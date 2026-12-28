using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Reports;

public enum ColumnKind
{
    Text,
    Integer,

    /// <summary>Millimetres.</summary>
    Length,

    Money,

    /// <summary>A measured or calculated value with two decimals.</summary>
    Number,

    /// <summary>A web address.</summary>
    Link
}

/// <param name="Weight">Share of the width of the table.</param>
public sealed record ReportColumn(string Title, ColumnKind Kind, double Weight);

/// <param name="Cells">One value for each column: a string, an int, a double, a decimal or null.</param>
/// <param name="Pipe">Index of the pipe in the plan that the row is about.</param>
/// <param name="NeedsAttention">True when the row has a value that must be checked before it is used.</param>
public sealed record ReportRow(IReadOnlyList<object?> Cells, int? Pipe = null, bool NeedsAttention = false);

/// <param name="Total">Values of a last row with sums, or null.</param>
public sealed record ReportTable(string Title, IReadOnlyList<ReportColumn> Columns, IReadOnlyList<ReportRow> Rows, IReadOnlyList<object?>? Total = null);

/// <summary>Lists of a plan in the language of the application. The window and all exports show the same tables.</summary>
public sealed record Report(string Title, IReadOnlyList<string> Notes, IReadOnlyList<ReportTable> Tables)
{
    /// <summary>A cell as it is shown to the user.</summary>
    public static string Text(object? cell, ColumnKind kind) => cell switch
    {
        null => string.Empty,
        decimal money => PartDetails.Price(money),
        double number when kind == ColumnKind.Number => number.ToString("0.00", L.Culture),
        double length => length.ToString("0.#", L.Culture),
        IFormattable number => number.ToString(null, L.Culture),
        string address when kind == ColumnKind.Link => address.Replace("https://", string.Empty, StringComparison.Ordinal),
        _ => cell.ToString() ?? string.Empty
    };
}
