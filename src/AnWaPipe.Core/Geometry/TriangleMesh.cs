namespace AnWaPipe.Core.Geometry;

/// <summary>Triangles as consecutive groups of three vertices, in millimetres.</summary>
public sealed record TriangleMesh(IReadOnlyList<Vec3> Vertices)
{
    public (Vec3 Min, Vec3 Max) Bounds()
    {
        if (Vertices.Count == 0)
        {
            throw new InvalidOperationException("An empty mesh has no bounds.");
        }

        return (
            new Vec3(Vertices.Min(v => v.X), Vertices.Min(v => v.Y), Vertices.Min(v => v.Z)),
            new Vec3(Vertices.Max(v => v.X), Vertices.Max(v => v.Y), Vertices.Max(v => v.Z)));
    }
}
