namespace AnWaPipe.Core.Geometry;

/// <summary>A rotation around an axis of length 1.</summary>
public sealed record Rotation(Vec3 Axis, double Cos, double Sin)
{
    /// <summary>The rotation by an angle, clockwise seen in the direction of the axis.</summary>
    public static Rotation Around(Vec3 axis, double degrees)
    {
        (double sin, double cos) = Math.SinCos(double.DegreesToRadians(degrees));
        var exact = new Vec3(cos, sin, 0).Snapped();
        return new Rotation(axis, exact.X, exact.Y);
    }

    /// <summary>The smallest rotation from one direction to another one; both have the length 1.</summary>
    public static Rotation Between(Vec3 from, Vec3 to)
    {
        if ((from - to).Length < 1e-9)
        {
            return new Rotation(from, 1, 0);
        }

        if ((from + to).Length < 1e-9)
        {
            Vec3 up = Math.Abs(from.Z) > 1 - 1e-9 ? Vec3.UnitX : Vec3.UnitZ;
            return new Rotation(up.Across(from).Normalized(), -1, 0);
        }

        Vec3 normal = from.Cross(to);
        return new Rotation(normal.Normalized(), from.Dot(to), normal.Length);
    }

    public Vec3 Apply(Vec3 v) => (Axis * (Axis.Dot(v) * (1 - Cos))) + (v * Cos) + (Axis.Cross(v) * Sin);
}
