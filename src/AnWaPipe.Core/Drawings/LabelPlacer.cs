using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Drawings;

/// <summary>A drawn line that labels should not cover, for example a pipe.</summary>
/// <param name="IsThin">True for a line that a label may cover sooner, for example an extension line.</param>
public sealed record PaperStroke(PaperPoint From, PaperPoint To, double HalfWidth = 0, bool IsThin = false);

/// <summary>A place that a label can belong to.</summary>
/// <param name="Edge">The point on the model where the leader ends.</param>
/// <param name="Point">The same point on paper, or the centre of the label when it has no leader.</param>
/// <param name="Penalty">Higher for a place that suits less.</param>
/// <param name="Body">The body that the edge belongs to, or -1 for a label without a leader.</param>
public sealed record LabelTarget(Vec3 Edge, PaperPoint Point, double Penalty = 0, int Body = -1);

/// <summary>A text or position number to place; one of the targets is used.</summary>
/// <param name="Shoulder">Length of the horizontal piece between the leader and a text; 0 for a circle, where the leader points at the centre.</param>
public sealed record Label(IReadOnlyList<LabelTarget> Targets, double Width, double Height, double Shoulder = 0);

public sealed record PlacedLabel(Label Label, LabelTarget Target, PaperPoint Centre)
{
    public PaperRect Box => PaperRect.Around(Centre, Label.Width, Label.Height);

    public bool HasLeader => Target.Body >= 0;

    /// <summary>Where the leader meets the circle or the shoulder of the text.</summary>
    public PaperPoint LeaderEnd => Label.Shoulder == 0
        ? Centre
        : Centre with { X = Centre.X + (Math.Sign(Target.Point.X - Centre.X) * ((Label.Width / 2) + Label.Shoulder)) };
}

/// <summary>Finds places for labels: apart from each other, beside the drawn parts and with short leaders that do not cross.</summary>
public static class LabelPlacer
{
    private const double Clearance = 0.75;
    private const int Directions = 24;
    private const int Rounds = 4;
    private static readonly double[] s_leaders = [8, 12, 16, 21, 27, 34, 42, 52, 64, 80];

    /// <param name="area">The part of the sheet that the labels may use.</param>
    public static IReadOnlyList<PlacedLabel> Place(IReadOnlyList<Label> labels, IReadOnlyList<PaperStroke> strokes, PaperRect area)
    {
        // Sorted by the cost of the place itself; the drawn lines are only checked for places that can still win.
        Candidate[][] candidates = [.. labels.Select(l => Candidates(l).Select(c => new Candidate(c, PlaceCost(c, area))).OrderBy(c => c.Lowest).ToArray())];
        var placed = new PlacedLabel?[labels.Count];

        // The first round places one label after the other, the next ones move a label when the later ones are in its way.
        for (int round = 0; round < Rounds; round++)
        {
            bool changed = false;
            for (int i = 0; i < labels.Count; i++)
            {
                PlacedLabel? best = null;
                double lowest = double.MaxValue;
                foreach (Candidate candidate in candidates[i])
                {
                    if (candidate.Lowest >= lowest)
                    {
                        break;
                    }

                    PlacedLabel place = candidate.Place;
                    double cost = candidate.Cost ??= candidate.Lowest + StrokeCost(place, strokes);
                    for (int other = 0; other < placed.Length && cost < lowest; other++)
                    {
                        if (other != i && placed[other] is { } neighbour)
                        {
                            cost += Conflict(place, neighbour);
                        }
                    }

                    if (cost < lowest)
                    {
                        (best, lowest) = (place, cost);
                    }
                }

                changed |= best != placed[i];
                placed[i] = best;
            }

            if (!changed)
            {
                break;
            }
        }

        return [.. placed.Select(p => p ?? throw new ArgumentException("A label has no target.", nameof(labels)))];
    }

    private static IEnumerable<PlacedLabel> Candidates(Label label)
    {
        foreach (LabelTarget target in label.Targets)
        {
            if (target.Body < 0)
            {
                yield return new PlacedLabel(label, target, target.Point);
                continue;
            }

            foreach (double leader in s_leaders)
            {
                for (int i = 0; i < Directions; i++)
                {
                    // The box begins at the end of the leader.
                    (double sin, double cos) = Math.SinCos(2 * Math.PI * i / Directions);
                    if (label.Shoulder > 0 && Math.Abs(cos) < 0.25)
                    {
                        // SolidCraft starts the leader of a text at its left or right side.
                        continue;
                    }

                    PaperPoint offset = label.Shoulder > 0
                        ? new PaperPoint((cos * leader) + (Math.Sign(cos) * (label.Shoulder + (label.Width / 2))), sin * leader)
                        : new PaperPoint(cos * (leader + (label.Width / 2)), sin * (leader + (label.Height / 2)));
                    yield return new PlacedLabel(label, target, target.Point + offset);
                }
            }
        }
    }

    private sealed class Candidate(PlacedLabel place, double lowest)
    {
        public PlacedLabel Place => place;

        /// <summary>The cost without the drawn lines.</summary>
        public double Lowest => lowest;

        /// <summary>The cost without the other labels, once it is known.</summary>
        public double? Cost { get; set; }
    }

    private static double PlaceCost(PlacedLabel label, PaperRect area)
    {
        PaperRect box = label.Box;
        double outside = Math.Max(0, area.Min.X - box.Min.X) + Math.Max(0, area.Min.Y - box.Min.Y)
            + Math.Max(0, box.Max.X - area.Max.X) + Math.Max(0, box.Max.Y - area.Max.Y);
        return label.Target.Penalty + (outside > 0 ? 10_000 + (100 * outside) : 0)
            + (label.HasLeader ? (label.LeaderEnd - label.Target.Point).Length * 0.5 : 0);
    }

    private static double StrokeCost(PlacedLabel label, IReadOnlyList<PaperStroke> strokes)
    {
        PaperRect box = label.Box;
        PaperPoint start = label.Target.Point;
        PaperPoint end = label.LeaderEnd;
        if (label.HasLeader)
        {
            // The leader begins at the outline of its own part.
            start += (end - start) * (1 / (end - start).Length);
        }

        double cost = 0;
        foreach (PaperStroke stroke in strokes)
        {
            if (box.Enlarged(stroke.HalfWidth + Clearance).Intersects(stroke.From, stroke.To))
            {
                cost += stroke.IsThin ? 40 : 90;
            }

            if (label.HasLeader && Cross(start, end, stroke))
            {
                cost += stroke.IsThin ? 4 : 25;
            }
        }

        return cost;
    }

    private static double Conflict(PlacedLabel a, PlacedLabel b)
    {
        double cost = a.Box.Enlarged(Clearance).Intersects(b.Box.Enlarged(Clearance)) ? 1000 : 0;
        if (a.HasLeader && b.Box.Enlarged(Clearance).Intersects(a.Target.Point, a.LeaderEnd))
        {
            cost += 200;
        }

        if (b.HasLeader && a.Box.Enlarged(Clearance).Intersects(b.Target.Point, b.LeaderEnd))
        {
            cost += 200;
        }

        return a.HasLeader && b.HasLeader && Cross(a.Target.Point, a.LeaderEnd, new PaperStroke(b.Target.Point, b.LeaderEnd)) ? cost + 60 : cost;
    }

    private static bool Cross(PaperPoint from, PaperPoint to, PaperStroke stroke)
    {
        if (Side(from, to, stroke.From) * Side(from, to, stroke.To) < 0 && Side(stroke.From, stroke.To, from) * Side(stroke.From, stroke.To, to) < 0)
        {
            return true;
        }

        // A leader that begins at the outline and runs into the part.
        return stroke.HalfWidth > 0 && Distance(from, stroke) < stroke.HalfWidth - 0.1;
    }

    private static double Side(PaperPoint a, PaperPoint b, PaperPoint p) => ((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X));

    private static double Distance(PaperPoint point, PaperStroke stroke)
    {
        PaperPoint line = stroke.To - stroke.From;
        PaperPoint to = point - stroke.From;
        double square = (line.X * line.X) + (line.Y * line.Y);
        double t = square == 0 ? 0 : Math.Clamp(((to.X * line.X) + (to.Y * line.Y)) / square, 0, 1);
        return (to - (line * t)).Length;
    }
}
