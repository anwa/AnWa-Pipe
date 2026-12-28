using System.Text.Json;

namespace AnWaPipe.Core.Parts;

/// <summary>Dimensions that the user measured on samples, by part and name of the dimension.</summary>
public sealed record Measurements(IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> Parts)
{
    public static Measurements None { get; } = new(new Dictionary<string, IReadOnlyDictionary<string, double>>());

    /// <summary>The measured dimensions of a part; empty when there are none.</summary>
    public IReadOnlyDictionary<string, double> Of(string partId) =>
        Parts.TryGetValue(partId, out IReadOnlyDictionary<string, double>? measured) ? measured : new Dictionary<string, double>();

    /// <summary>Replaces all measured dimensions of a part; without any the dimensions of the shop apply again.</summary>
    public Measurements Set(string partId, IReadOnlyDictionary<string, double> measured)
    {
        var parts = new Dictionary<string, IReadOnlyDictionary<string, double>>(Parts);
        parts.Remove(partId);
        if (measured.Count > 0)
        {
            parts[partId] = measured;
        }

        return new Measurements(parts);
    }
}

/// <summary>Keeps the measured dimensions in a JSON file in the application data folder of the user.</summary>
public sealed class MeasurementStore(string folder)
{
    public const string FileName = "measurements.json";

    private static readonly JsonSerializerOptions s_options = new() { WriteIndented = true };

    private readonly string _path = Path.Combine(folder, FileName);

    /// <exception cref="JsonException">The file is damaged. It is kept, because it can hold the work of the user.</exception>
    public Measurements Load()
    {
        if (!File.Exists(_path))
        {
            return Measurements.None;
        }

        Dictionary<string, Dictionary<string, double>?>? parts =
            JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, double>?>>(File.ReadAllText(_path), s_options);
        return new Measurements((parts ?? []).Where(p => p.Value is not null).ToDictionary(p => p.Key, p => (IReadOnlyDictionary<string, double>)p.Value!));
    }

    /// <summary>Writes the file completely before it replaces the old one.</summary>
    public void Save(Measurements measurements)
    {
        Directory.CreateDirectory(folder);
        string temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(measurements.Parts, s_options));
        File.Move(temporary, _path, overwrite: true);
    }
}
