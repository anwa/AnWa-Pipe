using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Planning;

/// <summary>A fitting at its place.</summary>
public sealed record PlacedFitting(Fitting Fitting, Placement Placement)
{
    public Vec3 SocketDirection(int socket) => Placement.Direction(Fitting.Sockets[socket].Direction);

    public Vec3 StopPoint(int socket) => Placement.Origin + (SocketDirection(socket) * Fitting.Sockets[socket].StopDistance);
}

/// <summary>A pipe between the sockets of two fittings; its local X axis runs from the start to the end.</summary>
public sealed record PlacedPipe(Pipe Pipe, CutLength Length, Placement Placement, int StartFitting, int EndFitting);

/// <summary>Fittings connected by pipes. Every new fitting is placed at the end of a pipe that starts at an existing one.</summary>
public sealed class PipeAssembly
{
    private readonly List<PlacedFitting> _fittings = [];
    private readonly List<PlacedPipe> _pipes = [];
    private readonly HashSet<(int Fitting, int Socket)> _used = [];

    public PipeAssembly(Fitting first, Placement placement)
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
    public int Connect(int startFitting, int startSocket, Pipe pipe, double distance, Fitting fitting, int socket, Placement orientation)
    {
        PlacedFitting start = _fittings[startFitting];
        Vec3 direction = start.SocketDirection(startSocket);
        if ((orientation.Direction(fitting.Sockets[socket].Direction) + direction).Length > 1e-6)
        {
            throw new ArgumentException("The socket of the new fitting does not face the start fitting.", nameof(orientation));
        }

        if (start.Fitting.PipeDiameter != pipe.OuterDiameter || fitting.PipeDiameter != pipe.OuterDiameter)
        {
            throw new ArgumentException("The pipe does not fit into the sockets.", nameof(pipe));
        }

        if (_used.Contains((startFitting, startSocket)))
        {
            throw new InvalidOperationException("The socket is already connected.");
        }

        CutLength length = CutLength.Between(distance, start.Fitting.Sockets[startSocket], fitting.Sockets[socket]);
        int index = _fittings.Count;
        _used.Add((startFitting, startSocket));
        _used.Add((index, socket));
        _fittings.Add(new PlacedFitting(fitting, new Placement(start.Placement.Origin + (direction * distance), orientation.XAxis, orientation.ZAxis)));
        _pipes.Add(new PlacedPipe(pipe, length, Placement.Along(start.StopPoint(startSocket), direction), startFitting, index));
        return index;
    }
}
