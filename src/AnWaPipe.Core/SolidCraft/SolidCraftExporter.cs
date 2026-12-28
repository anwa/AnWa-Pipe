using System.Globalization;
using System.Text.Json.Nodes;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;

namespace AnWaPipe.Core.SolidCraft;

/// <summary>Files written by <see cref="SolidCraftExporter.ExportAsync"/>.</summary>
public sealed record ExportResult(string Drawing, string Design, string Step);

/// <summary>Creates library meshes, the assembly and the exploded drawing with SolidCraft.</summary>
public sealed class SolidCraftExporter(SolidCraftCli cli)
{
    private const string DrawingName = "Assembly";
    private const double ExplodedGap = 60;
    private const double MeshTolerance = 0.2;

    /// <summary>Writes the mesh of a part for the 3D view, with the fingerprint of its model in the header.</summary>
    public async Task WriteMeshAsync(Part part, string path, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<SolidCraftCommand> model = PartModel.Create(part);
        await cli.RunAsync(
            model,
            null,
            ["--out", path, "--chord", MeshTolerance.ToString(CultureInfo.InvariantCulture), "--curved-faces", "chord", "--flat-faces", "compact"],
            cancellationToken).ConfigureAwait(false);
        StlHeader.Write(path, PartModel.Fingerprint(model));
    }

    /// <summary>Writes the assembly as SolidCraft design and STEP and the exploded view with parts list as PDF.</summary>
    /// <param name="fileName">File name without extension.</param>
    public async Task<ExportResult> ExportAsync(PipeAssembly assembly, string title, string folder, string fileName, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(folder);
        var result = new ExportResult(
            Path.GetFullPath(Path.Combine(folder, fileName + ".pdf")),
            Path.GetFullPath(Path.Combine(folder, fileName + ".sc")),
            Path.GetFullPath(Path.Combine(folder, fileName + ".step")));

        DirectoryInfo work = Directory.CreateTempSubdirectory("AnWa-Pipe-");
        try
        {
            IReadOnlyList<PartInstance> parts = Instances(assembly, work.FullName);
            await Task.WhenAll(parts.DistinctBy(p => p.File).Select(p => cli.RunAsync(p.Model, null, ["--save", p.File], cancellationToken))).ConfigureAwait(false);

            // SolidCraft assigns the ids of parts, views and tables, so every stage reads those of the one before.
            string placed = Path.Combine(work.FullName, "placed.sc");
            JsonArray inserted = await cli.RunAsync(InsertCommands(parts), null, ["--save", placed], cancellationToken).ConfigureAwait(false);
            int[] occurrences = [.. inserted.Take(parts.Count).Select(r => Read<int>(r, "occurrence"))];

            ExplodedLayout exploded = ExplodedLayout.Create(assembly, ExplodedGap);
            DrawingLayout layout = DrawingLayout.Create(assembly, exploded);
            string drawn = Path.Combine(work.FullName, "drawn.sc");
            Vec3[] shifts = [.. exploded.Fittings, .. exploded.Pipes];
            JsonArray sheet = await cli.RunAsync(SheetCommands(occurrences, shifts, layout), placed, ["--save", drawn], cancellationToken).ConfigureAwait(false);

            JsonArray finished = await cli.RunAsync(
                FinishCommands(assembly, layout, occurrences, sheet, title, result.Drawing),
                drawn,
                ["--save", result.Design, "--out", result.Step],
                cancellationToken).ConfigureAwait(false);
            CheckPartsList(assembly, finished[0]);
            CheckBalloons(finished);
            return result;
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    /// <summary>Compares SolidCraft's parts list, which the drawing shows, with the one of the plan.</summary>
    internal static void CheckPartsList(PipeAssembly assembly, JsonNode? bom)
    {
        IEnumerable<PartsListRow> drawn = (bom?["rows"]?.AsArray() ?? []).Select(row => new PartsListRow(
            Read<string>(row, "part_number"), Read<string>(row, "description"), Read<int>(row, "count")));
        if (!PartsList.Create(assembly).ToHashSet().SetEquals(drawn))
        {
            throw new SolidCraftException("The parts list of the drawing does not match the plan.");
        }
    }

    private static void CheckBalloons(JsonArray results)
    {
        foreach (JsonNode? balloon in results.Where(r => r is JsonObject o && o.ContainsKey("balloon")))
        {
            if (Read<string>(balloon, "status") != "ok" || Read<string>(balloon, "row_status") != "ok")
            {
                throw new SolidCraftException("A position number of the drawing has no line in the parts list.");
            }
        }
    }

    /// <summary>All fittings, then all pipes; equal parts share one model file.</summary>
    private static IReadOnlyList<PartInstance> Instances(PipeAssembly assembly, string folder) =>
    [
        .. assembly.Fittings.Select(f => new PartInstance(
            Path.Combine(folder, f.Fitting.Id + ".sc"),
            f.Fitting.Id,
            f.Fitting.Id,
            PartTexts.Describe(f.Fitting),
            f.Placement,
            PartModel.Create(f.Fitting))),
        .. assembly.Pipes.Select(p => (Pipe: p, Name: $"{p.Pipe.Id} L{p.Length.Cut.ToString("0.###", CultureInfo.InvariantCulture)}")).Select(p => new PartInstance(
            Path.Combine(folder, p.Name + ".sc"),
            p.Name,
            p.Pipe.Pipe.Id,
            PartTexts.Describe(p.Pipe.Pipe, p.Pipe.Length),
            p.Pipe.Placement,
            PartModel.Create(p.Pipe.Pipe, p.Pipe.Length.Cut)))
    ];

    private static List<SolidCraftCommand> InsertCommands(IReadOnlyList<PartInstance> parts)
    {
        var commands = new List<SolidCraftCommand>();
        var inserted = new HashSet<string>();
        foreach (PartInstance part in parts)
        {
            Placement p = part.Placement;
            var parameters = new JsonObject
            {
                ["path"] = part.File,
                ["name"] = part.Name,
                ["matrix"] = new JsonArray(
                    p.XAxis.X, p.YAxis.X, p.ZAxis.X, p.Origin.X,
                    p.XAxis.Y, p.YAxis.Y, p.ZAxis.Y, p.Origin.Y,
                    p.XAxis.Z, p.YAxis.Z, p.ZAxis.Z, p.Origin.Z)
            };
            if (!inserted.Add(part.Name))
            {
                parameters["reuse"] = true;
            }

            commands.Add(new SolidCraftCommand("component.insert_design", parameters));
        }

        foreach (PartInstance part in parts.DistinctBy(p => p.Name))
        {
            commands.Add(new SolidCraftCommand("component.metadata.set", new JsonObject
            {
                ["component"] = part.Name,
                ["part_number"] = part.ArticleNumber,
                ["description"] = part.Description
            }));
        }

        return commands;
    }

    private static List<SolidCraftCommand> SheetCommands(int[] occurrences, Vec3[] shifts, DrawingLayout layout)
    {
        // The first fitting stays in place; SolidCraft gets only parts that move.
        JsonArray moves = [.. occurrences.Zip(shifts).Where(m => m.Second != Vec3.Zero)
            .Select(m => (JsonNode)new JsonObject { ["occurrence"] = m.First, ["translate"] = PartModel.Array(m.Second) })];
        return
        [
            new SolidCraftCommand("explode.create", new JsonObject { ["name"] = "Exploded", ["moves"] = moves }),
            new SolidCraftCommand("drawing.create", new JsonObject
            {
                ["template"] = "iso-a3-assembly",
                ["language"] = L.Language,
                ["name"] = DrawingName,
                ["first_sheet_name"] = DrawingName,
                ["projection"] = "first",
                ["reply"] = "short"
            }),
            new SolidCraftCommand("drawing.view.base", new JsonObject
            {
                ["sheet"] = DrawingName,
                ["view"] = "iso",
                ["exploded"] = "Exploded",
                ["position_mm"] = new JsonArray(150, 160),
                ["scale"] = $"1:{layout.Scale.ToString(CultureInfo.InvariantCulture)}"
            }),

            // Grouped by definition: by article number, pipes of different lengths would become one line.
            new SolidCraftCommand("drawing.table.add", new JsonObject
            {
                ["sheet"] = DrawingName,
                ["kind"] = "parts_list",
                ["set"] = new JsonObject { ["list"] = new JsonObject { ["group_by"] = "definition" }, ["columns"] = SheetTexts.Columns() }
            }),
            new SolidCraftCommand("drawing.inspect", [])
        ];
    }

    private static List<SolidCraftCommand> FinishCommands(PipeAssembly assembly, DrawingLayout layout, int[] occurrences, JsonArray sheet, string title, string pdf)
    {
        string view = Read<string>(sheet[2], "view");
        string table = Read<string>(sheet[3], "table");
        JsonObject titleBlock = sheet[4]?["sheets"]?[0]?["title_block"] as JsonObject
            ?? throw new SolidCraftException("The drawing template has no title block.");

        var commands = new List<SolidCraftCommand>
        {
            new("assembly.bom", new JsonObject { ["group_by"] = "definition" }),
            new("drawing.open", new JsonObject { ["drawing"] = DrawingName, ["reply"] = "short" }),
            new("drawing.sheet.set", new JsonObject
            {
                ["sheet"] = DrawingName,
                ["title_block"] = SheetTexts.Translate(titleBlock),
                ["title_block_overrides"] = SheetTexts.TitleBlockValues(title)
            })
        };
        foreach (Balloon balloon in layout.Balloons)
        {
            int occurrence = occurrences[balloon.IsPipe ? assembly.Fittings.Count + balloon.Index : balloon.Index];
            commands.Add(new SolidCraftCommand("drawing.balloon.add", new JsonObject
            {
                ["view"] = view,
                ["parts_list"] = table,
                ["edge"] = new JsonObject { ["point"] = PartModel.Array(balloon.Edge), ["path"] = new JsonArray(occurrence) },
                ["at_edge"] = "picked",
                ["at"] = new JsonArray(balloon.Circle.X, balloon.Circle.Y)
            }));
        }

        commands.Add(new SolidCraftCommand("drawing.export", new JsonObject { ["format"] = "pdf", ["path"] = pdf }));
        return commands;
    }

    private static T Read<T>(JsonNode? node, string property)
    {
        try
        {
            if (node?[property] is JsonNode value)
            {
                return value.GetValue<T>();
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or FormatException)
        {
            throw new SolidCraftException($"SolidCraft gave an unexpected value for \"{property}\".", exception);
        }

        throw new SolidCraftException($"The answer of SolidCraft has no \"{property}\".");
    }

    private sealed record PartInstance(string File, string Name, string ArticleNumber, string Description, Placement Placement, IReadOnlyList<SolidCraftCommand> Model);
}
