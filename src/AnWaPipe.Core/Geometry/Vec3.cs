namespace AnWaPipe.Core.Geometry;

/// <summary>A point or direction in millimetres, Z up, in double precision.</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
    public static readonly Vec3 Zero = new(0, 0, 0);
    public static readonly Vec3 UnitX = new(1, 0, 0);
    public static readonly Vec3 UnitY = new(0, 1, 0);
    public static readonly Vec3 UnitZ = new(0, 0, 1);

    public double Length => Math.Sqrt(Dot(this));

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Vec3 operator -(Vec3 a) => new(-a.X, -a.Y, -a.Z);

    public static Vec3 operator *(Vec3 a, double factor) => new(a.X * factor, a.Y * factor, a.Z * factor);

    /// <summary>The X, Y or Z component for the axis 0, 1 or 2.</summary>
    public double this[int axis] => axis switch { 0 => X, 1 => Y, 2 => Z, _ => throw new ArgumentOutOfRangeException(nameof(axis)) };

    public Vec3 With(int axis, double value) => axis switch
    {
        0 => this with { X = value },
        1 => this with { Y = value },
        2 => this with { Z = value },
        _ => throw new ArgumentOutOfRangeException(nameof(axis))
    };

    /// <summary>The unit vector of an axis, in the direction of the sign.</summary>
    public static Vec3 Along(int axis, double sign = 1) => Zero.With(axis, sign < 0 ? -1 : 1);

    /// <summary>The axis (0, 1, 2) with the largest component.</summary>
    public int MainAxis()
    {
        double x = Math.Abs(X);
        double y = Math.Abs(Y);
        double z = Math.Abs(Z);
        return x >= y && x >= z ? 0 : y >= z ? 1 : 2;
    }

    public double Dot(Vec3 other) => (X * other.X) + (Y * other.Y) + (Z * other.Z);

    public Vec3 Cross(Vec3 other) => new(
        (Y * other.Z) - (Z * other.Y),
        (Z * other.X) - (X * other.Z),
        (X * other.Y) - (Y * other.X));

    public Vec3 Normalized()
    {
        double length = Length;
        return length > 0 ? this * (1 / length) : throw new InvalidOperationException("A zero vector has no direction.");
    }
}
