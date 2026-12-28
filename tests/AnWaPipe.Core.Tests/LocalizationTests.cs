using System.Text.RegularExpressions;

using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.SolidCraft;

namespace AnWaPipe.Core.Tests;

public partial class LocalizationTests
{
    [Fact]
    public void GermanIsTheDefault()
    {
        Assert.Equal(L.German, L.Language);
        Assert.Equal("Stückliste", L.T("Parts list"));
    }

    [Fact]
    public void EveryTextHasAGermanTranslation()
    {
        IEnumerable<string> data = DimensionTexts.Names.Values.Concat(SheetTexts.CellLabels.Values);
        string source = Path.Combine(RepositoryRoot(), "src");
        IEnumerable<string> code = Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal)) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => Texts().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)
                .Concat(Templates().Matches(File.ReadAllText(f)).Select(m => Template(m.Groups[1].Value))));

        Assert.All(data.Concat(code).Distinct(), text => Assert.True(L.GermanTexts.ContainsKey(text), $"No German text for \"{text}\"."));
    }

    /// <summary>Numbers the placeholders as the text handler does, which keeps the format of a number.</summary>
    private static string Template(string interpolated)
    {
        int index = 0;
        return Placeholder().Replace(interpolated, m => $"{{{index++}{m.Groups[1].Value}}}");
    }

    [GeneratedRegex("""L\.F\(\$"((?:\{(?:[^{}"]|"[^"]*")*\}|[^"{}])+)"\)""")]
    private static partial Regex Templates();

    [GeneratedRegex("""\{[^{}]*?(:[-+0#.;]+)?\}""")]
    private static partial Regex Placeholder();

    internal static string RepositoryRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "AnWaPipe.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("The repository was not found.");
    }

    [GeneratedRegex("""(?:L\.T\("|\{w:Text '|Column\("[a-z_]+", ")([^"'{]+)["']""")]
    private static partial Regex Texts();
}
