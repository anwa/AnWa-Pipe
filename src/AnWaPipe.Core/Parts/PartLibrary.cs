using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnWaPipe.Core.Parts;

/// <summary>A problem in a data file; the other parts are still loaded.</summary>
public sealed record PartProblem(string File, string? PartId, string Message);

/// <summary>The parts from the data files next to the application.</summary>
public sealed class PartLibrary
{
    internal static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    private readonly Dictionary<string, Part> _parts;
    private readonly Dictionary<string, Part> _standards;

    private PartLibrary(IReadOnlyList<Part> parts, IReadOnlyList<PartProblem> problems)
    {
        Parts = parts;
        Problems = problems;
        _parts = parts.ToDictionary(p => p.Id);
        _standards = parts.Where(p => p.IsOwn && p.Data.IsStandard).DistinctBy(p => p.Data.BasedOn).ToDictionary(p => p.Data.BasedOn!);
    }

    public static string DefaultFolder { get; } = Path.Combine(AppContext.BaseDirectory, "Data", "Parts");

    /// <summary>All usable parts, by category and then in the order of the files.</summary>
    public IReadOnlyList<Part> Parts { get; }

    public IReadOnlyList<PartProblem> Problems { get; }

    public Part this[string id] => _parts.TryGetValue(id, out Part? part) ? part : throw new KeyNotFoundException($"The library has no part \"{id}\".");

    /// <summary>The part that plans use for a library part: an own part that takes its place, or the library part itself.</summary>
    public Part Standard(string id) => _standards.TryGetValue(id, out Part? part) ? part : this[id];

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
            RawFile? raw = Try(() => JsonSerializer.Deserialize<RawFile>(File.ReadAllText(file), JsonOptions), name, null);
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

    /// <summary>The shipped library with everything that the user has added.</summary>
    public PartLibrary With(UserCatalog catalog) => With(catalog.Parts).With(catalog.Prices).With(catalog.Measurements);

    /// <summary>The library with own parts. A part that is not valid is reported and left out.</summary>
    public PartLibrary With(IReadOnlyList<PartData> own)
    {
        var parts = new List<Part>(Parts);
        var problems = new List<PartProblem>(Problems);
        foreach (PartData data in own)
        {
            try
            {
                parts.Add(CreateOwn(data, parts));
            }
            catch (PartDataException exception)
            {
                problems.Add(new PartProblem(CatalogStore.PartsFile, data.Id, exception.Message));
            }
        }

        return new PartLibrary([.. parts.OrderBy(p => p.Data.Category)], problems);
    }

    /// <summary>Checks an own part against the parts that exist already.</summary>
    /// <exception cref="PartDataException">The part is not valid.</exception>
    public static Part CreateOwn(PartData data, IReadOnlyCollection<Part> others)
    {
        if (string.IsNullOrWhiteSpace(data.Supplier))
        {
            throw new PartDataException("The supplier is missing.");
        }

        Part original = others.FirstOrDefault(p => !p.IsOwn && p.Id == data.BasedOn) ?? throw new PartDataException("The part that it is based on is unknown.");
        if (data.Kind != original.Data.Kind)
        {
            throw new PartDataException("The type differs from the part that it is based on.");
        }

        if (others.Any(p => string.Equals(p.Id, data.Id, StringComparison.OrdinalIgnoreCase)
            || p.Data.Articles.Any(a => data.Articles.Any(b => string.Equals(a.Number, b.Number, StringComparison.OrdinalIgnoreCase)))))
        {
            throw new PartDataException("The part or one of its article numbers exists twice.");
        }

        Part part = Create(data, data.Supplier, data.PriceDate ?? original.PriceDate);
        return !data.IsStandard || CanReplace(original, part) ? part : throw new PartDataException("The part does not fit in place of the part that it is based on.");
    }

    /// <summary>True when plans can use a part in place of another: it has the same connections, only its dimensions differ.</summary>
    public static bool CanReplace(Part original, Part part) =>
        part.Data.Kind == original.Data.Kind
        && part.Data.Thread == original.Data.Thread
        && original.Dimensions.Keys.All(part.Dimensions.ContainsKey)
        && new[] { "pipeDiameter", "hoseDiameter" }.All(d => !original.Dimensions.TryGetValue(d, out Dimension value) || value.Value == part[d])
        && original.Connections.Select(Fit).SequenceEqual(part.Connections.Select(Fit))
        && (original.Data.Articles.Any(a => a.LengthMm is null) || part.Data.Articles.All(a => a.LengthMm is not null))
        && (original.Data.Articles.Any(a => a.VolumeMl is null) || part.Data.Articles.All(a => a.VolumeMl is not null));

    private static (int, ConnectionType, double, Geometry.Vec3) Fit(Connection c) => (c.End, c.Type, c.Diameter, c.Direction);

    /// <summary>The library with newer prices. A price that is older than the one in the data files does not count.</summary>
    public PartLibrary With(PriceBook prices) =>
        new([.. Parts.Select(p =>
        {
            KnownPrice[] known = [.. p.Data.Articles.Select(a =>
                prices.Articles.TryGetValue(a.Number, out KnownPrice? price) && price.Date >= p.PriceDate ? price : new KnownPrice(a.Price, p.PriceDate))];
            return new Part(p.Data with { Articles = [.. p.Data.Articles.Zip(known, (a, k) => a with { Price = k.Price })] }, p.Supplier, known.Min(k => k.Date));
        })], Problems);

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
        Create(element.Deserialize<PartData>(JsonOptions) ?? throw new PartDataException("The entry is empty."), file.Supplier, file.PriceDate);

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

        if ((data.Url is not null || data.BasedOn is null) && (!Uri.TryCreate(data.Url, UriKind.Absolute, out Uri? url) || url.Scheme != Uri.UriSchemeHttps))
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
