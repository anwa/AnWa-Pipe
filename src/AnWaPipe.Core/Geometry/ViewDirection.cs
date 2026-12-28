namespace AnWaPipe.Core.Geometry;

/// <summary>A point on paper: X to the right, Y up.</summary>
public readonly record struct PaperPoint(double X, double Y)
{
    public static PaperPoint operator +(PaperPoint a, PaperPoint b) => new(a.X + b.X, a.Y + b.Y);

    public static PaperPoint operator -(PaperPoint a, PaperPoint b) => new(a.X - b.X, a.Y - b.Y);

    public static PaperPoint operator *(PaperPoint a, double factor) => new(a.X * factor, a.Y * factor);

    public double Length => Math.Sqrt((X * X) + (Y * Y));
}

/// <summary>A rectangle on paper.</summary>
public readonly record struct PaperRect(PaperPoint Min, PaperPoint Max)
{
    public double Width => Max.X - Min.X;

    public double Height => Max.Y - Min.Y;

    public PaperPoint Centre => (Min + Max) * 0.5;

    public static PaperRect Around(PaperPoint centre, double width, double height)
    {
        var half = new PaperPoint(width / 2, height / 2);
        return new PaperRect(centre - half, centre + half);
    }

    public static PaperRect Around(IReadOnlyCollection<PaperPoint> points) => new(
        new PaperPoint(points.Min(p => p.X), points.Min(p => p.Y)),
        new PaperPoint(points.Max(p => p.X), points.Max(p => p.Y)));

    public PaperRect Enlarged(double margin) => new(Min - new PaperPoint(margin, margin), Max + new PaperPoint(margin, margin));

    public bool Contains(PaperPoint point) => point.X >= Min.X && point.X <= Max.X && point.Y >= Min.Y && point.Y <= Max.Y;

    public bool Intersects(PaperRect other) => Min.X < other.Max.X && other.Min.X < Max.X && Min.Y < other.Max.Y && other.Min.Y < Max.Y;

    /// <summary>True when a line from one point to another runs through the rectangle.</summary>
    public bool Intersects(PaperPoint from, PaperPoint to)
    {
        double enter = 0;
        double leave = 1;
        PaperPoint d = to - from;
        return Clip(-d.X, from.X - Min.X) && Clip(d.X, Max.X - from.X) && Clip(-d.Y, from.Y - Min.Y) && Clip(d.Y, Max.Y - from.Y);

        bool Clip(double p, double q)
        {
            if (p == 0)
            {
                return q >= 0;
            }

            double t = q / p;
            if (p < 0)
            {
                enter = Math.Max(enter, t);
            }
            else
            {
                leave = Math.Min(leave, t);
            }

            return enter <= leave;
        }
    }
}

/// <summary>A standard view of SolidCraft with parallel projection.</summary>
/// <param name="Name">The name of the view in SolidCraft.</param>
/// <param name="Right">The model direction that points to the right on paper.</param>
/// <param name="Up">The model direction that points up on paper.</param>
public sealed record ViewDirection(string Name, Vec3 Right, Vec3 Up)
{
    /// <summary>Seen from the front right and above.</summary>
    public static readonly ViewDirection Isometric = new("iso", new Vec3(1, 1, 0).Normalized(), new Vec3(-1, 1, 2).Normalized());

    public static readonly ViewDirection FromTop = new("top", Vec3.UnitX, Vec3.UnitY);

    public static readonly ViewDirection FromFront = new("front", Vec3.UnitX, Vec3.UnitZ);

    public static readonly ViewDirection FromRight = new("right", Vec3.UnitY, Vec3.UnitZ);

    public Vec3 TowardsViewer { get; } = Right.Cross(Up);

    /// <summary>The place of a point on paper at full size.</summary>
    public PaperPoint Project(Vec3 point) => new(point.Dot(Right), point.Dot(Up));

    /// <summary>The model direction that lies in the paper plane and appears as the given paper direction.</summary>
    public Vec3 Unproject(PaperPoint direction) => (Right * direction.X) + (Up * direction.Y);

    /// <summary>True when a model axis is seen as a point.</summary>
    public bool IsEndOn(Vec3 axis) => Project(axis).Length < 1e-9;

    /// <summary>The points of a circle that lie on its outline on paper: the two ends of its long side, or four points when it is seen end-on.</summary>
    public IEnumerable<Vec3> Rim(Vec3 centre, Vec3 axis, double diameter)
    {
        PaperPoint line = Project(axis);
        PaperPoint[] sides = IsEndOn(axis)
            ? [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)]
            : [new PaperPoint(line.Y, -line.X) * (1 / line.Length), new PaperPoint(-line.Y, line.X) * (1 / line.Length)];
        return sides.Select(side => centre + (Unproject(side) * (diameter / 2)));
    }
}
