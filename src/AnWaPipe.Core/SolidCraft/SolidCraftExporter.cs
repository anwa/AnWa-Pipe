using System.Globalization;
using System.Text.Json.Nodes;

using AnWaPipe.Core.Drawings;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;

using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AnWaPipe.Core.SolidCraft;

/// <summary>Files written by <see cref="SolidCraftExporter.ExportAsync"/>; the models are null when they were not wanted.</summary>
public sealed record ExportResult(string Drawing, string? Design, string? Step);

/// <summary>Creates library meshes and the drawings and 3D models of a plan with SolidCraft.</summary>
public sealed class SolidCraftExporter(SolidCraftCli cli)
{
    private const double MeshTolerance = 0.2;
    private const string DrawingName = "Assembly";
    private const string ExplodedName = "Exploded";

    /// <summary>Points of a dimension set that SolidCraft accepts.</summary>
    private const int MostTargets = 64;

    /// <summary>SolidCraft processes at the same time.</summary>
    private static readonly int s_processes = Math.Clamp(Environment.ProcessorCount / 2, 1, 6);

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

    /// <summary>Writes all sheets into one PDF and, when wanted, the room with its pipes as SolidCraft design and STEP beside it.</summary>
    /// <param name="pdf">Path of the PDF; the models get the same name with their own extension.</param>
    /// <param name="progress">Receives the finished share from 0 to 1.</param>
    public async Task<ExportResult> ExportAsync(DrawingSet set, string pdf, bool withModels, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        pdf = Path.GetFullPath(pdf);
        Directory.CreateDirectory(Path.GetDirectoryName(pdf)!);
        DirectoryInfo work = Directory.CreateTempSubdirectory("AnWa-Pipe-");
        try
        {
            string folder = work.FullName;
            (Dictionary<string, string> files, List<(string File, IReadOnlyList<SolidCraftCommand> Model)> models) = Models(set, folder);
            int steps = models.Count + (set.Exploded.Count * 3) + 6;
            int done = 0;
            await Parallel.ForEachAsync(models, Options(cancellationToken), async (model, token) =>
            {
                await cli.RunAsync(model.Model, null, ["--save", model.File], token).ConfigureAwait(false);
                Report();
            }).ConfigureAwait(false);

            string rooms = Path.Combine(folder, "room.pdf");
            string design = Path.Combine(folder, "room.sc");
            string step = Path.Combine(folder, "room.step");
            string[] exploded = [.. set.Exploded.Select((_, i) => Path.Combine(folder, $"exploded{i}.pdf"))];
            IEnumerable<Func<CancellationToken, Task>> jobs =
            [
                token => ExportRoomsAsync(set, files, folder, rooms, design, withModels ? step : null, () => { Report(); Report(); }, token),
                .. set.Exploded.Select((sheet, i) => (Func<CancellationToken, Task>)(token =>
                    ExportExplodedAsync(sheet, files, Path.Combine(folder, $"exploded{i}"), exploded[i], new SheetNumber(set.Rooms.Count + i + 1, set.SheetCount), set.Name, Report, token)))
            ];
            await Parallel.ForEachAsync(jobs, Options(cancellationToken), async (job, token) => await job(token).ConfigureAwait(false)).ConfigureAwait(false);

            string merged = Path.Combine(folder, "merged.pdf");
            Merge([rooms, .. exploded], merged, set);

            // The finished files replace older ones only after everything has succeeded.
            File.Copy(merged, pdf, overwrite: true);
            if (!withModels)
            {
                return new ExportResult(pdf, null, null);
            }

            var result = new ExportResult(pdf, Path.ChangeExtension(pdf, ".sc"), Path.ChangeExtension(pdf, ".step"));
            File.Copy(design, result.Design!, overwrite: true);
            File.Copy(step, result.Step!, overwrite: true);
            return result;

            void Report() => progress?.Report(Math.Min(1, Interlocked.Increment(ref done) / (double)steps));
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    /// <summary>Compares SolidCraft's parts list, which the drawing shows, with the one of the plan.</summary>
    internal static void CheckPartsList(IReadOnlyList<PartsListRow> expected, JsonNode? bom)
    {
        IEnumerable<PartsListRow> drawn = (bom?["rows"]?.AsArray() ?? []).Select(row => new PartsListRow(
            Read<string>(row, "part_number"), Read<string>(row, "description"), Read<int>(row, "count")));
        if (!expected.ToHashSet().SetEquals(drawn))
        {
            throw new SolidCraftException("The parts list of the drawing does not match the plan.");
        }
    }

    private static ParallelOptions Options(CancellationToken cancellationToken) =>
        new() { MaxDegreeOfParallelism = s_processes, CancellationToken = cancellationToken };

    /// <summary>One model file for every different body; fittings of the same type share one.</summary>
    private static (Dictionary<string, string> Files, List<(string File, IReadOnlyList<SolidCraftCommand> Model)> Models) Models(DrawingSet set, string folder)
    {
        var files = new Dictionary<string, string>();
        var models = new List<(string File, IReadOnlyList<SolidCraftCommand> Model)>();
        foreach (RoomBody body in set.Bodies)
        {
            string file = Path.Combine(folder, $"part{files.Count}.sc");
            if (files.TryAdd(body.Name, file))
            {
                models.Add((file, PartModel.Create(body.Solids)));
            }
        }

        return (files, models);
    }

    private static void CheckMarks(JsonArray results)
    {
        foreach (JsonNode? mark in results.Where(r => r is JsonObject o && (o.ContainsKey("balloon") || o.ContainsKey("dimension") || o.ContainsKey("note"))))
        {
            if (Read<string>(mark, "status") != "ok" || (mark is JsonObject o && o.ContainsKey("balloon") && Read<string>(mark, "row_status") != "ok"))
            {
                throw new SolidCraftException("A dimension, text or position number of the drawing has lost its part.");
            }
        }
    }

    private static List<SolidCraftCommand> InsertCommands(IEnumerable<(string Name, Placement Placement)> parts, Dictionary<string, string> files)
    {
        var commands = new List<SolidCraftCommand>();
        var inserted = new HashSet<string>();
        foreach ((string name, Placement p) in parts)
        {
            var parameters = new JsonObject
            {
                ["path"] = files[name],
                ["name"] = name,
                ["matrix"] = new JsonArray(
                    p.XAxis.X, p.YAxis.X, p.ZAxis.X, p.Origin.X,
                    p.XAxis.Y, p.YAxis.Y, p.ZAxis.Y, p.Origin.Y,
                    p.XAxis.Z, p.YAxis.Z, p.ZAxis.Z, p.Origin.Z)
            };
            if (!inserted.Add(name))
            {
                parameters["reuse"] = true;
            }

            commands.Add(new SolidCraftCommand("component.insert_design", parameters));
        }

        return commands;
    }

    private async Task ExportRoomsAsync(
        DrawingSet set, Dictionary<string, string> files, string folder, string pdf, string design, string? step, Action report, CancellationToken cancellationToken)
    {
        // SolidCraft assigns the ids of parts and views, so every stage reads those of the one before.
        string placed = Path.Combine(folder, "room-placed.sc");
        List<SolidCraftCommand> insert = InsertCommands(set.Bodies.Select(b => (b.Name, b.Placement)), files);
        foreach (IGrouping<BodyKind, RoomBody> group in set.Bodies.GroupBy(b => b.Kind))
        {
            insert.Add(new SolidCraftCommand("appearance.assign", new JsonObject
            {
                ["components"] = new JsonArray([.. group.Select(b => b.Name).Distinct().Select(n => (JsonNode)n)]),
                ["color"] = Color(group.Key)
            }));
        }

        JsonArray inserted = await cli.RunAsync(insert, null, ["--save", placed], cancellationToken).ConfigureAwait(false);
        int[] occurrences = [.. inserted.Take(set.Bodies.Count).Select(r => Read<int>(r, "occurrence"))];
        report();

        string drawn = Directory.CreateDirectory(Path.Combine(folder, "room")).FullName + @"\AnWa-Pipe.sc";
        try
        {
            await DrawRoomsAsync(set, occurrences, placed, drawn, pdf, design, step, true, report, cancellationToken).ConfigureAwait(false);
        }
        catch (SolidCraftException exception) when (exception.Message.Contains("LimitExceeded", StringComparison.Ordinal))
        {
            // SolidCraft limits the triangles of a shaded picture. A large plan shows its overview with lines instead.
            await DrawRoomsAsync(set, occurrences, placed, drawn, pdf, design, step, false, () => { }, cancellationToken).ConfigureAwait(false);
            report();
        }
    }

    private async Task DrawRoomsAsync(
        DrawingSet set, int[] occurrences, string placed, string drawn, string pdf, string design, string? step, bool shaded, Action report, CancellationToken cancellationToken)
    {
        JsonArray sheets = await cli.RunAsync(RoomViews(set, occurrences, shaded), placed, ["--save", drawn], cancellationToken).ConfigureAwait(false);
        report();

        string[] views = [.. sheets.Where(r => r is JsonObject o && o.ContainsKey("view")).Select(r => Read<string>(r, "view"))];
        var commands = new List<SolidCraftCommand> { Open() };
        for (int i = 0; i < set.Rooms.Count; i++)
        {
            RoomSheet sheet = set.Rooms[i];
            commands.Add(TitleBlock(SheetName(i), TitleBlockOf(sheets[^1], i), sheet.Title, set.Name, L.T("Building drawing"), new SheetNumber(i + 1, set.SheetCount), string.Empty));
            AddDimensions(commands, sheet, views[i], occurrences, set.Bodies);
            commands.AddRange(sheet.Notes.Select(n => n.Part < 0 ? Note(n, views[i], 0) : Note(n with { Edge = EdgePoint(set.Bodies[n.Part].Pipe, n.Edge) }, views[i], occurrences[n.Part])));
            commands.Add(Remark(SheetName(i), sheet.Remark));
        }

        commands.Add(Export(pdf));
        CheckMarks(await cli.RunAsync(commands, drawn, step is null ? [] : ["--save", design, "--out", step], cancellationToken).ConfigureAwait(false));
        report();
    }

    private static List<SolidCraftCommand> RoomViews(DrawingSet set, int[] occurrences, bool shaded)
    {
        List<SolidCraftCommand> commands = [CreateDrawing(SheetName(0))];
        for (int i = 0; i < set.Rooms.Count; i++)
        {
            RoomSheet sheet = set.Rooms[i];
            if (i > 0)
            {
                commands.Add(new SolidCraftCommand("drawing.sheet.add", new JsonObject { ["name"] = SheetName(i) }));
            }

            JsonObject view = View(SheetName(i), sheet.View, sheet.Centre, sheet.Scale);
            view["hide"] = new JsonArray([.. sheet.Hidden.Select(h => (JsonNode)new JsonArray(occurrences[h]))]);
            if (shaded && sheet.View == ViewDirection.Isometric)
            {
                view["visual_style"] = "shaded_visible";
            }

            commands.Add(new SolidCraftCommand("drawing.view.base", view));
        }

        commands.Add(new SolidCraftCommand("drawing.inspect", []));
        return commands;
    }

    private static void AddDimensions(List<SolidCraftCommand> commands, RoomSheet sheet, string view, int[] occurrences, IReadOnlyList<RoomBody> bodies)
    {
        int floor = Enumerable.Range(0, bodies.Count).First(i => bodies[i].Kind == BodyKind.Floor);
        AddOrdinates(sheet.Across, "horizontal");
        AddOrdinates(sheet.Upwards, "vertical");
        if (sheet.ShowsSize)
        {
            Vec3 size = ((Block)bodies[floor].Solids[0]).Size;
            AddSize(new Vec3(0, size.Y, 0), new Vec3(size.X, size.Y, 0), "horizontal", 12);
            AddSize(new Vec3(size.X, 0, 0), new Vec3(size.X, size.Y, 0), "vertical", -14);
        }

        void AddOrdinates(IReadOnlyList<MeasuredPoint> points, string direction)
        {
            foreach (MeasuredPoint[] chunk in points.Chunk(MostTargets))
            {
                var dimension = new JsonObject
                {
                    ["view"] = view,
                    ["kind"] = new JsonObject
                    {
                        ["ordinate"] = new JsonObject
                        {
                            ["origin"] = Corner(Vec3.Zero, floor),
                            ["targets"] = new JsonArray([.. chunk.Select(p => (JsonNode)(p.IsCircle
                                ? new JsonObject { ["centre"] = new JsonObject { ["point"] = PartModel.Array(EdgePoint(bodies[p.Body].Pipe, p.Point)) }, ["path"] = new JsonArray(occurrences[p.Body]) }
                                : Corner(p.Point, p.Body)))]),
                            ["direction"] = direction
                        }
                    },
                    ["decimals"] = 0
                };
                if (sheet.MeasuresBesideRoom)
                {
                    // Negative: below and on the right, where only the empty room is crossed.
                    dimension["offset_mm"] = -10;
                }

                commands.Add(new SolidCraftCommand("drawing.dimension.add", dimension));
            }
        }

        void AddSize(Vec3 from, Vec3 to, string direction, double offset) =>
            commands.Add(new SolidCraftCommand("drawing.dimension.add", new JsonObject
            {
                ["view"] = view,
                ["kind"] = new JsonObject { ["linear"] = new JsonObject { ["a"] = Corner(from, floor), ["b"] = Corner(to, floor), ["direction"] = direction } },
                ["offset_mm"] = offset,
                ["decimals"] = 0
            }));

        JsonObject Corner(Vec3 point, int body) => new() { ["point"] = PartModel.Array(point), ["path"] = new JsonArray(occurrences[body]) };
    }

    private async Task ExportExplodedAsync(
        ExplodedSheet sheet, Dictionary<string, string> files, string work, string pdf, SheetNumber number, string plan, Action report, CancellationToken cancellationToken)
    {
        string placed = work + "-placed.sc";
        List<SolidCraftCommand> insert = InsertCommands(sheet.Parts.Select(p => (p.Name, p.Placement)), files);
        foreach (ExplodedPart part in sheet.Parts.DistinctBy(p => p.Name))
        {
            insert.Add(new SolidCraftCommand("component.metadata.set", new JsonObject
            {
                ["component"] = part.Name,
                ["part_number"] = part.Part.Id,
                ["description"] = part.Description
            }));
        }

        JsonArray inserted = await cli.RunAsync(insert, null, ["--save", placed], cancellationToken).ConfigureAwait(false);
        int[] occurrences = [.. inserted.Take(sheet.Parts.Count).Select(r => Read<int>(r, "occurrence"))];
        report();

        string drawn = Path.Combine(Directory.CreateDirectory(work).FullName, "AnWa-Pipe.sc");
        JsonArray views = await cli.RunAsync(ExplodedViews(sheet, occurrences), placed, ["--save", drawn], cancellationToken).ConfigureAwait(false);
        report();

        string view = Read<string>(views[^3], "view");
        string table = Read<string>(views[^2], "table");
        List<SolidCraftCommand> commands =
        [
            new("assembly.bom", new JsonObject { ["group_by"] = "definition" }),
            Open(),
            TitleBlock(DrawingName, TitleBlockOf(views[^1], 0), sheet.Title, plan, L.T("Exploded view"), number, L.T("Cut lengths: see parts list")),
            .. sheet.Balloons.Select(balloon => new SolidCraftCommand("drawing.balloon.add", new JsonObject
            {
                ["view"] = view,
                ["parts_list"] = table,
                ["edge"] = new JsonObject { ["point"] = PartModel.Array(EdgePoint(sheet.Parts[balloon.Part].Pipe, balloon.Edge)), ["path"] = new JsonArray(occurrences[balloon.Part]) },
                ["at_edge"] = "picked",
                ["at"] = new JsonArray(balloon.Centre.X, balloon.Centre.Y)
            })),
            .. sheet.Notes.Select(n => Note(n with { Edge = EdgePoint(sheet.Parts[n.Part].Pipe, n.Edge) }, view, occurrences[n.Part])),
            Export(pdf)
        ];
        JsonArray finished = await cli.RunAsync(commands, drawn, [], cancellationToken).ConfigureAwait(false);
        CheckPartsList(sheet.PartsList, finished[0]);
        CheckMarks(finished);
        report();
    }

    /// <summary>
    /// SolidCraft finds an edge within about 0.1 % of the size of its part. At a long pipe that is more than the wall,
    /// so the point moves outwards until only the outer edge is near enough.
    /// </summary>
    internal static Vec3 EdgePoint(PlacedPipe? pipe, Vec3 edge)
    {
        if (pipe is null || pipe.Length.Cut < 1500)
        {
            return edge;
        }

        // A bent hose is smaller than it is long.
        Vec3[] seams = [.. pipe.Seams.Select(s => s.Point)];
        double size = seams.Max(a => seams.Max(b => (a - b).Length));
        Vec3 radial = edge - seams.MinBy(s => (edge - s).Length);
        return edge + (radial * (size * 0.0008 / radial.Length));
    }

    private static List<SolidCraftCommand> ExplodedViews(ExplodedSheet sheet, int[] occurrences)
    {
        JsonArray moves = [.. occurrences.Zip(sheet.Parts).Where(m => m.Second.Shift != Vec3.Zero)
            .Select(m => (JsonNode)new JsonObject { ["occurrence"] = m.First, ["translate"] = PartModel.Array(m.Second.Shift) })];
        JsonObject view = View(DrawingName, ViewDirection.Isometric, ExplodedSheet.Area.Centre, sheet.Scale);
        List<SolidCraftCommand> commands = [];
        if (moves.Count > 0)
        {
            // A single pipe between two devices has nothing to pull apart, and SolidCraft refuses it.
            view["exploded"] = ExplodedName;
            commands.Add(new SolidCraftCommand("explode.create", new JsonObject { ["name"] = ExplodedName, ["moves"] = moves }));
        }

        return
        [
            .. commands,
            CreateDrawing(DrawingName),
            new("drawing.view.base", view),

            // Grouped by definition: by article number, pipes of different lengths would become one line.
            new("drawing.table.add", new JsonObject
            {
                ["sheet"] = DrawingName,
                ["kind"] = "parts_list",
                ["set"] = new JsonObject { ["list"] = new JsonObject { ["group_by"] = "definition" }, ["columns"] = SheetTexts.Columns(), ["cap_mm"] = 2.5, ["row_height_mm"] = 5.5 }
            }),
            new("drawing.inspect", [])
        ];
    }

    private static string SheetName(int index) => $"Sheet {index + 1}";

    private static SolidCraftCommand CreateDrawing(string sheet) => new("drawing.create", new JsonObject
    {
        ["template"] = "iso-a3-assembly",
        ["language"] = L.Language,
        ["name"] = DrawingName,
        ["first_sheet_name"] = sheet,
        ["projection"] = "first",
        ["reply"] = "short"
    });

    private static SolidCraftCommand Open() => new("drawing.open", new JsonObject { ["drawing"] = DrawingName, ["reply"] = "short" });

    private static SolidCraftCommand Export(string pdf) => new("drawing.export", new JsonObject { ["format"] = "pdf", ["path"] = pdf });

    private static JsonObject View(string sheet, ViewDirection view, PaperPoint centre, int scale) => new()
    {
        ["sheet"] = sheet,
        ["view"] = view.Name,
        ["position_mm"] = new JsonArray(centre.X, centre.Y),
        ["scale"] = $"1:{scale.ToString(CultureInfo.InvariantCulture)}"
    };

    private static JsonObject TitleBlockOf(JsonNode? inspected, int sheet) =>
        inspected?["sheets"]?[sheet]?["title_block"] as JsonObject ?? throw new SolidCraftException("The drawing template has no title block.");

    private static SolidCraftCommand TitleBlock(string sheet, JsonObject block, string title, string plan, string type, SheetNumber number, string remark) =>
        new("drawing.sheet.set", new JsonObject
        {
            ["sheet"] = sheet,
            ["title_block"] = SheetTexts.Translate(block),
            ["title_block_overrides"] = SheetTexts.TitleBlockValues(title, plan, type, number.ToString(), remark)
        });

    private static SolidCraftCommand Note(DrawingNote note, string view, int occurrence) => new("drawing.note.add", new JsonObject
    {
        ["anchor"] = note.Part < 0
            ? new JsonObject { ["view"] = view }
            : new JsonObject
            {
                ["edge"] = new JsonObject
                {
                    ["view"] = view,
                    ["edge"] = new JsonObject { ["point"] = PartModel.Array(note.Edge), ["path"] = new JsonArray(occurrence) }
                }
            },
        ["at"] = new JsonArray(note.Centre.X, note.Centre.Y),
        ["at_edge"] = "picked",
        ["align"] = "centre",
        ["cap_mm"] = ExplodedSheet.TextHeight,
        ["content"] = note.Text
    });

    /// <summary>A text beside the title block.</summary>
    private static SolidCraftCommand Remark(string sheet, string text) => new("drawing.note.add", new JsonObject
    {
        ["anchor"] = new JsonObject { ["sheet"] = sheet },
        ["at"] = new JsonArray(16, 22),
        ["cap_mm"] = 2.5,
        ["wrap_mm"] = 215,
        ["content"] = text
    });

    private static string Color(BodyKind kind) => kind switch
    {
        BodyKind.Floor => "#d9d9d6",
        BodyKind.Wall => "#ecebe6",
        BodyKind.Device => "#9db4d6",
        BodyKind.Pool => "#bfe0ea",
        BodyKind.Fitting => "#3d4149",
        _ => "#6b717c"
    };

    private static void Merge(IReadOnlyList<string> files, string path, DrawingSet set)
    {
        using var merged = new PdfDocument();
        merged.Info.Title = set.Name;
        merged.Info.Creator = "AnWa-Pipe";
        foreach (string file in files)
        {
            using PdfDocument source = PdfReader.Open(file, PdfDocumentOpenMode.Import);
            foreach (PdfPage page in source.Pages)
            {
                merged.AddPage(page);
            }
        }

        if (merged.PageCount != set.SheetCount)
        {
            throw new SolidCraftException("The drawing does not have all sheets.");
        }

        for (int i = 0; i < merged.PageCount; i++)
        {
            merged.Outlines.Add(i < set.Rooms.Count ? set.Rooms[i].Title : set.Exploded[i - set.Rooms.Count].Title, merged.Pages[i]);
        }

        merged.Save(path);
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

    private readonly record struct SheetNumber(int Number, int Count)
    {
        public override string ToString() => $"{Number}/{Count}";
    }
}
