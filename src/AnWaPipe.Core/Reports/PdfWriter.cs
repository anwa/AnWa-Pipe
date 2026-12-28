using AnWaPipe.Core.Localization;

using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

using PdfSharp.Fonts;

namespace AnWaPipe.Core.Reports;

/// <summary>Writes a report as a PDF in A4 landscape.</summary>
public static class PdfWriter
{
    /// <summary>Printable width in centimetres.</summary>
    private const double Width = 26.7;

    private static readonly Color s_accent = new(63, 81, 181);
    private static readonly Color s_attention = new(255, 243, 205);
    private static readonly Color s_line = new(208, 212, 228);

    public static void Save(Report report, DateOnly date, string path)
    {
        using var buffer = new MemoryStream();
        Write(report, date, buffer);
        File.WriteAllBytes(path, buffer.ToArray());
    }

    public static void Write(Report report, DateOnly date, Stream stream)
    {
        GlobalFontSettings.UseWindowsFontsUnderWindows = true;
        var renderer = new PdfDocumentRenderer { Document = Create(report, date) };
        renderer.RenderDocument();
        renderer.PdfDocument.Save(stream, closeStream: false);
    }

    private static Document Create(Report report, DateOnly date)
    {
        var document = new Document();
        document.Info.Title = report.Title;
        Style normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = "Arial";
        normal.Font.Size = 8.5;

        Section section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Landscape;
        section.PageSetup.LeftMargin = section.PageSetup.RightMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.TopMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(1.6);
        section.PageSetup.FooterDistance = Unit.FromCentimeter(0.8);

        Paragraph footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Color = Colors.Gray;
        footer.Format.TabStops.ClearAll();
        footer.Format.TabStops.AddTabStop(Unit.FromCentimeter(Width), TabAlignment.Right);
        footer.AddText($"AnWa-Pipe · {report.Title} · {date.ToString("d", L.Culture)}");
        footer.AddTab();
        footer.AddText(L.T("Page") + " ");
        footer.AddPageField();
        footer.AddText(" / ");
        footer.AddNumPagesField();

        Paragraph title = section.AddParagraph(report.Title);
        title.Format.Font.Size = 18;
        title.Format.Font.Bold = true;
        title.Format.Font.Color = s_accent;
        title.Format.SpaceAfter = 6;
        foreach (string note in report.Notes)
        {
            section.AddParagraph(note).Format.SpaceAfter = 2;
        }

        foreach (ReportTable table in report.Tables)
        {
            AddTable(section, table);
        }

        return document;
    }

    private static void AddTable(Section section, ReportTable source)
    {
        Paragraph title = section.AddParagraph(source.Title);
        title.Format.Font.Size = 12;
        title.Format.Font.Bold = true;
        title.Format.Font.Color = s_accent;
        title.Format.SpaceBefore = 14;
        title.Format.SpaceAfter = 4;
        title.Format.KeepWithNext = true;

        Table table = section.AddTable();
        table.Borders.Bottom.Color = s_line;
        table.Borders.Bottom.Width = 0.5;
        table.TopPadding = table.BottomPadding = 2;
        double weights = source.Columns.Sum(c => c.Weight);
        foreach (ReportColumn column in source.Columns)
        {
            Column added = table.AddColumn(Unit.FromCentimeter(Width * column.Weight / weights));
            added.Format.Alignment = column.Kind is ColumnKind.Text or ColumnKind.Link ? ParagraphAlignment.Left : ParagraphAlignment.Right;
        }

        Row header = table.AddRow();
        header.HeadingFormat = true;
        header.Shading.Color = s_accent;
        header.Format.Font.Bold = true;
        header.Format.Font.Color = Colors.White;
        header.VerticalAlignment = VerticalAlignment.Bottom;
        for (int i = 0; i < source.Columns.Count; i++)
        {
            header.Cells[i].AddParagraph(source.Columns[i].Title);
        }

        foreach (ReportRow row in source.Rows)
        {
            Row added = Add(row.Cells);
            if (row.NeedsAttention)
            {
                added.Shading.Color = s_attention;
            }
        }

        if (source.Total is not null)
        {
            Add(source.Total).Format.Font.Bold = true;
        }

        Row Add(IReadOnlyList<object?> cells)
        {
            Row row = table.AddRow();
            for (int i = 0; i < cells.Count; i++)
            {
                Paragraph paragraph = row.Cells[i].AddParagraph();
                string text = Report.Text(cells[i], source.Columns[i].Kind);
                if (source.Columns[i].Kind == ColumnKind.Link && cells[i] is string address)
                {
                    // Long addresses have no spaces, so they get places where the line may break.
                    Hyperlink link = paragraph.AddHyperlink(address, HyperlinkType.Web);
                    link.Font.Color = s_accent;
                    link.Font.Size = 7;
                    link.AddText(text.Replace("-", "-\u200B", StringComparison.Ordinal).Replace("/", "/\u200B", StringComparison.Ordinal));
                }
                else
                {
                    paragraph.AddText(text);
                }
            }

            return row;
        }
    }
}
