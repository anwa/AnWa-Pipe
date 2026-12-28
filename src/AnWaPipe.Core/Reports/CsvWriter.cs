using System.Globalization;
using System.Text;

using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Reports;

/// <summary>Writes one table as CSV with the separators of the language, as Excel expects them.</summary>
public static class CsvWriter
{
    /// <summary>With a byte order mark, so that Excel recognises UTF-8.</summary>
    public static void Save(ReportTable table, string path) => File.WriteAllText(path, Write(table), new UTF8Encoding(true));

    public static string Write(ReportTable table)
    {
        CultureInfo culture = L.Culture;
        string separator = culture.TextInfo.ListSeparator;
        var text = new StringBuilder();
        Append(table.Columns.Select(c => c.Title));
        foreach (IReadOnlyList<object?> cells in table.Rows.Select(r => r.Cells).Concat(table.Total is null ? [] : [table.Total]))
        {
            Append(cells.Select(Value));
        }

        return text.ToString();

        string Value(object? cell) => cell switch
        {
            decimal money => money.ToString("0.00", culture),
            double length => length.ToString("0.##", culture),
            string value => Harmless(value),
            _ => Convert.ToString(cell, culture) ?? string.Empty
        };

        void Append(IEnumerable<string> cells) => text.AppendJoin(separator, cells.Select(Quote)).Append("\r\n");

        string Quote(string value) =>
            value.Contains(separator, StringComparison.Ordinal) || value.AsSpan().ContainsAny('"', '\r', '\n')
                ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : value;
    }

    /// <summary>A name that the user typed is not taken for a formula.</summary>
    private static string Harmless(string value) => value.Length > 0 && value[0] is '=' or '+' or '-' or '@' ? "'" + value : value;
}
