using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Parts;

public enum ConnectionType
{
    /// <summary>Solvent-cement socket that takes a pipe.</summary>
    Socket,

    /// <summary>Solvent-cement spigot that goes into a socket.</summary>
    Spigot,

    FemaleThread,
    MaleThread,

    /// <summary>Clamp for a flexible hose.</summary>
    Clamp,

    /// <summary>Sits around a pipe that passes through.</summary>
    Saddle
}

/// <summary>
/// A connection of a part. It reaches from the stop, <see cref="StopDistance"/> from <see cref="Base"/>, to the rim,
/// <see cref="Depth"/> further out in <see cref="Direction"/>. For a socket or clamp the pipe or hose ends at the stop.
/// </summary>
/// <param name="End">Connections with the same number are alternatives at the same end of the part.</param>
/// <param name="Diameter">Diameter of the pipe, hose, spigot or thread in millimetres.</param>
/// <param name="RimDiameter">Outside diameter of the part at the rim.</param>
public sealed record Connection(
    int End,
    ConnectionType Type,
    double Diameter,
    Vec3 Base,
    Vec3 Direction,
    double StopDistance,
    double Depth,
    double RimDiameter)
{
    public double RimDistance => StopDistance + Depth;
}

/// <summary>A part of the library with the connections and the model that its template derives from the dimensions.</summary>
public sealed class Part
{
    private static readonly IReadOnlyDictionary<string, Dimension> s_none = new Dictionary<string, Dimension>();

    /// <summary>Dimensions that decide how long a pipe or hose has to be cut.</summary>
    private static readonly HashSet<string> s_cutRelevant =
        ["length", "branchLength", "socketDepth", "stopDistance", "clampDepth", "spigotLength", "threadDepth", "femaleThreadDepth"];

    internal Part(PartData data, string supplier, DateOnly priceDate)
    {
        Data = data;
        Supplier = supplier;
        PriceDate = priceDate;
        PartGeometry geometry = PartTemplates.Create(this);
        Connections = geometry.Connections;
        Model = geometry.Model;
    }

    public PartData Data { get; }

    public string Id => Data.Id;

    /// <summary>True for a part that the user has added.</summary>
    public bool IsOwn => Data.BasedOn is not null;

    /// <summary>True for a library part and for own parts that were copied from it.</summary>
    public bool IsLike(string libraryId) => Id == libraryId || Data.BasedOn == libraryId;

    public string Name => Data.Name.ToString();

    public string Supplier { get; }

    public DateOnly PriceDate { get; }

    public IReadOnlyDictionary<string, Dimension> Dimensions => Data.Dimensions ?? s_none;

    public IReadOnlyList<Connection> Connections { get; }

    /// <summary>The bodies of the 3D model; empty for consumables.</summary>
    public IReadOnlyList<Solid> Model { get; }

    /// <summary>True when an unconfirmed dimension can make a cut length wrong.</summary>
    public bool CutLengthIsUnconfirmed => Dimensions.Any(d => IsCutRelevant(d.Key) && !d.Value.IsConfirmed);

    public static bool IsCutRelevant(string dimension) => s_cutRelevant.Contains(dimension);

    /// <summary>A dimension that the template of the part needs.</summary>
    public double this[string dimension] =>
        Dimensions.TryGetValue(dimension, out Dimension value) ? value.Value : throw new PartDataException($"The dimension \"{dimension}\" is missing.");
}

/// <summary>An entry of a data file is incomplete or contradictory.</summary>
public sealed class PartDataException(string message) : Exception(message);
