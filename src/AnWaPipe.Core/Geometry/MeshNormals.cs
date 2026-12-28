namespace AnWaPipe.Core.Geometry;

/// <summary>Normals for shading: curved surfaces look smooth, edges stay sharp.</summary>
public static class MeshNormals
{
    private const double CreaseCosine = 0.82; // about 35 degrees
    private const double Grid = 1e-3;

    /// <summary>One normal per vertex: the average of the adjoining triangles that meet at less than the crease angle.</summary>
    public static IReadOnlyList<Vec3> Create(TriangleMesh mesh)
    {
        IReadOnlyList<Vec3> vertices = mesh.Vertices;
        var faces = new Vec3[vertices.Count / 3];
        var adjoining = new Dictionary<(long, long, long), List<int>>();
        for (int face = 0; face < faces.Length; face++)
        {
            int i = face * 3;

            // The cross product is not normalized here, so that large triangles weigh more.
            faces[face] = (vertices[i + 1] - vertices[i]).Cross(vertices[i + 2] - vertices[i]);
            for (int corner = 0; corner < 3; corner++)
            {
                (long, long, long) key = Key(vertices[i + corner]);
                if (!adjoining.TryGetValue(key, out List<int>? list))
                {
                    adjoining[key] = list = [];
                }

                list.Add(face);
            }
        }

        var normals = new Vec3[vertices.Count];
        for (int i = 0; i < normals.Length; i++)
        {
            Vec3 own = faces[i / 3];
            double length = own.Length;
            if (length == 0)
            {
                normals[i] = Vec3.UnitZ;
                continue;
            }

            Vec3 sum = Vec3.Zero;
            foreach (int face in adjoining[Key(vertices[i])])
            {
                if (faces[face].Dot(own) >= CreaseCosine * length * faces[face].Length)
                {
                    sum += faces[face];
                }
            }

            normals[i] = sum.Normalized();
        }

        return normals;
    }

    private static (long, long, long) Key(Vec3 v) => ((long)Math.Round(v.X / Grid), (long)Math.Round(v.Y / Grid), (long)Math.Round(v.Z / Grid));
}
