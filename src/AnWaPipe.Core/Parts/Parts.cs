using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Parts;

public enum FittingKind
{
    Elbow90,
    Tee90,
    Coupling
}

/// <summary>
/// A solvent-cement socket of a fitting. The pipe ends at the stop, which lies <see cref="StopDistance"/> from the
/// origin of the fitting (z dimension) in <see cref="Direction"/>; the socket opens <see cref="SocketDepth"/> further out.
/// </summary>
public sealed record Socket(Vec3 Direction, double StopDistance, double SocketDepth)
{
    /// <summary>Distance from the origin of the fitting to the rim of the socket.</summary>
    public double RimDistance => StopDistance + SocketDepth;
}

/// <summary>A dimension that the shop does not state or that is doubtful, with the value used in the meantime.</summary>
public sealed record UnconfirmedDimension(string Name, double Value);

/// <summary>A fitting of the library. Its origin is the intersection of the socket axes. Lengths in millimetres.</summary>
public sealed record Fitting(
    string ArticleNumber,
    FittingKind Kind,
    string Name,
    double PipeDiameter,
    double OuterDiameter,
    double BoreDiameter,
    IReadOnlyList<Socket> Sockets,
    IReadOnlyList<UnconfirmedDimension> Unconfirmed);

/// <summary>A pressure pipe sold by length. Lengths in millimetres.</summary>
public sealed record Pipe(string ArticleNumber, string Name, double OuterDiameter, double WallThickness)
{
    public double InnerDiameter => OuterDiameter - (2 * WallThickness);
}
