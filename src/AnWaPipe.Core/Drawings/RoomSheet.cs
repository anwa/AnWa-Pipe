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
    Pipe,
    Pool
}

/// <summary>A body of the room model: a wall, a device or a part of the plan.</summary>
/// <param name="Wall">The wall that it belongs to.</param>
/// <param name="IsLintel">True for the piece of wall above an opening, which hides the opening from above.</param>
/// <param name="Pipe">The pipe that it shows.</param>
/// <param name="IsOutside">True outside the walls of the room.</param>
public sealed record RoomBody(string Name, BodyKind Kind, IReadOnlyList<Solid> Solids, Placement Placement, Wall? Wall = null, bool IsLintel = false, PlacedPipe? Pipe = null, bool IsOutside = false);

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
/// <param name="MeasuresBesideRoom">True to put the measures below and on the right, where the empty room is, and not across the pool.</param>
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
    string Remark,
    bool MeasuresBesideRoom = false)
{
    /// <summary>A thin shell shows the pool; the plan knows only its inner faces.</summary>
    private const double PoolShell = 50;

    /// <summary>What a sheet of a plan with a pool shows.</summary>
    private enum Scope
    {
        Room,
        Outside,
        Everything
    }

    /// <summary>The sheet inside its frame, above the title block.</summary>
    private static readonly PaperRect s_sheet = new(new PaperPoint(14, 60), new PaperPoint(406, 283));

    /// <summary>The same with room for the dimensions on the left, below and on the upper and right side.</summary>
    private static readonly PaperRect s_dimensioned = new(new PaperPoint(46, 92), new PaperPoint(390, 270));

    private static readonly int[] s_scales = [5, 10, 15, 20, 25, 30, 40, 50, 100, 200, 500];

    public static IReadOnlyList<RoomBody> Bodies(RoomPlan plan, PlanModel model) =>
    [
        .. Walls(plan.Room),
        .. plan.Pool is { } pool ? [Basin(pool)] : Array.Empty<RoomBody>(),
        .. plan.Devices.Where(d => d.Shape != DeviceShape.FreeSpace).Select(d => new RoomBody(DeviceName(d), BodyKind.Device, d.Solids, d.Placement, IsOutside: plan.IsOutside(d.Bounds))),
        .. model.Fittings.Select(f => new RoomBody(f.Fitting.Fitting.Id, BodyKind.Fitting, f.Fitting.Fitting.Model, f.Fitting.Placement, IsOutside: IsOutside(plan, f.Fitting.Placement.Origin))),
        .. model.Pipes.Select((p, i) => new RoomBody(
            ExplodedSheet.PieceName(i + 1), BodyKind.Pipe, p.Pipe.Solids, p.Pipe.Placement, Pipe: p.Pipe, IsOutside: IsOutside(plan, (p.Pipe.Line[0] + p.Pipe.Line[1]) * 0.5)))
    ];

    private static bool IsOutside(RoomPlan plan, Vec3 point) => plan.IsOutside(Box3.Around(point, point, 1));

    private static RoomBody Basin(Pool pool)
    {
        Box3 inner = pool.Bounds;
        Vec3 size = inner.Max - inner.Min;
        Vec3 centre = (inner.Min + inner.Max) * 0.5;
        var origin = new Placement(Vec3.Zero, Vec3.UnitX, Vec3.UnitZ);
        if (pool.Shape == PoolShape.Round)
        {
            Vec3 floor = centre with { Z = inner.Min.Z };
            double diameter = Math.Min(size.X, size.Y);
            double outside = diameter + (2 * PoolShell);
            return new RoomBody(PoolName, BodyKind.Pool, [new Round(false, floor - (Vec3.UnitZ * PoolShell), Vec3.UnitZ, size.Z + PoolShell, outside, outside), new Round(true, floor, Vec3.UnitZ, size.Z, diameter, diameter)], origin, IsOutside: true);
        }

        return new RoomBody(
            PoolName,
            BodyKind.Pool,
            [
                new Block(false, centre - (Vec3.UnitZ * (PoolShell / 2)), size + new Vec3(2 * PoolShell, 2 * PoolShell, PoolShell)),
                new Block(true, centre, size)
            ],
            origin,
            IsOutside: true);
    }

    private const string PoolName = "Pool";

    public static IReadOnlyList<RoomSheet> Create(RoomPlan plan, PlanModel model, IReadOnlyList<RoomBody> bodies)
    {
        string pipes = L.T("Distances in mm from the left wall, the front wall and the floor to the axes of the pipes, rounded to whole millimetres.");
        if (plan.Routes.Any(r => r.Hose is null && Enumerable.Range(0, r.SectionCount).Any(r.IsSlanted)))
        {
            pipes += " " + L.T("Slanted pipes are measured at their ends; the list of slanted pipes names the way from corner to corner.");
        }

        List<RoomSheet> sheets =
        [
            Create(L.T("Overview"), ViewDirection.Isometric, plan, model, bodies, false, L.T("Front wall and right wall are not shown. Devices are simplified.")),
            Create(L.T("Devices"), ViewDirection.FromTop, plan, model, bodies, true,
                L.T("Distances in mm from the left and the front wall: to the edge of a box, to the centre of a round device, rounded to whole millimetres. Devices are simplified.") + " " + L.F($"Height of the room: {plan.Room.Height} mm."))
        ];
        if (bodies.Any(b => b.Kind == BodyKind.Pipe && !b.IsOutside))
        {
            sheets.Add(Create(L.T("Pipes, floor plan"), ViewDirection.FromTop, plan, model, bodies, false, pipes));
            sheets.Add(Create(L.T("Pipes, from the front"), ViewDirection.FromFront, plan, model, bodies, false, pipes));
            sheets.Add(Create(L.T("Pipes, from the right"), ViewDirection.FromRight, plan, model, bodies, false, pipes));
        }

        if (plan.Pool is not null)
        {
            string outside = L.T("Distances in mm from the inner faces of the left wall and the front wall and from the floor of the room to the axes of the pipes and hoses, rounded to whole millimetres. The pool is drawn with an assumed wall.");
            sheets.Add(Create(L.T("Room and pool"), ViewDirection.Isometric, plan, model, bodies, false, L.T("Front wall and right wall are not shown. Devices are simplified."), Scope.Everything));
            sheets.Add(Create(L.T("Pool side, floor plan"), ViewDirection.FromTop, plan, model, bodies, false, outside, Scope.Outside));
            sheets.Add(Create(L.T("Pool side, from the front"), ViewDirection.FromFront, plan, model, bodies, false, outside, Scope.Outside));
            sheets.Add(Create(L.T("Pool side, from the right"), ViewDirection.FromRight, plan, model, bodies, false, outside, Scope.Outside));
        }

        return sheets;
    }

    private static string DeviceName(Device device) => $"{device.Name} #{device.Id}";

    private static double TubeDiameter(Device device) => Math.Min(device.Size.Y, device.Size.Z);

    private static List<RoomBody> Walls(Room room)
    {
        double T = room.WallThickness;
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

    private static RoomSheet Create(string title, ViewDirection view, RoomPlan plan, PlanModel model, IReadOnlyList<RoomBody> bodies, bool devicesOnly, string remark, Scope scope = Scope.Room)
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
            MeasureDevices(plan, bodies, hidden, across, upwards);
        }
        else if (dimensioned)
        {
            MeasurePipes(model, bodies, hidden, view, across, upwards);
            if (scope == Scope.Outside)
            {
                MeasurePool(plan.Pool!, bodies, view, across, upwards);
            }
        }

        across = Sorted(across, scope);
        upwards = Sorted(upwards, scope);

        // Labels keep clear of the pipes, the outlines of the devices and the extension lines.
        PaperRect paper = bounds with { Min = OnPaper(bounds.Min), Max = OnPaper(bounds.Max) };
        List<PaperStroke> strokes = devicesOnly ? [] :
        [
            .. model.Pipes.Where((_, i) => !hidden.Contains(PipeBody(i))).SelectMany(p => Outline.Strokes(p.Pipe, view))
                .Concat(model.Fittings.Where((_, i) => !hidden.Contains(PipeBody(i) - model.Fittings.Count)).SelectMany(f => Outline.Strokes(f.Fitting, view)))
                .Select(s => new PaperStroke(OnPaper(s.From), OnPaper(s.To), s.HalfWidth / scale))
        ];
        strokes.AddRange(across.Select(m => OnPaper(view.Project(m.Point))).Select(p => new PaperStroke(p, p with { Y = paper.Min.Y }, IsThin: true)));
        strokes.AddRange(upwards.Select(m => OnPaper(view.Project(m.Point))).Select(p => new PaperStroke(p, p with { X = scope == Scope.Outside ? paper.Max.X : paper.Min.X }, IsThin: true)));
        List<(Device Device, PaperRect Box)> devices = [.. plan.Devices.Where(d => d.Shape != DeviceShape.FreeSpace && !IsHidden(bodies.First(b => b.Name == DeviceName(d)))).Select(d =>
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

        strokes.AddRange(RoomEdges(plan.Room, scope == Scope.Room ? null : plan.Pool, view).Select(s => new PaperStroke(OnPaper(s.From), OnPaper(s.To))));

        List<string> texts = [];
        List<Label> items = [];
        foreach ((Device device, PaperRect box) in devices.Where(d => !IsHiddenBehindAnother(d.Device) && !IsBehindWall(Corners(d.Device.Bounds))))
        {
            string text = devicesOnly ? DeviceText(device) : device.Name;
            Add(text, [.. Around(text, box, [.. devices.Where(d => d.Device != device).Select(d => d.Box)]), .. DeviceTargets(device)]);
        }

        if (scope != Scope.Room && plan.Pool is { } pool)
        {
            string text = L.T("Pool") + "\n" + string.Create(L.Culture, $"{pool.Length} × {pool.Width} × {pool.Depth}");
            if (pool.HasSupports)
            {
                text += "\n" + L.F($"with supports {pool.Length + (2 * pool.SupportX)} × {pool.Width + (2 * pool.SupportY)}");
            }

            PaperPoint middle = OnPaper(view.Project((pool.Bounds.Min + pool.Bounds.Max) * 0.5));
            Add(text, Around(text, new PaperRect(middle, middle), []));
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
                if (targets.Length > 0 && !IsBehindWall(targets.Select(t => t.Edge)))
                {
                    Add(route.Name, targets);
                }
            }
        }

        // The labels stay in the room, or anywhere on the sheet in the overview.
        PaperPoint centre = area.Centre;
        PaperRect free = dimensioned ? paper : new PaperRect(area.Min - centre, area.Max - centre);
        IReadOnlyList<PlacedLabel> placed = LabelPlacer.Place(items, strokes, free);
        return new RoomSheet(title, view, scale, centre, hidden, across, upwards, devicesOnly, [.. placed.Select((p, i) => ExplodedSheet.Note(texts[i], p))], remark, scope == Scope.Outside);

        PaperPoint OnPaper(PaperPoint point) => (point - bounds.Centre) * (1.0 / scale);

        bool IsHidden(RoomBody body) =>
            (devicesOnly && body.Kind is (BodyKind.Fitting or BodyKind.Pipe))
            || (scope == Scope.Room && body.IsOutside)
            || (scope == Scope.Outside && !body.IsOutside && body.Kind is (BodyKind.Fitting or BodyKind.Pipe or BodyKind.Device) && !IsPassage(body))
            || (view == ViewDirection.FromTop && body.IsLintel)
            || (body.Wall == Wall.Front && (view == ViewDirection.FromFront || view == ViewDirection.Isometric))
            || (body.Wall == Wall.Right && (view == ViewDirection.FromRight || view == ViewDirection.Isometric));

        bool IsPassage(RoomBody body) => plan.Devices.Any(d => d.Mount is not null && DeviceName(d) == body.Name);

        int PipeBody(int pipe) => bodies.Count - model.Pipes.Count + pipe;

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
            return edges.Select(edge => new LabelTarget(edge, OnPaper(view.Project(edge)), Penalty(edge, 5), index));
        }

        LabelTarget[] PipeTargets(PipeRoute route) =>
        [
            .. model.Pipes.Select((p, i) => (p.Pipe, p.Route, Body: PipeBody(i))).Where(p => p.Route == route.Id && !hidden.Contains(p.Body)).SelectMany(p =>
            {
                return view.Rim(p.Pipe.Placement.Origin, p.Pipe.Placement.XAxis, p.Pipe.Diameter)
                    .Concat(view.Rim(p.Pipe.End, p.Pipe.EndDirection, p.Pipe.Diameter))
                    .Select(edge => new LabelTarget(edge, OnPaper(view.Project(edge)), Penalty(edge, 0), p.Body));
            })
        ];

        double Penalty(Vec3 edge, double visible) => IsBehindWall([edge]) ? 200 : IsCovered(edge) ? 100 : visible;

        // From above, the names of the parts below the pool and in the walls are useful although the parts are hidden.
        bool IsBehindWall(IEnumerable<Vec3> points) => scope != Scope.Room && view != ViewDirection.FromTop && points.All(p => IsBlocked(plan, p, view.TowardsViewer));

        // Behind a device the leader would seem to point at the device.
        bool IsCovered(Vec3 point) => IsCoveredBy(devices.Select(d => d.Device), point);

        // A name beside a device that cannot be seen would be read as the name of the one in front of it.
        bool IsHiddenBehindAnother(Device device) =>
            new[] { device.Bounds.Min, device.Bounds.Max, device.Bounds.Min with { X = device.Bounds.Max.X }, device.Bounds.Max with { X = device.Bounds.Min.X }, (device.Bounds.Min + device.Bounds.Max) * 0.5 }
                .All(point => IsCoveredBy(devices.Select(d => d.Device).Where(d => d != device), point));

        bool IsCoveredBy(IEnumerable<Device> others, Vec3 point) => others.Where(d => d.Shape != DeviceShape.FreeSpace).SelectMany(d => d.Boxes).Any(box =>
            PaperRect.Around([view.Project(box.Min), view.Project(box.Max), view.Project(box.Min with { X = box.Max.X }), view.Project(box.Max with { X = box.Min.X })]).Contains(view.Project(point))
            && Math.Max(box.Min.Dot(view.TowardsViewer), box.Max.Dot(view.TowardsViewer)) > point.Dot(view.TowardsViewer));
    }

    /// <summary>True if the left wall, the back wall or the pool lies between a point and the viewer.</summary>
    private static bool IsBlocked(RoomPlan plan, Vec3 point, Vec3 towardsViewer)
    {
        const double Step = PoolShell / 3;
        Box3 site = plan.Site;
        Box3 room = plan.Room.Bounds;
        Box3 outside = plan.Room.Outside;
        for (Vec3 p = point + towardsViewer; p.X <= site.Max.X && p.Y >= site.Min.Y && p.Z <= site.Max.Z; p += towardsViewer * Step)
        {
            bool inWall = p.Z > outside.Min.Z && p.Z < room.Max.Z && p.Y > 0
                && ((p.X > outside.Min.X && p.X < 0 && p.Y < outside.Max.Y) || (p.Y > room.Max.Y && p.Y < outside.Max.Y && p.X > outside.Min.X && p.X < outside.Max.X));
            if (inWall || (plan.Pool is { } pool && IsInShell(pool, p)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInShell(Pool pool, Vec3 point)
    {
        Box3 inner = pool.Bounds;
        if (point.Z >= inner.Max.Z || point.Z <= inner.Min.Z - PoolShell)
        {
            return false;
        }

        Vec3 centre = (inner.Min + inner.Max) * 0.5;
        Vec3 half = (inner.Max - inner.Min) * 0.5;

        // How far the point is outside the inner face; negative inside the pool.
        double beyond = pool.Shape == PoolShape.Round
            ? ((point - centre) with { Z = 0 }).Length - Math.Min(half.X, half.Y)
            : Math.Max(Math.Abs(point.X - centre.X) - half.X, Math.Abs(point.Y - centre.Y) - half.Y);
        return beyond < PoolShell && (beyond > 0 || point.Z < inner.Min.Z);
    }

    private static IEnumerable<Vec3> Corners(Box3 box) =>
        from x in new[] { box.Min.X, box.Max.X } from y in new[] { box.Min.Y, box.Max.Y } from z in new[] { box.Min.Z, box.Max.Z } select new Vec3(x, y, z);

    private static string DeviceText(Device device)
    {
        string text = device.Name + "\n" + string.Create(L.Culture, $"{device.Size.X} × {device.Size.Y} × {device.Size.Z}") + "\n" + L.F($"Lower edge {Math.Round(device.Bounds.Min.Z)}");
        return device.IsPlaceholder ? text + "\n" + L.T("not confirmed") : text;
    }

    /// <summary>The lines of the walls and the pool in a view.</summary>
    private static IEnumerable<PaperStroke> RoomEdges(Room room, Pool? pool, ViewDirection view)
    {
        foreach (Box3 box in new[] { room.Bounds, room.Outside with { Min = room.Outside.Min with { Z = 0 } }, pool?.Bounds ?? room.Bounds }.Distinct())
        {
            Vec3[] corners = [.. Corners(box)];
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

    /// <summary>Outside the room, distances to the left, to the front and downwards are negative.</summary>
    private static List<MeasuredPoint> Sorted(List<MeasuredPoint> points, Scope scope) =>
        [.. points.Where(p => (scope == Scope.Room ? p.Value : Math.Abs(p.Value)) > 0.05).DistinctBy(p => Math.Round(p.Value, 1)).OrderBy(p => p.Value)];

    private static void MeasureDevices(RoomPlan plan, IReadOnlyList<RoomBody> bodies, int[] hidden, List<MeasuredPoint> across, List<MeasuredPoint> upwards)
    {
        foreach (Device device in plan.Devices.Where(d => d.Shape != DeviceShape.FreeSpace))
        {
            int body = IndexOf(b => b.Name == DeviceName(device));
            if (hidden.Contains(body))
            {
                continue;
            }

            Placement place = device.Placement;
            if (device.Bodies is not null)
            {
                if (FreeCorner(device) is { } corner)
                {
                    Add(new MeasuredPoint(body, corner.Point, corner.IsCircle, 0), corner.Place);
                }
            }
            else if (device.Shape == DeviceShape.Box)
            {
                Vec3 corner = device.Attitude is null ? device.Bounds.Min : device.Shapes[0].Outline(Vec3.UnitZ).MinBy(p => (Math.Round(Sum(p), 3), p.Z));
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

    /// <summary>
    /// A point of the largest body of a 3D model that no other body hides: the corner of a box that is nearest to the left and front wall,
    /// or the edge of an upright cylinder with its centre.
    /// </summary>
    private static (Vec3 Point, bool IsCircle, Vec3 Place)? FreeCorner(Device device)
    {
        foreach (int i in Enumerable.Range(0, device.Bodies!.Count).OrderByDescending(i => device.Bodies[i].Size.X * device.Bodies[i].Size.Y * device.Bodies[i].Size.Z))
        {
            List<(Vec3 Point, bool IsCircle, Vec3 Place)> points = [];
            DeviceBody body = device.Bodies[i];
            if (device.Attitude is not null)
            {
                // The corners of a turned box, or the edges of a cylinder in any direction.
                if (body.Shape == BodyShape.Box)
                {
                    points.AddRange(device.Shapes[i].Outline(Vec3.UnitZ).Where(p => IsFree(p, i)).Select(p => (p, false, p)));
                }
                else if (body.Shape == BodyShape.Cylinder)
                {
                    TurnedBody round = device.Shapes[i];
                    points.AddRange(new[] { -1, 1 }.Select(end => round.Centre + (round.Z * (round.Half.Z * end)))
                        .Select(centre => (centre + (round.X * round.Half.X), true, centre)).Where(p => IsFree(p.Item1, i)));
                }

                if (points.Count > 0)
                {
                    return points.MinBy(p => p.Place.X + p.Place.Y);
                }

                continue;
            }

            Box3 box = device.ToRoom(body.Bounds).Bounds;
            foreach (double z in new[] { box.Min.Z, box.Max.Z })
            {
                if (body.Shape == BodyShape.Box)
                {
                    points.AddRange(new[] { box.Min, box.Max, box.Min with { X = box.Max.X }, box.Max with { X = box.Min.X } }.Select(p => p with { Z = z })
                        .Where(p => IsFree(p, i)).Select(p => (p, false, p)));
                }
                else if (body is { Shape: BodyShape.Cylinder, Axis: 2 })
                {
                    Vec3 centre = ((box.Min + box.Max) * 0.5) with { Z = z };
                    Vec3 edge = centre + (Vec3.UnitX * (Math.Min(body.Size.X, body.Size.Y) / 2));
                    if (IsFree(edge, i))
                    {
                        points.Add((edge, true, centre));
                    }
                }
            }

            if (points.Count > 0)
            {
                return points.MinBy(p => p.Place.X + p.Place.Y);
            }
        }

        return null;

        bool IsFree(Vec3 point, int own) => device.Attitude is not null
            ? !device.Shapes.Where((_, i) => i != own).Any(s => s.Overlap(TurnedBody.Along(point, point, 1)) > 0.5)
            : !device.Boxes.Where((_, i) => i != own).Any(b => b.Contains(Box3.Around(point, point), 0.5));
    }

    /// <summary>Every straight piece of a pipe run gives its place in the directions across its axis.</summary>
    private static void MeasurePipes(PlanModel model, IReadOnlyList<RoomBody> bodies, int[] hidden, ViewDirection view, List<MeasuredPoint> across, List<MeasuredPoint> upwards)
    {
        for (int i = 0; i < model.Pipes.Count; i++)
        {
            PlacedPipe pipe = model.Pipes[i].Pipe;
            int body = bodies.Count - model.Pipes.Count + i;
            if (hidden.Contains(body))
            {
                continue;
            }

            foreach (CurvePiece piece in pipe.Course.Where(p => p.Centre is null))
            {
                Vec3 start = pipe.Placement.Point(piece.Start);
                Vec3 axis = pipe.Placement.Direction(piece.Direction);

                // Beside the seams that run along the pieces of a hose: where they meet the circle, the edge would be ambiguous.
                Vec3 radial = pipe.IsHose ? new Vec3(0, 0.6, 0.8) : Vec3.UnitZ;
                var point = new MeasuredPoint(body, Placement.Along(start, axis).Point(radial * (pipe.Diameter / 2)), true, 0);
                if (Math.Abs(axis.Dot(view.Right)) < 1e-6)
                {
                    across.Add(point with { Value = start.Dot(view.Right) });
                }

                if (Math.Abs(axis.Dot(view.Up)) < 1e-6)
                {
                    upwards.Add(point with { Value = start.Dot(view.Up) });
                }

                // A pipe that this view shows slanted is measured at its ends, except where the pipe behind the corner tells the same.
                if (!pipe.IsHose && !model.Pipes[i].IsDiagonal && Math.Abs(axis.Dot(view.Right)) > 1e-6 && Math.Abs(axis.Dot(view.Up)) > 1e-6)
                {
                    foreach ((Vec3 end, int fitting) in new[] { (start, pipe.StartFitting), (pipe.End, pipe.EndFitting) })
                    {
                        if (fitting >= 0 && model.Fittings[fitting].InlinePart is not null)
                        {
                            continue;
                        }

                        Vec3[] neighbours = [.. model.Pipes.Where(p => p.Pipe != pipe && !p.Pipe.IsHose && fitting >= 0 && (p.Pipe.StartFitting == fitting || p.Pipe.EndFitting == fitting)).Select(p => p.Pipe.Placement.XAxis)];
                        MeasuredPoint measured = point with { Point = Placement.Along(end, axis).Point(radial * (pipe.Diameter / 2)) };
                        if (!neighbours.Any(n => Math.Abs(n.Dot(view.Right)) < 1e-6))
                        {
                            across.Add(measured with { Value = end.Dot(view.Right) });
                        }

                        if (!neighbours.Any(n => Math.Abs(n.Dot(view.Up)) < 1e-6))
                        {
                            upwards.Add(measured with { Value = end.Dot(view.Up) });
                        }
                    }
                }
            }
        }
    }

    /// <summary>The inner corners of the pool from above, its rim from the side.</summary>
    private static void MeasurePool(Pool pool, IReadOnlyList<RoomBody> bodies, ViewDirection view, List<MeasuredPoint> across, List<MeasuredPoint> upwards)
    {
        int body = Enumerable.Range(0, bodies.Count).First(i => bodies[i].Kind == BodyKind.Pool);
        Box3 inner = pool.Bounds;
        Vec3 far = inner.Max;
        Vec3 near = inner.Min with { Z = far.Z };
        if (pool.Shape == PoolShape.Round)
        {
            Vec3 centre = (near + far) * 0.5;
            Vec3 rim = centre + (Vec3.UnitX * (Math.Min(pool.Length, pool.Width) / 2));
            if (view == ViewDirection.FromTop)
            {
                across.Add(new MeasuredPoint(body, rim, true, centre.X));
                upwards.Add(new MeasuredPoint(body, rim, true, centre.Y));
            }
        }
        else if (view == ViewDirection.FromTop)
        {
            across.AddRange([new MeasuredPoint(body, near, false, near.X), new MeasuredPoint(body, far, false, far.X)]);
            upwards.AddRange([new MeasuredPoint(body, near, false, near.Y), new MeasuredPoint(body, far, false, far.Y)]);
        }
        else
        {
            var shell = new Vec3(PoolShell, -PoolShell, 0);
            Vec3 corner = near with { X = far.X };
            upwards.Add(new MeasuredPoint(body, corner + shell, false, far.Z));
        }
    }
}
