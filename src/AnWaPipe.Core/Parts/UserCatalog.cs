using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

using AnWaPipe.Core.Rooms;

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

/// <summary>Own parts and devices in one file, as they are exported, imported and written by a language model.</summary>
public sealed record LibraryFile(IReadOnlyList<PartData>? Parts = null, IReadOnlyList<DeviceEntry>? Devices = null)
{
    [JsonIgnore]
    public int Count => (Parts?.Count ?? 0) + (Devices?.Count ?? 0);
}

/// <summary>What the user has added to the shipped library: own parts and devices, newer prices and measured dimensions.</summary>
public sealed record UserCatalog(IReadOnlyList<PartData> Parts, PriceBook Prices, Measurements Measurements)
{
    public IReadOnlyList<DeviceEntry> Devices { get; init; } = [];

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

    /// <summary>Adds an own device or replaces the one with the id <paramref name="previousId"/>.</summary>
    /// <exception cref="PartDataException">The device is not valid, or another one has its id or name.</exception>
    public UserCatalog Set(DeviceEntry device, string? previousId = null)
    {
        device.Check();
        List<DeviceEntry> devices = [.. Devices];
        int index = previousId is null ? -1 : devices.FindIndex(d => IsSame(d.Id, previousId));
        if (devices.Where((d, i) => i != index).Concat(DeviceLibrary.Shipped()).Any(d => IsSame(d.Id, device.Id) || IsSame(d.Name.De, device.Name.De) || IsSame(d.Name.En, device.Name.En)))
        {
            throw new PartDataException("A device with this name exists already.");
        }

        if (index >= 0)
        {
            devices[index] = device;
        }
        else
        {
            devices.Add(device);
        }

        return this with { Devices = devices };
    }

    public UserCatalog RemoveDevice(string id) => this with { Devices = [.. Devices.Where(d => d.Id != id)] };

    /// <summary>True when the file has a part or device that the user already has.</summary>
    public bool Knows(LibraryFile file) =>
        file.Parts?.Any(p => Parts.Any(o => IsSame(o.Id, p.Id))) == true || file.Devices?.Any(d => Devices.Any(o => IsSame(o.Id, d.Id))) == true;

    /// <summary>Adds the parts and devices of a file. What is not valid is left out.</summary>
    /// <param name="replace">True to replace own parts and devices with the same id, false to leave them out.</param>
    public (UserCatalog Catalog, int Added, IReadOnlyList<PartProblem> Left) Import(PartLibrary library, LibraryFile file, bool replace = false)
    {
        UserCatalog catalog = this;
        IReadOnlyList<PartData> parts = file.Parts ?? [];
        PartData[] replaced = replace ? [.. Parts.Where(o => parts.Any(p => IsSame(p.Id, o.Id)))] : [];
        List<PartProblem> left = [];
        int added = 0;
        if (parts.Count > 0)
        {
            catalog = this with { Parts = [.. Parts.Except(replaced)] };
            Part[] known = [.. library.Parts.Where(p => !p.IsOwn || replaced.All(r => r.Id != p.Id))];
            (catalog, added, IReadOnlyList<PartProblem> problems) = catalog.Import(known, [.. parts.Select(p => p with { IsStandard = replaced.Any(r => IsSame(r.Id, p.Id) && r.IsStandard) })]);
            left.AddRange(problems);

            // An own part is only given up for one that is valid.
            catalog = catalog with { Parts = [.. catalog.Parts, .. replaced.Where(r => catalog.Parts.All(p => !IsSame(p.Id, r.Id)))] };
        }

        foreach (DeviceEntry device in file.Devices ?? [])
        {
            try
            {
                catalog = catalog.Set(device, replace ? device.Id : null);
                added++;
            }
            catch (PartDataException exception)
            {
                left.Add(new PartProblem(CatalogStore.DevicesFile, device.Id, exception.Message));
            }
        }

        return (catalog, added, left);
    }

    /// <summary>
    /// Adds parts that someone else has exported. A part that exists already or is not valid is left out, and plans only
    /// use the new parts instead of library parts when the user chooses that.
    /// </summary>
    public (UserCatalog Catalog, int Added, IReadOnlyList<PartProblem> Left) Import(PartLibrary library, IReadOnlyList<PartData> parts) =>
        Import(library.Parts, [.. parts.Select(p => p with { IsStandard = false })]);

    private (UserCatalog Catalog, int Added, IReadOnlyList<PartProblem> Left) Import(IReadOnlyList<Part> existing, IReadOnlyList<PartData> parts)
    {
        List<Part> known = [.. existing];
        List<PartData> added = [];
        List<PartProblem> left = [];
        foreach (PartData part in parts)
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

    private static bool IsSame(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public UserCatalog Remove(string id) => this with { Parts = [.. Parts.Where(p => p.Id != id)] };
}

/// <summary>Keeps the own parts and devices, prices and measured dimensions in the application data folder of the user.</summary>
public sealed class CatalogStore(string folder)
{
    public const string PartsFile = "parts.json";
    public const string DevicesFile = "devices.json";
    public const string PricesFile = "prices.json";

    private static readonly JsonSerializerOptions s_options = new(PartLibrary.JsonOptions)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new PlanFile.Vec3Converter() }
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
            Try(_measurements.Load, MeasurementStore.FileName) ?? Measurements.None)
        {
            Devices = Try(LoadDevices, DevicesFile) ?? []
        };

        // A device that is not valid would damage every plan that it is placed in.
        List<DeviceEntry>? LoadDevices()
        {
            string path = Path.Combine(folder, DevicesFile);
            if (!File.Exists(path))
            {
                return null;
            }

            List<DeviceEntry> valid = [];
            foreach (DeviceEntry device in Read(File.ReadAllText(path)).Devices ?? [])
            {
                try
                {
                    device.Check();
                    valid.Add(device);
                }
                catch (PartDataException exception)
                {
                    problems.Add(new PartProblem(DevicesFile, device.Id, exception.Message));
                }
            }

            return valid;
        }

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

    public void Save(IReadOnlyList<DeviceEntry> devices) => WriteLibrary(Path.Combine(folder, DevicesFile), new LibraryFile(Devices: devices));

    public static void WriteLibrary(string path, LibraryFile file) => Write(path, file);

    /// <summary>Reads parts and devices from a file or from the answer of a language model, which can have text around the data.</summary>
    /// <exception cref="JsonException">The text is damaged; the message names the place.</exception>
    /// <exception cref="PartDataException">There are no parts or devices in it.</exception>
    public static LibraryFile Read(string text)
    {
        int start = text.IndexOf('{', StringComparison.Ordinal);
        int end = text.LastIndexOf('}');
        LibraryFile? file = start < 0 || end < start ? null : JsonSerializer.Deserialize<LibraryFile>(text[start..(end + 1)], s_options);
        return file is not null && (file.Parts is not null || file.Devices is not null) && file.Parts?.Any(p => p is null) != true && file.Devices?.Any(d => d is null) != true
            ? file : throw new PartDataException("The file contains no parts or devices.");
    }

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
