using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Rooms;

/// <summary>
/// Proposes the course of a pipe run parallel to the axes of the room; only its ends can be slanted. It tries simple courses and takes the one with
/// the fewest collisions, corners and metres; the user moves the sections afterwards.
/// </summary>
internal static class RouteFinder
{
    /// <summary>Radius of a socket, rounded up.</summary>
    internal const double Clearance = 32;

    /// <summary>Two 90° elbows of 58 mm each need this distance between their axes.</summary>
    internal const double ShortestSection = 116;

    /// <summary>The part of it that belongs to one 45° elbow.</summary>
    internal const double HalfElbow45 = 42.5;

    private static readonly Vec3 s_clearance = new(Clearance, Clearance, Clearance);
    private const double CornerCost = 300;
    private const double CrossingCost = 5_000;
    internal const double ShortCost = 100_000;
    private const double BlockedCost = 1_000_000;

    private static readonly double[] s_leads = [130, 200, 300];

    /// <summary>Length between a port and the point where its hose can bend: the adapter for a thread, or also a clamp with its short pipe.</summary>
    internal static double HoseEnd(bool clamped) => clamped ? 210 : 60;

    private static readonly (int First, int Second, int Third)[] s_orders = [(0, 1, 2), (0, 2, 1), (1, 0, 2), (1, 2, 0), (2, 0, 1), (2, 1, 0)];

    /// <summary>The best course from one end to the other. The directions point away from the ends.</summary>
    public static (IReadOnlyList<Vec3> Points, double Cost) Find(RoomPlan plan, int route, Vec3 start, Vec3 startDirection, Vec3 end, Vec3 endDirection, HoseRun? hose = null)
    {
        IReadOnlyList<Vec3> best = [start, end];
        double cost = double.PositiveInfinity;
        foreach ((IReadOnlyList<Vec3> points, double candidate) in Candidates(plan, route, start, startDirection, end, endDirection, hose))
        {
            if (candidate < cost - 1e-6)
            {
                (best, cost) = (points, candidate);
            }
        }

        return (best, cost);
    }

    /// <summary>The best course of every shape that can be built, the cheapest first. A shape is the order of its directions.</summary>
    /// <param name="others">Courses from another search that compete with the simple ones.</param>
    public static IReadOnlyList<(IReadOnlyList<Vec3> Points, double Cost)> FindAll(
        RoomPlan plan, int route, Vec3 start, Vec3 startDirection, Vec3 end, Vec3 endDirection, HoseRun? hose, IEnumerable<IReadOnlyList<Vec3>> others) =>
    [
        .. Candidates(plan, route, start, startDirection, end, endDirection, hose, others)
            .Where(c => c.Cost < ShortCost)
            .GroupBy(c => string.Concat(Enumerable.Range(1, c.Points.Count - 1).Select(i => (c.Points[i] - c.Points[i - 1]) is var d ? $"{(d[d.MainAxis()] > 0 ? '+' : '-')}{d.MainAxis()}" : null)))
            .Select(shape => shape.MinBy(c => c.Cost))
            .OrderBy(c => c.Cost)
    ];

    /// <summary>
    /// Courses between two parallel ends that bridge an offset in two directions with one slanted section, and so with two
    /// elbows instead of four.
    /// </summary>
    public static IEnumerable<(IReadOnlyList<Vec3> Points, double Cost)> Slanted(RoomPlan plan, int route, Vec3 start, Vec3 startDirection, Vec3 end, Vec3 endDirection, HoseRun? hose)
    {
        Vec3 aside = (end - start).Across(startDirection);
        if (hose is not null || (startDirection + endDirection).Length > 1e-6 || aside.Length < 1
            || (!PipeRoute.IsSlanted(Vec3.Zero, aside) && !PipeRoute.IsSlanted(Vec3.Zero, startDirection)))
        {
            return [];
        }

        double distance = (end - start).Dot(startDirection);
        return Candidates(plan, route, start, startDirection, end, endDirection, hose, [Course(0), Course(aside.Length)], onlyOthers: true).Where(c => c.Cost < ShortCost).ToList();

        Vec3[] Course(double forwards)
        {
            Vec3 first = start + (startDirection * ((distance - forwards) / 2));
            return [start, first, first + aside + (startDirection * forwards), end];
        }
    }

    private static IEnumerable<(IReadOnlyList<Vec3> Points, double Cost)> Candidates(
        RoomPlan plan, int route, Vec3 start, Vec3 startDirection, Vec3 end, Vec3 endDirection, HoseRun? hose,
        IEnumerable<IReadOnlyList<Vec3>>? others = null, bool onlyOthers = false)
    {
        List<Box3> obstacles = [.. plan.Devices.Where(d => d.Attitude is null).SelectMany(d => d.Boxes)];
        List<IReadOnlyList<TurnedBody>> turned = [.. plan.Devices.Where(d => d.Attitude is not null).Select(d => d.Shapes)];
        Box3? inside = new Box3(plan.Room.Bounds.Min + s_clearance, plan.Room.Bounds.Max - s_clearance);
        if (plan.Pool is { } pool)
        {
            // Next to the pool a pipe may be anywhere outside; between inside and outside it needs a wall passage.
            obstacles.Add(pool.FreeSpace);
            bool startsInside = plan.Room.Bounds.Contains(new Box3(start, start));
            bool endsInside = plan.Room.Bounds.Contains(new Box3(end, end));
            inside = startsInside && endsInside ? inside : null;
            if (!startsInside && !endsInside)
            {
                obstacles.Add(plan.Room.Outside);
            }
        }

        var limits = new Limits(inside, hose is null ? ShortestSection : 2 * hose.BendRadius, Lead(hose?.ClampStart), Lead(hose?.ClampEnd));
        List<Box3> pipes = [.. plan.Routes.Where(r => r.Id != route)
            .SelectMany(r => PipeCourse.Boxes(r.Points, Clearance))];
        List<Box3> beside = [.. obstacles, .. plan.Devices.Where(d => d.Attitude is not null).Select(d => d.Bounds)];
        foreach (IReadOnlyList<Vec3> course in (onlyOthers ? [] : Courses(plan, beside, limits, start, startDirection, end, endDirection)).Concat(others ?? []))
        {
            IReadOnlyList<Vec3> points = Simplify(course);
            if (Leaves(points, startDirection, endDirection, hose is not null))
            {
                yield return (points, Cost(limits, obstacles, turned, pipes, points));
            }
        }

        double Lead(bool? clamped) => hose is null ? 0 : hose.BendRadius + HoseEnd(clamped == true);
    }

    /// <param name="Inside">The space for the pipe, or null without a limit.</param>
    /// <param name="Section">Shortest section between two corners.</param>
    /// <param name="Start">Shortest first section with a corner; 0 to use the usual lengths of a pipe.</param>
    /// <param name="End">The same for the last section.</param>
    private sealed record Limits(Box3? Inside, double Section, double Start, double End);

    /// <summary>True when a course leaves both ends in their direction and has only corners that a pipe or a hose can take.</summary>
    public static bool Leaves(IReadOnlyList<Vec3> points, Vec3 startDirection, Vec3 endDirection, bool isHose = false)
    {
        for (int i = 1; i < points.Count; i++)
        {
            if ((points[i] - points[i - 1]).Length < 0.01
                || (i > 1 && !IsCorner(PipeRoute.Direction(points[i - 2], points[i - 1]), PipeRoute.Direction(points[i - 1], points[i]), isHose)))
            {
                return false;
            }
        }

        Vec3 first = points[1] - points[0];
        Vec3 last = points[^2] - points[^1];
        return first.Dot(startDirection) > first.Length - 1e-6 && last.Dot(endDirection) > last.Length - 1e-6;
    }

    /// <summary>True when an elbow of 90° or 45° leads from one direction to the other; a hose can take every turn up to 90°.</summary>
    internal static bool IsCorner(Vec3 from, Vec3 to, bool isHose = false)
    {
        double straight = from.Dot(to);
        return Math.Abs(straight) < 1e-6 || Math.Abs(straight - Math.Sqrt(0.5)) < 1e-6 || (isHose && straight > 0);
    }

    /// <summary>Removes sections without length and corners without a change of direction.</summary>
    public static IReadOnlyList<Vec3> Simplify(IReadOnlyList<Vec3> points)
    {
        List<Vec3> result = [points[0]];
        for (int i = 1; i < points.Count; i++)
        {
            Vec3 point = points[i];
            if ((point - result[^1]).Length < 0.01)
            {
                continue;
            }

            if (result.Count > 1 && IsStraight(result[^2], result[^1], point))
            {
                result[^1] = point;
                if ((result[^1] - result[^2]).Length < 0.01)
                {
                    result.RemoveAt(result.Count - 1);
                }

                continue;
            }

            result.Add(point);
        }

        if (result.Count == 1)
        {
            result.Add(points[^1]);
        }

        return result;

        static bool IsStraight(Vec3 a, Vec3 b, Vec3 c) => PipeRoute.IsSlanted(a, b) || PipeRoute.IsSlanted(b, c)
            ? (b - a).Normalized().Cross((c - b).Normalized()).Length < 1e-6
            : (b - a).MainAxis() == (c - b).MainAxis();
    }

    private static IEnumerable<Vec3[]> Courses(RoomPlan plan, List<Box3> obstacles, Limits limits, Vec3 start, Vec3 startDirection, Vec3 end, Vec3 endDirection)
    {
        yield return [start, end];
        if (PipeRoute.IsSlanted(Vec3.Zero, startDirection) || PipeRoute.IsSlanted(Vec3.Zero, endDirection))
        {
            foreach (Vec3[] course in FromSlantedEnds(plan, obstacles, limits, start, startDirection, end, endDirection))
            {
                yield return course;
            }

            yield break;
        }

        foreach (double startLead in Leads(limits.Start))
        {
            Vec3 a = start + (startDirection * startLead);
            foreach (double endLead in Leads(limits.End))
            {
                Vec3 b = end + (endDirection * endLead);
                foreach ((int first, int second, int third) in s_orders)
                {
                    Vec3 p = a.With(first, b[first]);
                    yield return [start, a, p, p.With(second, b[second]), b, end];
                }

                for (int axis = 0; axis < 3; axis++)
                {
                    int second = (axis + 1) % 3;
                    int third = (axis + 2) % 3;
                    foreach (double level in Levels(plan, obstacles, limits, axis, a, b))
                    {
                        Vec3 p = a.With(axis, level);
                        Vec3 q = b.With(axis, level);
                        yield return [start, a, p, p.With(second, q[second]), q, b, end];
                        yield return [start, a, p, p.With(third, q[third]), q, b, end];
                    }
                }
            }
        }
    }

    /// <summary>
    /// Courses from a connection of a turned device: one or two elbows bring the pipe into the direction of an axis of the room, and from
    /// there it runs like any other.
    /// </summary>
    private static IEnumerable<Vec3[]> FromSlantedEnds(RoomPlan plan, List<Box3> obstacles, Limits limits, Vec3 start, Vec3 startDirection, Vec3 end, Vec3 endDirection)
    {
        bool both = PipeRoute.IsSlanted(Vec3.Zero, startDirection) && PipeRoute.IsSlanted(Vec3.Zero, endDirection);
        Vec3[][] exits = [.. Exits(end, endDirection, limits.End)];
        foreach (Vec3[] from in Exits(start, startDirection, limits.Start))
        {
            Vec3 a = from[^1];
            foreach (Vec3[] to in exits)
            {
                Vec3 b = to[^1];
                Vec3[] back = [.. to.Reverse()];
                foreach ((int first, int second, int third) in s_orders)
                {
                    Vec3 p = a.With(first, b[first]);
                    yield return [.. from, p, p.With(second, b[second]), .. back];
                }

                for (int axis = 0; axis < 3; axis++)
                {
                    foreach (double level in both ? [(a[axis] + b[axis]) / 2, a[axis] + 200, a[axis] - 200] : Levels(plan, obstacles, limits, axis, a, b))
                    {
                        Vec3 p = a.With(axis, level);
                        Vec3 q = b.With(axis, level);
                        yield return [.. from, p, p.With((axis + 1) % 3, q[(axis + 1) % 3]), q, .. back];
                        yield return [.. from, p, p.With((axis + 2) % 3, q[(axis + 2) % 3]), q, .. back];
                    }
                }
            }
        }

        IEnumerable<Vec3[]> Exits(Vec3 point, Vec3 direction, double shortest)
        {
            bool isSlanted = PipeRoute.IsSlanted(Vec3.Zero, direction);
            foreach (double lead in both ? Leads(shortest)[..1] : Leads(shortest))
            {
                Vec3 a = point + (direction * lead);
                yield return [point, a];
                if (!isSlanted)
                {
                    continue;
                }

                foreach (int axis in Enumerable.Range(0, 3))
                {
                    // Perpendicular to the connection and to the axis that the next section follows.
                    Vec3 aside = direction.Cross(Vec3.Along(axis)).Normalized().Snapped();
                    double way = Math.Max(limits.Section, s_leads[0]);
                    yield return [point, a, a + (aside * way)];
                    yield return [point, a, a - (aside * way)];
                }
            }
        }
    }

    private static double[] Leads(double shortest) => shortest == 0 ? s_leads : [shortest, shortest + 150, shortest + 400];

    /// <summary>Positions between the ends, beside every device and next to the ceiling.</summary>
    private static IEnumerable<double> Levels(RoomPlan plan, List<Box3> obstacles, Limits limits, int axis, Vec3 a, Vec3 b)
    {
        const double Gap = 80;
        yield return (a[axis] + b[axis]) / 2;
        foreach (Box3 box in obstacles)
        {
            yield return box.Min[axis] - Gap;
            yield return box.Max[axis] + Gap;
        }

        if (limits.Start > 0)
        {
            // A hose needs room for two bends, also where a direct course would be too short.
            foreach (double end in new[] { a[axis], b[axis] })
            {
                yield return end - limits.Section;
                yield return end + limits.Section;
            }
        }

        if (axis == 2)
        {
            yield return plan.Room.Height - Gap;
        }
    }

    private static double Cost(Limits limits, List<Box3> obstacles, List<IReadOnlyList<TurnedBody>> turned, List<Box3> pipes, IReadOnlyList<Vec3> points)
    {
        double cost = (points.Count - 2) * CornerCost;
        for (int i = 0; i + 1 < points.Count; i++)
        {
            Vec3 a = points[i];
            Vec3 b = points[i + 1];
            double length = (b - a).Length;
            bool first = i == 0;
            bool last = i + 2 == points.Count;
            cost += length;
            double shortest = points.Count == 2 ? ShortestSection : first ? Math.Max(ShortestSection, limits.Start) : last ? Math.Max(ShortestSection, limits.End) : limits.Section;
            if (length < shortest)
            {
                cost += ShortCost;
            }

            if (!first && limits.Inside is { } inside && !inside.Contains(new Box3(a, a)))
            {
                cost += BlockedCost;
            }

            // The sections at the ends begin at the face of a device; without the margin they do not touch it.
            Box3[] boxes = [.. PipeCourse.Boxes(a, b, first || last ? 1 : Clearance)];
            cost += obstacles.Count(o => boxes.Any(box => o.Intersects(box, 1.5))) * BlockedCost;
            if (turned.Count > 0)
            {
                var pipe = TurnedBody.Along(a, b, first || last ? 1 : Clearance);
                cost += turned.Count(shapes => shapes.Any(s => s.Overlap(pipe) > 1.5)) * BlockedCost;
            }

            int crossings = pipes.Count(p => boxes.Any(box => p.Intersects(box)));

            // The host of a branch touches the first section; a crossing counts from the second pipe on.
            cost += (first || last ? Math.Max(0, crossings - 1) : crossings) * CrossingCost;
        }

        return cost;
    }
}
