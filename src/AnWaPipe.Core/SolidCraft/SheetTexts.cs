using System.Text.Json.Nodes;

using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.SolidCraft;

/// <summary>
/// Texts of the drawing sheet in the language of the application. SolidCraft's templates have English texts only,
/// also with another drawing language.
/// </summary>
internal static class SheetTexts
{
    internal static readonly IReadOnlyDictionary<string, string> CellLabels = new Dictionary<string, string>
    {
        ["title"] = "Title",
        ["reference"] = "Drawing number",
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

    public static JsonObject TitleBlockValues(string title) => new()
    {
        ["title"] = title,
        ["reference"] = "AnWa-Pipe",
        ["document_type"] = L.T("Exploded view"),
        ["material"] = "PVC-U",
        ["date_of_issue"] = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        ["general_tolerances"] = L.T("Cut lengths: see parts list")
    };

    private static JsonObject Column(string key, string heading, string align) => new()
    {
        ["name"] = key,
        ["heading"] = L.T(heading),
        ["align"] = align,
        ["content"] = new JsonArray(new JsonObject { ["field"] = new JsonObject { ["source"] = "row", ["key"] = key, ["format"] = new JsonObject { ["decimals"] = null, ["unit"] = null } } }),
        ["width_mm"] = null
    };
}
