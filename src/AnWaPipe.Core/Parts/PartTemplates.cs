using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Parts;

internal sealed record PartGeometry(IReadOnlyList<Connection> Connections, IReadOnlyList<Solid> Model);

/// <summary>
/// One template per kind of part. Connections and outer dimensions follow the data exactly; the remaining shape is
/// simplified. Straight parts lie along the X axis with the origin in the middle of their length.
/// </summary>
internal static class PartTemplates
{
    /// <summary>Length of the piece that stands for a pipe or hose in the library.</summary>
    internal const double SampleLength = 300;

    private static readonly double s_hexCorner = 1 / Math.Cos(Math.PI / 6);

    public static PartGeometry Create(Part part) => part.Data.Kind switch
    {
        PartKind.Pipe => Tube(part["pipeDiameter"], part["pipeDiameter"] - (2 * part["wallThickness"])),
        PartKind.Hose => Tube(part["hoseDiameter"], part["bore"]),
        PartKind.Elbow => Elbow(part),
        PartKind.Tee => Tee(part),
        PartKind.Coupling => Straight(part).Build(),
        PartKind.Union => Straight(part).Ring(-part["nutWidth"] / 2, part["nutWidth"], part["nutDiameter"]).Build(),
        PartKind.FemaleAdapter => FemaleAdapter(part),
        PartKind.MaleAdapter => MaleAdapter(part),
        PartKind.Cap => Cap(part),
        PartKind.ClampSpigot or PartKind.ClampThread => HoseClamp(part),
        PartKind.BallValve => BallValve(part),
        PartKind.CheckValve => CheckValve(part),
        PartKind.ElectrodeHolder => ElectrodeHolder(part),
        PartKind.Saddle => Saddle(part),
        PartKind.WallPassage => WallPassage(part),
        PartKind.PipeClip => PipeClip(part),
        PartKind.Consumable => new PartGeometry([], []),
        _ => throw new PartDataException($"The kind \"{part.Data.Kind}\" has no template.")
    };

    private static PartGeometry Tube(double outside, double inside)
    {
        var start = new Vec3(-SampleLength / 2, 0, 0);
        return new PartGeometry([], [Cylinder(false, start, Vec3.UnitX, SampleLength, outside), Cylinder(true, start, Vec3.UnitX, SampleLength, inside)]);
    }

    private static PartGeometry Elbow(Part part)
    {
        // The angle of an elbow is the change of direction of the flow, not the angle between its arms.
        (double sin, double cos) = Math.SinCos(double.DegreesToRadians(part["angle"]));
        if (Math.Abs(cos) < 1e-12)
        {
            cos = 0;
        }

        Connection first = Socket(part, 0, Vec3.UnitX, part["stopDistance"], part["outerDiameter"]);
        Connection second = Socket(part, 1, new Vec3(-cos, 0, sin).Normalized(), part["stopDistance"], part["outerDiameter"]);
        return Arms(part, [first, second], roundCorner: true);
    }

    private static PartGeometry Tee(Part part)
    {
        double run = (part["length"] / 2) - part["socketDepth"];
        return Arms(
            part,
            [
                Socket(part, 0, -Vec3.UnitX, run, part["outerDiameter"]),
                Socket(part, 1, Vec3.UnitX, run, part["outerDiameter"]),
                Socket(part, 2, Vec3.UnitZ, part["branchLength"] - part["socketDepth"], part["outerDiameter"])
            ],
            roundCorner: false);
    }

    /// <summary>Arms that meet in the origin and end in sockets.</summary>
    private static PartGeometry Arms(Part part, IReadOnlyList<Connection> sockets, bool roundCorner)
    {
        double outside = part["outerDiameter"];
        double bore = part["bore"];
        List<Solid> model = [.. sockets.Select(s => Cylinder(false, Vec3.Zero, s.Direction, s.RimDistance, outside))];
        if (roundCorner)
        {
            model.Add(new Ball(false, Vec3.Zero, outside));
        }

        model.AddRange(sockets.Select(s => Cylinder(true, Vec3.Zero, s.Direction, s.RimDistance, bore)));
        if (roundCorner)
        {
            model.Add(new Ball(true, Vec3.Zero, bore));
        }

        model.AddRange(sockets.Select(s => Cylinder(true, s.Direction * s.StopDistance, s.Direction, s.Depth, s.Diameter)));
        return new PartGeometry(sockets, model);
    }

    /// <summary>A tube with the length and outside diameter of the part and a socket at both ends.</summary>
    private static StraightBuilder Straight(Part part)
    {
        double outside = part["outerDiameter"];
        return new StraightBuilder(part["length"], part["bore"])
            .Ring(-part["length"] / 2, part["length"], outside)
            .Opening(0, ConnectionType.Socket, part["pipeDiameter"], part["socketDepth"], outside)
            .Opening(1, ConnectionType.Socket, part["pipeDiameter"], part["socketDepth"], outside);
    }

    private static PartGeometry FemaleAdapter(Part part)
    {
        double outside = part["outerDiameter"];
        double length = part["length"];
        return new StraightBuilder(length, part["bore"])
            .Ring(-length / 2, length, outside)
            .Ring(-part["collarWidth"] / 2, part["collarWidth"], part["hexWidth"] * s_hexCorner)
            .Opening(0, ConnectionType.Socket, part["pipeDiameter"], part["socketDepth"], outside)
            .Opening(1, ConnectionType.FemaleThread, part["threadDiameter"], part["threadDepth"], outside)
            .Build();
    }

    private static PartGeometry MaleAdapter(Part part)
    {
        double length = part["length"];
        double collar = (-length / 2) + part["spigotLength"];
        return new StraightBuilder(length, part["bore"])
            .Ring(-length / 2, length, part["threadDiameter"])
            .Ring(-length / 2, part["spigotLength"], part["spigotDiameter"])
            .Ring(collar, part["collarWidth"], part["hexWidth"] * s_hexCorner)
            .Opening(0, ConnectionType.Socket, part["pipeDiameter"], part["socketDepth"], part["spigotDiameter"])
            .Outside(0, ConnectionType.Spigot, part["spigotDiameter"], part["spigotLength"])
            .Outside(1, ConnectionType.MaleThread, part["threadDiameter"], part["threadDepth"])
            .Build();
    }

    private static PartGeometry Cap(Part part)
    {
        double depth = part["socketDepth"];
        double outside = part["outerDiameter"];

        // The origin is the stop, the socket opens towards +X and the closed end is domed.
        return new PartGeometry(
            [Socket(part, 0, Vec3.UnitX, 0, part["rimDiameter"])],
            [
                Cylinder(false, Vec3.Zero, Vec3.UnitX, depth, outside),
                new Round(false, Vec3.Zero, -Vec3.UnitX, part["length"] - depth, outside, outside * 0.6),
                Cylinder(false, new Vec3(depth - part["rimWidth"], 0, 0), Vec3.UnitX, part["rimWidth"], part["rimDiameter"]),
                Cylinder(true, Vec3.Zero, Vec3.UnitX, depth, part["pipeDiameter"])
            ]);
    }

    private static PartGeometry HoseClamp(Part part)
    {
        double length = part["length"];
        double start = -length / 2;
        double clamp = part["clampDiameter"];
        bool thread = part.Data.Kind == PartKind.ClampThread;
        double end = part[thread ? "threadDepth" : "spigotLength"];
        StraightBuilder builder = new StraightBuilder(length, part["bore"])
            .Ring(start, end, part[thread ? "threadDiameter" : "spigotDiameter"])
            .Ring(start + end, (0.42 * length) - end, clamp * 0.78);
        AddClampNut(builder, start + (0.4 * length), length / 2, clamp, part["hoseDiameter"]);
        builder.Opening(1, ConnectionType.Clamp, part["hoseDiameter"], part["clampDepth"], part["hoseDiameter"] + 12);
        if (thread)
        {
            builder.Outside(0, ConnectionType.MaleThread, part["threadDiameter"], end);
        }
        else
        {
            builder.Opening(0, ConnectionType.Socket, part["pipeDiameter"], part["socketDepth"], part["spigotDiameter"])
                .Outside(0, ConnectionType.Spigot, part["spigotDiameter"], end);
        }

        return builder.Build();
    }

    private static void AddClampNut(StraightBuilder builder, double from, double to, double diameter, double hose)
    {
        double cone = from + ((to - from) * 0.55);
        builder.Ring(from, cone - from, diameter).Cone(cone, to - cone, diameter, hose + 12);
    }

    private static PartGeometry BallValve(Part part)
    {
        double length = part["length"];
        double outside = part["outerDiameter"];
        double nut = part["nutDiameter"];
        bool clamp = part.Dimensions.ContainsKey("hoseDiameter");

        // The body with the ball is as long as in the version with two sockets: about 0.7 of 144 mm around the handle.
        const double HalfBody = 51;
        const double NutWidth = 32;
        double handle = clamp ? (-length / 2) + 78 : 0;
        StraightBuilder builder = new StraightBuilder(length, part["bore"])
            .Ring(-length / 2, length, outside)
            .Ring(handle - HalfBody, 2 * HalfBody, nut * 0.82)
            .Ring(handle - HalfBody, NutWidth, nut)
            .Ring(handle + HalfBody - NutWidth, NutWidth, nut)
            .Opening(0, ConnectionType.Socket, part["pipeDiameter"], part["socketDepth"], outside);
        if (clamp)
        {
            AddClampNut(builder, (length / 2) - 76, length / 2, nut, part["hoseDiameter"]);
            builder.Opening(1, ConnectionType.Clamp, part["hoseDiameter"], part["clampDepth"], part["hoseDiameter"] + 12);
        }
        else
        {
            builder.Opening(1, ConnectionType.Socket, part["pipeDiameter"], part["socketDepth"], outside);
        }

        // The height reaches from the bottom of the nuts to the top of the handle.
        const double HandleThickness = 14;
        double top = part["height"] - (nut / 2);
        builder.Extra(Cylinder(false, new Vec3(handle, 0, 0), Vec3.UnitZ, top - (HandleThickness / 2), 32));
        builder.Extra(new Block(false, new Vec3(handle, 0, top - (HandleThickness / 2)), new Vec3(part["handleWidth"], 24, HandleThickness)));
        return builder.Build();
    }

    private static PartGeometry CheckValve(Part part)
    {
        double length = part["length"];
        double nut = part["nutDiameter"];
        double half = 0.36 * length;
        double width = 0.22 * length;
        return Straight(part)
            .Ring(-half, 2 * half, nut * 0.82)
            .Ring(-half, width, nut)
            .Ring(half - width, width, nut)
            .Build();
    }

    private static PartGeometry ElectrodeHolder(Part part)
    {
        double length = part["length"];
        double ringWidth = 0.12 * length;
        double last = (length / 2) - part["portOffset"];
        StraightBuilder builder = Straight(part)
            .Ring(-0.3 * length, 0.6 * length, part["bodyDiameter"])
            .Ring(-0.38 * length, ringWidth, part["ringDiameter"])
            .Ring((0.38 * length) - ringWidth, ringWidth, part["ringDiameter"]);
        for (int port = 0; port < 3; port++)
        {
            var axis = new Vec3(last - (port * part["portSpacing"]), 0, 0);
            double rim = part["threadDiameter"] + 10;
            builder.Extra(Cylinder(false, axis, Vec3.UnitZ, part["portHeight"], rim));
            builder.Extra(Cylinder(true, axis, Vec3.UnitZ, part["portHeight"], part["threadDiameter"]));
            builder.Extra(new Connection(
                port + 2, ConnectionType.FemaleThread, part["threadDiameter"], axis, Vec3.UnitZ, part["portHeight"] - part["threadDepth"], part["threadDepth"], rim));
        }

        return builder.Build();
    }

    private static PartGeometry Saddle(Part part)
    {
        double width = part["width"];
        var start = new Vec3(-width / 2, 0, 0);
        return new PartGeometry(
            [Through(part, width)],
            [
                Cylinder(false, start, Vec3.UnitX, width, part["outerDiameter"]),
                Cylinder(false, Vec3.Zero, Vec3.UnitZ, part["portHeight"], part["portDiameter"]),
                new Block(false, Vec3.Zero, new Vec3(width, part["outerDiameter"] + 24, 14)),
                Cylinder(true, start, Vec3.UnitX, width, part["pipeDiameter"])
            ]);
    }

    private static PartGeometry WallPassage(Part part)
    {
        double length = part["length"];
        double female = part["femaleThreadDepth"];
        double male = part["threadDepth"];
        double outside = part["outerDiameter"];
        double flange = (-length / 2) + female;
        StraightBuilder builder = new StraightBuilder(length, part["bore"])
            .Ring(-length / 2, female, outside)
            .Ring(flange, part["flangeWidth"], part["flangeDiameter"])
            .Ring((length / 2) - male, male, part["threadDiameter"]);
        double cone = flange + part["flangeWidth"];
        return builder.Cone(cone, (length / 2) - male - cone, outside, part["threadDiameter"])
            .Opening(0, ConnectionType.FemaleThread, part["threadDiameter"], female, outside)
            .Outside(1, ConnectionType.MaleThread, part["threadDiameter"], male)
            .Opening(1, ConnectionType.Socket, part["pipeDiameter"], part["socketDepth"], part["threadDiameter"])
            .Build();
    }

    private static PartGeometry PipeClip(Part part)
    {
        double width = part["width"];
        double outside = part["outerDiameter"];
        double pipe = part["pipeDiameter"];

        // The origin is the pipe axis; the clip stands on its foot below and is open at the top.
        double foot = part["seatHeight"] + (pipe / 2);
        double top = part["height"] - foot;
        var start = new Vec3(-width / 2, 0, 0);
        return new PartGeometry(
            [Through(part, width)],
            [
                Cylinder(false, start, Vec3.UnitX, width, outside),
                new Block(false, new Vec3(0, 0, -foot / 2), new Vec3(width, outside, foot)),
                Cylinder(true, start, Vec3.UnitX, width, pipe),
                new Block(true, new Vec3(0, 0, top + outside), new Vec3(width * 2, outside * 2, outside * 2)),
                Cylinder(true, new Vec3(0, 0, -foot), Vec3.UnitZ, foot, part["screwHole"])
            ]);
    }

    private static Connection Through(Part part, double width) =>
        new(0, ConnectionType.Saddle, part["pipeDiameter"], Vec3.Zero, Vec3.UnitX, 0, width / 2, part["outerDiameter"]);

    private static Connection Socket(Part part, int end, Vec3 direction, double stop, double rim) =>
        new(end, ConnectionType.Socket, part["pipeDiameter"], Vec3.Zero, direction, stop, part["socketDepth"], rim);

    private static Round Cylinder(bool cut, Vec3 start, Vec3 axis, double length, double diameter) => new(cut, start, axis, length, diameter, diameter);

    /// <summary>Collects rings, openings and connections of a part along the X axis; end 0 is at −X, end 1 at +X.</summary>
    private sealed class StraightBuilder(double length, double bore)
    {
        private readonly List<Solid> _rings = [];
        private readonly List<Solid> _openings = [Cylinder(true, new Vec3(-length / 2, 0, 0), Vec3.UnitX, length, bore)];
        private readonly List<Connection> _connections = [];

        public StraightBuilder Ring(double from, double width, double diameter) => Cone(from, width, diameter, diameter);

        public StraightBuilder Cone(double from, double width, double diameter, double endDiameter)
        {
            _rings.Add(new Round(false, new Vec3(from, 0, 0), Vec3.UnitX, width, diameter, endDiameter));
            return this;
        }

        /// <summary>A connection whose counterpart goes into the part.</summary>
        public StraightBuilder Opening(int end, ConnectionType type, double diameter, double depth, double rimDiameter)
        {
            Connection connection = At(end, type, diameter, depth, rimDiameter);
            _openings.Add(Cylinder(true, connection.Direction * connection.StopDistance, connection.Direction, depth, diameter));
            _connections.Add(connection);
            return this;
        }

        /// <summary>A connection that goes into its counterpart.</summary>
        public StraightBuilder Outside(int end, ConnectionType type, double diameter, double depth)
        {
            _connections.Add(At(end, type, diameter, depth, diameter));
            return this;
        }

        public void Extra(Solid solid) => (solid.Cut ? _openings : _rings).Add(solid);

        public void Extra(Connection connection) => _connections.Add(connection);

        public PartGeometry Build() => new([.. _connections.OrderBy(c => c.End)], [.. _rings, .. _openings]);

        private Connection At(int end, ConnectionType type, double diameter, double depth, double rimDiameter) =>
            new(end, type, diameter, Vec3.Zero, end == 0 ? -Vec3.UnitX : Vec3.UnitX, (length / 2) - depth, depth, rimDiameter);
    }
}
