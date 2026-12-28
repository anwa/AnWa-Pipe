using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace AnWaPipe.Core.Reports;

/// <summary>Writes a report as an Excel workbook with one sheet for each table.</summary>
public static class XlsxWriter
{
    private const int Title = 1;
    private const int Header = 2;
    private const int Money = 3;
    private const int Length = 4;
    private const int Link = 5;
    private const int Bold = 6;
    private const int BoldMoney = 7;
    private const int Attention = 8;
    private const int AttentionLength = 9;
    private const int Decimals = 10;

    private static readonly XNamespace s_main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace s_relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace s_package = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace s_types = "http://schemas.openxmlformats.org/package/2006/content-types";

    public static void Save(Report report, string path)
    {
        // Written in memory first, so that an error leaves an existing file as it is.
        using var buffer = new MemoryStream();
        Write(report, buffer);
        File.WriteAllBytes(path, buffer.ToArray());
    }

    public static void Write(Report report, Stream stream)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        int[] sheets = [.. Enumerable.Range(1, report.Tables.Count)];
        const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
        const string Sheet = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
        Add("[Content_Types].xml", new XElement(
            s_types + "Types",
            new XElement(s_types + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            Override("/xl/workbook.xml", "sheet.main+xml"),
            Override("/xl/styles.xml", "styles+xml"),
            sheets.Select(i => Override($"/xl/worksheets/sheet{i}.xml", "worksheet+xml"))));
        Add("_rels/.rels", Relations([("rId1", Office + "officeDocument", "xl/workbook.xml", false)]));
        Add("xl/workbook.xml", new XElement(
            s_main + "workbook",
            new XAttribute(XNamespace.Xmlns + "r", s_relations),
            new XElement(s_main + "sheets", sheets.Select(i => new XElement(
                s_main + "sheet",
                new XAttribute("name", report.Tables[i - 1].Title),
                new XAttribute("sheetId", i),
                new XAttribute(s_relations + "id", $"rId{i}"))))));
        Add("xl/_rels/workbook.xml.rels", Relations(
            [.. sheets.Select(i => ($"rId{i}", Office + "worksheet", $"worksheets/sheet{i}.xml", false)), ("rIdStyles", Office + "styles", "styles.xml", false)]));
        Add("xl/styles.xml", Styles());
        foreach (int i in sheets)
        {
            (XElement sheet, IReadOnlyList<string> links) = CreateSheet(report, report.Tables[i - 1]);
            Add($"xl/worksheets/sheet{i}.xml", sheet);
            if (links.Count > 0)
            {
                Add($"xl/worksheets/_rels/sheet{i}.xml.rels", Relations([.. links.Select((link, n) => ($"rId{n + 1}", Office + "hyperlink", link, true))]));
            }
        }

        XElement Override(string part, string type) =>
            new(s_types + "Override", new XAttribute("PartName", part), new XAttribute("ContentType", Sheet + type));

        void Add(string name, XElement content)
        {
            using Stream entry = archive.CreateEntry(name).Open();
            using var writer = new StreamWriter(entry, new UTF8Encoding(false));
            new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), content).Save(writer, SaveOptions.DisableFormatting);
        }
    }

    private static XElement Relations(IEnumerable<(string Id, string Type, string Target, bool External)> relations) => new(
        s_package + "Relationships",
        relations.Select(r => new XElement(
            s_package + "Relationship",
            new XAttribute("Id", r.Id),
            new XAttribute("Type", r.Type),
            new XAttribute("Target", r.Target),
            r.External ? new XAttribute("TargetMode", "External") : null)));

    private static (XElement Sheet, IReadOnlyList<string> Links) CreateSheet(Report report, ReportTable table)
    {
        List<XElement> rows = [];
        List<XElement> hyperlinks = [];
        List<string> links = [];
        AddRow([Text(report.Title, Title)]);
        foreach (string note in report.Notes)
        {
            AddRow([Text(note, 0)]);
        }

        AddRow([]);
        AddRow(table.Columns.Select(c => Text(c.Title, Header)));
        int header = rows.Count;
        foreach (ReportRow row in table.Rows)
        {
            AddRow(row.Cells.Select((cell, i) => Cell(cell, table.Columns[i].Kind, row.NeedsAttention)));
            for (int i = 0; i < row.Cells.Count; i++)
            {
                if (table.Columns[i].Kind == ColumnKind.Link && row.Cells[i] is string address)
                {
                    links.Add(address);
                    hyperlinks.Add(new XElement(s_main + "hyperlink", new XAttribute("ref", $"{Column(i)}{rows.Count}"), new XAttribute(s_relations + "id", $"rId{links.Count}")));
                }
            }
        }

        if (table.Total is not null)
        {
            int last = rows.Count;
            AddRow(table.Total.Select((cell, i) => cell is decimal total
                ? new XElement(s_main + "c", new XAttribute("s", BoldMoney), new XElement(s_main + "f", $"SUM({Column(i)}{header + 1}:{Column(i)}{last})"), Value(total))
                : Text(cell as string ?? string.Empty, Bold)));
        }

        var sheet = new XElement(
            s_main + "worksheet",
            new XAttribute(XNamespace.Xmlns + "r", s_relations),
            new XElement(s_main + "sheetPr", new XElement(s_main + "pageSetUpPr", new XAttribute("fitToPage", 1))),
            new XElement(s_main + "sheetViews", new XElement(
                s_main + "sheetView",
                new XAttribute("workbookViewId", 0),
                new XElement(s_main + "pane", new XAttribute("ySplit", header), new XAttribute("topLeftCell", $"A{header + 1}"), new XAttribute("activePane", "bottomLeft"), new XAttribute("state", "frozen")))),
            new XElement(s_main + "cols", table.Columns.Select((c, i) => new XElement(
                s_main + "col",
                new XAttribute("min", i + 1),
                new XAttribute("max", i + 1),
                new XAttribute("width", Width(table, i).ToString(CultureInfo.InvariantCulture)),
                new XAttribute("customWidth", 1)))),
            new XElement(s_main + "sheetData", rows),
            hyperlinks.Count > 0 ? new XElement(s_main + "hyperlinks", hyperlinks) : null,
            new XElement(s_main + "pageSetup", new XAttribute("paperSize", 9), new XAttribute("orientation", "landscape"), new XAttribute("fitToHeight", 0)));
        return (sheet, links);

        void AddRow(IEnumerable<XElement> cells)
        {
            int number = rows.Count + 1;
            rows.Add(new XElement(s_main + "row", new XAttribute("r", number), cells.Select((cell, i) =>
            {
                cell.SetAttributeValue("r", $"{Column(i)}{number}");
                return cell;
            })));
        }
    }

    private static double Width(ReportTable table, int column) =>
        Math.Clamp(table.Rows.Select(r => Report.Text(r.Cells[column], ColumnKind.Text).Length).Append(table.Columns[column].Title.Length).Max() + 3, 8, 90);

    private static XElement Cell(object? cell, ColumnKind kind, bool attention) => cell switch
    {
        decimal money => Number(money, Money),
        double number when kind == ColumnKind.Number => Number((decimal)Math.Round(number, 2), Decimals),
        double length => Number((decimal)length, attention ? AttentionLength : Length),
        int number => Number(number, attention ? Attention : 0),
        _ => Text(cell as string ?? string.Empty, kind == ColumnKind.Link ? Link : attention ? Attention : 0)
    };

    private static XElement Number(decimal value, int style) => new(s_main + "c", new XAttribute("s", style), Value(value));

    private static XElement Value(decimal value) => new(s_main + "v", value.ToString(CultureInfo.InvariantCulture));

    private static XElement Text(string value, int style) => new(
        s_main + "c",
        new XAttribute("s", style),
        new XAttribute("t", "inlineStr"),
        new XElement(s_main + "is", new XElement(s_main + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), Printable(value))));

    /// <summary>A name from a damaged file can hold characters that XML does not allow.</summary>
    private static string Printable(string value) => string.Concat(value.Where(c => c >= ' ' && !char.IsSurrogate(c) && c < '\uFFFE'));

    private static string Column(int index) => ((char)('A' + index)).ToString();

    private static XElement Styles()
    {
        return new XElement(
            s_main + "styleSheet",
            new XElement(s_main + "numFmts", new XAttribute("count", 2), Format(164, "#,##0.00\\ \"€\""), Format(165, "0.0")),
            new XElement(s_main + "fonts", new XAttribute("count", 5), Font(11, false, null), Font(16, true, "FF3F51B5"), Font(11, true, "FFFFFFFF"), Font(11, false, "FF3F51B5"), Font(11, true, null)),
            new XElement(s_main + "fills", new XAttribute("count", 4), Fill("none", null), Fill("gray125", null), Fill("solid", "FF3F51B5"), Fill("solid", "FFFFF3CD")),
            new XElement(s_main + "borders", new XAttribute("count", 1), new XElement(s_main + "border")),
            new XElement(s_main + "cellStyleXfs", new XAttribute("count", 1), new XElement(s_main + "xf")),
            new XElement(
                s_main + "cellXfs",
                new XAttribute("count", 11),
                Style(0, 0, 0), Style(0, 1, 0), Style(0, 2, 2), Style(164, 0, 0), Style(165, 0, 0), Style(0, 3, 0), Style(0, 4, 0), Style(164, 4, 0), Style(0, 0, 3), Style(165, 0, 3), Style(2, 0, 0)));

        static XElement Format(int id, string code) => new(s_main + "numFmt", new XAttribute("numFmtId", id), new XAttribute("formatCode", code));

        static XElement Font(int size, bool bold, string? color) => new(
            s_main + "font",
            bold ? new XElement(s_main + "b") : null,
            new XElement(s_main + "sz", new XAttribute("val", size)),
            color is null ? null : new XElement(s_main + "color", new XAttribute("rgb", color)),
            new XElement(s_main + "name", new XAttribute("val", "Calibri")));

        static XElement Fill(string pattern, string? color) => new(
            s_main + "fill",
            new XElement(s_main + "patternFill", new XAttribute("patternType", pattern), color is null ? null : new XElement(s_main + "fgColor", new XAttribute("rgb", color))));

        static XElement Style(int format, int font, int fill) => new(
            s_main + "xf",
            new XAttribute("numFmtId", format),
            new XAttribute("fontId", font),
            new XAttribute("fillId", fill),
            new XAttribute("borderId", 0),
            new XAttribute("xfId", 0),
            new XAttribute("applyNumberFormat", 1),
            new XAttribute("applyFont", 1),
            new XAttribute("applyFill", 1));
    }
}
