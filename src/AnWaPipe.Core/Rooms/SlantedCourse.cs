using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Rooms;

/// <summary>Brings a pipe run with slanted sections back to its ends after they have moved.</summary>
internal static class SlantedCourse
{
    private const double Tolerance = 1e-6;

    /// <summary>
    /// The course with moved ends, or null when it cannot reach them with its elbows. The sections next to a moved end
    /// become longer or shorter; when that is not enough, a slanted section between two parallel ones turns.
    /// </summary>
    public static Vec3[]? Follow(PipeRoute route, Vec3 start, Vec3 end)
    {
        int count = route.SectionCount;
        Vec3[] directions = [.. Enumerable.Range(0, count).Select(route.Direction)];
        double[] lengths = [.. Enumerable.Range(0, count).Select(route.Length)];
        Vec3 byStart = start - route.Points[0];
        Vec3 byEnd = end - route.Points[^1];
        double[] changed = [.. lengths];
        if (Absorb(directions, changed, Enumerable.Range(0, count), -byStart) && Absorb(directions, changed, Enumerable.Range(0, count).Reverse(), byEnd) && changed.All(l => l > 0.01))
        {
            return Points(start, end, directions, changed);
        }

        for (int section = 1; section + 1 < count; section++)
        {
            Vec3 along = directions[section - 1];
            if ((along - directions[section + 1]).Length > Tolerance || !route.IsSlanted(section))
            {
                continue;
            }

            // What the slanted section and the two beside it have to bridge.
            Vec3 way = end - start;
            for (int i = 0; i < count; i++)
            {
                way -= Math.Abs(i - section) <= 1 ? Vec3.Zero : directions[i] * lengths[i];
            }

            Vec3 aside = way.Across(along);
            double forwards = Math.Abs(directions[section].Dot(along)) < Tolerance ? 0 : aside.Length;
            double rest = way.Dot(along) - forwards - lengths[section - 1] - lengths[section + 1];
            if (aside.Length < 0.01)
            {
                continue;
            }

            Vec3 slanted = aside + (along * forwards);
            Vec3[] turned = [.. directions];
            double[] others = [.. lengths];
            turned[section] = slanted.Normalized();
            others[section] = slanted.Length;
            others[byStart.Length > Tolerance ? section - 1 : section + 1] += rest;
            if (others.All(l => l > 0.01))
            {
                return Points(start, end, turned, others);
            }
        }

        return null;
    }

    private static Vec3[] Points(Vec3 start, Vec3 end, Vec3[] directions, double[] lengths)
    {
        Vec3[] points = new Vec3[lengths.Length + 1];
        points[0] = start;
        for (int i = 0; i < lengths.Length; i++)
        {
            points[i + 1] = points[i] + (directions[i] * lengths[i]);
        }

        points[^1] = end;
        return points;
    }

    /// <summary>Changes the lengths of the first sections in an order whose directions together make up a movement.</summary>
    private static bool Absorb(Vec3[] directions, double[] lengths, IEnumerable<int> order, Vec3 movement)
    {
        // Directions perpendicular to each other, each with the sections that make it up.
        List<(Vec3 Direction, double[] Shares)> basis = [];
        Vec3 rest = movement;
        double[] change = new double[lengths.Length];
        foreach (int section in order)
        {
            if (rest.Length < Tolerance)
            {
                break;
            }

            Vec3 own = directions[section];
            double[] shares = new double[lengths.Length];
            shares[section] = 1;
            foreach ((Vec3 direction, double[] other) in basis)
            {
                double part = own.Dot(direction);
                own -= direction * part;
                for (int i = 0; i < shares.Length; i++)
                {
                    shares[i] -= other[i] * part;
                }
            }

            if (own.Length < 1e-3)
            {
                continue;
            }

            double scale = 1 / own.Length;
            own *= scale;
            shares = [.. shares.Select(s => s * scale)];
            basis.Add((own, shares));
            double needed = rest.Dot(own);
            rest -= own * needed;
            for (int i = 0; i < change.Length; i++)
            {
                change[i] += shares[i] * needed;
            }
        }

        for (int i = 0; i < change.Length; i++)
        {
            lengths[i] += change[i];
        }

        return rest.Length < Tolerance;
    }
}
