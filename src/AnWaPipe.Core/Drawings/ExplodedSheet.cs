using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Drawings;

/// <summary>A pipe or fitting of an exploded view.</summary>
/// <param name="Name">Equal parts have the same name; every pipe has its own.</param>
/// <param name="Description">The text of its line in the parts list.</param>
/// <param name="Shift">Displacement in the exploded view.</param>
public sealed record ExplodedPart(string Name, string Description, PlacedPipe? Pipe, PlacedFitting? Fitting, Vec3 Shift)
{
    public Part Part => Pipe?.Pipe ?? Fitting!.Fitting;

    public Placement Placement => Pipe?.Placement ?? Fitting!.Placement;

    internal IEnumerable<PaperStroke> Strokes(ViewDirection view)
    {
        PaperPoint shift = view.Project(Shift);
        IEnumerable<PaperStroke> strokes = Pipe is not null ? Outline.Strokes(Pipe, view) : Outline.Strokes(Fitting!, view);
        return strokes.Select(s => s with { From = s.From + shift, To = s.To + shift });
    }

    internal IEnumerable<PaperPoint> Outlines(ViewDirection view)
    {
        PaperPoint shift = view.Project(Shift);
        return (Pipe is not null ? Outline.Points(Pipe, view) : Outline.Points(Fitting!.Fitting.Model, Fitting.Placement, view)).Select(p => p + shift);
    }

    /// <summary>The points of the part where a leader can end, in the assembled state.</summary>
    internal IEnumerable<Vec3> Rims(ViewDirection view)
    {
        if (Pipe is not null)
        {
            return view.Rim(Pipe.Placement.Origin, Pipe.Placement.XAxis, Pipe.Diameter).Concat(view.Rim(Pipe.End, Pipe.EndDirection, Pipe.Diameter));
        }

        if (Fitting!.Fitting.Data.Kind == PartKind.PipeClip)
        {
            // The ring of a clip is open at the top and ends in the foot, so the leader ends at the bottom edges of the foot.
            Block foot = Fitting.Fitting.Model.OfType<Block>().First(b => !b.Cut);
            Vec3 half = foot.Size * 0.5;
            return new[] { Vec3.UnitX * half.X, Vec3.UnitX * -half.X, Vec3.UnitY * half.Y, Vec3.UnitY * -half.Y }
                .Where(side => Fitting.Placement.Direction(side).Dot(view.TowardsViewer) > 1e-6)
                .Select(side => Fitting.Placement.Point(foot.Centre + side - (Vec3.UnitZ * half.Z)));
        }

        return Fitting.Fitting.Connections.SelectMany((c, i) => view.Rim(Fitting.RimPoint(i), Fitting.Direction(i), c.RimDiameter));
    }
}

/// <summary>A position number: a circle of 10 mm with the line of the parts list.</summary>
/// <param name="Part">Index in the parts of the sheet.</param>
/// <param name="Edge">Point on an edge of the part in the assembled state.</param>
/// <param name="Centre">Centre of the circle on paper, from the centre of the view.</param>
public sealed record Balloon(int Part, Vec3 Edge, PaperPoint Centre);

/// <summary>A text with a leader.</summary>
/// <param name="Part">Index of the part or body that the leader points at, or -1 without a leader.</param>
/// <param name="Edge">Point on an edge of the part in the assembled state.</param>
/// <param name="Centre">Centre of the text on paper, from the centre of the view.</param>
public sealed record DrawingNote(string Text, int Part, Vec3 Edge, PaperPoint Centre);

/// <summary>An exploded view of a pipe run, or of a part of a long one, with its parts list.</summary>
public sealed record ExplodedSheet(string Title, IReadOnlyList<ExplodedPart> Parts, int Scale, IReadOnlyList<Balloon> Balloons, IReadOnlyList<DrawingNote> Notes)
{
    /// <summary>The part of the A3 sheet beside the parts list and above the title block.</summary>
    public static readonly PaperRect Area = new(new PaperPoint(14, 60), new PaperPoint(262, 283));

    private const double BalloonSize = 10;

    /// <summary>Room around the parts for the position numbers.</summary>
    private const double Margin = 18;

    /// <summary>The parts move apart by the depth of a socket and this distance on paper.</summary>
    private const double Gap = 5;

    private const double Socket = 35;

    /// <summary>The lines of the parts list that fit above the title block.</summary>
    private const int MostPipes = 16;

    private static readonly ViewDirection s_view = ViewDirection.Isometric;
    private static readonly int[] s_scales = [5, 10, 15, 20, 25, 50, 100];

    /// <summary>A pipe run is spread over several sheets before it becomes smaller than this.</summary>
    private const int SmallestScale = 15;

    public IReadOnlyList<PartsListRow> PartsList =>
        [.. Parts.GroupBy(p => (p.Part.Id, p.Description)).Select(g => new PartsListRow(g.Key.Id, g.Key.Description, g.Count()))];

    /// <summary>The sheets of all pipe runs, in the order of the plan.</summary>
    public static IReadOnlyList<ExplodedSheet> Create(RoomPlan plan, PlanModel model, IReadOnlyList<CutPiece> pieces) =>
        [.. plan.Routes.SelectMany(route => Create(plan, route, Links(route, model, pieces)))];

    /// <summary>A pipe with the fittings that appear together with it.</summary>
    private sealed record Link(PlacedPipe Pipe, int Number, string Description, PlacedFitting? Before, IReadOnlyList<PlacedFitting> Around, PlacedFitting? After);

    private static List<Link> Links(PipeRoute route, PlanModel model, IReadOnlyList<CutPiece> pieces)
    {
        List<Link> links = [];
        HashSet<int> used = [];
        List<PlacedFitting> clips = [.. model.Fittings.Where(f => f.Route == route.Id && !model.Pipes.Any(p => IsAt(p, f))).Select(f => f.Fitting)];
        for (int i = 0; i < model.Pipes.Count; i++)
        {
            PlannedPipe planned = model.Pipes[i];
            if (planned.Route != route.Id)
            {
                continue;
            }

            PlacedPipe pipe = planned.Pipe;
            PlacedFitting? before = Take(pipe.StartFitting);
            PlacedFitting[] around = [.. clips.Where(c => Holds(pipe, c))];
            clips.RemoveAll(around.Contains);
            string length = Math.Round(pipe.Length.Cut, 1, MidpointRounding.AwayFromZero).ToString("0.#", L.Culture);
            string description = pipe.IsHose ? L.F($"Hose {pieces[i].Number}: {length} mm") : L.F($"Cut piece {pieces[i].Number}: {length} mm");
            if (pieces[i].IsCutToFit)
            {
                description += ", " + L.T("measure on site");
            }

            if (!planned.IsConfirmed)
            {
                description += ", " + L.T("not confirmed");
            }

            links.Add(new Link(pipe, pieces[i].Number, description, before, around, Take(pipe.EndFitting)));
        }

        return links;

        // The tee at the end of a branch belongs to the other pipe run.
        PlacedFitting? Take(int fitting) =>
            fitting >= 0 && model.Fittings[fitting].Route == route.Id && used.Add(fitting) ? model.Fittings[fitting].Fitting : null;

        bool IsAt(PlannedPipe pipe, PlannedFitting fitting) =>
            (pipe.Pipe.StartFitting >= 0 && model.Fittings[pipe.Pipe.StartFitting] == fitting) || (pipe.Pipe.EndFitting >= 0 && model.Fittings[pipe.Pipe.EndFitting] == fitting);
    }

    /// <summary>True when a part around the pipe sits on this pipe.</summary>
    private static bool Holds(PlacedPipe pipe, PlacedFitting clip)
    {
        Vec3 local = pipe.Placement.Local(clip.Placement.Origin);
        return pipe.Course.Any(p => p.Centre is null && (local - p.Start).Dot(p.Direction) is double along && along >= 0 && along <= p.Length && (p.At(along).Point - local).Length < 1);
    }

    private static List<ExplodedSheet> Create(RoomPlan plan, PipeRoute route, List<Link> links)
    {
        List<(List<ExplodedPart> Parts, int Scale)> chunks = [];
        for (int first = 0; first < links.Count;)
        {
            int count = 1;
            (List<ExplodedPart> Parts, int Scale) chunk = Layout(links.GetRange(first, 1));
            while (first + count < links.Count && count < MostPipes && Layout(links.GetRange(first, count + 1)) is { Scale: <= SmallestScale } longer)
            {
                chunk = longer;
                count++;
            }

            chunks.Add(chunk);
            first += count;
        }

        List<ExplodedSheet> sheets = [];
        for (int i = 0; i < chunks.Count; i++)
        {
            string title = chunks.Count == 1 ? route.Name : L.F($"{route.Name}, part {i + 1} of {chunks.Count}");
            string start = i == 0 ? L.F($"From: {End(plan, route.Start)}") : L.T("Continued from the previous sheet");
            string end = i == chunks.Count - 1 ? L.F($"To: {End(plan, route.End)}") : L.T("Continued on the next sheet");
            sheets.Add(Create(title, chunks[i].Parts, chunks[i].Scale, start, end));
        }

        return sheets;
    }

    private static string End(RoomPlan plan, RouteEnd end) => end switch
    {
        PortEnd port when plan.FindDevice(port.Device) is { } device => $"{device.Name}, {device.Ports[port.Port].Name}",
        BranchEnd branch when plan.FindRoute(branch.Route) is { } route => L.F($"tee in {route.Name}"),
        OpenEnd open => open.Kind == OpenEndKind.Cap ? L.T("cap") : L.T("open end"),
        _ => string.Empty
    };

    /// <summary>Moves the parts apart along the pipes and chooses the largest scale that fits.</summary>
    private static (List<ExplodedPart> Parts, int Scale) Layout(List<Link> links)
    {
        List<ExplodedPart> parts = [];
        foreach (int scale in s_scales)
        {
            parts = Explode(links, Socket + (Gap * scale));
            PaperRect bounds = PaperRect.Around([.. parts.SelectMany(p => p.Outlines(s_view))]);
            if (bounds.Width / scale <= Area.Width - (2 * Margin) && bounds.Height / scale <= Area.Height - (2 * Margin))
            {
                return (parts, scale);
            }
        }

        throw new InvalidOperationException(L.T("A pipe is too long for a drawing sheet."));
    }

    private static List<ExplodedPart> Explode(List<Link> links, double gap)
    {
        List<ExplodedPart> parts = [];
        Vec3 shift = Vec3.Zero;
        foreach (Link link in links)
        {
            AddFitting(link.Before, shift);
            shift += link.Pipe.Placement.XAxis * gap;
            parts.Add(new ExplodedPart(PieceName(link.Number), link.Description, link.Pipe, null, shift));
            foreach (PlacedFitting clip in link.Around)
            {
                // Away from the pipe, towards the foot of the clip.
                AddFitting(clip, shift - (clip.Placement.ZAxis * (gap + clip.Fitting.Connections[0].RimDiameter)));
            }

            shift += link.Pipe.EndDirection * gap;
            AddFitting(link.After, shift);
        }

        // The first part keeps its place; a pipe that is alone does not move at all.
        Vec3 start = parts[0].Shift;
        return [.. parts.Select(p => p with { Shift = p.Shift - start })];

        void AddFitting(PlacedFitting? fitting, Vec3 at)
        {
            if (fitting is not null)
            {
                parts.Add(new ExplodedPart(fitting.Fitting.Id, PartTexts.Describe(fitting.Fitting), null, fitting, at));
            }
        }
    }

    private static ExplodedSheet Create(string title, List<ExplodedPart> parts, int scale, string start, string end)
    {
        PaperPoint centre = PaperRect.Around([.. parts.SelectMany(p => p.Outlines(s_view))]).Centre;
        int last = parts.FindLastIndex(p => p.Pipe is not null || PlanParts.IsAtPipeEnd(p.Part));
        int[] numbered = [.. Enumerable.Range(0, parts.Count).DistinctBy(i => parts[i].Name)];
        Label[] labels =
        [
            .. numbered.Select(i => new Label(Targets(i), BalloonSize, BalloonSize)),
            TextLabel(start, Ends(0, parts.First(p => p.Pipe is not null).Pipe!, atStart: true)),
            TextLabel(end, Ends(last, parts.Last(p => p.Pipe is not null).Pipe!, atStart: false))
        ];
        PaperStroke[] strokes = [.. parts.SelectMany(p => p.Strokes(s_view)).Select(s => new PaperStroke(OnPaper(s.From), OnPaper(s.To), s.HalfWidth / scale))];
        IReadOnlyList<PlacedLabel> placed = LabelPlacer.Place(labels, strokes, PaperRect.Around(default, Area.Width, Area.Height));
        return new ExplodedSheet(
            title,
            parts,
            scale,
            [.. numbered.Select((part, i) => new Balloon(part, placed[i].Target.Edge, placed[i].Centre))],
            [Note(start, placed[^2]), Note(end, placed[^1])]);

        PaperPoint OnPaper(PaperPoint point) => (point - centre) * (1.0 / scale);

        LabelTarget[] Targets(int part) =>
            [.. parts[part].Rims(s_view).Select(edge => new LabelTarget(edge, OnPaper(s_view.Project(edge + parts[part].Shift)), 0, part))];

        // The two edge points that are farthest from the other end of the first or last pipe.
        LabelTarget[] Ends(int part, PlacedPipe pipe, bool atStart)
        {
            Vec3 from = atStart ? pipe.End : pipe.Placement.Origin;
            return [.. Targets(part).OrderByDescending(t => Math.Round((t.Edge - from).Length)).Take(2)];
        }
    }

    /// <summary>SolidCraft sorts the parts list by names, so the numbers have leading zeros.</summary>
    internal static string PieceName(int number) => L.F($"Cut piece {number.ToString("000", L.Culture)}");

    internal static Label TextLabel(string text, IReadOnlyList<LabelTarget> targets)
    {
        string[] lines = text.Split('\n');
        return new Label(targets, lines.Max(l => l.Length) * TextWidth, lines.Length * TextLine, TextShoulder);
    }

    internal static DrawingNote Note(string text, PlacedLabel place) => new(text, place.Target.Body, place.Target.Edge, place.Centre);

    /// <summary>Height of the capital letters of a note, its line spacing and the usual width of a character.</summary>
    internal const double TextHeight = 3;

    private const double TextLine = 5;
    private const double TextWidth = 2.2;

    /// <summary>SolidCraft draws 5 mm beside the text and leaves 1 mm free.</summary>
    private const double TextShoulder = 6;
}
