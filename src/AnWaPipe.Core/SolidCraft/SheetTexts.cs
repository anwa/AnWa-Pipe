using System.Text.Json.Nodes;

using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.SolidCraft;

/// <summary>
/// Texts of the drawing sheet in the language of the application. SolidCraft's templates have English texts only,
/// also with another drawing language.
/// </summary>
internal static class SheetTexts
{
    private const int LongestName = 34;

    internal static readonly IReadOnlyDictionary<string, string> CellLabels = new Dictionary<string, string>
    {
        ["title"] = "Title",
        ["reference"] = "Plan",
        ["document_type"] = "Document type",
        ["created_by"] = "Created by",
        ["approved_by"] = "Approved by",
        ["date_of_issue"] = "Date",
        ["language"] = "Language",
        ["sheet"] = "Sheet",
        ["material"] = "Material",
        ["finish"] = "Finish",
        ["mass"] = "Mass",
        ["scale"] = "Scale",
        ["units"] = "Units",
        ["legal_owner"] = "Owner",
        ["general_tolerances"] = "Tolerances",
        ["projection"] = "Projection"
    };

    public static JsonArray Columns() =>
    [
        Column("item", "Item", "centre"),
        Column("quantity", "Quantity", "centre"),
        Column("part_number", "Article number", "start"),
        Column("description", "Description", "start")
    ];

    public static JsonObject Translate(JsonObject titleBlock)
    {
        var result = (JsonObject)titleBlock.DeepClone();
        foreach (JsonNode? cell in result["cells"]?.AsArray() ?? [])
        {
            if (cell?["label"] is JsonObject label && cell["name"]?.GetValue<string>() is string name && CellLabels.TryGetValue(name, out string? text))
            {
                label["text"] = L.T(text);
            }
        }

        return result;
    }

    public static JsonObject TitleBlockValues(string title, string plan, string type, string sheet, string remark) => new()
    {
        ["title"] = Short(title),
        ["reference"] = Short(plan),
        ["document_type"] = type,
        ["material"] = "PVC-U",
        ["sheet"] = sheet,
        ["date_of_issue"] = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        ["general_tolerances"] = remark
    };

    /// <summary>A long name would run over its cell.</summary>
    private static string Short(string text) => text.Length <= LongestName ? text : string.Concat(text.AsSpan(0, LongestName - 1), "…");

    private static JsonObject Column(string key, string heading, string align) => new()
    {
        ["name"] = key,
        ["heading"] = L.T(heading),
        ["align"] = align,
        ["content"] = new JsonArray(new JsonObject { ["field"] = new JsonObject { ["source"] = "row", ["key"] = key, ["format"] = new JsonObject { ["decimals"] = null, ["unit"] = null } } }),
        ["width_mm"] = null
    };
}
