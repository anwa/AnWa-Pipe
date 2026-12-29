using System.Text.RegularExpressions;

using AnWaPipe.Core.Localization;
using AnWaPipe.ModelBuilder;

namespace AnWaPipe.Core.Tests;

public partial class ManualTests
{
    private static readonly string s_folder = Path.Combine(LocalizationTests.RepositoryRoot(), "docs", "manual");

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void PageIsCurrentAndItsLinksWork(string language)
    {
        string page = File.ReadAllText(Path.Combine(s_folder, $"manual.{language}.html")).ReplaceLineEndings("\n");
        Assert.Equal(ManualPage.Create(File.ReadAllText(Path.Combine(s_folder, $"manual.{language}.md")), language), page);

        string[] ids = [.. Ids().Matches(page).Select(m => m.Groups[1].Value)];
        Assert.All(Anchors().Matches(page).Select(m => Uri.UnescapeDataString(m.Groups[1].Value)), anchor => Assert.Contains(anchor, ids));
        Assert.All(Images().Matches(page).Select(m => m.Groups[1].Value), image => Assert.True(File.Exists(Path.Combine(s_folder, image)), image));
    }

    /// <summary>The manual names functions in bold. They must be called the same in the application.</summary>
    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void BoldNamesExistInTheApplication(string language)
    {
        string[] known = [.. language == L.German ? L.GermanTexts.Values : L.GermanTexts.Keys];
        // Descriptions that are not names in the application.
        string[] others = ["Vor dem ersten Schnitt", "Einbauteile", "Maße und Position", "Art des Anschlusses", "Kennlinie", "Kv-Wert", "Verschieben", "Fluchten", "Auswählen", "Löschen", "Hindernis", "45°-Winkel", "Flexschlauch", "Module für die ganze Leitung", "Rohrlänge", "Ein Teil ändern", "Ein Teil löschen",
            "Before the first cut", "Built-in parts", "Dimensions and position", "Type of the connection", "curve", "Kv value", "Move", "Align", "Select", "Delete", "Obstacle", "45° elbows", "Flexible hose", "Modules for the whole pipe run", "Length of a pipe", "Change a part", "Delete a part",
            "−15°", "+15°", "Was sich mitdreht", "Was fest ist", "Schräge Wege", "What turns along", "What is fixed", "Slanted courses"];
        IEnumerable<string> names = Bold().Matches(File.ReadAllText(Path.Combine(s_folder, $"manual.{language}.md"))).Select(m => m.Groups[1].Value.TrimEnd(':'))
            .Where(name => !name.Contains('…', StringComparison.Ordinal));
        Assert.All(names.Except(others), name => Assert.Contains(known, k => k.StartsWith(name, StringComparison.OrdinalIgnoreCase)));
    }

    [GeneratedRegex("id=\"([^\"]+)\"")]
    private static partial Regex Ids();

    [GeneratedRegex("href=\"#([^\"]+)\"")]
    private static partial Regex Anchors();

    [GeneratedRegex("<img src=\"([^\"]+)\"")]
    private static partial Regex Images();

    [GeneratedRegex(@"\*\*([^*]+)\*\*")]
    private static partial Regex Bold();
}
