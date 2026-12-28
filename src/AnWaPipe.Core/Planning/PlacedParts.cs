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

/// <summary>A pipe between the sockets of two fittings, or a hose; its local X axis runs from the start along its axis.</summary>
/// <param name="StartFitting">Index of the fitting at the start, or -1 at a device.</param>
/// <param name="EndFitting">Index of the fitting at the end, or -1 at a device.</param>
/// <param name="Bends">The course of a hose in its local coordinates, or null for a straight pipe.</param>
public sealed record PlacedPipe(Part Pipe, CutLength Length, Placement Placement, int StartFitting, int EndFitting, IReadOnlyList<CurvePiece>? Bends = null)
{
    public bool IsHose => Pipe.Data.Kind == PartKind.Hose;

    public double Diameter => Pipe[IsHose ? "hoseDiameter" : "pipeDiameter"];

    /// <summary>The course in local coordinates; a pipe is one straight piece.</summary>
    public IReadOnlyList<CurvePiece> Course => Bends ?? [new CurvePiece(Vec3.Zero, Vec3.UnitX, Length.Cut)];

    public Vec3 End => Placement.Point(Course[^1].End);

    /// <summary>The direction in which the pipe runs at its end.</summary>
    public Vec3 EndDirection => Placement.Direction(Course[^1].At(Course[^1].Length).Direction);

    /// <summary>The point of the axis and the direction where every piece of the course begins, and the end.</summary>
    public IEnumerable<(Vec3 Point, Vec3 Direction)> Seams =>
        Course.Select(p => (Placement.Point(p.Start), Placement.Direction(p.Direction))).Append((End, EndDirection));

    /// <summary>The course as straight lines; an arc is divided into steps of at most 10°.</summary>
    public IReadOnlyList<Vec3> Line
    {
        get
        {
            List<Vec3> points = [Placement.Origin];
            foreach (CurvePiece piece in Course)
            {
                int steps = Math.Max(1, (int)Math.Ceiling(piece.Angle * 18 / Math.PI));
                points.AddRange(Enumerable.Range(1, steps).Select(i => Placement.Point(piece.At(piece.Length * i / steps).Point)));
            }

            return points;
        }
    }

    /// <summary>The body in local coordinates.</summary>
    public IReadOnlyList<Solid> Solids
    {
        get
        {
            double inside = Diameter - (2 * Pipe["wallThickness"]);
            return [.. Course.Select(p => Solid(false, p, Diameter)), .. Course.Select(p => Solid(true, p, inside))];
        }
    }

    private static Solid Solid(bool cut, CurvePiece piece, double diameter) => piece.Centre is { } centre
        ? new Bend(cut, piece.Start, piece.Direction, centre, piece.Angle, diameter)
        : new Round(cut, piece.Start, piece.Direction, piece.Length, diameter, diameter);
}
