using System.Text.Json;
using System.Text.Json.Serialization;

using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Settings;

public enum ThemeChoice
{
    System,
    Light,
    Dark
}

/// <summary>Preferences of the user.</summary>
public sealed record AppSettings(string Language = L.German, ThemeChoice Theme = ThemeChoice.System);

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
            return settings is { Language: L.German or L.English } ? settings : new AppSettings();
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
