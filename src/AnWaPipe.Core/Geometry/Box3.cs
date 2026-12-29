namespace AnWaPipe.Core.Geometry;

/// <summary>A box parallel to the axes.</summary>
public readonly record struct Box3(Vec3 Min, Vec3 Max)
{
    /// <summary>The box around two points, enlarged by a margin.</summary>
    public static Box3 Around(Vec3 a, Vec3 b, double margin = 0) => new(
        new Vec3(Math.Min(a.X, b.X) - margin, Math.Min(a.Y, b.Y) - margin, Math.Min(a.Z, b.Z) - margin),
        new Vec3(Math.Max(a.X, b.X) + margin, Math.Max(a.Y, b.Y) + margin, Math.Max(a.Z, b.Z) + margin));

    /// <summary>True when the boxes share a volume; boxes that only touch do not intersect.</summary>
    public bool Intersects(Box3 other, double tolerance = 0.01)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            if (Max[axis] <= other.Min[axis] + tolerance || other.Max[axis] <= Min[axis] + tolerance)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>How far one of the boxes has to move until they no longer share a volume; 0 when they do not.</summary>
    public double Overlap(Box3 other)
    {
        double least = double.PositiveInfinity;
        for (int axis = 0; axis < 3; axis++)
        {
            least = Math.Min(least, Math.Min(Max[axis] - other.Min[axis], other.Max[axis] - Min[axis]));
        }

        return Math.Max(0, least);
    }

    /// <summary>The shortest way between the surfaces of the boxes; 0 when they touch or share a volume.</summary>
    public double Distance(Box3 other)
    {
        Vec3 gap = Vec3.Zero;
        for (int axis = 0; axis < 3; axis++)
        {
            gap = gap.With(axis, Math.Max(0, Math.Max(other.Min[axis] - Max[axis], Min[axis] - other.Max[axis])));
        }

        return gap.Length;
    }

    public bool Contains(Box3 other, double tolerance = 0.01)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            if (other.Min[axis] < Min[axis] - tolerance || other.Max[axis] > Max[axis] + tolerance)
            {
                return false;
            }
        }

        return true;
    }
}
