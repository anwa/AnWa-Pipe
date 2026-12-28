using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Drawings;

public enum BodyKind
{
    Floor,
    Wall,
    Device,
    Fitting,
    Pipe
}

/// <summary>A body of the room model: a wall, a device or a part of the plan.</summary>
/// <param name="Wall">The wall that it belongs to.</param>
/// <param name="IsLintel">True for the piece of wall above an opening, which hides the opening from above.</param>
/// <param name="Pipe">The pipe that it shows.</param>
public sealed record RoomBody(string Name, BodyKind Kind, IReadOnlyList<Solid> Solids, Placement Placement, Wall? Wall = null, bool IsLintel = false, PlacedPipe? Pipe = null);

/// <summary>A point that is measured.</summary>
/// <param name="Body">Index in the bodies.</param>
/// <param name="Point">A corner, or a point on a circle.</param>
/// <param name="IsCircle">True to measure to the centre of the circle.</param>
/// <param name="Value">Distance from the left wall, the front wall or the floor.</param>
public sealed record MeasuredPoint(int Body, Vec3 Point, bool IsCircle, double Value);

/// <summary>A view of the room with the distances from the walls and the floor.</summary>
/// <param name="Centre">Centre of the view on the sheet.</param>
/// <param name="Hidden">Indices of the bodies that this view leaves out.</param>
/// <param name="Across">Points measured from the left edge of the view.</param>
/// <param name="Upwards">Points measured from its lower edge.</param>
/// <param name="ShowsSize">True to dimension the room itself.</param>
public sealed record RoomSheet(
    string Title,
    ViewDirection View,
    int Scale,
    PaperPoint Centre,
    IReadOnlyList<int> Hidden,
    IReadOnlyList<MeasuredPoint> Across,
    IReadOnlyList<MeasuredPoint> Upwards,
    bool ShowsSize,
    IReadOnlyList<DrawingNote> Notes,
    string Remark)
{
    /// <summary>A thin wall for the drawing; the plan knows only the inner faces.</summary>
    public const double WallThickness = 60;

    private static readonly Vec3 s_walls = new(WallThickness, WallThickness, 0);

    /// <summary>The sheet inside its frame, above the title block.</summary>
    private static readonly PaperRect s_sheet = new(new PaperPoint(14, 60), new PaperPoint(406, 283));

    /// <summary>The same with room for the dimensions on the left, below and on the upper and right side.</summary>
    private static readonly PaperRect s_dimensioned = new(new PaperPoint(46, 92), new PaperPoint(390, 270));

    private static readonly int[] s_scales = [5, 10, 15, 20, 25, 30, 40, 50, 100, 200, 500];

    public static IReadOnlyList<RoomBody> Bodies(RoomPlan plan, PlanModel model) =>
    [
        .. Walls(plan.Room),
        .. plan.Devices.Where(d => d.Shape != DeviceShape.FreeSpace).Select(d => new RoomBody(DeviceName(d), BodyKind.Device, Solids(d), d.Placement)),
        .. model.Fittings.Select(f => new RoomBody(f.Fitting.Fitting.Id, BodyKind.Fitting, f.Fitting.Fitting.Model, f.Fitting.Placement)),
        .. model.Pipes.Select((p, i) => new RoomBody(ExplodedSheet.PieceName(i + 1), BodyKind.Pipe, Pipe(p.Pipe), p.Pipe.Placement, Pipe: p.Pipe))
    ];

    public static IReadOnlyList<RoomSheet> Create(RoomPlan plan, PlanModel model, IReadOnlyList<RoomBody> bodies)
    {
        string pipes = L.T("Distances in mm from the left wall, the front wall and the floor to the axes of the pipes, rounded to whole millimetres.");
        List<RoomSheet> sheets =
        [
            Create(L.T("Overview"), ViewDirection.Isometric, plan, model, bodies, false, L.T("Front wall and right wall are not shown. Devices are simplified.")),
            Create(L.T("Devices"), ViewDirection.FromTop, plan, model, bodies, true,
                L.T("Distances in mm from the left and the front wall: to the edge of a box, to the centre of a round device, rounded to whole millimetres. Devices are simplified; the walls are drawn with an assumed thickness.") + " " + L.F($"Height of the room: {plan.Room.Height} mm."))
        ];
        if (model.Pipes.Count > 0)
        {
            sheets.Add(Create(L.T("Pipes, floor plan"), ViewDirection.FromTop, plan, model, bodies, false, pipes));
            sheets.Add(Create(L.T("Pipes, from the front"), ViewDirection.FromFront, plan, model, bodies, false, pipes));
            sheets.Add(Create(L.T("Pipes, from the right"), ViewDirection.FromRight, plan, model, bodies, false, pipes));
        }

        return sheets;
    }

    private static string DeviceName(Device device) => $"{device.Name} #{device.Id}";

    private static IReadOnlyList<Solid> Pipe(PlacedPipe pipe)
    {
        double outside = pipe.Pipe["pipeDiameter"];
        double inside = outside - (2 * pipe.Pipe["wallThickness"]);
        return
        [
            new Round(false, Vec3.Zero, Vec3.UnitX, pipe.Length.Cut, outside, outside),
            new Round(true, Vec3.Zero, Vec3.UnitX, pipe.Length.Cut, inside, inside)
        ];
    }

    private static List<Solid> Solids(Device device)
    {
        Vec3 size = device.Size;
        double round = TubeDiameter(device);
        List<Solid> solids =
        [
            device.Shape switch
            {
                DeviceShape.Cylinder => new Round(false, Vec3.Zero, Vec3.UnitZ, device.BodyHeight, Math.Min(size.X, size.Y), Math.Min(size.X, size.Y)),
                DeviceShape.Tube => new Round(false, new Vec3(-size.X / 2, 0, size.Z / 2), Vec3.UnitX, size.X, round, round),
                _ => new Block(false, new Vec3(0, 0, device.BodyHeight / 2), new Vec3(size.X, size.Y, device.BodyHeight))
            }
        ];
        if (device.Head is { } head)
        {
            solids.Add(new Round(false, new Vec3(0, 0, device.BodyHeight), Vec3.UnitZ, head.Height, head.Diameter, head.Diameter));
        }

        return solids;
    }

    private static double TubeDiameter(Device device) => Math.Min(device.Size.Y, device.Size.Z);

    private static List<RoomBody> Walls(Room room)
    {
        const double T = WallThickness;
        var origin = new Placement(Vec3.Zero, Vec3.UnitX, Vec3.UnitZ);
        List<RoomBody> bodies = [new(L.T("Floor"), BodyKind.Floor, [Box(false, new Vec3(0, 0, -T), new Vec3(room.Length, room.Width, 0))], origin)];
        foreach ((Wall wall, string name, Vec3 min, Vec3 max) in new[]
        {
            (Wall.Front, L.T("Front wall"), new Vec3(-T, -T, -T), new Vec3(room.Length + T, 0, room.Height)),
            (Wall.Back, L.T("Back wall"), new Vec3(-T, room.Width, -T), new Vec3(room.Length + T, room.Width + T, room.Height)),
            (Wall.Left, L.T("Left wall"), new Vec3(-T, 0, -T), new Vec3(0, room.Width, room.Height)),
            (Wall.Right, L.T("Right wall"), new Vec3(room.Length, 0, -T), new Vec3(room.Length + T, room.Width, room.Height))
        })
        {
            int along = wall is Wall.Front or Wall.Back ? 0 : 1;
            List<Solid> solids = [Box(false, min, max)];
            int number = 0;
            foreach (Opening opening in room.Openings.Where(o => o.Wall == wall))
            {
                // The opening goes up to the ceiling; the wall above it is a body of its own.
                double top = opening.Sill + opening.Height;
                solids.Add(Box(true, min.With(along, opening.Offset).With(2, opening.Sill), max.With(along, opening.Offset + opening.Width).With(2, room.Height)));
                if (top < room.Height)
                {
                    Solid lintel = Box(false, min.With(along, opening.Offset).With(2, top), max.With(along, opening.Offset + opening.Width).With(2, room.Height));
                    bodies.Add(new RoomBody(L.F($"{name}, lintel {++number}"), BodyKind.Wall, [lintel], origin, wall, true));
                }
            }

            bodies.Add(new RoomBody(name, BodyKind.Wall, solids, origin, wall));
        }

        return bodies;

        static Block Box(bool cut, Vec3 min, Vec3 max) => new(cut, (min + max) * 0.5, max - min);
    }

    private static RoomSheet Create(string title, ViewDirection view, RoomPlan plan, PlanModel model, IReadOnlyList<RoomBody> bodies, bool devicesOnly, string remark)
    {
        bool dimensioned = view != ViewDirection.Isometric;
        int[] hidden = [.. Enumerable.Range(0, bodies.Count).Where(i => IsHidden(bodies[i]))];
        PaperRect bounds = PaperRect.Around([.. bodies.Where((_, i) => !hidden.Contains(i)).SelectMany(b => Outline.Points(b.Solids, b.Placement, view))]);
        PaperRect area = dimensioned ? s_dimensioned : s_sheet;
        double labels = dimensioned ? 0 : 10;
        int scale = s_scales.FirstOrDefault(s => bounds.Width / s <= area.Width - (2 * labels) && bounds.Height / s <= area.Height - (2 * labels));
        if (scale == 0)
        {
            throw new InvalidOperationException(L.T("The room is too large for a drawing sheet."));
        }

        List<MeasuredPoint> across = [];
        List<MeasuredPoint> upwards = [];
        if (devicesOnly)
        {
            MeasureDevices(plan, bodies, across, upwards);
        }
        else if (dimensioned)
        {
            MeasurePipes(model, bodies, view, across, upwards);
        }

        across = Sorted(across);
        upwards = Sorted(upwards);

        // Labels keep clear of the pipes, the outlines of the devices and the extension lines.
        PaperRect paper = bounds with { Min = OnPaper(bounds.Min), Max = OnPaper(bounds.Max) };
        List<PaperStroke> strokes = devicesOnly ? [] :
        [
            .. model.Pipes.Select(p => Outline.Stroke(p.Pipe, view)).Concat(model.Fittings.SelectMany(f => Outline.Strokes(f.Fitting, view)))
                .Select(s => new PaperStroke(OnPaper(s.From), OnPaper(s.To), s.HalfWidth / scale))
        ];
        strokes.AddRange(across.Select(m => OnPaper(view.Project(m.Point))).Select(p => new PaperStroke(p, p with { Y = paper.Min.Y }, IsThin: true)));
        strokes.AddRange(upwards.Select(m => OnPaper(view.Project(m.Point))).Select(p => new PaperStroke(p, p with { X = paper.Min.X }, IsThin: true)));
        List<(Device Device, PaperRect Box)> devices = [.. plan.Devices.Where(d => d.Shape != DeviceShape.FreeSpace).Select(d =>
        {
            RoomBody body = bodies.First(b => b.Name == DeviceName(d));
            PaperRect box = PaperRect.Around([.. Outline.Points(body.Solids, body.Placement, view)]);
            return (d, new PaperRect(OnPaper(box.Min), OnPaper(box.Max)));
        })];
        foreach ((_, PaperRect box) in devices)
        {
            var left = new PaperPoint(box.Min.X, box.Max.Y);
            var right = new PaperPoint(box.Max.X, box.Min.Y);
            strokes.AddRange([new(box.Min, left), new(left, box.Max), new(box.Max, right), new(right, box.Min)]);
        }

        strokes.AddRange(RoomEdges(plan.Room, view).Select(s => new PaperStroke(OnPaper(s.From), OnPaper(s.To))));

        List<string> texts = [];
        List<Label> items = [];
        foreach ((Device device, PaperRect box) in devices.Where(d => !IsHiddenBehindAnother(d.Device)))
        {
            string text = devicesOnly ? DeviceText(device) : device.Name;
            Add(text, [.. Around(text, box, [.. devices.Where(d => d.Device != device).Select(d => d.Box)]), .. DeviceTargets(device)]);
        }

        if (devicesOnly)
        {
            foreach (Opening opening in plan.Room.Openings)
            {
                (Vec3 low, Vec3 high) = opening.Corners(plan.Room);
                string text = L.F($"Opening {opening.Width} × {opening.Height}") + "\n" + L.F($"Lower edge {opening.Sill}");
                Add(text, Around(text, PaperRect.Around([OnPaper(view.Project(low)), OnPaper(view.Project(high))]), [.. devices.Select(d => d.Box)]));
            }
        }
        else
        {
            foreach (PipeRoute route in plan.Routes)
            {
                LabelTarget[] targets = PipeTargets(route);
                if (targets.Length > 0)
                {
                    Add(route.Name, targets);
                }
            }
        }

        // The labels stay in the room, or anywhere on the sheet in the overview.
        PaperPoint centre = area.Centre;
        PaperRect free = dimensioned ? paper : new PaperRect(area.Min - centre, area.Max - centre);
        IReadOnlyList<PlacedLabel> placed = LabelPlacer.Place(items, strokes, free);
        return new RoomSheet(title, view, scale, centre, hidden, across, upwards, devicesOnly, [.. placed.Select((p, i) => ExplodedSheet.Note(texts[i], p))], remark);

        PaperPoint OnPaper(PaperPoint point) => (point - bounds.Centre) * (1.0 / scale);

        bool IsHidden(RoomBody body) =>
            (devicesOnly && body.Kind is (BodyKind.Fitting or BodyKind.Pipe))
            || (view == ViewDirection.FromTop && body.IsLintel)
            || (body.Wall == Wall.Front && (view == ViewDirection.FromFront || view == ViewDirection.Isometric))
            || (body.Wall == Wall.Right && (view == ViewDirection.FromRight || view == ViewDirection.Isometric));

        void Add(string text, IReadOnlyList<LabelTarget> targets)
        {
            texts.Add(text);
            items.Add(ExplodedSheet.TextLabel(text, targets));
        }

        // With a leader the name of a device can stand farther away.
        IEnumerable<LabelTarget> DeviceTargets(Device device)
        {
            int index = Enumerable.Range(0, bodies.Count).First(i => bodies[i].Name == DeviceName(device));
            RoomBody body = bodies[index];
            IEnumerable<Vec3> edges = body.Solids[0] switch
            {
                Round round => new[] { 0, round.Length }.SelectMany(at =>
                    view.Rim(body.Placement.Point(round.Start + (round.Axis * at)), body.Placement.Direction(round.Axis), round.Diameter)),
                Block block => from x in new[] { -0.5, 0.5 }
                               from y in new[] { -0.25, 0.25 }
                               from top in new[] { -0.5, 0.5 }
                               select body.Placement.Point(block.Centre + new Vec3(block.Size.X * x, block.Size.Y * y, block.Size.Z * top)),
                _ => []
            };
            return edges.Select(edge => new LabelTarget(edge, OnPaper(view.Project(edge)), IsCovered(edge) ? 100 : 5, index));
        }

        LabelTarget[] PipeTargets(PipeRoute route) =>
        [
            .. model.Pipes.Select((p, i) => (p.Pipe, p.Route, Body: bodies.Count - model.Pipes.Count + i)).Where(p => p.Route == route.Id).SelectMany(p =>
            {
                double diameter = p.Pipe.Pipe["pipeDiameter"];
                Vec3 axis = p.Pipe.Placement.XAxis;
                return view.Rim(p.Pipe.Placement.Origin, axis, diameter)
                    .Concat(view.Rim(p.Pipe.Placement.Point(Vec3.UnitX * p.Pipe.Length.Cut), axis, diameter))
                    .Select(edge => new LabelTarget(edge, OnPaper(view.Project(edge)), IsCovered(edge) ? 100 : 0, p.Body));
            })
        ];

        // Behind a device the leader would seem to point at the device.
        bool IsCovered(Vec3 point) => IsCoveredBy(plan.Devices, point);

        // A name beside a device that cannot be seen would be read as the name of the one in front of it.
        bool IsHiddenBehindAnother(Device device) =>
            new[] { device.Bounds.Min, device.Bounds.Max, device.Bounds.Min with { X = device.Bounds.Max.X }, device.Bounds.Max with { X = device.Bounds.Min.X }, (device.Bounds.Min + device.Bounds.Max) * 0.5 }
                .All(point => IsCoveredBy(plan.Devices.Where(d => d != device), point));

        bool IsCoveredBy(IEnumerable<Device> others, Vec3 point) => others.Where(d => d.Shape != DeviceShape.FreeSpace).SelectMany(d => d.Boxes).Any(box =>
            PaperRect.Around([view.Project(box.Min), view.Project(box.Max), view.Project(box.Min with { X = box.Max.X }), view.Project(box.Max with { X = box.Min.X })]).Contains(view.Project(point))
            && Math.Max(box.Min.Dot(view.TowardsViewer), box.Max.Dot(view.TowardsViewer)) > point.Dot(view.TowardsViewer));
    }

    private static string DeviceText(Device device)
    {
        string text = device.Name + "\n" + string.Create(L.Culture, $"{device.Size.X} × {device.Size.Y} × {device.Size.Z}") + "\n" + L.F($"Lower edge {Math.Round(device.Position.Z)}");
        return device.IsPlaceholder ? text + "\n" + L.T("not confirmed") : text;
    }

    /// <summary>The lines of the walls in a view.</summary>
    private static IEnumerable<PaperStroke> RoomEdges(Room room, ViewDirection view)
    {
        foreach (Box3 box in new[] { room.Bounds, new Box3(room.Bounds.Min - s_walls, room.Bounds.Max + s_walls) })
        {
            Vec3[] corners = [.. from x in new[] { box.Min.X, box.Max.X } from y in new[] { box.Min.Y, box.Max.Y } from z in new[] { box.Min.Z, box.Max.Z } select new Vec3(x, y, z)];
            for (int a = 0; a < corners.Length; a++)
            {
                foreach (int bit in new[] { 1, 2, 4 }.Where(bit => (a & bit) == 0))
                {
                    yield return new PaperStroke(view.Project(corners[a]), view.Project(corners[a | bit]));
                }
            }
        }
    }

    /// <summary>Places for a text without a leader: in the box, or directly beside it.</summary>
    private static LabelTarget[] Around(string text, PaperRect box, IReadOnlyList<PaperRect> others)
    {
        const double Step = 2;
        Label size = ExplodedSheet.TextLabel(text, []);
        List<LabelTarget> targets = [];
        for (double x = box.Min.X - (size.Width / 2) - 2; x <= box.Max.X + (size.Width / 2) + 2; x += Step)
        {
            for (double y = box.Min.Y - (size.Height / 2) - 2; y <= box.Max.Y + (size.Height / 2) + 2; y += Step)
            {
                var centre = new PaperPoint(x, y);
                PaperRect place = PaperRect.Around(centre, size.Width, size.Height);
                double penalty = ((centre - box.Centre).Length * 0.3) + (others.Any(place.Intersects) ? 60 : 0);
                targets.Add(new LabelTarget(Vec3.Zero, centre, penalty));
            }
        }

        return [.. targets];
    }

    private static List<MeasuredPoint> Sorted(List<MeasuredPoint> points) =>
        [.. points.Where(p => p.Value > 0.05).DistinctBy(p => Math.Round(p.Value, 1)).OrderBy(p => p.Value)];

    private static void MeasureDevices(RoomPlan plan, IReadOnlyList<RoomBody> bodies, List<MeasuredPoint> across, List<MeasuredPoint> upwards)
    {
        foreach (Device device in plan.Devices.Where(d => d.Shape != DeviceShape.FreeSpace))
        {
            int body = IndexOf(b => b.Name == DeviceName(device));
            Placement place = device.Placement;
            if (device.Shape == DeviceShape.Box)
            {
                Vec3 corner = device.Bounds.Min;
                Add(new MeasuredPoint(body, corner, false, 0), corner);
            }
            else if (device.Shape == DeviceShape.Cylinder)
            {
                double radius = Math.Min(device.Size.X, device.Size.Y) / 2;
                Add(new MeasuredPoint(body, place.Point(Vec3.UnitX * radius), true, 0), place.Origin);
            }
            else
            {
                // The end of the tube that is nearer to the left or the front wall.
                Vec3 centre = new(-device.Size.X / 2, 0, device.Size.Z / 2);
                Vec3 other = centre with { X = -centre.X };
                Vec3 end = Sum(place.Point(centre)) <= Sum(place.Point(other)) ? centre : other;
                Add(new MeasuredPoint(body, place.Point(end + (Vec3.UnitZ * (TubeDiameter(device) / 2))), true, 0), place.Point(end));
            }
        }

        foreach (Opening opening in plan.Room.Openings)
        {
            int body = IndexOf(b => b.Wall == opening.Wall && !b.IsLintel);
            (Vec3 low, Vec3 high) = opening.Corners(plan.Room);
            Vec3 end = high with { Z = low.Z };
            if (opening.Wall is Wall.Front or Wall.Back)
            {
                across.AddRange([new MeasuredPoint(body, low, false, low.X), new MeasuredPoint(body, end, false, end.X)]);
            }
            else
            {
                upwards.AddRange([new MeasuredPoint(body, low, false, low.Y), new MeasuredPoint(body, end, false, end.Y)]);
            }
        }

        void Add(MeasuredPoint point, Vec3 place)
        {
            across.Add(point with { Value = place.X });
            upwards.Add(point with { Value = place.Y });
        }

        int IndexOf(Func<RoomBody, bool> condition) => Enumerable.Range(0, bodies.Count).First(i => condition(bodies[i]));

        static double Sum(Vec3 v) => v.X + v.Y;
    }

    /// <summary>Every section of a pipe run gives its place in the directions across its axis.</summary>
    private static void MeasurePipes(PlanModel model, IReadOnlyList<RoomBody> bodies, ViewDirection view, List<MeasuredPoint> across, List<MeasuredPoint> upwards)
    {
        for (int i = 0; i < model.Pipes.Count; i++)
        {
            PlacedPipe pipe = model.Pipes[i].Pipe;
            Vec3 axis = pipe.Placement.XAxis;
            var point = new MeasuredPoint(
                bodies.Count - model.Pipes.Count + i, pipe.Placement.Point(Vec3.UnitZ * (pipe.Pipe["pipeDiameter"] / 2)), true, 0);
            if (Math.Abs(axis.Dot(view.Right)) < 1e-6)
            {
                across.Add(point with { Value = pipe.Placement.Origin.Dot(view.Right) });
            }

            if (Math.Abs(axis.Dot(view.Up)) < 1e-6)
            {
                upwards.Add(point with { Value = pipe.Placement.Origin.Dot(view.Up) });
            }
        }
    }
}
