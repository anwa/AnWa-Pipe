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
