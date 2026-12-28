using System.Globalization;

using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Parts;

/// <summary>Instructions for a language model that turns a data sheet into a part or device of the library.</summary>
public static class LibraryPrompt
{
    /// <summary>The text with the parts that an own part can be based on.</summary>
    public static string Create(PartLibrary library, string language)
    {
        using Stream stream = typeof(LibraryPrompt).Assembly.GetManifestResourceStream($"AnWaPipe.Core.Prompts.new-part.{language}.md")
            ?? throw new ArgumentException($"There is no text in the language {language}.", nameof(language));
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").Replace("{{parts}}", Parts(library, language), StringComparison.Ordinal);
    }

    private static string Parts(PartLibrary library, string language) => string.Join('\n', library.Parts.Where(p => !p.IsOwn && p.Dimensions.Count > 0).Select(p =>
        $"- `{p.Id}` ({Camel(p.Data.Kind)}, {Camel(p.Data.Category)}) {(language == L.German ? p.Data.Name.De : p.Data.Name.En)}: {string.Join(", ", p.Dimensions.Keys)}{(p.Data.Thread is null ? string.Empty : $"; thread {p.Data.Thread}")}"));

    private static string Camel<T>(T value)
        where T : struct, Enum
    {
        string name = value.ToString();
        return string.Create(CultureInfo.InvariantCulture, $"{char.ToLowerInvariant(name[0])}{name[1..]}");
    }
}
