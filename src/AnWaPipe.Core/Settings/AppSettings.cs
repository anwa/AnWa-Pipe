using System.Text.Json;
using System.Text.Json.Serialization;

using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Purchasing;

namespace AnWaPipe.Core.Settings;

public enum ThemeChoice
{
    System,
    Light,
    Dark
}

/// <summary>Preferences of the user.</summary>
/// <param name="Cutting">Assumptions about sawing and gluing; null for the defaults.</param>
/// <param name="Purchase">What the shopping list includes; null for the defaults.</param>
/// <param name="Flow">Limits for the velocity of the water; null for the defaults.</param>
public sealed record AppSettings(string Language = L.German, ThemeChoice Theme = ThemeChoice.System, CuttingSettings? Cutting = null, PurchaseOptions? Purchase = null,
    FlowSettings? Flow = null);

/// <summary>Keeps the preferences in a JSON file in the application data folder of the user.</summary>
public sealed class SettingsStore(string folder)
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    private readonly string _path = Path.Combine(folder, "settings.json");

    public static string DefaultFolder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnWa-Pipe");

    /// <summary>The saved preferences, or the defaults when there are none or the file cannot be read.</summary>
    public AppSettings Load()
    {
        try
        {
            AppSettings? settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), s_options);
            return settings is not { Language: L.German or L.English } ? new AppSettings() : settings with
            {
                Cutting = settings.Cutting is { IsValid: false } ? null : settings.Cutting,
                Flow = settings.Flow is { IsValid: false } ? null : settings.Flow
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
        }
    }

    /// <summary>Writes the file completely before it replaces the old one.</summary>
    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(folder);
        string temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, s_options));
        File.Move(temporary, _path, overwrite: true);
    }
}
