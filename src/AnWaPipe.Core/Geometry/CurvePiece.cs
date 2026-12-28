namespace AnWaPipe.Core.Geometry;

/// <summary>A straight line, or an arc when it has a centre.</summary>
/// <param name="Direction">Direction at the start.</param>
/// <param name="Length">Length along the line or the arc.</param>
public sealed record CurvePiece(Vec3 Start, Vec3 Direction, double Length, Vec3? Centre = null)
{
    public double Radius => Centre is { } centre ? (Start - centre).Length : double.PositiveInfinity;

    /// <summary>The angle of an arc in radians; 0 for a line.</summary>
    public double Angle => Centre is null ? 0 : Length / Radius;

    public Vec3 End => At(Length).Point;

    /// <summary>The point and the direction at a distance from the start.</summary>
    public (Vec3 Point, Vec3 Direction) At(double distance)
    {
        if (Centre is not { } centre)
        {
            return (Start + (Direction * distance), Direction);
        }

        Vec3 spoke = Start - centre;
        double radius = spoke.Length;
        (double sin, double cos) = Math.SinCos(distance / radius);
        return (centre + (spoke * cos) + (Direction * (radius * sin)), ((Direction * cos) - (spoke * (sin / radius))).Normalized());
    }
}
