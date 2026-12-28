namespace AnWaPipe.Core.Geometry;

/// <summary>A point on paper: X to the right, Y up.</summary>
public readonly record struct PaperPoint(double X, double Y)
{
    public static PaperPoint operator +(PaperPoint a, PaperPoint b) => new(a.X + b.X, a.Y + b.Y);

    public static PaperPoint operator -(PaperPoint a, PaperPoint b) => new(a.X - b.X, a.Y - b.Y);

    public static PaperPoint operator *(PaperPoint a, double factor) => new(a.X * factor, a.Y * factor);

    public double Length => Math.Sqrt((X * X) + (Y * Y));
}

/// <summary>SolidCraft's "iso" view, seen from the front right and above, at full size.</summary>
public static class IsometricView
{
    private static readonly Vec3 s_right = new Vec3(1, 1, 0).Normalized();
    private static readonly Vec3 s_up = new Vec3(-1, 1, 2).Normalized();

    public static PaperPoint Project(Vec3 point) => new(point.Dot(s_right), point.Dot(s_up));

    /// <summary>The model direction that lies in the paper plane and appears as the given paper direction.</summary>
    public static Vec3 Unproject(PaperPoint direction) => (s_right * direction.X) + (s_up * direction.Y);

    /// <summary>The unit direction on paper beside a model axis, pointing down, or left for a vertical axis.</summary>
    public static PaperPoint Beside(Vec3 axis)
    {
        PaperPoint line = Project(axis);
        if (line.Length < 1e-9)
        {
            throw new ArgumentException("The axis points at the viewer.", nameof(axis));
        }

        var side = new PaperPoint(line.Y / line.Length, -line.X / line.Length);
        bool flip = Math.Abs(side.Y) < 1e-9 ? side.X > 0 : side.Y > 0;
        return flip ? side * -1 : side;
    }
}
