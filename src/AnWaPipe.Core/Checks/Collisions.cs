using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Checks;

/// <summary>
/// Finds pipes, fittings and handles that take up the same space, and what stands in the free space of a device.
/// Pipes are compared with their real distance, all other shapes with the boxes around them.
/// </summary>
internal sealed class Collisions
{
    /// <summary>Parts that only touch, and small differences of the simplified shapes, are no collision.</summary>
    private const double Tolerance = 2;

    /// <summary>Length of the pieces of a bent or diagonal shape.</summary>
    private const double Step = 25;

    private readonly RoomPlan _plan;
    private readonly PlanModel _model;
    private readonly List<PlanProblem> _problems = [];
    private readonly List<Body> _bodies = [];

    private Collisions(RoomPlan plan, PlanModel model)
    {
        _plan = plan;
        _model = model;
    }

    public static IReadOnlyList<PlanProblem> Find(RoomPlan plan, PlanModel model)
    {
        var search = new Collisions(plan, model);
        search._bodies.AddRange(model.Pipes.Select(Body.Of));
        search._bodies.AddRange(model.Fittings.Select((f, i) => Body.Of(f, i, plan)));
        search.CheckPairs();
        search.CheckSurroundings();
        search.CheckSpaces();
        return search._problems;
    }

    /// <summary>A pipe or fitting with its space.</summary>
    /// <param name="Fittings">The fitting itself, or the fittings at both ends of a pipe.</param>
    /// <param name="Line">The axis of a pipe, or null for a fitting.</param>
    private sealed record Body(string Name, int Route, int Section, int[] Fittings, PlannedFitting? Fitting, Box3 Outside, Box3[] Boxes, IReadOnlyList<Vec3>? Line, double Radius)
    {
        /// <summary>The same body with its real directions, for the comparison with a turned device.</summary>
        private readonly Lazy<TurnedBody[]> _shapes = new(() => Line is not null
            ? [.. Enumerable.Range(0, Line.Count - 1).Select(i => TurnedBody.Along(Line[i], Line[i + 1], Radius))]
            : [.. Fitting!.Fitting.Fitting.Model.Where(s => !s.Cut).Select(s => TurnedBody.Of(s, Fitting.Fitting.Placement)).OfType<TurnedBody>()]);

        public PartKind? Kind => Fitting?.Fitting.Fitting.Data.Kind;

        /// <summary>True for a part around the pipe, which touches the pipe everywhere.</summary>
        public bool IsAround => Kind is PartKind.PipeClip or PartKind.Saddle;

        public static Body Of(PlannedPipe planned)
        {
            PlacedPipe pipe = planned.Pipe;
            double radius = pipe.Diameter / 2;
            IReadOnlyList<Vec3> line = pipe.Line;
            Box3[] boxes = [.. Enumerable.Range(0, line.Count - 1).SelectMany(i => Boxed(line[i], line[i + 1], radius))];
            return new Body(string.Empty, planned.Route, planned.Section, [pipe.StartFitting, pipe.EndFitting], null, Around(boxes), boxes, line, radius);
        }

        public static Body Of(PlannedFitting planned, int index, RoomPlan plan)
        {
            Placement placement = planned.Fitting.Placement;
            Box3[] boxes =
            [
                .. planned.Fitting.Fitting.Model.Where(s => !s.Cut).SelectMany(solid => solid switch
                {
                    Round round => Boxed(
                        placement.Point(round.Start), placement.Point(round.Start + (round.Axis.Normalized() * round.Length)), Math.Max(round.Diameter, round.EndDiameter) / 2),
                    Ball ball => [Box3.Around(placement.Point(ball.Centre), placement.Point(ball.Centre), ball.Diameter / 2)],
                    Block block => Boxed(placement, block),
                    _ => []
                })
            ];
            string name = planned.InlinePart is null
                ? L.F($"{planned.Fitting.Fitting.Name} in {plan.FindRoute(planned.Route)!.Name}, section {planned.Section + 1}")
                : L.F($"{planned.Fitting.Fitting.Name} in {plan.FindRoute(planned.Route)!.Name}");
            return new Body(name, planned.Route, planned.Section, [index], planned, Around(boxes), boxes, null, 0);
        }

        /// <summary>The boxes around a round piece; an oblique one is divided, because its box would be much larger than itself.</summary>
        private static IEnumerable<Box3> Boxed(Vec3 from, Vec3 to, double radius)
        {
            Vec3 line = to - from;
            double length = line.Length;
            int axis = line.MainAxis();
            if (length - Math.Abs(line[axis]) < 1e-6)
            {
                Vec3 across = new Vec3(radius, radius, radius).With(axis, 0);
                Box3 box = Box3.Around(from, to);
                yield return new Box3(box.Min - across, box.Max + across);
                yield break;
            }

            int count = (int)Math.Ceiling(length / Step);
            double margin = radius * 0.8;
            for (int i = 0; i < count; i++)
            {
                yield return Box3.Around(from + (line * ((double)i / count)), from + (line * ((i + 1.0) / count)), margin);
            }
        }

        /// <summary>The boxes around a block; one that is turned out of the axes is divided for the same reason.</summary>
        private static IEnumerable<Box3> Boxed(Placement placement, Block block)
        {
            Vec3 low = block.Centre - (block.Size * 0.5);
            bool isStraight = new[] { placement.XAxis, placement.ZAxis }.All(a => 1 - Math.Abs(a[a.MainAxis()]) < 1e-9);
            int[] counts = [.. Enumerable.Range(0, 3).Select(axis => isStraight ? 1 : (int)Math.Ceiling(block.Size[axis] / (Step / 2)))];
            var cell = new Vec3(block.Size.X / counts[0], block.Size.Y / counts[1], block.Size.Z / counts[2]);
            return from x in Enumerable.Range(0, counts[0])
                   from y in Enumerable.Range(0, counts[1])
                   from z in Enumerable.Range(0, counts[2])
                   let corner = low + new Vec3(cell.X * x, cell.Y * y, cell.Z * z)
                   select isStraight
                       ? Box3.Around(placement.Point(corner), placement.Point(corner + cell))
                       : Box3.Around(placement.Point(corner + (cell * 0.5)), placement.Point(corner + (cell * 0.5)), cell[cell.MainAxis()] / 2);
        }

        private static Box3 Around(Box3[] boxes) => boxes.Length == 0 ? default : new Box3(
            new Vec3(boxes.Min(b => b.Min.X), boxes.Min(b => b.Min.Y), boxes.Min(b => b.Min.Z)),
            new Vec3(boxes.Max(b => b.Max.X), boxes.Max(b => b.Max.Y), boxes.Max(b => b.Max.Z)));

        public bool Hits(Box3 box) => Outside.Intersects(box, Tolerance) && Boxes.Any(b => b.Intersects(box, Tolerance));

        /// <summary>The millimetres that a box would have to be farther away; 0 when it is far enough.</summary>
        public double Missing(IEnumerable<Box3> boxes) =>
            boxes.Where(b => Outside.Intersects(b, Tolerance)).SelectMany(box => Boxes.Select(b => b.Overlap(box))).Where(d => d > Tolerance).DefaultIfEmpty().Max();

        /// <summary>The millimetres that a device would have to be farther away; 0 when it is far enough.</summary>
        public double Missing(Device device) => device.Attitude is null ? Missing(device.Boxes)
            : Outside.Intersects(device.Bounds, Tolerance) ? Deep(_shapes.Value.Select(device.Overlap)) : 0;

        /// <summary>The same for the free space beside a device.</summary>
        public double Missing(TurnedBody space, bool isTurned) => !isTurned ? Missing([space.Bounds])
            : Outside.Intersects(space.Bounds, Tolerance) ? Deep(_shapes.Value.Select(space.Overlap)) : 0;

        private static double Deep(IEnumerable<double> depths) => depths.Where(d => d > Tolerance).DefaultIfEmpty().Max();

        /// <summary>The millimetres that another body would have to be farther away; 0 when it is far enough.</summary>
        public double Missing(Body other)
        {
            if (!Outside.Intersects(other.Outside, Tolerance))
            {
                return 0;
            }

            if (Line is null || other.Line is null)
            {
                return Missing(other.Boxes);
            }

            double nearest = Enumerable.Range(0, Line.Count - 1).Min(i => Enumerable.Range(0, other.Line.Count - 1)
                .Min(j => Distance(Line[i], Line[i + 1], other.Line[j], other.Line[j + 1])));
            double missing = Radius + other.Radius - nearest;
            return missing > Tolerance ? missing : 0;
        }
    }

    private void CheckPairs()
    {
        // Pipes and fittings that are joined touch each other, also the two fittings of one pipe.
        HashSet<(int, int)> joined = [.. _model.Pipes.Select(p => Ordered(p.Pipe.StartFitting, p.Pipe.EndFitting))];
        HashSet<(int, int, int, int)> found = [];
        for (int i = 0; i < _bodies.Count; i++)
        {
            for (int j = i + 1; j < _bodies.Count; j++)
            {
                Body a = _bodies[i];
                Body b = _bodies[j];

                // Most pairs are far apart; this test is the cheapest one.
                if (!a.Outside.Intersects(b.Outside, Tolerance))
                {
                    continue;
                }

                bool sameSection = a.Route == b.Route && a.Section == b.Section;
                if (a.Fittings.Intersect(b.Fittings).Any(f => f >= 0)
                    || (sameSection && (a.IsAround != b.IsAround))
                    || (a.Fitting is not null && b.Fitting is not null && joined.Contains(Ordered(a.Fittings[0], b.Fittings[0])))
                    || a.Missing(b) is not (> 0 and var missing))
                {
                    continue;
                }

                // One hint for each pair of sections, however many parts of them touch.
                if (Compare(a, b) > 0)
                {
                    (a, b) = (b, a);
                }

                if (found.Add((a.Route, a.Section, b.Route, b.Section)))
                {
                    _problems.Add(new PlanProblem(false, L.F($"{Name(a)} and {Name(b)} collide: {Math.Ceiling(missing)} mm are missing between them."), Route: a.Route, Section: a.Section));
                }
            }
        }

        static (int, int) Ordered(int a, int b) => a < b ? (a, b) : (b, a);

        static int Compare(Body a, Body b) => (a.Route, a.Section).CompareTo((b.Route, b.Section));
    }

    /// <summary>Fittings and handles against devices and walls; the plan itself compares the pipes with them.</summary>
    private void CheckSurroundings()
    {
        HashSet<(int, int, int)> found = [];
        foreach (Body body in _bodies.Where(b => b.Fitting is not null && b.Boxes.Length > 0))
        {
            if (_model.Problems.Any(p => p.Route == body.Route && p.Section == body.Section))
            {
                continue;
            }

            PipeRoute route = _plan.FindRoute(body.Route)!;
            bool isJoint = body.Kind is PartKind.Coupling or PartKind.MaleAdapter or PartKind.FemaleAdapter or PartKind.ClampThread or PartKind.ClampSpigot;
            foreach (Device device in _plan.Devices.Where(d => !(isJoint && IsAt(route, d)) && body.Missing(d) > 0))
            {
                if (found.Add((body.Route, body.Section, device.Id)))
                {
                    _problems.Add(new PlanProblem(false, L.F($"{Name(body)} and {device.Name} collide: {Math.Ceiling(body.Missing(device))} mm are missing between them."), Route: body.Route, Section: body.Section));
                }
            }

            // A clip is fixed to the wall, and joints sit at the wall passages.
            Room room = _plan.Room;
            bool isInside = room.Bounds.Contains(Box3.Around(body.Fitting!.Fitting.Placement.Origin, body.Fitting.Fitting.Placement.Origin));
            if (isInside && !isJoint && body.Kind != PartKind.PipeClip && Surfaces.Beyond(room, body.Outside, Tolerance) is { } beyond && found.Add((body.Route, body.Section, 0)))
            {
                _problems.Add(new PlanProblem(false, L.F($"{Name(body)} has too little room ({beyond.Surface.Name()}): {Math.Ceiling(beyond.Missing)} mm are missing."), Route: body.Route, Section: body.Section));
            }
        }
    }

    /// <summary>The free space on every side of a device. Its own pipe runs may lie in it.</summary>
    private void CheckSpaces()
    {
        foreach (Device device in _plan.Devices.Where(d => d.Space is not null))
        {
            foreach ((string side, TurnedBody turned) in Spaces(device))
            {
                Box3 space = turned.Bounds;
                bool isTurned = device.Attitude is not null;
                string? blocker = null;
                double missing = 0;
                if (_plan.Devices.FirstOrDefault(d => d.Id != device.Id && d.Shape != DeviceShape.FreeSpace && d.Overlap(turned) > Tolerance) is { } other)
                {
                    (blocker, missing) = (other.Name, other.Overlap(turned));
                }
                else if (_bodies.FirstOrDefault(b => !IsAt(_plan.FindRoute(b.Route)!, device) && b.Missing(turned, isTurned) > 0) is { } body)
                {
                    (blocker, missing) = (Name(body), body.Missing(turned, isTurned));
                }
                else if (_plan.IsOutside(device.Bounds))
                {
                    if (space.Overlap(_plan.Room.Outside) is > Tolerance and var overlap)
                    {
                        (blocker, missing) = (L.T("the wall of the room"), overlap);
                    }
                }
                else if (device.Mount is null && Surfaces.Beyond(_plan.Room, space, Tolerance) is { } beyond)
                {
                    (blocker, missing) = (beyond.Surface.Name(), beyond.Missing);
                }

                if (blocker is not null)
                {
                    _problems.Add(new PlanProblem(false, L.F($"{device.Name} needs free space for maintenance ({side}), but {blocker} is in it: {Math.Ceiling(missing)} mm are missing."), Device: device.Id));
                }
            }
        }
    }

    /// <summary>The spaces that have to stay free around a device, with the names of their sides.</summary>
    internal static IEnumerable<(string Side, TurnedBody Space)> Spaces(Device device)
    {
        if (device.Space is not { } space)
        {
            yield break;
        }

        var low = new Vec3(-device.Size.X / 2, -device.Size.Y / 2, 0);
        Vec3 high = low + device.Size;
        (string Name, int Axis, double Low, double High)[] sides =
        [
            (L.T("at its left end"), 0, low.X - space.Left, low.X), (L.T("at its right end"), 0, high.X, high.X + space.Right),
            (L.T("in front of it"), 1, low.Y - space.Front, low.Y), (L.T("behind it"), 1, high.Y, high.Y + space.Back),
            (L.T("above it"), 2, high.Z, high.Z + space.Above), (L.T("below it"), 2, low.Z - space.Below, low.Z)
        ];
        foreach ((string name, int axis, double from, double to) in sides.Where(s => s.High > s.Low))
        {
            yield return (name, device.ToRoom(new Box3(low.With(axis, from), high.With(axis, to))));
        }
    }

    private string Name(Body body) => body.Name.Length > 0 ? body.Name : L.F($"{_plan.FindRoute(body.Route)!.Name}, section {body.Section + 1}");

    private static bool IsAt(PipeRoute route, Device device) =>
        route.Start is PortEnd a && a.Device == device.Id || route.End is PortEnd b && b.Device == device.Id;

    /// <summary>The smallest distance between two lines.</summary>
    internal static double Distance(Vec3 a, Vec3 b, Vec3 c, Vec3 d)
    {
        Vec3 u = b - a;
        Vec3 v = d - c;
        Vec3 w = a - c;
        double uu = u.Dot(u);
        double uv = u.Dot(v);
        double vv = v.Dot(v);
        double uw = u.Dot(w);
        double vw = v.Dot(w);
        double determinant = (uu * vv) - (uv * uv);

        // The nearest point on the first line, then on the second one for it, then the first one again.
        double s = determinant < 1e-9 * uu * vv || determinant == 0 ? 0 : Math.Clamp(((uv * vw) - (vv * uw)) / determinant, 0, 1);
        double t = vv == 0 ? 0 : Math.Clamp(((uv * s) + vw) / vv, 0, 1);
        s = uu == 0 ? 0 : Math.Clamp(((uv * t) - uw) / uu, 0, 1);
        return (a + (u * s) - (c + (v * t))).Length;
    }
}
