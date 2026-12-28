using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Rooms;

/// <summary>
/// Proposes the course of a pipe run parallel to the axes of the room. It tries simple courses and takes the one with
/// the fewest collisions, corners and metres; the user moves the sections afterwards.
/// </summary>
internal static class RouteFinder
{
    /// <summary>Radius of a socket, rounded up.</summary>
    internal const double Clearance = 32;

    /// <summary>Two 90° elbows of 58 mm each need this distance between their axes.</summary>
    private const double ShortestSection = 116;
    private const double CornerCost = 300;
    private const double CrossingCost = 5_000;
    private const double ShortCost = 100_000;
    private const double BlockedCost = 1_000_000;

    private static readonly double[] s_leads = [130, 200, 300];
    private static readonly (int First, int Second, int Third)[] s_orders = [(0, 1, 2), (0, 2, 1), (1, 0, 2), (1, 2, 0), (2, 0, 1), (2, 1, 0)];

    /// <summary>The best course from one end to the other. The directions point away from the ends.</summary>
    public static (IReadOnlyList<Vec3> Points, double Cost) Find(RoomPlan plan, int route, Vec3 start, Vec3 startDirection, Vec3 end, Vec3 endDirection)
    {
        List<Box3> obstacles = [.. plan.Devices.SelectMany(d => d.Boxes)];
        List<Box3> pipes = [.. plan.Routes.Where(r => r.Id != route)
            .SelectMany(r => Enumerable.Range(0, r.SectionCount).Select(s => Box3.Around(r.Points[s], r.Points[s + 1], Clearance)))];
        IReadOnlyList<Vec3> best = [start, end];
        double cost = double.PositiveInfinity;
        foreach (Vec3[] course in Courses(plan, obstacles, start, startDirection, end, endDirection))
        {
            IReadOnlyList<Vec3> points = Simplify(course);
            if (!Leaves(points, startDirection, endDirection))
            {
                continue;
            }

            double candidate = Cost(plan.Room, obstacles, pipes, points);
            if (candidate < cost - 1e-6)
            {
                (best, cost) = (points, candidate);
            }
        }

        return (best, cost);
    }

    /// <summary>True when a course consists of sections parallel to the axes and leaves both ends in their direction.</summary>
    public static bool Leaves(IReadOnlyList<Vec3> points, Vec3 startDirection, Vec3 endDirection)
    {
        for (int i = 1; i < points.Count; i++)
        {
            Vec3 section = points[i] - points[i - 1];
            if (section.Length < 0.01 || section.Length - Math.Abs(section[section.MainAxis()]) > 1e-6)
            {
                return false;
            }
        }

        Vec3 first = points[1] - points[0];
        Vec3 last = points[^2] - points[^1];
        return first.Dot(startDirection) > first.Length - 1e-6 && last.Dot(endDirection) > last.Length - 1e-6;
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

            if (result.Count > 1 && (result[^1] - result[^2]).MainAxis() == (point - result[^1]).MainAxis())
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
    }

    private static IEnumerable<Vec3[]> Courses(RoomPlan plan, List<Box3> obstacles, Vec3 start, Vec3 startDirection, Vec3 end, Vec3 endDirection)
    {
        yield return [start, end];
        foreach (double startLead in s_leads)
        {
            Vec3 a = start + (startDirection * startLead);
            foreach (double endLead in s_leads)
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
                    foreach (double level in Levels(plan, obstacles, axis, a, b))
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

    /// <summary>Positions between the ends, beside every device and next to the ceiling.</summary>
    private static IEnumerable<double> Levels(RoomPlan plan, List<Box3> obstacles, int axis, Vec3 a, Vec3 b)
    {
        const double Gap = 80;
        yield return (a[axis] + b[axis]) / 2;
        foreach (Box3 box in obstacles)
        {
            yield return box.Min[axis] - Gap;
            yield return box.Max[axis] + Gap;
        }

        if (axis == 2)
        {
            yield return plan.Room.Height - Gap;
        }
    }

    private static double Cost(Room room, List<Box3> obstacles, List<Box3> pipes, IReadOnlyList<Vec3> points)
    {
        double cost = (points.Count - 2) * CornerCost;
        Box3 inside = new(room.Bounds.Min + new Vec3(Clearance, Clearance, Clearance), room.Bounds.Max - new Vec3(Clearance, Clearance, Clearance));
        for (int i = 0; i + 1 < points.Count; i++)
        {
            Vec3 a = points[i];
            Vec3 b = points[i + 1];
            double length = (b - a).Length;
            bool first = i == 0;
            bool last = i + 2 == points.Count;
            cost += length;
            if (length < ShortestSection)
            {
                cost += ShortCost;
            }

            if (!first && !inside.Contains(new Box3(a, a)))
            {
                cost += BlockedCost;
            }

            // The sections at the ends begin at the face of a device; without the margin they do not touch it.
            Box3 pipe = Box3.Around(a, b, Clearance);
            Box3 slim = Box3.Around(a, b, 1);
            cost += obstacles.Count(o => o.Intersects(first || last ? slim : pipe, 1.5)) * BlockedCost;
            if (!first && !last)
            {
                cost += pipes.Count(p => p.Intersects(pipe)) * CrossingCost;
            }
            else
            {
                // The host of a branch touches the first section; a crossing counts from the second pipe on.
                cost += Math.Max(0, pipes.Count(p => p.Intersects(slim)) - 1) * CrossingCost;
            }
        }

        return cost;
    }
}
