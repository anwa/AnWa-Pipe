namespace AnWaPipe.Core.Geometry;

/// <summary>Position and rotation of a part: its origin and its local X and Z axes in world coordinates.</summary>
public sealed record Placement
{
    private const double Tolerance = 1e-9;

    public Placement(Vec3 origin, Vec3 xAxis, Vec3 zAxis)
    {
        XAxis = xAxis.Normalized();
        ZAxis = zAxis.Normalized();
        if (Math.Abs(XAxis.Dot(ZAxis)) > Tolerance)
        {
            throw new ArgumentException("The X and Z axes must be perpendicular.", nameof(zAxis));
        }

        Origin = origin;
        YAxis = ZAxis.Cross(XAxis);
    }

    public Vec3 Origin { get; }

    public Vec3 XAxis { get; }

    public Vec3 YAxis { get; }

    public Vec3 ZAxis { get; }

    /// <summary>A placement whose X axis points along a direction; the rotation around that direction is arbitrary.</summary>
    public static Placement Along(Vec3 origin, Vec3 direction)
    {
        Vec3 x = direction.Normalized();
        Vec3 helper = Math.Abs(x.Z) < 0.9 ? Vec3.UnitZ : Vec3.UnitX;
        return new Placement(origin, x, helper - (x * helper.Dot(x)));
    }

    public Vec3 Direction(Vec3 local) => (XAxis * local.X) + (YAxis * local.Y) + (ZAxis * local.Z);

    public Vec3 Point(Vec3 local) => Origin + Direction(local);

    /// <summary>The local coordinates of a world direction.</summary>
    public Vec3 LocalDirection(Vec3 world) => new(world.Dot(XAxis), world.Dot(YAxis), world.Dot(ZAxis));

    /// <summary>The local coordinates of a world point.</summary>
    public Vec3 Local(Vec3 world) => LocalDirection(world - Origin);
}
