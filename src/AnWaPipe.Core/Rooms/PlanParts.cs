using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Rooms;

/// <summary>The parts of the library that the plan inserts itself, and the ones that the user can put into a pipe.</summary>
public static class PlanParts
{
    public const string Pipe = "AS0050.P10";
    public const string Hose = "SC0301.050";
    public const string Elbow = "AS0403.000.050";
    public const string Elbow45 = "AS0401.000.050";
    public const string Coupling = "AS0101.000.050";
    public const string Tee = "AS0502.000.050";
    public const string Adapter112 = "AS0302.050.050";
    public const string Adapter2 = "AS0302.050.063";
    public const string FemaleAdapter112 = "AS0102.050.050";
    public const string Cap = "AS0815.000.050";
    public const string BallValve = "AK0950.000.050";
    public const string ElectrodeHolder = "AK0310.000.050";
    public const string ElectrodeSaddle = "PU0001.050.012";
    public const string DosingSaddle = "PU0001.050.S04";
    public const string ClampSocket = "PZA151.050.050";
    public const string ClampThread112 = "PZA154.050.050";

    /// <summary>The parts that fit into a straight 50 mm pipe or around it.</summary>
    public static IReadOnlyList<Part> Insertable(PartLibrary library)
    {
        double diameter = library.Standard(Pipe)["pipeDiameter"];
        return [.. library.Parts.Where(p => p.Connections.Any(c => c.Diameter == diameter) && (SplitsPipe(p) || p.Connections[0].Type == ConnectionType.Saddle))];
    }

    /// <summary>The part between a connection of a device and the pipe, or null for a socket and when the library has none.</summary>
    public static Part? AdapterFor(PartLibrary library, PortType type) => type switch
    {
        PortType.Socket => null,
        PortType.Spigot => library.Standard(Coupling),
        PortType.Thread112 => library.Standard(Adapter112),
        PortType.Thread2 => library.Standard(Adapter2),
        PortType.MaleThread112 => library.Standard(FemaleAdapter112),
        _ => library.Parts.FirstOrDefault(p => p.Data is { Kind: PartKind.FemaleAdapter, Thread: "2\"" } && p["pipeDiameter"] == library.Standard(Pipe)["pipeDiameter"])
    };

    /// <summary>A smaller gap between a clip and its wall is no reason for a warning.</summary>
    public const double ClipTolerance = 1;

    /// <summary>Distance of the pipe axis from the face that a pipe clip is screwed to.</summary>
    public static double Foot(Part clip) => clip["seatHeight"] + (clip["pipeDiameter"] / 2);

    /// <summary>The direction behind an elbow.</summary>
    /// <param name="onwards">The direction of the pipe before it.</param>
    /// <param name="across">The direction across this pipe into which the elbow leads.</param>
    internal static Vec3 Way(Part elbow, Vec3 onwards, Vec3 across) =>
        Math.Abs(elbow["angle"] - 90) < 1 ? across : ((onwards + across) * Math.Sqrt(0.5)).Snapped();

    /// <summary>False for a part that sits around a pipe.</summary>
    public static bool IsAtPipeEnd(Part part) => part.Connections[0].Type != ConnectionType.Saddle;

    /// <summary>True for a part with a socket at both ends; the pipe is cut there. Other parts sit around the pipe.</summary>
    public static bool SplitsPipe(Part part) =>
        part.Connections.Any(c => c.Type == ConnectionType.Socket && c.Direction == Vec3.UnitX)
        && part.Connections.Any(c => c.Type == ConnectionType.Socket && c.Direction == -Vec3.UnitX);
}
