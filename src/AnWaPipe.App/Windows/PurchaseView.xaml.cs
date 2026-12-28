using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;

using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Reports;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.Settings;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

using Microsoft.Win32;

namespace AnWaPipe.Windows;

/// <summary>Cutting list, shopping list and their exports for the open plan.</summary>
public partial class PurchaseView : UserControl
{
    private PlanSession? _session;
    private Report? _report;
    private bool _outdated = true;
    private bool _updating;

    public PurchaseView() => InitializeComponent();

    private static AppSettings Settings => ((App)Application.Current).Settings;

    private static CuttingSettings Cutting => Settings.Cutting ?? new CuttingSettings();

    private static PurchaseOptions Options => Settings.Purchase ?? new PurchaseOptions();

    public void Show(PlanSession session)
    {
        (Spares.IsChecked, Glue.IsChecked) = (Options.Spares, Options.Glue);
        _session = session;
        session.Changed += OnPlanChanged;
        AddAssumption("kerf", L.T("Saw cut width in mm"), Cutting.Kerf, v => Cutting with { Kerf = v });
        AddAssumption("saw", L.T("Sawn length ± mm"), Cutting.SawTolerance, v => Cutting with { SawTolerance = v });
        AddAssumption("stop", L.T("Pipe stop of a fitting ± mm"), Cutting.PartTolerance, v => Cutting with { PartTolerance = v });
        AddAssumption("glue", L.T("Glued pipe ends before its stop by mm"), Cutting.GlueGap, v => Cutting with { GlueGap = v });
        AddAssumption("thread", L.T("Thread stays out by mm"), Cutting.ThreadGap, v => Cutting with { ThreadGap = v });
    }

    /// <summary>The session outlives the window; this view no longer follows it.</summary>
    public void Stop() => _session?.Changed -= OnPlanChanged;

    private void AddAssumption(string id, string label, double value, Func<double, CuttingSettings> change) =>
        Assumptions.Children.Add(PlanProperties.NumberField(id, label, value, v => Apply(Settings with { Cutting = change(v) }), 0, 20));

    private void OnOption(object sender, RoutedEventArgs e)
    {
        // Without a session the view only shows the saved options.
        if (_session is not null)
        {
            Apply(Settings with { Purchase = new PurchaseOptions(Spares.IsChecked == true, Glue.IsChecked == true) });
        }
    }

    /// <summary>The prices belong to the plan, so this is a change that can be undone and is saved with it.</summary>
    private void OnFixPrices(object sender, RoutedEventArgs e)
    {
        bool isFixed = FixedPrices.IsChecked == true;
        if (_session is not null && isFixed != _session.Plan.Prices is not null)
        {
            _session.Change(_session.Plan with { Prices = isFixed ? PriceBook.Of(_session.Library) : null });
        }
    }

    private void Apply(AppSettings settings)
    {
        try
        {
            ((App)Application.Current).Apply(settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The settings could not be saved"), StatusKind.Error, L.T("OK"));
        }

        Refresh();
    }

    /// <summary>The lists are only calculated while they can be seen, so that dragging in the plan stays fast.</summary>
    private void OnPlanChanged()
    {
        _outdated = true;
        if (IsVisible && !_updating)
        {
            Refresh();
        }
    }

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible && _outdated && _session is not null)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        PlanSession session = _session!;
        PurchasePlan purchase;
        try
        {
            purchase = PurchasePlan.Create(session.Plan, session.Model, session.Library, Cutting, Options);
        }
        catch (Exception exception) when (exception is KeyNotFoundException or ArgumentException)
        {
            // The library page reports the missing or damaged part.
            _report = null;
            NoteText.Text = exception.Message;
            Grid.ItemsSource = null;
            return;
        }

        _outdated = false;
        _report = PlanReport.Create(session.Plan, session.Model, purchase, session.Check);
        FixedPrices.IsChecked = session.Plan.Prices is not null;
        PlanName.Text = session.Plan.Name;
        TotalText.Text = PartDetails.Price(purchase.Total);
        PipeText.Text = L.F($"{purchase.Cutting.Pipes.Count} pipes and rolls for {purchase.Pieces.Count} pieces");
        NoteText.Text = string.Join(Environment.NewLine, _report.Notes);
        NoteBanner.Visibility = _report.Notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        int selected = Math.Max(0, Tables.SelectedIndex);
        Tables.ItemsSource = _report.Tables;
        Tables.SelectedIndex = selected;
    }

    private void OnTableSelected(object sender, SelectionChangedEventArgs e)
    {
        if (Tables.SelectedItem is not ReportTable table)
        {
            return;
        }

        _updating = true;
        Grid.ItemsSource = null;
        Grid.Columns.Clear();
        for (int i = 0; i < table.Columns.Count; i++)
        {
            Grid.Columns.Add(CreateColumn(table.Columns[i], i));
        }

        List<GridRow> rows = [.. table.Rows.Select(r => new GridRow(Texts(r.Cells), r.Pipe, r.NeedsAttention, false))];
        if (table.Total is not null && rows.Count > 0)
        {
            rows.Add(new GridRow(Texts(table.Total), null, false, true));
        }

        Grid.ItemsSource = rows;
        RowHint.Visibility = table.Rows.Any(r => r.Pipe is not null) ? Visibility.Visible : Visibility.Hidden;
        _updating = false;

        string[] Texts(IReadOnlyList<object?> cells) => [.. cells.Select((cell, i) => Report.Text(cell, table.Columns[i].Kind))];
    }

    private static DataGridColumn CreateColumn(ReportColumn column, int index)
    {
        var binding = new Binding($"{nameof(GridRow.Cells)}[{index}]");
        var width = new DataGridLength(column.Weight, DataGridLengthUnitType.Star);
        if (column.Kind == ColumnKind.Link)
        {
            // The style of the design library would replace the link colour of this table.
            return new DataGridHyperlinkColumn { Header = column.Title, Binding = binding, Width = width, ElementStyle = new Style(typeof(TextBlock)) };
        }

        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));

        // The title of a narrow column stays readable.
        return new DataGridTextColumn { Header = column.Title, Binding = binding, Width = width, MinWidth = (column.Title.Length * 8.5) + 38, ElementStyle = style };
    }

    private void OnRowSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating && Grid.SelectedItem is GridRow { Pipe: int index })
        {
            PlannedPipe pipe = _session!.Model.Pipes[index];

            // Only the selection in the plan changes, so the lists stay as they are.
            _updating = true;
            _session.Select(new PlanSelection(Route: pipe.Route, Section: pipe.Section));
            _updating = false;
            _outdated = false;
        }
    }

    private void OnLink(object sender, RoutedEventArgs e)
    {
        if (Grid.SelectedIndex < 0 || Tables.SelectedItem is not ReportTable table || Grid.SelectedIndex >= table.Rows.Count
            || table.Rows[Grid.SelectedIndex].Cells[^1] is not string address || table.Columns[^1].Kind != ColumnKind.Link)
        {
            return;
        }

        e.Handled = true;
        try
        {
            // The library accepts https addresses only.
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception exception)
        {
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The page could not be opened"), StatusKind.Error, L.T("OK"));
        }
    }

    private void OnSavePdf(object sender, RoutedEventArgs e) =>
        Save(L.T("PDF file"), ".pdf", L.T("Cutting and shopping"), (report, path) => PdfWriter.Save(report, DateOnly.FromDateTime(DateTime.Today), path));

    private void OnSaveExcel(object sender, RoutedEventArgs e) => Save(L.T("Excel file"), ".xlsx", L.T("Cutting and shopping"), XlsxWriter.Save);

    private void OnSaveCsv(object sender, RoutedEventArgs e)
    {
        if (Tables.SelectedItem is ReportTable table)
        {
            Save(L.T("CSV file"), ".csv", table.Title, (_, path) => CsvWriter.Save(table, path));
        }
    }

    private void Save(string type, string extension, string content, Action<Report, string> write)
    {
        if (_report is null)
        {
            return;
        }

        string name = string.Concat($"{_report.Title} - {content}".Split(Path.GetInvalidFileNameChars()));
        var dialog = new SaveFileDialog { Filter = $"{type} (*{extension})|*{extension}", DefaultExt = extension, FileName = name };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        try
        {
            write(_report, dialog.FileName);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The list could not be saved"), StatusKind.Error, L.T("OK"));
        }
    }

    private sealed record GridRow(IReadOnlyList<string> Cells, int? Pipe, bool NeedsAttention, bool IsTotal);
}
