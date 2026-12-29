using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Rooms;

/// <summary>Height at which an automatic course prefers to run.</summary>
public enum PipeLevel
{
    Any,
    Low,
    High
}

/// <summary>What the search for a course prefers.</summary>
/// <param name="CornerCost">Millimetres of pipe that a corner is worth.</param>
/// <param name="Lead">Shortest straight piece at both ends.</param>
public sealed record RouteStyle(double CornerCost = 300, PipeLevel Level = PipeLevel.Any, double Lead = 130);

/// <summary>
/// Finds the best course of a pipe inside the room around devices, other pipes, openings and spaces for maintenance.
/// The search (A*) runs on the lines on which a good course can bend: beside every obstacle, along the walls and at both
/// ends. In contrast to <see cref="RouteFinder"/>, which tries simple courses, it finds a way whenever these lines have one.
/// </summary>
internal sealed class GridRouter
{
    /// <summary>Distance of a pipe axis from walls, devices and other pipes.</summary>
    private const double Gap = 80;

    /// <summary>Up to this distance a clip can hold the pipe on a wall, the floor or the ceiling.</summary>
    private const double NearWall = 130;

    /// <summary>Extra cost of a pipe that hangs free in the room, as a share of its length.</summary>
    private const double FreeCost = 0.5;

    /// <summary>The same for a pipe through the space for maintenance or behind a door.</summary>
    private const double ServiceCost = 10;

    /// <summary>Depth of the space behind a door that a person needs to come in.</summary>
    private const double DoorSpace = 700;

    /// <summary>An opening that begins lower than this is a door.</summary>
    private const double HighestStep = 300;

    private const double Shortest = RouteFinder.ShortestSection;
    private const double Tolerance = 1.5;

    [Flags]
    private enum Cell : byte
    {
        Free = 0,
        Blocked = 1,
        Service = 2
    }

    private readonly RouteStyle _style;
    private readonly Room _room;
    private readonly List<Box3> _obstacles = [];

    /// <summary>Turned devices: the boxes around them give the lines beside them, their pieces block the way.</summary>
    private readonly List<Box3> _turned = [];
    private readonly List<Box3> _pieces = [];
    private const double TurnedPiece = 60;
    private readonly List<Box3> _pipes = [];
    private readonly Box3[] _services;
    private readonly double[][] _lines = new double[3][];

    /// <summary>For every axis the state between a node and the next one along it.</summary>
    private readonly Cell[][] _cells = new Cell[3][];

    [ThreadStatic]
    private static double[]? s_costs;

    [ThreadStatic]
    private static int[]? s_previous;

    [ThreadStatic]
    private static PriorityQueue<int, double>? s_queue;

    [ThreadStatic]
    private static Cell[]?[]? s_cells;

    private GridRouter(RoomPlan plan, int route, Vec3 start, Vec3 end, RouteStyle style)
    {
        _style = style;
        _room = plan.Room;
        _services = [.. plan.Devices.SelectMany(PlanCheck.Spaces), .. _room.Openings.Where(o => o.Sill < HighestStep).Select(o => InFront(o, DoorSpace)), .. FreePorts(plan, start, end)];
        _obstacles.AddRange(plan.Devices.Where(d => d.Attitude is null).SelectMany(d => d.Boxes));
        foreach (Device device in plan.Devices.Where(d => d.Attitude is not null))
        {
            _turned.Add(device.Bounds);
            _pieces.AddRange(device.Shapes.SelectMany(s => s.Pieces(TurnedPiece)));
        }

        // A pipe right in front of a door or a window is in the way.
        _obstacles.AddRange(_room.Openings.Select(o => InFront(o, NearWall)));
        _pipes.AddRange(plan.Routes.Where(r => r.Id != route)
            .SelectMany(r => PipeCourse.Boxes(r.Points, RouteFinder.Clearance)));
    }

    /// <summary>The best course between two ends inside the room; its cost is infinite when there is none.</summary>
    public static (IReadOnlyList<Vec3> Points, double Cost) Find(RoomPlan plan, int route, Vec3 start, Vec3 startDirection, Vec3 end, Vec3 endDirection, RouteStyle style)
    {
        if (PipeRoute.IsSlanted(Vec3.Zero, startDirection) || PipeRoute.IsSlanted(Vec3.Zero, endDirection))
        {
            // The lines of the search are parallel to the axes.
            return ([start, end], double.PositiveInfinity);
        }

        var router = new GridRouter(plan, route, start, end, style);
        double direct = (end - start).Dot(startDirection);
        if (startDirection == -endDirection && Math.Abs(direct - (end - start).Length) < 1e-6 && direct >= Shortest
            && router.IsEndClear(start, end, start) && router.IsEndClear(start, end, end))
        {
            return ([start, end], direct);
        }

        router.CreateLines(start, startDirection, end, endDirection);
        router.MarkCells();
        (IReadOnlyList<Vec3> Points, double Cost) found = router.Search(start, startDirection, end, endDirection);

        // The search does not know the way behind it. Where the course meets itself, it has to find another one.
        const int MostAttempts = 4;
        for (int attempt = 0; attempt < MostAttempts && Crossing(found.Points) is { } section; attempt++)
        {
            router.Mark(section, Cell.Blocked);
            (IReadOnlyList<Vec3> Points, double Cost) other = router.Search(start, startDirection, end, endDirection);
            if (double.IsInfinity(other.Cost))
            {
                break;
            }

            found = other;
        }

        return found;
    }

    /// <summary>A section between the ends of a course that is too near to another section of it.</summary>
    private static Box3? Crossing(IReadOnlyList<Vec3> points)
    {
        // Half the distance that elbows need beside each other.
        const double Elbow = 45;
        for (int i = 0; i + 1 < points.Count; i++)
        {
            for (int j = i + 2; j + 1 < points.Count; j++)
            {
                if (Box3.Around(points[i], points[i + 1], Elbow).Intersects(Box3.Around(points[j], points[j + 1], Elbow)))
                {
                    int section = j + 2 < points.Count ? j : i;
                    return Box3.Around(points[section], points[section + 1], Elbow - RouteFinder.Clearance);
                }
            }
        }

        return null;
    }

    /// <summary>The space in front of connections that still need a pipe; without it the next pipe finds no way out.</summary>
    private static IEnumerable<Box3> FreePorts(RoomPlan plan, Vec3 start, Vec3 end)
    {
        const double Depth = 250;
        return from device in plan.Devices
               from port in Enumerable.Range(0, device.Ports.Count)
               let point = device.PortPoint(port)
               where point != start && point != end && !PlanEditor.IsConnected(plan, device.Id, port)
               select Box3.Around(point, point + (device.PortDirection(port) * Depth), RouteFinder.Clearance);
    }

    private Box3 InFront(Opening opening, double depth)
    {
        (Vec3 low, Vec3 high) = opening.Corners(_room);
        Vec3 across = opening.Wall is Wall.Front or Wall.Back ? new Vec3(0, depth, 0) : new Vec3(depth, 0, 0);
        return new Box3(low - across, high + across);
    }

    private void CreateLines(Vec3 start, Vec3 startDirection, Vec3 end, Vec3 endDirection)
    {
        const double Merge = 20;
        for (int axis = 0; axis < 3; axis++)
        {
            double size = _room.Bounds.Max[axis];
            Vec3 a = start + (startDirection * _style.Lead);
            Vec3 b = end + (endDirection * _style.Lead);
            List<double> lines = [];
            foreach (double exact in new[] { start[axis], end[axis], a[axis], b[axis] })
            {
                if (!lines.Any(l => Math.Abs(l - exact) < 1e-6))
                {
                    lines.Add(exact);
                }
            }

            IEnumerable<double> others =
            [
                Gap, size - Gap,
                .. new[] { a[axis], b[axis] }.SelectMany(v => new[] { v - 150, v + 150, v + 300, v - 300 }),
                .. _obstacles.Concat(_turned).Concat(_services).SelectMany(o => new[] { o.Min[axis] - Gap, o.Max[axis] + Gap }),
                .. _pipes.SelectMany(p => new[] { p.Min[axis] + RouteFinder.Clearance - Gap, p.Max[axis] - RouteFinder.Clearance + Gap })
            ];
            foreach (double other in others)
            {
                if (other >= RouteFinder.Clearance && other <= size - RouteFinder.Clearance && !lines.Any(l => Math.Abs(l - other) < Merge))
                {
                    lines.Add(other);
                }
            }

            lines.Sort();
            _lines[axis] = [.. lines];
        }
    }

    /// <summary>The large arrays are kept for the next search of the thread, because many searches follow each other.</summary>
    private static T[] Buffer<T>(ref T[]? kept, int size, T value)
    {
        if (kept is null || kept.Length < size)
        {
            kept = new T[size + (size / 2)];
        }

        Array.Fill(kept, value, 0, size);
        return kept;
    }

    private int NodeCount => _lines[0].Length * _lines[1].Length * _lines[2].Length;

    private int Stride(int axis) => axis switch
    {
        0 => 1,
        1 => _lines[0].Length,
        _ => _lines[0].Length * _lines[1].Length
    };

    private int Index(int node, int axis) => node / Stride(axis) % _lines[axis].Length;

    private Vec3 Point(int node) => new(_lines[0][Index(node, 0)], _lines[1][Index(node, 1)], _lines[2][Index(node, 2)]);

    private int Node(Vec3 point)
    {
        int node = 0;
        for (int axis = 0; axis < 3; axis++)
        {
            node += Stride(axis) * Array.FindIndex(_lines[axis], l => Math.Abs(l - point[axis]) < 1e-6);
        }

        return node;
    }

    private void MarkCells()
    {
        s_cells ??= new Cell[]?[3];
        for (int axis = 0; axis < 3; axis++)
        {
            _cells[axis] = Buffer(ref s_cells[axis], NodeCount, Cell.Free);
        }

        foreach (Box3 box in _obstacles.Concat(_pieces).Concat(_pipes))
        {
            Mark(box, Cell.Blocked);
        }

        foreach (Box3 space in _services)
        {
            Mark(space, Cell.Service);
        }
    }

    private void Mark(Box3 box, Cell state)
    {
        const double Reach = RouteFinder.Clearance - Tolerance;
        for (int axis = 0; axis < 3; axis++)
        {
            (int From, int To)[] ranges = new (int, int)[3];
            for (int other = 0; other < 3; other++)
            {
                double low = box.Min[other] - Reach;
                double high = box.Max[other] + Reach;
                double[] lines = _lines[other];

                // Along the axis the piece between two lines counts, across it the line itself.
                int from = Array.FindIndex(lines, l => l > low);
                int to = Array.FindLastIndex(lines, l => l < high);
                ranges[other] = (from < 0 ? lines.Length : from, to);
                if (other == axis)
                {
                    ranges[other] = ((from < 0 ? lines.Length : from) - 1, Math.Min(to, lines.Length - 2));
                    ranges[other].From = Math.Max(0, ranges[other].From);
                }
            }

            for (int z = ranges[2].From; z <= ranges[2].To; z++)
            {
                for (int y = ranges[1].From; y <= ranges[1].To; y++)
                {
                    for (int x = ranges[0].From; x <= ranges[0].To; x++)
                    {
                        _cells[axis][x + (y * Stride(1)) + (z * Stride(2))] |= state;
                    }
                }
            }
        }
    }

    /// <summary>
    /// True when the first or last section is free. Its own device and the pipe that it branches off from touch it at
    /// the end; they only count when the axis itself runs into them.
    /// </summary>
    private bool IsEndClear(Vec3 from, Vec3 to, Vec3 end)
    {
        Box3 pipe = Box3.Around(from, to, RouteFinder.Clearance);
        Box3 slim = Box3.Around(from, to, 1);
        Box3 touch = Box3.Around(end, end, 2);
        return !_obstacles.Concat(_pieces).Any(o => o.Intersects(o.Intersects(touch) ? slim : pipe, Tolerance))
            && !_pipes.Any(p => !p.Intersects(touch) && p.Intersects(pipe, Tolerance));
    }

    /// <summary>The nodes on the line of an end at which the course can turn.</summary>
    private IEnumerable<int> Turns(Vec3 end, Vec3 direction)
    {
        int axis = direction.MainAxis();
        foreach (double line in _lines[axis])
        {
            Vec3 point = end.With(axis, line);
            if ((point - end).Dot(direction) >= _style.Lead - 1e-6 && line >= RouteFinder.Clearance && line <= _room.Bounds.Max[axis] - RouteFinder.Clearance && IsEndClear(end, point, end))
            {
                yield return Node(point);
            }
        }
    }

    private double EndCost(Vec3 end, Vec3 turn)
    {
        int axis = (turn - end).MainAxis();
        Box3 pipe = Box3.Around(end, turn, RouteFinder.Clearance);
        double service = _services.Where(s => s.Intersects(pipe, Tolerance)).Sum(s => Math.Min(s.Max[axis], Math.Max(end[axis], turn[axis])) - Math.Max(s.Min[axis], Math.Min(end[axis], turn[axis])));
        return (turn - end).Length + (Math.Max(0, service) * ServiceCost);
    }

    private (IReadOnlyList<Vec3> Points, double Cost) Search(Vec3 start, Vec3 startDirection, Vec3 end, Vec3 endDirection)
    {
        int endAxis = endDirection.MainAxis();
        Dictionary<int, double> goals = Turns(end, endDirection).ToDictionary(n => n, n => EndCost(end, Point(n)));

        // A state is a node and the axis of the last section; the next section always turns.
        int count = NodeCount * 3;
        double[] costs = Buffer(ref s_costs, count, double.PositiveInfinity);
        int[] previous = Buffer(ref s_previous, count, -1);
        PriorityQueue<int, double> queue = s_queue ??= new PriorityQueue<int, double>();
        queue.Clear();
        foreach (int node in Turns(start, startDirection))
        {
            Relax((node * 3) + startDirection.MainAxis(), EndCost(start, Point(node)), -1);
        }

        (double Cost, int State) best = (double.PositiveInfinity, -1);
        while (queue.TryDequeue(out int state, out double estimate) && estimate < best.Cost)
        {
            (int node, int last) = (state / 3, state % 3);
            double cost = costs[state];
            if (estimate > cost + Remaining(node) + 1e-6)
            {
                continue;
            }

            if (last != endAxis && goals.TryGetValue(node, out double rest) && cost + _style.CornerCost + rest < best.Cost)
            {
                best = (cost + _style.CornerCost + rest, state);
            }

            for (int axis = 0; axis < 3; axis++)
            {
                if (axis == last)
                {
                    continue;
                }

                double weight = Weight(node, axis);
                Walk(state, node, axis, 1, cost, weight);
                Walk(state, node, axis, -1, cost, weight);
            }
        }

        if (best.State < 0)
        {
            return ([start, end], double.PositiveInfinity);
        }

        List<Vec3> points = [end];
        for (int state = best.State; state >= 0; state = previous[state])
        {
            points.Add(Point(state / 3));
        }

        points.Add(start);
        points.Reverse();
        return (RouteFinder.Simplify(points), best.Cost);

        void Walk(int state, int node, int axis, int sign, double cost, double weight)
        {
            double[] lines = _lines[axis];
            int from = Index(node, axis);
            double total = cost + _style.CornerCost;
            for (int i = from + sign; i >= 0 && i < lines.Length; i += sign)
            {
                int next = node + ((i - from) * Stride(axis));
                Cell cell = _cells[axis][sign > 0 ? next - Stride(axis) : next];
                if ((cell & Cell.Blocked) != 0)
                {
                    return;
                }

                total += Math.Abs(lines[i] - lines[i - sign]) * ((cell & Cell.Service) != 0 ? weight + ServiceCost : weight);
                if (Math.Abs(lines[i] - lines[from]) >= Shortest)
                {
                    Relax((next * 3) + axis, total, state);
                }
            }
        }

        void Relax(int state, double cost, int from)
        {
            if (cost < costs[state] - 1e-6)
            {
                costs[state] = cost;
                previous[state] = from;
                queue.Enqueue(state, cost + Remaining(state / 3));
            }
        }

        // Never more than the real rest, so the first course found is the best one. Every direction in which the end is
        // still away needs a section of its own, and every section begins with a corner.
        double Remaining(int node)
        {
            double remaining = 0;
            for (int axis = 0; axis < 3; axis++)
            {
                double away = Math.Abs(_lines[axis][Index(node, axis)] - end[axis]);
                remaining += away < 1e-6 ? 0 : away + _style.CornerCost;
            }

            return remaining;
        }
    }

    /// <summary>Cost of a millimetre of pipe through a node along an axis.</summary>
    private double Weight(int node, int axis)
    {
        double weight = 1;
        bool held = false;
        for (int other = 0; other < 3; other++)
        {
            if (other != axis)
            {
                double line = _lines[other][Index(node, other)];
                held |= line <= NearWall || line >= _room.Bounds.Max[other] - NearWall;
            }
        }

        if (!held)
        {
            weight += FreeCost;
        }

        if (axis != 2 && _style.Level != PipeLevel.Any)
        {
            double height = _lines[2][Index(node, 2)] / _room.Height;
            weight += _style.Level == PipeLevel.Low ? height : 1 - height;
        }

        return weight;
    }
}
