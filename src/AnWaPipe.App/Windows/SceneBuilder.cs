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

/// <summary>Creates the content of the 3D views from parts and assemblies.</summary>
internal static class SceneBuilder
{
    // Black PVC-U, lightened so that the shape stays visible.
    private static readonly PhongMaterial s_black = Material(Color.FromRgb(0x2B, 0x2E, 0x35));
    private static readonly PhongMaterial s_blackPipe = Material(Color.FromRgb(0x5A, 0x60, 0x6B));
    private static readonly PhongMaterial s_grey = Material(Color.FromRgb(0x8C, 0x93, 0x9E));
    private static readonly PhongMaterial s_transparent = Material(Color.FromArgb(0x70, 0x9F, 0xC4, 0xDC));

    private static readonly Dictionary<string, (MeshGeometry3D Mesh, Vec3 Min, Vec3 Max)> s_meshes = [];

    public static SceneContent Create(Part part)
    {
        if (part.Model.Count == 0)
        {
            return new SceneContent([], default, 0);
        }

        (MeshGeometry3D mesh, Vec3 min, Vec3 max) = Load(part);
        Vec3 centre = (min + max) * 0.5;
        return new SceneContent([Element(mesh, part, new Placement(Vec3.Zero, Vec3.UnitX, Vec3.UnitZ))], ToPoint(centre), (max - centre).Length * 1.1);
    }

    public static SceneContent Create(PipeAssembly assembly)
    {
        IReadOnlyList<PlacedFitting> fittings = assembly.Fittings;
        var minimum = new Vec3(fittings.Min(f => f.Placement.Origin.X), fittings.Min(f => f.Placement.Origin.Y), fittings.Min(f => f.Placement.Origin.Z));
        var maximum = new Vec3(fittings.Max(f => f.Placement.Origin.X), fittings.Max(f => f.Placement.Origin.Y), fittings.Max(f => f.Placement.Origin.Z));
        Vec3 centre = (minimum + maximum) * 0.5;
        double radius = fittings.Max(f => (f.Placement.Origin - centre).Length + f.Fitting.Connections.Max(c => c.RimDiameter + c.RimDistance));
        return new SceneContent(
            [
                .. fittings.Select(f => Element(Load(f.Fitting).Mesh, f.Fitting, f.Placement)),
                .. assembly.Pipes.Select(p => Element(PipeMesh(p), p.Pipe, p.Placement))
            ],
            ToPoint(centre),
            radius);
    }

    /// <summary>The mesh of a part; every mesh is read once.</summary>
    private static (MeshGeometry3D Mesh, Vec3 Min, Vec3 Max) Load(Part part)
    {
        if (!s_meshes.TryGetValue(part.Id, out (MeshGeometry3D Mesh, Vec3 Min, Vec3 Max) entry))
        {
            TriangleMesh mesh = StlReader.Read(ModelFiles.ShippedPath(part));
            (Vec3 min, Vec3 max) = mesh.Bounds();
            var geometry = new MeshGeometry3D
            {
                Positions = [.. mesh.Vertices.Select(ToVector)],
                Normals = [.. MeshNormals.Create(mesh).Select(ToVector)],
                Indices = [.. Enumerable.Range(0, mesh.Vertices.Count)]
            };
            s_meshes[part.Id] = entry = (geometry, min, max);
        }

        return entry;
    }

    private static MeshGeometry3D PipeMesh(PlacedPipe pipe)
    {
        double outside = pipe.Pipe["pipeDiameter"];
        var builder = new MeshBuilder();
        builder.AddPipe(Vector3.Zero, new Vector3((float)pipe.Length.Cut, 0, 0), (float)(outside - (2 * pipe.Pipe["wallThickness"])), (float)outside, 48);
        return builder.ToMeshGeometry3D();
    }

    private static MeshGeometryModel3D Element(MeshGeometry3D geometry, Part part, Placement p)
    {
        // WPF multiplies row vectors: every row is an axis of the part.
        var matrix = new Matrix3D(
            p.XAxis.X, p.XAxis.Y, p.XAxis.Z, 0,
            p.YAxis.X, p.YAxis.Y, p.YAxis.Z, 0,
            p.ZAxis.X, p.ZAxis.Y, p.ZAxis.Z, 0,
            p.Origin.X, p.Origin.Y, p.Origin.Z, 1);
        PhongMaterial material = part.Data.Color switch
        {
            PartColor.Grey => s_grey,
            PartColor.Transparent => s_transparent,
            _ => part.Data.Kind == PartKind.Pipe ? s_blackPipe : s_black
        };
        return new MeshGeometryModel3D
        {
            Geometry = geometry,
            Material = material,
            IsTransparent = part.Data.Color == PartColor.Transparent,
            Transform = new MatrixTransform3D(matrix)
        };
    }

    private static PhongMaterial Material(Color color) => new()
    {
        DiffuseColor = color.ToColor4(),
        AmbientColor = color.ToColor4(),
        SpecularColor = Color.FromRgb(0x50, 0x50, 0x50).ToColor4(),
        SpecularShininess = 30
    };

    private static Vector3 ToVector(Vec3 v) => new((float)v.X, (float)v.Y, (float)v.Z);

    private static Point3D ToPoint(Vec3 v) => new(v.X, v.Y, v.Z);
}
