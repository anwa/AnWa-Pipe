using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Planning;

/// <summary>A fitting at its place.</summary>
public sealed record PlacedFitting(Part Fitting, Placement Placement)
{
    /// <param name="connection">Index in the connections of the part.</param>
    public Vec3 Direction(int connection) => Placement.Direction(Fitting.Connections[connection].Direction);

    public Vec3 StopPoint(int connection) => PointOn(connection, Fitting.Connections[connection].StopDistance);

    public Vec3 RimPoint(int connection) => PointOn(connection, Fitting.Connections[connection].RimDistance);

    private Vec3 PointOn(int connection, double distance) =>
        Placement.Point(Fitting.Connections[connection].Base) + (Direction(connection) * distance);
}

/// <summary>A pipe between the sockets of two fittings; its local X axis runs from the start to the end.</summary>
/// <param name="StartFitting">Index of the fitting at the start, or -1 at a device.</param>
/// <param name="EndFitting">Index of the fitting at the end, or -1 at a device.</param>
public sealed record PlacedPipe(Part Pipe, CutLength Length, Placement Placement, int StartFitting, int EndFitting);

/// <summary>Fittings connected by pipes. Every new fitting is placed at the end of a pipe that starts at an existing one.</summary>
public sealed class PipeAssembly
{
    private readonly List<PlacedFitting> _fittings = [];
    private readonly List<PlacedPipe> _pipes = [];
    private readonly HashSet<(int Fitting, int Socket)> _used = [];

    public PipeAssembly(Part first, Placement placement)
    {
        _fittings.Add(new PlacedFitting(first, placement));
    }

    public IReadOnlyList<PlacedFitting> Fittings => _fittings;

    public IReadOnlyList<PlacedPipe> Pipes => _pipes;

    /// <summary>
    /// Connects a new fitting with a pipe and returns its index.
    /// </summary>
    /// <param name="distance">Distance between the origins of the two fittings in millimetres.</param>
    /// <param name="orientation">Rotation of the new fitting; its socket must face the start fitting.</param>
    public int Connect(int startFitting, int startSocket, Part pipe, double distance, Part fitting, int socket, Placement orientation)
    {
        PlacedFitting start = _fittings[startFitting];
        Vec3 direction = start.Direction(startSocket);
        if ((orientation.Direction(fitting.Connections[socket].Direction) + direction).Length > 1e-6)
        {
            throw new ArgumentException("The socket of the new fitting does not face the start fitting.", nameof(orientation));
        }

        if (!Takes(start.Fitting.Connections[startSocket], pipe) || !Takes(fitting.Connections[socket], pipe))
        {
            throw new ArgumentException("The pipe does not fit into the sockets.", nameof(pipe));
        }

        if (_used.Contains((startFitting, startSocket)))
        {
            throw new InvalidOperationException("The socket is already connected.");
        }

        CutLength length = CutLength.Between(distance, start.Fitting.Connections[startSocket], fitting.Connections[socket]);
        int index = _fittings.Count;
        _used.Add((startFitting, startSocket));
        _used.Add((index, socket));
        _fittings.Add(new PlacedFitting(fitting, new Placement(start.Placement.Origin + (direction * distance), orientation.XAxis, orientation.ZAxis)));
        _pipes.Add(new PlacedPipe(pipe, length, Placement.Along(start.StopPoint(startSocket), direction), startFitting, index));
        return index;
    }

    private static bool Takes(Connection connection, Part pipe) =>
        pipe.Data.Kind == PartKind.Pipe && connection.Type == ConnectionType.Socket && connection.Diameter == pipe["pipeDiameter"];
}
