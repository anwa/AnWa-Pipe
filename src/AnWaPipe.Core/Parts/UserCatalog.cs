using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnWaPipe.Core.Parts;

/// <summary>A price in euros and the day on which it was valid.</summary>
public sealed record KnownPrice(decimal Price, DateOnly Date);

/// <summary>Prices by article number that apply instead of those in the data files.</summary>
public sealed record PriceBook(IReadOnlyDictionary<string, KnownPrice> Articles)
{
    public static PriceBook None { get; } = new(new Dictionary<string, KnownPrice>());

    [JsonIgnore]
    public bool IsValid => Articles is not null && Articles.All(a => a.Value is { Price: > 0 and < 1_000_000 });

    /// <summary>All prices that a library has now.</summary>
    public static PriceBook Of(PartLibrary library) =>
        new(library.Parts.SelectMany(p => p.Data.Articles.Select(a => (a.Number, Price: new KnownPrice(a.Price, p.PriceDate)))).ToDictionary(a => a.Number, a => a.Price));

    public PriceBook Set(IEnumerable<KeyValuePair<string, KnownPrice>> prices)
    {
        var articles = new Dictionary<string, KnownPrice>(Articles);
        foreach ((string number, KnownPrice price) in prices)
        {
            articles[number] = price;
        }

        return new PriceBook(articles);
    }

    public Article Apply(Article article) => Articles.TryGetValue(article.Number, out KnownPrice? known) ? article with { Price = known.Price } : article;
}

/// <summary>What the user has added to the shipped library: own parts, newer prices and measured dimensions.</summary>
public sealed record UserCatalog(IReadOnlyList<PartData> Parts, PriceBook Prices, Measurements Measurements)
{
    public static UserCatalog Empty { get; } = new([], PriceBook.None, Measurements.None);

    /// <summary>
    /// Adds an own part or replaces the one with the id <paramref name="previousId"/>. Only one part can take the place of
    /// the same library part.
    /// </summary>
    public UserCatalog Set(PartData part, string? previousId = null)
    {
        List<PartData> parts = [.. Parts.Select(p => part.IsStandard && p.BasedOn == part.BasedOn ? p with { IsStandard = false } : p)];
        int index = parts.FindIndex(p => p.Id == previousId);
        if (index >= 0)
        {
            parts[index] = part;
        }
        else
        {
            parts.Add(part);
        }

        // The price that was just entered counts, not an older one from the shop.
        return this with { Parts = parts, Prices = new PriceBook(Prices.Articles.Where(p => part.Articles.All(a => a.Number != p.Key)).ToDictionary()) };
    }

    /// <summary>
    /// Adds parts that someone else has exported. A part that exists already or is not valid is left out, and plans only
    /// use the new parts instead of library parts when the user chooses that.
    /// </summary>
    public (UserCatalog Catalog, int Added, IReadOnlyList<PartProblem> Left) Import(PartLibrary library, IReadOnlyList<PartData> parts)
    {
        List<Part> known = [.. library.Parts];
        List<PartData> added = [];
        List<PartProblem> left = [];
        foreach (PartData part in parts.Select(p => p with { IsStandard = false }))
        {
            try
            {
                known.Add(PartLibrary.CreateOwn(part, known));
                added.Add(part);
            }
            catch (PartDataException exception)
            {
                left.Add(new PartProblem(CatalogStore.PartsFile, part.Id, exception.Message));
            }
        }

        return (this with { Parts = [.. Parts, .. added] }, added.Count, left);
    }

    public UserCatalog Remove(string id) => this with { Parts = [.. Parts.Where(p => p.Id != id)] };
}

/// <summary>Keeps the own parts, prices and measured dimensions in the application data folder of the user.</summary>
public sealed class CatalogStore(string folder)
{
    public const string PartsFile = "parts.json";
    public const string PricesFile = "prices.json";

    private static readonly JsonSerializerOptions s_options = new(PartLibrary.JsonOptions)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly MeasurementStore _measurements = new(folder);

    /// <summary>
    /// Reads what can be read. A damaged file is reported with its message and stays, because it can hold the work of
    /// the user.
    /// </summary>
    public UserCatalog Load(ICollection<PartProblem> problems)
    {
        return new UserCatalog(
            Try(() => ReadParts(Path.Combine(folder, PartsFile)), PartsFile) ?? [],
            Try(() => ReadPrices(Path.Combine(folder, PricesFile)), PricesFile) ?? PriceBook.None,
            Try(_measurements.Load, MeasurementStore.FileName) ?? Measurements.None);

        T? Try<T>(Func<T?> read, string name)
            where T : class
        {
            try
            {
                return read();
            }
            catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException or PartDataException)
            {
                problems.Add(new PartProblem(name, null, exception.Message));
                return null;
            }
        }
    }

    public void Save(Measurements measurements) => _measurements.Save(measurements);

    public void Save(PriceBook prices) => Write(Path.Combine(folder, PricesFile), prices.Articles);

    public void Save(IReadOnlyList<PartData> parts) => WriteParts(Path.Combine(folder, PartsFile), parts);

    /// <summary>Reads own parts, also from a file that someone else has exported.</summary>
    /// <exception cref="JsonException">The file is damaged.</exception>
    /// <exception cref="PartDataException">The file has no parts.</exception>
    public static IReadOnlyList<PartData>? ReadParts(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        PartsDocument? document = JsonSerializer.Deserialize<PartsDocument>(File.ReadAllText(path), s_options);
        return document?.Parts is { } parts && parts.All(p => p is not null) ? parts : throw new PartDataException("The file contains no parts.");
    }

    public static void WriteParts(string path, IReadOnlyList<PartData> parts) => Write(path, new PartsDocument(parts));

    private static PriceBook? ReadPrices(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var book = new PriceBook(JsonSerializer.Deserialize<Dictionary<string, KnownPrice>>(File.ReadAllText(path), s_options) ?? []);
        return book.IsValid ? book : throw new PartDataException("A price is not valid.");
    }

    /// <summary>Writes the file completely before it replaces the old one.</summary>
    private static void Write<T>(string path, T content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(content, s_options));
        File.Move(temporary, path, overwrite: true);
    }

    private sealed record PartsDocument(IReadOnlyList<PartData> Parts);
}
