using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Rooms;

/// <summary>A straight piece of a pipe run on the pipe axis, between two corners or ends.</summary>
/// <param name="Section">The section that it belongs to; a diagonal belongs to the section before its corner.</param>
/// <param name="IsDiagonal">True between two 45° elbows that replace a 90° elbow.</param>
internal sealed record Leg(Vec3 Start, Vec3 End, Vec3 Direction, int Section, bool IsDiagonal);

/// <summary>
/// The way that a pipe run really takes. The points of a run stay parallel to the axes, which keeps them easy to move;
/// 45° elbows cut their corners and a hose rounds them.
/// </summary>
internal static class PipeCourse
{
    /// <summary>Step in which curves and diagonals are compared with devices.</summary>
    private const double Step = 60;

    private const double Tolerance = 0.01;

    /// <summary>The straight pieces of a rigid pipe run, or null when its 45° elbows do not fit into the sections.</summary>
    public static IReadOnlyList<Leg>? Legs(PipeRoute route)
    {
        List<Leg> legs = [];
        for (int section = 0; section < route.SectionCount; section++)
        {
            Vec3 direction = route.Direction(section);
            double before = route.Setback(section);
            double after = route.Setback(section + 1);
            double rest = route.Length(section) - before - after;
            if (rest < -Tolerance)
            {
                return null;
            }

            Vec3 start = route.Points[section] + (direction * before);
            Vec3 end = route.Points[section + 1] - (direction * after);
            if (rest > Tolerance)
            {
                legs.Add(new Leg(start, end, direction, section, false));
            }
            else if (section == 0 || section == route.SectionCount - 1)
            {
                // The ends of a run are always left straight.
                return null;
            }

            if (after > 0)
            {
                Vec3 onwards = route.Points[section + 1] + (route.Direction(section + 1) * after);
                Vec3 diagonal = (onwards - end).Normalized();
                if (legs[^1].IsDiagonal && (legs[^1].Direction - diagonal).Length < 1e-6)
                {
                    // Two cut corners that meet in the middle are one straight pipe.
                    legs[^1] = legs[^1] with { End = onwards };
                }
                else
                {
                    legs.Add(new Leg(end, onwards, diagonal, section, true));
                }
            }
        }

        return legs;
    }

    /// <summary>
    /// The curve of a hose around the corners between two points, with the length that a section is short of.
    /// A small offset between parallel sections becomes an S with less than 90° in each bend.
    /// </summary>
    /// <param name="start">Point in the first section where the hose may begin to bend.</param>
    /// <param name="end">Point in the last section where it has to be straight again.</param>
    /// <returns>The pieces are only a course when nothing is missing.</returns>
    public static (IReadOnlyList<CurvePiece> Pieces, double Missing, int Section) Curve(PipeRoute route, double radius, int firstSection, Vec3 start, int lastSection, Vec3 end)
    {
        List<CurvePiece> pieces = [];
        Vec3 at = start;
        double missing = 0;
        int narrow = firstSection;
        for (int section = firstSection; section < lastSection;)
        {
            Vec3 direction = route.Direction(section);
            Vec3 next = route.Direction(section + 1);
            Vec3 corner = route.Points[section + 1];
            double offset = route.Length(section + 1);
            if (section + 2 <= lastSection && offset < 2 * radius && (route.Direction(section + 2) - direction).Length < 1e-6)
            {
                // Both bends turn by the angle at which they reach half of the offset.
                double angle = Math.Acos(1 - (offset / (2 * radius)));
                double half = radius * Math.Sin(angle);
                AddStraight(corner - (direction * half), direction, section);
                var first = new CurvePiece(at, direction, radius * angle, at + (next * radius));
                pieces.Add(first);
                (Vec3 middle, Vec3 across) = first.At(first.Length);
                var second = new CurvePiece(middle, across, radius * angle, corner + (direction * half) + (next * (offset - radius)));
                pieces.Add(second);
                at = second.At(second.Length).Point;
                section += 2;
                continue;
            }

            AddStraight(corner - (direction * radius), direction, section);
            pieces.Add(new CurvePiece(at, direction, radius * Math.PI / 2, at + (next * radius)));
            at = corner + (next * radius);
            section++;
        }

        AddStraight(end, route.Direction(lastSection), lastSection);
        return (pieces, missing, narrow);

        void AddStraight(Vec3 to, Vec3 direction, int section)
        {
            double length = (to - at).Dot(direction);
            if (length < -missing - Tolerance)
            {
                (missing, narrow) = (-length, section);
            }

            if (length > Tolerance)
            {
                pieces.Add(new CurvePiece(at, direction, length));
            }

            at = to;
        }
    }

    /// <summary>The course as short straight lines with their sections, for the search of collisions.</summary>
    public static IEnumerable<(Vec3 From, Vec3 To, int Section)> Lines(PipeRoute route)
    {
        if (route.Hose is { } hose)
        {
            (IReadOnlyList<CurvePiece> pieces, double missing, _) = Curve(route, hose.BendRadius, 0, route.Points[0], route.SectionCount - 1, route.Points[^1]);
            if (missing == 0)
            {
                foreach (CurvePiece piece in pieces)
                {
                    int count = piece.Centre is null ? 1 : (int)Math.Ceiling(piece.Length / Step);
                    for (int i = 0; i < count; i++)
                    {
                        Vec3 from = piece.At(piece.Length * i / count).Point;
                        Vec3 to = piece.At(piece.Length * (i + 1) / count).Point;
                        yield return (from, to, Nearest(route, (from + to) * 0.5));
                    }
                }

                yield break;
            }
        }
        else if (Legs(route) is { } legs)
        {
            foreach (Leg leg in legs)
            {
                int count = leg.IsDiagonal ? (int)Math.Ceiling((leg.End - leg.Start).Length / Step) : 1;
                for (int i = 0; i < count; i++)
                {
                    Vec3 step = (leg.End - leg.Start) * (1.0 / count);
                    yield return (leg.Start + (step * i), leg.Start + (step * (i + 1)), leg.Section);
                }
            }

            yield break;
        }

        for (int section = 0; section < route.SectionCount; section++)
        {
            yield return (route.Points[section], route.Points[section + 1], section);
        }
    }

    private static int Nearest(PipeRoute route, Vec3 point) => PlanEditor.Nearest(route.Points, point).Section;
}
