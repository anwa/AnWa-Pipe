using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Geometry;

public enum TurnedForm
{
    Block,

    /// <summary>A cylinder around its Z axis; half its X size is the radius.</summary>
    Cylinder,

    Ball
}

/// <summary>A body in any direction, for comparing turned devices, pipes and fittings with each other.</summary>
/// <param name="X">Its own axes with the length 1, perpendicular to each other.</param>
/// <param name="Half">Half its size along its own axes.</param>
public sealed record TurnedBody(Vec3 Centre, Vec3 X, Vec3 Y, Vec3 Z, Vec3 Half, TurnedForm Form)
{
    /// <summary>The box parallel to the axes of the room around the body.</summary>
    public Box3 Bounds { get; } = Around(Centre, X, Y, Z, Half, Form);

    public static TurnedBody Of(Box3 box) =>
        new((box.Min + box.Max) * 0.5, Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ, (box.Max - box.Min) * 0.5, TurnedForm.Block);

    /// <summary>A round pipe between two points; the margin is its radius and also added at both ends.</summary>
    public static TurnedBody Along(Vec3 from, Vec3 to, double margin)
    {
        Vec3 line = to - from;
        return Round((from + to) * 0.5, line.Length > 0 ? line.Normalized() : Vec3.UnitZ, margin, (line.Length / 2) + margin);
    }

    /// <summary>The outside of a solid of a part or device, or null for a bend, which its parts describe otherwise.</summary>
    public static TurnedBody? Of(Solid solid, Placement placement)
    {
        switch (solid)
        {
            case Block block:
                return new TurnedBody(placement.Point(block.Centre), placement.XAxis, placement.YAxis, placement.ZAxis, block.Size * 0.5, TurnedForm.Block);
            case Round round:
                Vec3 axis = round.Axis.Normalized();
                return Round(
                    placement.Point(round.Start + (axis * (round.Length / 2))), placement.Direction(axis).Normalized(), Math.Max(round.Diameter, round.EndDiameter) / 2, round.Length / 2);
            case Ball ball:
                double radius = ball.Diameter / 2;
                return new TurnedBody(placement.Point(ball.Centre), Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ, new Vec3(radius, radius, radius), TurnedForm.Ball);
            default:
                return null;
        }
    }

    private static TurnedBody Round(Vec3 centre, Vec3 axis, double radius, double half)
    {
        Placement frame = Placement.Along(centre, axis);
        return new TurnedBody(centre, frame.YAxis, frame.ZAxis, frame.XAxis, new Vec3(radius, radius, half), TurnedForm.Cylinder);
    }

    /// <summary>
    /// How far the bodies reach into each other: the way that one of them has to move at most until they are apart. A negative
    /// value is a distance that they have at least.
    /// </summary>
    public double Depth(TurnedBody other)
    {
        Vec3 between = other.Centre - Centre;
        double least = double.PositiveInfinity;
        foreach (Vec3 candidate in Directions(this, other, between).Concat(Directions(other, this, between)).Append(between).Concat(Edges(other)))
        {
            double length = candidate.Length;
            if (length < 1e-6)
            {
                continue;
            }

            Vec3 direction = candidate * (1 / length);
            least = Math.Min(least, Extent(direction) + other.Extent(direction) - Math.Abs(between.Dot(direction)));
        }

        return least;
    }

    /// <summary>The same without a distance: 0 when the bodies do not share a volume.</summary>
    public double Overlap(TurnedBody other) => Bounds.Intersects(other.Bounds, 0) ? Math.Max(0, Depth(other)) : 0;

    /// <summary>The points whose outline is the outline of the body in every view; a ball gives points around its centre.</summary>
    public IEnumerable<Vec3> Outline(Vec3 view)
    {
        const int Count = 48;
        if (Form == TurnedForm.Block)
        {
            return from x in new[] { -1, 1 }
                   from y in new[] { -1, 1 }
                   from z in new[] { -1, 1 }
                   select Centre + (X * (Half.X * x)) + (Y * (Half.Y * y)) + (Z * (Half.Z * z));
        }

        bool isBall = Form == TurnedForm.Ball;
        Placement circle = Placement.Along(Centre, isBall ? view : Z);
        return from i in Enumerable.Range(0, Count)
               let angle = 2 * Math.PI * i / Count
               from end in isBall ? new[] { 0.0 } : [-Half.Z, Half.Z]
               select circle.Point(new Vec3(end, Math.Cos(angle) * Half.X, Math.Sin(angle) * Half.X));
    }

    /// <summary>Small boxes parallel to the axes of the room that together cover the body.</summary>
    internal IEnumerable<Box3> Pieces(double step)
    {
        int[] counts = [.. Enumerable.Range(0, 3).Select(axis => Math.Max(1, (int)Math.Ceiling(2 * Half[axis] / step)))];
        var cell = new Vec3(Half.X / counts[0], Half.Y / counts[1], Half.Z / counts[2]);
        Vec3 extent = Around(Vec3.Zero, X, Y, Z, cell, TurnedForm.Block).Max;
        return from x in Enumerable.Range(0, counts[0])
               from y in Enumerable.Range(0, counts[1])
               from z in Enumerable.Range(0, counts[2])
               let local = new Vec3(((2 * x) + 1) * cell.X, ((2 * y) + 1) * cell.Y, ((2 * z) + 1) * cell.Z) - Half
               where Form == TurnedForm.Block || (local with { Z = Form == TurnedForm.Ball ? local.Z : 0 }).Length <= Half.X + (step / 4)
               let centre = Centre + (X * local.X) + (Y * local.Y) + (Z * local.Z)
               select new Box3(centre - extent, centre + extent);
    }

    private static Box3 Around(Vec3 centre, Vec3 x, Vec3 y, Vec3 z, Vec3 half, TurnedForm form)
    {
        var extent = new Vec3(Extent(Vec3.UnitX, x, y, z, half, form), Extent(Vec3.UnitY, x, y, z, half, form), Extent(Vec3.UnitZ, x, y, z, half, form));
        return new Box3(centre - extent, centre + extent);
    }

    /// <summary>How far the body reaches from its centre in a direction.</summary>
    private double Extent(Vec3 direction) => Extent(direction, X, Y, Z, Half, Form);

    private static double Extent(Vec3 direction, Vec3 x, Vec3 y, Vec3 z, Vec3 half, TurnedForm form)
    {
        if (form == TurnedForm.Ball)
        {
            return half.X;
        }

        double along = direction.Dot(z);
        return form == TurnedForm.Cylinder
            ? (Math.Abs(along) * half.Z) + (half.X * Math.Sqrt(Math.Max(0, 1 - (along * along))))
            : (Math.Abs(direction.Dot(x)) * half.X) + (Math.Abs(direction.Dot(y)) * half.Y) + (Math.Abs(along) * half.Z);
    }

    /// <summary>Directions in which a gap can lie because of the faces of a body.</summary>
    private static IEnumerable<Vec3> Directions(TurnedBody body, TurnedBody other, Vec3 between) => body.Form switch
    {
        TurnedForm.Block => [body.X, body.Y, body.Z],
        TurnedForm.Cylinder => [body.Z, between.Across(body.Z), other.X.Across(body.Z), other.Y.Across(body.Z), other.Z.Across(body.Z)],
        _ => []
    };

    private IEnumerable<Vec3> Edges(TurnedBody other) =>
        from a in Lines(this) from b in Lines(other) select a.Cross(b);

    private static Vec3[] Lines(TurnedBody body) => body.Form switch
    {
        TurnedForm.Block => [body.X, body.Y, body.Z],
        TurnedForm.Cylinder => [body.Z],
        _ => []
    };
}
