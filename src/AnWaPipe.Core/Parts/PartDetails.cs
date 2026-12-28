using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Parts;

public sealed record DimensionRow(string Name, string Value, DimensionSource Source, string SourceText, bool IsConfirmed);

public sealed record ArticleRow(string Number, string Size, string Price, string MinimumOrder);

/// <summary>The data of a part as texts in the language of the application.</summary>
public static class PartDetails
{
    public static string Category(PartCategory category) => category switch
    {
        PartCategory.Pipe => L.T("Pipes and hoses"),
        PartCategory.Fitting => L.T("Fittings"),
        PartCategory.Clamp => L.T("Clamp fittings"),
        PartCategory.Valve => L.T("Valves"),
        PartCategory.Measuring => L.T("Measuring and dosing"),
        PartCategory.Pool => L.T("Pool connection"),
        _ => L.T("Mounting and consumables")
    };

    /// <summary>The name with the length or content of an article.</summary>
    public static string Name(Part part, Article article) =>
        article.LengthMm is double length ? $"{part.Name}, {(length / 1000).ToString("0.##", L.Culture)} m"
            : article.VolumeMl is double volume ? $"{part.Name}, {volume.ToString("0", L.Culture)} ml" : part.Name;

    public static string Price(decimal price) => $"{price.ToString("N2", L.Culture)} €";

    /// <summary>The price, or the lowest one when the part has several articles.</summary>
    public static string PriceSummary(Part part)
    {
        string lowest = Price(part.Data.Articles.Min(a => a.Price));
        return part.Data.Articles.Count == 1 ? lowest : L.F($"from {lowest}");
    }

    public static IReadOnlyList<ArticleRow> Articles(Part part) =>
    [
        .. part.Data.Articles.Select(a => new ArticleRow(
            a.Number,
            a.LengthMm is double length ? $"{(length / 1000).ToString("0.##", L.Culture)} m"
                : a.VolumeMl is double volume ? $"{volume.ToString("0", L.Culture)} ml" : string.Empty,
            Price(a.Price),
            a.MinimumOrder > 1 ? L.F($"at least {a.MinimumOrder} pieces") : string.Empty))
    ];

    public static IReadOnlyList<DimensionRow> Dimensions(Part part) =>
    [
        .. part.Dimensions.Select(d => new DimensionRow(
            DimensionTexts.Name(d.Key),
            DimensionTexts.Format(d.Key, d.Value.Value),
            d.Value.Source,
            Source(d.Value.Source),
            d.Value.IsConfirmed))
    ];

    /// <summary>A dimension with its source, for example "shop: 27 mm".</summary>
    public static string Shop(Dimension dimension, string name) => $"{Source(dimension.Source)}: {DimensionTexts.Format(name, dimension.Value)}";

    public static IReadOnlyList<string> Connections(Part part) =>
    [
        .. part.Connections.Select(c => c.Type switch
        {
            ConnectionType.Socket => L.F($"Glue socket {Size(c.Diameter)}, {Size(c.Depth)} deep"),
            ConnectionType.Spigot => L.F($"Glue spigot {Size(c.Diameter)}, {Size(c.Depth)} long"),
            ConnectionType.FemaleThread => L.F($"Female thread {part.Data.Thread}, {Size(c.Depth)} long"),
            ConnectionType.MaleThread => L.F($"Male thread {part.Data.Thread}, {Size(c.Depth)} long"),
            ConnectionType.Clamp => L.F($"Hose clamp {Size(c.Diameter)}, {Size(c.Depth)} deep"),
            _ => L.F($"Around the pipe {Size(c.Diameter)}")
        }).GroupBy(text => text).Select(group => group.Count() == 1 ? group.Key : $"{group.Count()} × {group.Key}")
    ];

    /// <summary>True when every word of the search is part of a name or an article number.</summary>
    public static bool Matches(Part part, string search)
    {
        string text = string.Join(' ', part.Data.Articles.Select(a => a.Number).Append(part.Id).Append(part.Data.Name.De).Append(part.Data.Name.En));
        return search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => text.Contains(word, StringComparison.CurrentCultureIgnoreCase));
    }

    private static string Size(double diameter) => $"{diameter.ToString("0.##", L.Culture)} mm";

    public static string Source(DimensionSource source) => source switch
    {
        DimensionSource.Shop => L.T("shop"),
        DimensionSource.DataSheet => L.T("data sheet"),
        DimensionSource.Measured => L.T("measured"),
        DimensionSource.Doubtful => L.T("doubtful"),
        _ => L.T("estimated")
    };
}
