using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;

namespace AnWaPipe.Core.Drawings;

/// <summary>What a part covers on paper.</summary>
public static class Outline
{
    /// <summary>Points on paper at full size whose bounding box is the one of the part.</summary>
    public static IEnumerable<PaperPoint> Points(IEnumerable<Solid> solids, Placement placement, ViewDirection view) =>
        solids.Where(s => !s.Cut).SelectMany(s => Points(s, placement, view));

    public static IEnumerable<PaperPoint> Points(PlacedPipe pipe, ViewDirection view) => Points(pipe.Solids, pipe.Placement, view);

    /// <summary>The pipe as lines of its width, at full size: one for a pipe, several for a bent hose.</summary>
    public static IEnumerable<PaperStroke> Strokes(PlacedPipe pipe, ViewDirection view)
    {
        PaperPoint[] line = [.. pipe.Line.Select(view.Project)];
        return line.Zip(line.Skip(1), (from, to) => new PaperStroke(from, to, pipe.Diameter / 2));
    }

    /// <summary>The bodies of a fitting as lines of their width, at full size.</summary>
    public static IEnumerable<PaperStroke> Strokes(PlacedFitting fitting, ViewDirection view)
    {
        foreach (Solid solid in fitting.Fitting.Model.Where(s => !s.Cut))
        {
            (Vec3 centre, Vec3 half, double radius) = solid switch
            {
                Round round => (round.Start + (round.Axis * (round.Length / 2)), round.Axis * (round.Length / 2), Math.Max(round.Diameter, round.EndDiameter) / 2),
                Ball ball => (ball.Centre, Vec3.Zero, ball.Diameter / 2),
                Block block => Longest(block),
                Bend bend => (bend.Start, Vec3.Zero, bend.Diameter / 2),
                _ => throw new ArgumentException($"Unknown body {solid.GetType().Name}.", nameof(fitting))
            };

            // The round ends of the line stay within the body.
            half *= half.Length > radius ? 1 - (radius / half.Length) : 0;
            yield return new PaperStroke(view.Project(fitting.Placement.Point(centre - half)), view.Project(fitting.Placement.Point(centre + half)), radius);
        }

        static (Vec3 Centre, Vec3 Half, double Radius) Longest(Block block)
        {
            int axis = block.Size.MainAxis();
            Vec3 across = block.Size.With(axis, 0);
            return (block.Centre, Vec3.Along(axis) * (block.Size[axis] / 2), across[across.MainAxis()] / 2);
        }
    }

    private static IEnumerable<PaperPoint> Points(Solid solid, Placement placement, ViewDirection view)
    {
        switch (solid)
        {
            case Round round:
                return Extremes(round.Start, round.Diameter).Concat(Extremes(round.Start + (round.Axis * round.Length), round.EndDiameter));

                // The extreme points of a circle in space along the two paper axes.
                IEnumerable<PaperPoint> Extremes(Vec3 centre, double diameter)
                {
                    Vec3 middle = placement.Point(centre);
                    Vec3 axis = placement.Direction(round.Axis);
                    foreach (Vec3 along in new[] { view.Right, view.Up })
                    {
                        Vec3 inPlane = along - (axis * along.Dot(axis));
                        if (inPlane.Length > 1e-9)
                        {
                            Vec3 step = inPlane.Normalized() * (diameter / 2);
                            yield return view.Project(middle + step);
                            yield return view.Project(middle - step);
                        }
                    }
                }

            case Bend bend:
                const int Steps = 9;
                var arc = new CurvePiece(bend.Start, bend.Direction, bend.Angle * (bend.Start - bend.Centre).Length, bend.Centre);
                return Enumerable.Range(0, Steps + 1).SelectMany(i =>
                {
                    PaperRect box = PaperRect.Around(view.Project(placement.Point(arc.At(arc.Length * i / Steps).Point)), bend.Diameter, bend.Diameter);
                    return new[] { box.Min, box.Max };
                });
            case Ball ball:
                PaperRect box = PaperRect.Around(view.Project(placement.Point(ball.Centre)), ball.Diameter, ball.Diameter);
                return [box.Min, box.Max];
            case Block block:
                return from x in new[] { -0.5, 0.5 }
                       from y in new[] { -0.5, 0.5 }
                       from z in new[] { -0.5, 0.5 }
                       select view.Project(placement.Point(block.Centre + new Vec3(block.Size.X * x, block.Size.Y * y, block.Size.Z * z)));
            default:
                throw new ArgumentException($"Unknown body {solid.GetType().Name}.", nameof(solid));
        }
    }
}
