using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnWaPipe.Core.Parts;

/// <summary>A problem in a data file; the other parts are still loaded.</summary>
public sealed record PartProblem(string File, string? PartId, string Message);

/// <summary>The parts from the data files next to the application.</summary>
public sealed class PartLibrary
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    private readonly Dictionary<string, Part> _parts;

    private PartLibrary(IReadOnlyList<Part> parts, IReadOnlyList<PartProblem> problems)
    {
        Parts = parts;
        Problems = problems;
        _parts = parts.ToDictionary(p => p.Id);
    }

    public static string DefaultFolder { get; } = Path.Combine(AppContext.BaseDirectory, "Data", "Parts");

    /// <summary>All usable parts, by category and then in the order of the files.</summary>
    public IReadOnlyList<Part> Parts { get; }

    public IReadOnlyList<PartProblem> Problems { get; }

    public Part this[string id] => _parts.TryGetValue(id, out Part? part) ? part : throw new KeyNotFoundException($"The library has no part \"{id}\".");

    public static PartLibrary Load(string folder)
    {
        var parts = new List<Part>();
        var problems = new List<PartProblem>();
        var numbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : [];
        if (files.Length == 0)
        {
            problems.Add(new PartProblem(folder, null, "No data files found."));
        }

        foreach (string file in files.Order(StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(file);
            RawFile? raw = Try(() => JsonSerializer.Deserialize<RawFile>(File.ReadAllText(file), s_options), name, null);
            foreach (JsonElement element in raw?.Parts ?? [])
            {
                string? id = element.ValueKind == JsonValueKind.Object && element.TryGetProperty("id", out JsonElement value) ? value.ToString() : null;
                Part? part = Try(() => Read(element, raw!), name, id);
                if (part is null)
                {
                    continue;
                }

                if (!ids.Add(part.Id) || part.Data.Articles.Any(a => !numbers.Add(a.Number)))
                {
                    problems.Add(new PartProblem(name, id, "The part or one of its article numbers exists twice."));
                    continue;
                }

                parts.Add(part);
            }
        }

        return new PartLibrary([.. parts.OrderBy(p => p.Data.Category)], problems);

        T? Try<T>(Func<T?> read, string file, string? id)
            where T : class
        {
            try
            {
                return read();
            }
            catch (Exception exception) when (exception is JsonException or PartDataException or IOException or UnauthorizedAccessException)
            {
                problems.Add(new PartProblem(file, id, exception.Message));
                return null;
            }
        }
    }

    /// <summary>
    /// The library with the measured dimensions of the user instead of those of the shop. A measurement that does not fit
    /// its part is reported and the part keeps its dimensions.
    /// </summary>
    public PartLibrary With(Measurements measurements)
    {
        var problems = new List<PartProblem>(Problems);
        Part[] parts = [.. Parts.Select(p =>
        {
            if (!measurements.Parts.TryGetValue(p.Id, out IReadOnlyDictionary<string, double>? measured) || measured.Count == 0)
            {
                return p;
            }

            try
            {
                return Measure(p, measured);
            }
            catch (PartDataException exception)
            {
                problems.Add(new PartProblem(MeasurementStore.FileName, p.Id, exception.Message));
                return p;
            }
        })];
        return new PartLibrary(parts, problems);
    }

    /// <exception cref="PartDataException">The measured dimensions do not fit together.</exception>
    public static Part Measure(Part part, IReadOnlyDictionary<string, double> measured)
    {
        var dimensions = new Dictionary<string, Dimension>(part.Dimensions);
        foreach ((string name, double value) in measured)
        {
            if (!dimensions.ContainsKey(name))
            {
                throw new PartDataException($"The dimension \"{name}\" is unknown.");
            }

            dimensions[name] = new Dimension(value, DimensionSource.Measured);
        }

        return Create(part.Data with { Dimensions = dimensions }, part.Supplier, part.PriceDate);
    }

    private static Part Read(JsonElement element, RawFile file) =>
        Create(element.Deserialize<PartData>(s_options) ?? throw new PartDataException("The entry is empty."), file.Supplier, file.PriceDate);

    private static Part Create(PartData data, string supplier, DateOnly priceDate)
    {
        if (string.IsNullOrWhiteSpace(data.Id) || string.IsNullOrWhiteSpace(data.Name.De) || string.IsNullOrWhiteSpace(data.Name.En))
        {
            throw new PartDataException("The id or a name is empty.");
        }

        if (data.Articles.Count == 0 || data.Articles.Any(a => string.IsNullOrWhiteSpace(a.Number) || a.Price <= 0 || a.MinimumOrder < 1 || a.LengthMm <= 0 || a.VolumeMl <= 0 || a.UsableLengthMm <= 0 || a.UsableLengthMm > a.LengthMm))
        {
            throw new PartDataException("An article is missing or has an invalid price or size.");
        }

        if (!Uri.TryCreate(data.Url, UriKind.Absolute, out Uri? url) || url.Scheme != Uri.UriSchemeHttps)
        {
            throw new PartDataException("The link is not a valid https address.");
        }

        foreach ((string name, Dimension dimension) in data.Dimensions ?? new Dictionary<string, Dimension>())
        {
            if (!DimensionTexts.Names.ContainsKey(name))
            {
                throw new PartDataException($"The dimension \"{name}\" is unknown.");
            }

            if (!double.IsFinite(dimension.Value) || dimension.Value <= 0)
            {
                throw new PartDataException($"The dimension \"{name}\" must be greater than zero.");
            }
        }

        var part = new Part(data, supplier, priceDate);
        if (OpeningsOverlap(part) || part.Model.OfType<Round>().Any(r => r.Length <= 0 || r.Diameter <= 0 || r.EndDiameter <= 0))
        {
            throw new PartDataException("The dimensions contradict each other.");
        }

        return part;
    }

    /// <summary>
    /// True when two openings that face away from each other are deeper together than the part is long. A single stop
    /// may lie beyond the origin, for example the one of a deep hose clamp.
    /// </summary>
    private static bool OpeningsOverlap(Part part)
    {
        Connection[] openings = [.. part.Connections.Where(c => c.Type is ConnectionType.Socket or ConnectionType.FemaleThread or ConnectionType.Clamp)];
        return openings.Any(a => a.RimDistance <= 0 || openings.Any(b => a.Direction == -b.Direction && a.StopDistance + b.StopDistance < 0));
    }

    private sealed record RawFile(string Supplier, DateOnly PriceDate, IReadOnlyList<JsonElement> Parts);
}
