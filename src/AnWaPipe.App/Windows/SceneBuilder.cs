using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Media3D;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;

using HelixToolkit;
using HelixToolkit.Geometry;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;

using MeshGeometry3D = HelixToolkit.SharpDX.MeshGeometry3D;

namespace AnWaPipe.Windows;

/// <summary>Turns an assembly into the elements of the 3D view.</summary>
internal static class SceneBuilder
{
    // Black PVC-U, lightened so that the shape stays visible.
    private static readonly PhongMaterial s_fitting = Material(Color.FromRgb(0x2B, 0x2E, 0x35));
    private static readonly PhongMaterial s_pipe = Material(Color.FromRgb(0x5A, 0x60, 0x6B));

    public static IReadOnlyList<Element3D> Create(PipeAssembly assembly)
    {
        // Equal fittings share one mesh.
        Dictionary<string, MeshGeometry3D> meshes = assembly.Fittings.Select(f => f.Fitting).Distinct()
            .ToDictionary(f => f.ArticleNumber, f => Load(ModelFiles.ShippedPath(f)));

        return
        [
            .. assembly.Fittings.Select(f => Element(meshes[f.Fitting.ArticleNumber], s_fitting, f.Placement)),
            .. assembly.Pipes.Select(p => Element(PipeMesh(p), s_pipe, p.Placement))
        ];
    }

    /// <summary>A sphere around all fittings; every pipe lies between two of them.</summary>
    public static (Point3D Centre, double Radius) BoundingSphere(PipeAssembly assembly)
    {
        IReadOnlyList<PlacedFitting> fittings = assembly.Fittings;
        var minimum = new Vec3(fittings.Min(f => f.Placement.Origin.X), fittings.Min(f => f.Placement.Origin.Y), fittings.Min(f => f.Placement.Origin.Z));
        var maximum = new Vec3(fittings.Max(f => f.Placement.Origin.X), fittings.Max(f => f.Placement.Origin.Y), fittings.Max(f => f.Placement.Origin.Z));
        Vec3 centre = (minimum + maximum) * 0.5;
        double radius = fittings.Max(f => (f.Placement.Origin - centre).Length + f.Fitting.OuterDiameter + f.Fitting.Sockets.Max(s => s.RimDistance));
        return (new Point3D(centre.X, centre.Y, centre.Z), radius);
    }

    private static MeshGeometry3D Load(string path)
    {
        TriangleMesh mesh = StlReader.Read(path);
        return new MeshGeometry3D
        {
            Positions = [.. mesh.Vertices.Select(ToVector)],
            Normals = [.. MeshNormals.Create(mesh).Select(ToVector)],
            Indices = [.. Enumerable.Range(0, mesh.Vertices.Count)]
        };
    }

    private static MeshGeometry3D PipeMesh(PlacedPipe pipe)
    {
        var builder = new MeshBuilder();
        builder.AddPipe(Vector3.Zero, new Vector3((float)pipe.Length.Cut, 0, 0), (float)pipe.Pipe.InnerDiameter, (float)pipe.Pipe.OuterDiameter, 48);
        return builder.ToMeshGeometry3D();
    }

    private static MeshGeometryModel3D Element(MeshGeometry3D geometry, PhongMaterial material, Placement p)
    {
        // WPF multiplies row vectors: every row is an axis of the part.
        var matrix = new Matrix3D(
            p.XAxis.X, p.XAxis.Y, p.XAxis.Z, 0,
            p.YAxis.X, p.YAxis.Y, p.YAxis.Z, 0,
            p.ZAxis.X, p.ZAxis.Y, p.ZAxis.Z, 0,
            p.Origin.X, p.Origin.Y, p.Origin.Z, 1);
        return new MeshGeometryModel3D { Geometry = geometry, Material = material, Transform = new MatrixTransform3D(matrix) };
    }

    private static PhongMaterial Material(Color color) => new()
    {
        DiffuseColor = color.ToColor4(),
        AmbientColor = color.ToColor4(),
        SpecularColor = Color.FromRgb(0x50, 0x50, 0x50).ToColor4(),
        SpecularShininess = 30
    };

    private static Vector3 ToVector(Vec3 v) => new((float)v.X, (float)v.Y, (float)v.Z);
}
