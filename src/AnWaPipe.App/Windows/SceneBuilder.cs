using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Media3D;

using AnWaPipe.Core.Checks;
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

/// <summary>Creates the content of the 3D views from parts and plans.</summary>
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
    private static readonly PhongMaterial s_water = Material(Color.FromArgb(0x40, 0x3A, 0x8F, 0xB7));
    private static readonly PhongMaterial s_port = Material(Color.FromRgb(0x2E, 0x9E, 0x5B));
    private static readonly PhongMaterial s_selected = Material(Color.FromRgb(0xF0, 0x9A, 0x1A));
    private static readonly PhongMaterial s_selectedRoute = Material(Color.FromRgb(0xA8, 0x7A, 0x3A));

    /// <summary>The connections that the user has chosen; nothing else in the views has this color.</summary>
    public static readonly Color Chosen = Color.FromRgb(0xE0, 0x1E, 0x8C);

    private static readonly PhongMaterial s_chosen = Material(Chosen);
    private static readonly PhongMaterial s_wrong = Material(Color.FromRgb(0xC6, 0x3B, 0x32));
    private static readonly Dictionary<PhongMaterial, PhongMaterial> s_glass = [];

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

    /// <summary>A device of the library with its connections.</summary>
    public static SceneContent Create(DeviceEntry entry)
    {
        Device device = entry.ToDevice() with { Position = Vec3.Zero };
        List<Element3D> elements = [DeviceElement(device, false, false), .. Enumerable.Range(0, device.Ports.Count).Select(i => ConnectionElement(new FreeConnection(new PortTarget(0, i), device.PortPoint(i), device.PortDirection(i))))];
        return new SceneContent(elements, ToPoint(new Vec3(0, 0, device.Size.Z / 2)), device.Size.Length / 2 * 1.15);
    }

    /// <summary>The room with its devices, pipes and fittings. The elements carry what a click on them selects.</summary>
    /// <param name="xray">True to look through devices and fittings at the ends of the pipes.</param>
    public static SceneContent Create(PlanSession session, bool xray = false)
    {
        HashSet<PlanPiece> chosen = [.. session.ShownPieces];
        HashSet<(int? Route, int? Section)> wrong = [.. session.Model.Problems.Where(p => p.IsError && p.Route is not null).Select(p => (p.Route, p.Section))];
        RoomPlan plan = session.Shown;
        PlanSelection selection = session.Selection;
        Vec3 size = plan.Room.Bounds.Max;
        Box3 site = plan.Site;
        List<Element3D> elements = [Floor(size), RoomLines(plan.Room)];
        foreach (Device device in plan.Devices)
        {
            bool selected = selection.Device == device.Id;
            elements.Add(DeviceElement(device, selected, xray));
        }

        elements.AddRange(PlanBuilder.FreeConnections(plan, session.Library).Select(ConnectionElement));

        foreach (PlannedPipe pipe in session.Model.Pipes)
        {
            elements.Add(Tagged(Element(PipeMesh(pipe.Pipe), pipe.Pipe.Pipe, pipe.Pipe.Placement), PlanPieces.Of(pipe)));
        }

        foreach (PlannedFitting fitting in session.Model.Fittings)
        {
            MeshGeometryModel3D element = Tagged(Element(Load(fitting.Fitting.Fitting).Mesh, fitting.Fitting.Fitting, fitting.Fitting.Placement), PlanPieces.Of(fitting));
            if (wrong.Contains((fitting.Route, fitting.Section)) || (fitting.InlinePart is null && wrong.Contains((fitting.Route, fitting.Section + 1))))
            {
                // Both fittings beside a section that is too short; they are no finished pipe run.
                element.Material = s_wrong;
            }

            elements.Add(xray ? SeeThrough(element) : element);
        }

        if (selection.Device is int shown && plan.FindDevice(shown) is { Space: not null } served)
        {
            elements.AddRange(PlanCheck.TurnedSpaces(served).Select(FreeBox));
        }

        if (plan.Pool is { } pool)
        {
            // Last, so that everything behind the water is drawn already.
            elements.Add(PoolLines(pool));
            elements.Add(Water(pool));
        }

        elements.Add(Marks(session, plan));

        return new SceneContent(elements, ToPoint((site.Min + site.Max) * 0.5), (site.Max - site.Min).Length / 2);

        MeshGeometryModel3D Tagged(MeshGeometryModel3D element, PlanPiece tag)
        {
            element.Tag = tag;
            if (chosen.Contains(tag))
            {
                element.Material = s_selected;
                element.IsTransparent = false;
            }
            else if (chosen.Count < 2 && selection.Route == tag.Route)
            {
                bool exact = chosen.Count == 0 && selection.Section == tag.Section && (selection.Part is null || selection.Part == tag.InlinePart);
                element.Material = exact ? s_selected : s_selectedRoute;
                element.IsTransparent = false;
            }

            return element;
        }
    }

    /// <summary>The chosen connections and the lines of a movement. They are visible through everything else.</summary>
    private static TopMostGroup3D Marks(PlanSession session, RoomPlan plan)
    {
        var group = new TopMostGroup3D { EnableTopMost = true, IsHitTestVisible = false };
        foreach ((Vec3 place, Vec3 direction, string number) in session.Chosen(plan))
        {
            var builder = new MeshBuilder();
            Vec3 label = place + new Vec3(0, 0, 170);
            if (direction == Vec3.Zero)
            {
                builder.AddSphere(ToVector(place), 45, 32, 16);
            }
            else
            {
                // An arrow that points out of the connection.
                builder.AddCylinder(ToVector(place - (direction * 10)), ToVector(place + (direction * 45)), 80, 32);
                builder.AddCone(ToVector(place + (direction * 45)), ToVector(direction), 62, 0, 75, true, false, 32);
                label = place + (direction * 60) + new Vec3(0, 0, 170);
            }

            group.Children.Add(new MeshGeometryModel3D { Geometry = builder.ToMeshGeometry3D(), Material = s_chosen, IsHitTestVisible = false });
            group.Children.Add(new BillboardTextModel3D
            {
                Geometry = new BillboardSingleText3D
                {
                    TextInfo = new TextInfo($" {number} ", ToVector(label)),
                    FontSize = 18,
                    FontWeight = global::SharpDX.DirectWrite.FontWeight.Bold,
                    FontColor = Colors.White.ToColor4(),
                    BackgroundColor = Chosen.ToColor4()
                },
                IsHitTestVisible = false
            });
        }

        if (session.Moving is { Guides: { Count: > 0 } guides })
        {
            var lines = new LineBuilder();
            foreach (Guide guide in guides)
            {
                // Along the axes in the plane that both points share, and a little beyond them.
                Vec3 from = guide.From;
                foreach (int axis in Enumerable.Range(0, 3).Where(a => a != guide.Axis && Math.Abs(guide.To[a] - guide.From[a]) > 1).OrderByDescending(a => Math.Abs(guide.To[a] - guide.From[a])))
                {
                    Vec3 to = from.With(axis, guide.To[axis]);
                    Vec3 beyond = (to - from).Normalized() * 150;
                    lines.AddLine(ToVector(from - beyond), ToVector(to + beyond));
                    from = to;
                }

                foreach (Vec3 end in new[] { guide.From, guide.To })
                {
                    lines.AddBox(ToVector(end), 40, 40, 40);
                }
            }

            group.Children.Add(new LineGeometryModel3D { Geometry = lines.ToLineGeometry3D(), Color = Color.FromRgb(0xFF, 0x8C, 0x00), Thickness = 1.5, IsHitTestVisible = false });
        }

        return group;
    }

    /// <summary>Space that a device needs for its maintenance.</summary>
    private static MeshGeometryModel3D FreeBox(TurnedBody box)
    {
        var builder = new MeshBuilder();
        builder.AddBox(Vector3.Zero, (float)box.Half.X * 2, (float)box.Half.Y * 2, (float)box.Half.Z * 2);
        return new MeshGeometryModel3D { Geometry = builder.ToMeshGeometry3D(), Transform = Transform(new Placement(box.Centre, box.X, box.Z)), Material = s_free, IsTransparent = true, IsHitTestVisible = false };
    }

    private static MeshGeometryModel3D Floor(Vec3 size)
    {
        var builder = new MeshBuilder();
        builder.AddBox(new Vector3((float)size.X / 2, (float)size.Y / 2, -10), (float)size.X, (float)size.Y, 20);
        return new MeshGeometryModel3D { Geometry = builder.ToMeshGeometry3D(), Material = s_floor };
    }

    private static MeshGeometryModel3D Water(Pool pool)
    {
        var below = (float)pool.WaterBelowRim;
        Vector3 min = ToVector(pool.Bounds.Min);
        Vector3 size = ToVector(pool.Bounds.Max) - min;
        var builder = new MeshBuilder();
        if (pool.Shape == PoolShape.Round)
        {
            var centre = new Vector3(min.X + (size.X / 2), min.Y + (size.Y / 2), min.Z);
            builder.AddCylinder(centre, centre + new Vector3(0, 0, Math.Max(1, size.Z - below)), Math.Min(size.X, size.Y), 64);
        }
        else
        {
            size.Z = Math.Max(1, size.Z - below);
            builder.AddBox(min + (size / 2), size.X, size.Y, size.Z);
        }

        return new MeshGeometryModel3D { Geometry = builder.ToMeshGeometry3D(), Material = s_water, IsTransparent = true, IsHitTestVisible = false };
    }

    private static LineGeometryModel3D PoolLines(Pool pool)
    {
        var builder = new LineBuilder();
        Vec3 centre = (pool.Bounds.Min + pool.Bounds.Max) * 0.5;
        if (pool.Shape == PoolShape.Round)
        {
            const int Steps = 48;
            double radius = Math.Min(pool.Length, pool.Width) / 2;
            foreach (double height in new[] { pool.Bounds.Min.Z, pool.Bounds.Max.Z })
            {
                Vector3[] points = [.. Enumerable.Range(0, Steps + 1).Select(i => ToVector(
                    new Vec3(centre.X + (radius * Math.Cos(2 * Math.PI * i / Steps)), centre.Y + (radius * Math.Sin(2 * Math.PI * i / Steps)), height)))];
                for (int i = 0; i < Steps; i++)
                {
                    builder.AddLine(points[i], points[i + 1]);
                }
            }
        }
        else
        {
            builder.AddBox(ToVector(centre), pool.Length, pool.Width, pool.Depth);
        }

        if (pool.HasSupports)
        {
            AddSupports(builder, pool);
        }

        return new LineGeometryModel3D { Geometry = builder.ToLineGeometry3D(), Color = Color.FromRgb(0x3A, 0x8F, 0xB7), Thickness = 1.6, IsHitTestVisible = false };
    }

    /// <summary>The edge of the area with the supports, and legs from the rim to it. How many there are and where is not known.</summary>
    private static void AddSupports(LineBuilder builder, Pool pool)
    {
        const double Usual = 1000;
        Vec3 low = pool.Bounds.Min;
        Vec3 high = pool.Bounds.Max;
        Box3 foot = pool.Footprint;
        Vector3[] corners = [ToVector(foot.Min), ToVector(foot.Min with { X = foot.Max.X }), ToVector(foot.Max with { Z = foot.Min.Z }), ToVector(foot.Min with { Y = foot.Max.Y })];
        for (int i = 0; i < corners.Length; i++)
        {
            builder.AddLine(corners[i], corners[(i + 1) % corners.Length]);
        }

        for (int axis = 0; axis < 2; axis++)
        {
            int across = 1 - axis;
            int count = Math.Max(1, (int)((high[axis] - low[axis]) / Usual) - 1);
            for (int i = 1; i <= count; i++)
            {
                double along = low[axis] + ((high[axis] - low[axis]) * i / (count + 1));
                builder.AddLine(ToVector(high.With(axis, along).With(across, low[across])), ToVector(low.With(axis, along).With(across, foot.Min[across])));
                builder.AddLine(ToVector(high.With(axis, along)), ToVector(low.With(axis, along).With(across, foot.Max[across])));
            }
        }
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

    /// <summary>The same element in glass; every material is changed once.</summary>
    private static MeshGeometryModel3D SeeThrough(MeshGeometryModel3D element)
    {
        var material = (PhongMaterial)element.Material!;
        if (!s_glass.TryGetValue(material, out PhongMaterial? glass))
        {
            var color = material.DiffuseColor.ToColor();
            s_glass[material] = glass = Material(Color.FromArgb(Math.Min(color.A, (byte)0x60), color.R, color.G, color.B));
        }

        element.Material = glass;
        element.IsTransparent = true;
        return element;
    }

    private static MeshGeometryModel3D DeviceElement(Device device, bool selected, bool xray)
    {
        bool free = device.Shape == DeviceShape.FreeSpace;
        var element = new MeshGeometryModel3D
        {
            Geometry = Mesh(device.Solids),
            Material = free ? s_free : selected ? s_selected : s_device,
            IsTransparent = free,
            Transform = Transform(device.Placement),
            Tag = new PlanSelection(Device: device.Id)
        };
        return xray ? SeeThrough(element) : element;
    }

    private static MeshGeometryModel3D ConnectionElement(FreeConnection free)
    {
        var builder = new MeshBuilder();
        builder.AddCylinder(ToVector(free.Point), ToVector(free.Point + (free.Direction * 40)), 60, 32);
        return new MeshGeometryModel3D { Geometry = builder.ToMeshGeometry3D(), Material = s_port, Tag = free.Target };
    }

    /// <summary>The mesh of a part; every mesh is read once.</summary>
    private static (MeshGeometry3D Mesh, Vec3 Min, Vec3 Max) Load(Part part)
    {
        if (part.IsOwn)
        {
            // An own part of the same shape shows the mesh of the library part, any other its simple bodies.
            return ((App)System.Windows.Application.Current).Original(part) is { } original && original.Model.SequenceEqual(part.Model) ? Load(original) : Simple(part);
        }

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

    /// <summary>The outside of a part without its bores.</summary>
    private static (MeshGeometry3D Mesh, Vec3 Min, Vec3 Max) Simple(Part part)
    {
        MeshGeometry3D mesh = Mesh(part.Model);
        Vector3 min = mesh.Positions!.Aggregate(Vector3.Min);
        Vector3 max = mesh.Positions!.Aggregate(Vector3.Max);
        return (mesh, new Vec3(min.X, min.Y, min.Z), new Vec3(max.X, max.Y, max.Z));
    }

    private static MeshGeometry3D Mesh(IEnumerable<Solid> solids)
    {
        var builder = new MeshBuilder();
        foreach (Solid solid in solids.Where(s => !s.Cut))
        {
            switch (solid)
            {
                case Round round:
                    builder.AddCone(ToVector(round.Start), ToVector(round.Axis), (float)round.Diameter / 2, (float)round.EndDiameter / 2, (float)round.Length, true, true, 48);
                    break;
                case Ball ball:
                    builder.AddSphere(ToVector(ball.Centre), (float)ball.Diameter / 2, 32, 16);
                    break;
                case Block block:
                    builder.AddBox(ToVector(block.Centre), (float)block.Size.X, (float)block.Size.Y, (float)block.Size.Z);
                    break;
            }
        }

        return builder.ToMeshGeometry3D();
    }

    private static MeshGeometry3D PipeMesh(PlacedPipe pipe)
    {
        double outside = pipe.Diameter;
        var builder = new MeshBuilder();
        if (pipe.IsHose)
        {
            builder.AddTube([.. pipe.Line.Select(p => ToVector(pipe.Placement.Local(p)))], (float)outside, 32, false, true, true);
        }
        else
        {
            builder.AddPipe(Vector3.Zero, new Vector3((float)pipe.Length.Cut, 0, 0), (float)(outside - (2 * pipe.Pipe["wallThickness"])), (float)outside, 48);
        }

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
