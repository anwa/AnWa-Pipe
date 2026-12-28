using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Media3D;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Rooms;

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

    private static readonly PhongMaterial s_floor = Material(Color.FromRgb(0xC9, 0xCE, 0xD6));
    private static readonly PhongMaterial s_device = Material(Color.FromRgb(0x7F, 0x9C, 0xBF));
    private static readonly PhongMaterial s_free = Material(Color.FromArgb(0x38, 0xD9, 0x82, 0x2B));
    private static readonly PhongMaterial s_port = Material(Color.FromRgb(0x2E, 0x9E, 0x5B));
    private static readonly PhongMaterial s_selected = Material(Color.FromRgb(0xF0, 0x9A, 0x1A));
    private static readonly PhongMaterial s_selectedRoute = Material(Color.FromRgb(0xA8, 0x7A, 0x3A));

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

    /// <summary>The room with its devices, pipes and fittings. The elements carry what a click on them selects.</summary>
    public static SceneContent Create(PlanSession session)
    {
        RoomPlan plan = session.Plan;
        PlanSelection selection = session.Selection;
        Vec3 size = plan.Room.Bounds.Max;
        List<Element3D> elements = [Floor(size), RoomLines(plan.Room)];
        foreach (Device device in plan.Devices)
        {
            bool selected = selection.Device == device.Id;
            elements.Add(DeviceElement(device, selected));
            for (int port = 0; port < device.Ports.Count; port++)
            {
                if (!PlanEditor.IsConnected(plan, device.Id, port))
                {
                    var target = new PortTarget(device.Id, port);
                    elements.Add(PortElement(device, port, target, target == session.ConnectFrom));
                }
            }
        }

        foreach (PlannedPipe pipe in session.Model.Pipes)
        {
            elements.Add(Tagged(Element(PipeMesh(pipe.Pipe), pipe.Pipe.Pipe, pipe.Pipe.Placement), new PlanSelection(Route: pipe.Route, Section: pipe.Section)));
        }

        foreach (PlannedFitting fitting in session.Model.Fittings)
        {
            var tag = new PlanSelection(Route: fitting.Route, Section: fitting.Section, Part: fitting.InlinePart);
            elements.Add(Tagged(Element(Load(fitting.Fitting.Fitting).Mesh, fitting.Fitting.Fitting, fitting.Fitting.Placement), tag));
        }

        return new SceneContent(elements, ToPoint(size * 0.5), size.Length / 2);

        MeshGeometryModel3D Tagged(MeshGeometryModel3D element, PlanSelection tag)
        {
            element.Tag = tag;
            if (selection.Route == tag.Route)
            {
                bool exact = selection.Section == tag.Section && (selection.Part is null || selection.Part == tag.Part);
                element.Material = exact ? s_selected : s_selectedRoute;
                element.IsTransparent = false;
            }

            return element;
        }
    }

    private static MeshGeometryModel3D Floor(Vec3 size)
    {
        var builder = new MeshBuilder();
        builder.AddBox(new Vector3((float)size.X / 2, (float)size.Y / 2, -10), (float)size.X, (float)size.Y, 20);
        return new MeshGeometryModel3D { Geometry = builder.ToMeshGeometry3D(), Material = s_floor };
    }

    private static LineGeometryModel3D RoomLines(Room room)
    {
        var builder = new LineBuilder();
        builder.AddBox(ToVector(room.Bounds.Max * 0.5), room.Length, room.Width, room.Height);
        foreach (Opening opening in room.Openings)
        {
            (Vec3 a, Vec3 b) = opening.Corners(room);
            Vector3 low = ToVector(a);
            Vector3 high = ToVector(b);
            var c = new Vector3(high.X, high.Y, low.Z);
            var d = new Vector3(low.X, low.Y, high.Z);
            builder.AddLine(low, c);
            builder.AddLine(c, high);
            builder.AddLine(high, d);
            builder.AddLine(d, low);
        }

        return new LineGeometryModel3D { Geometry = builder.ToLineGeometry3D(), Color = Color.FromRgb(0x9A, 0xA1, 0xAD), Thickness = 1.2, IsHitTestVisible = false };
    }

    private static MeshGeometryModel3D DeviceElement(Device device, bool selected)
    {
        var builder = new MeshBuilder();
        Vec3 size = device.Size;
        switch (device.Shape)
        {
            case DeviceShape.Cylinder:
                builder.AddCylinder(Vector3.Zero, new Vector3(0, 0, (float)device.BodyHeight), (float)Math.Min(size.X, size.Y), 48);
                break;
            case DeviceShape.Tube:
                float height = (float)size.Z / 2;
                builder.AddCylinder(new Vector3((float)-size.X / 2, 0, height), new Vector3((float)size.X / 2, 0, height), (float)Math.Min(size.Y, size.Z), 48);
                break;
            default:
                builder.AddBox(new Vector3(0, 0, (float)device.BodyHeight / 2), (float)size.X, (float)size.Y, (float)device.BodyHeight);
                break;
        }

        if (device.Head is { } head)
        {
            builder.AddCylinder(new Vector3(0, 0, (float)device.BodyHeight), new Vector3(0, 0, (float)size.Z), (float)head.Diameter, 48);
        }

        bool free = device.Shape == DeviceShape.FreeSpace;
        return new MeshGeometryModel3D
        {
            Geometry = builder.ToMeshGeometry3D(),
            Material = free ? s_free : selected ? s_selected : s_device,
            IsTransparent = free,
            Transform = Transform(device.Placement),
            Tag = new PlanSelection(Device: device.Id)
        };
    }

    private static MeshGeometryModel3D PortElement(Device device, int port, PortTarget target, bool active)
    {
        Vec3 start = device.PortPoint(port);
        var builder = new MeshBuilder();
        builder.AddCylinder(ToVector(start), ToVector(start + (device.PortDirection(port) * 40)), 60, 32);
        return new MeshGeometryModel3D { Geometry = builder.ToMeshGeometry3D(), Material = active ? s_selected : s_port, Tag = target };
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
            Transform = Transform(p)
        };
    }

    /// <summary>WPF multiplies row vectors: every row is an axis of the part.</summary>
    private static MatrixTransform3D Transform(Placement p) => new(new Matrix3D(
        p.XAxis.X, p.XAxis.Y, p.XAxis.Z, 0,
        p.YAxis.X, p.YAxis.Y, p.YAxis.Z, 0,
        p.ZAxis.X, p.ZAxis.Y, p.ZAxis.Z, 0,
        p.Origin.X, p.Origin.Y, p.Origin.Z, 1));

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
