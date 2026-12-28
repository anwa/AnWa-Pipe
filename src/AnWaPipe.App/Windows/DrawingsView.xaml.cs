using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

using AnWaPipe.Core.Drawings;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.SolidCraft;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

using Microsoft.Win32;

namespace AnWaPipe.Windows;

/// <summary>The drawing sheets of the open plan and their export with SolidCraft.</summary>
public partial class DrawingsView : UserControl
{
    private readonly SolidCraftCli _cli = new(SolidCraftCli.DefaultExecutable);
    private CancellationTokenSource? _export;
    private PlanSession? _session;
    private DrawingSet? _set;
    private string? _saved;
    private bool _outdated = true;
    private int _run;

    public DrawingsView() => InitializeComponent();

    public void Show(PlanSession session)
    {
        _session = session;
        session.Changed += OnPlanChanged;
    }

    /// <summary>Stops a running export and no longer follows the plan, which outlives the window.</summary>
    public void Stop()
    {
        _session?.Changed -= OnPlanChanged;
        _export?.Cancel();
    }

    private void OnPlanChanged()
    {
        _outdated = true;
        if (IsVisible)
        {
            Refresh();
        }
    }

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        // The assumptions for the cutting list change its notes without a change of the plan.
        if (IsVisible && _session is not null)
        {
            Refresh();
        }
    }

    /// <summary>Lays out the sheets in the background; only the newest result is shown.</summary>
    private async void Refresh()
    {
        PlanSession session = _session!;
        (RoomPlan plan, PlanModel model, PartLibrary library) = (session.Plan, session.Model, session.Library);
        CuttingSettings cutting = ((App)Application.Current).Settings.Cutting ?? new CuttingSettings();
        int run = ++_run;
        if (_outdated && _export is null)
        {
            // A saved PDF no longer shows the plan.
            StatusText.Text = string.Empty;
            OpenButton.Visibility = Visibility.Collapsed;
        }

        _outdated = false;
        _set = null;
        UpdateButtons();
        List<string> notes = [];
        DrawingSet? set = null;
        try
        {
            set = await Task.Run(() => DrawingSet.Create(plan, model, PurchasePlan.Create(plan, model, library, cutting, new PurchaseOptions()).Pieces));
            int unconfirmed = model.Pipes.Count(p => !p.IsConfirmed);
            if (unconfirmed > 0)
            {
                notes.Add(L.F($"{unconfirmed} of {model.Pipes.Count} lengths depend on dimensions that are not confirmed. Measure the parts before you cut these pipes."));
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            notes.Add(exception.Message);
        }

        if (run != _run)
        {
            return;
        }

        if (!_cli.IsAvailable)
        {
            notes.Add(L.T("SolidCraft is not installed. The drawings need it."));
        }

        _set = set;
        PlanName.Text = plan.Name;
        CountText.Text = set is null ? L.T("No drawings") : L.F($"{set.SheetCount} sheets");
        Sheets.ItemsSource = set is null ? null : Rows(set);
        NoteText.Text = string.Join(Environment.NewLine, notes);
        NoteBanner.Visibility = notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
    }

    private static SheetRow[] Rows(DrawingSet set) =>
    [
        .. set.Rooms.Select(s => (s.Title, Type: L.T("Building drawing"), s.Scale))
            .Concat(set.Exploded.Select(s => (s.Title, Type: L.T("Exploded view"), s.Scale)))
            .Select((s, i) => new SheetRow(i + 1, s.Title, s.Type, $"1:{s.Scale}"))
    ];

    private void UpdateButtons()
    {
        bool running = _export is not null;
        CreateButton.IsEnabled = _set is not null && _cli.IsAvailable && !running;
        Models.IsEnabled = !running;
        Progress.Visibility = CancelButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnCreate(object sender, RoutedEventArgs e)
    {
        if (_set is not { } set)
        {
            return;
        }

        string name = string.Concat($"{set.Name} - {L.T("Drawings")}".Split(Path.GetInvalidFileNameChars()));
        var dialog = new SaveFileDialog { Filter = $"{L.T("PDF file")} (*.pdf)|*.pdf", DefaultExt = ".pdf", FileName = name };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        using var export = new CancellationTokenSource();
        _export = export;
        Progress.Value = 0;
        OpenButton.Visibility = Visibility.Collapsed;
        StatusText.Text = L.T("Creating the drawings. This can take a minute.");
        UpdateButtons();
        try
        {
            var progress = new Progress<double>(share => Progress.Value = share);
            bool models = Models.IsChecked == true;
            ExportResult result = await Task.Run(() => new SolidCraftExporter(_cli).ExportAsync(set, dialog.FileName, models, progress, export.Token), export.Token);
            _saved = result.Drawing;
            StatusText.Text = string.Join(Environment.NewLine, new[] { L.T("Saved:"), result.Drawing, result.Design, result.Step }.Where(line => line is not null));
            OpenButton.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = L.T("Cancelled. No file was written.");
        }
        catch (Exception exception) when (exception is SolidCraftException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            StatusText.Text = string.Empty;
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The drawings could not be created"), StatusKind.Error, L.T("OK"));
        }
        finally
        {
            _export = null;
            UpdateButtons();
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => _export?.Cancel();

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(_saved!) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception exception)
        {
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The file could not be opened"), StatusKind.Error, L.T("OK"));
        }
    }

    private sealed record SheetRow(int Number, string Title, string Type, string Scale);
}
