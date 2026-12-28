using System.Text.Json;
using System.Text.Json.Serialization;

using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Parts;

/// <summary>Type of a part. Every kind has one template for its connections and its 3D model.</summary>
public enum PartKind
{
    Pipe,
    Hose,
    Elbow,
    Tee,
    Coupling,
    Union,
    FemaleAdapter,
    MaleAdapter,
    Cap,
    ClampSpigot,
    ClampThread,
    BallValve,
    CheckValve,
    ElectrodeHolder,
    Saddle,
    WallPassage,
    PipeClip,
    Consumable
}

public enum PartCategory
{
    Pipe,
    Fitting,
    Clamp,
    Valve,
    Measuring,
    Pool,
    Accessory
}

public enum PartColor
{
    Black,
    Grey,
    Transparent
}

/// <summary>Where a dimension comes from.</summary>
public enum DimensionSource
{
    /// <summary>Stated by the shop.</summary>
    Shop,

    /// <summary>Measured on a sample.</summary>
    Measured,

    /// <summary>Stated by the shop, but contradictory or of unclear meaning.</summary>
    Doubtful,

    /// <summary>Not stated; estimated, for example from the proportions of a drawing.</summary>
    Estimated,

    /// <summary>Stated in a data sheet or drawing of the manufacturer.</summary>
    DataSheet
}

/// <summary>A dimension in millimetres (angles in degrees) with its source.</summary>
[JsonConverter(typeof(DimensionConverter))]
public readonly record struct Dimension(double Value, DimensionSource Source)
{
    public bool IsConfirmed => Source is DimensionSource.Shop or DimensionSource.Measured or DimensionSource.DataSheet;
}

/// <summary>A text in both languages of the application.</summary>
public sealed record LocalText(string De, string En)
{
    public override string ToString() => L.Language == L.English ? En : De;
}

/// <summary>What the shop sells: a part has several articles when it comes in different lengths or sizes.</summary>
/// <param name="Price">Gross price of one piece in euros.</param>
/// <param name="UsableLengthMm">What can be cut from a pipe for certain: without its length tolerance and a widened end.</param>
public sealed record Article(string Number, decimal Price, double? LengthMm = null, double? VolumeMl = null, int MinimumOrder = 1, double? UsableLengthMm = null);

/// <summary>One part as it is stored in the data files.</summary>
/// <param name="Url">Page of the shop; an own part can be without one.</param>
/// <param name="Supplier">For an own part; the shipped files name the supplier for all their parts.</param>
/// <param name="PriceDate">Day of the prices of an own part.</param>
/// <param name="BasedOn">Id of the library part that an own part was copied from. It gives the type and the function.</param>
/// <param name="IsStandard">True for an own part that plans use wherever they would use the library part.</param>
public sealed record PartData(
    string Id,
    PartKind Kind,
    PartCategory Category,
    LocalText Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Url,
    PartColor Color,
    IReadOnlyList<Article> Articles,
    IReadOnlyDictionary<string, Dimension>? Dimensions = null,
    string? Thread = null,
    double? MaxPressureBar = null,
    string? Supplier = null,
    DateOnly? PriceDate = null,
    string? BasedOn = null,
    bool IsStandard = false);

/// <summary>Reads a plain number as a dimension of the shop, and an object with "value" and "source" for all others.</summary>
internal sealed class DimensionConverter : JsonConverter<Dimension>
{
    public override Dimension Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            return new Dimension(reader.GetDouble(), DimensionSource.Shop);
        }

        Stored stored = JsonSerializer.Deserialize<Stored>(ref reader, options) ?? throw new JsonException("A dimension is empty.");
        return new Dimension(stored.Value, stored.Source);
    }

    public override void Write(Utf8JsonWriter writer, Dimension value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, new Stored(value.Value, value.Source), options);

    private sealed record Stored(double Value, DimensionSource Source);
}
