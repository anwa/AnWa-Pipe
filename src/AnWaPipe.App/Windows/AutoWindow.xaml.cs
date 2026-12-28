using System.Windows;
using System.Windows.Controls;

using AnWaPipe.Core.Automation;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.Settings;

using AnWaSoft.Design.Wpf.Controls;

using HelixToolkit.SharpDX;

namespace AnWaPipe.Windows;

/// <summary>Lays all pipes in several ways and lets the user compare them and choose one.</summary>
public partial class AutoWindow : ChromeWindow
{
    private readonly PlanSession _session;
    private readonly DefaultEffectsManager _effects = new();
    private CancellationTokenSource? _running;
    private bool _shown;

    public AutoWindow(PlanSession session, bool dark)
    {
        _session = session;
        InitializeComponent();
        Scene.Start(_effects);
        Scene.ApplyTheme(dark);
        Loaded += (_, _) => Calculate();
        Closed += (_, _) =>
        {
            _running?.Cancel();
            _effects.Dispose();
        };
    }

    /// <summary>The plan that the user has chosen.</summary>
    public RoomPlan? Chosen { get; private set; }

    private async void Calculate()
    {
        _running?.Cancel();
        using var running = new CancellationTokenSource();
        _running = running;
        Variants.ItemsSource = null;
        Accept.IsEnabled = false;
        Problem.Visibility = Visibility.Collapsed;
        Progress.Value = 0;
        Progress.Visibility = Visibility.Visible;
        var progress = new Progress<double>(value =>
        {
            if (_running == running)
            {
                Progress.Value = value;
            }
        });

        RoomPlan plan = _session.Plan;
        AppSettings settings = ((App)Application.Current).Settings;
        CuttingSettings cutting = settings.Cutting ?? new CuttingSettings();
        PurchaseOptions purchase = settings.Purchase ?? new PurchaseOptions();
        FlowSettings flow = _session.FlowSettings;
        var options = new AutoOptions(Keep.IsChecked == true, ShutOffs.IsChecked == true, Bypass.IsChecked == true);
        try
        {
            List<PlanVariant> variants = await Task.Run(() =>
            {
                List<PlanVariant> all = [.. PlanVariants.Create(plan, _session.Library, options, cutting, purchase, flow, progress, running.Token)];
                if (plan.Routes.Count > 0)
                {
                    all.Add(new PlanVariant(plan, PlanFigures.Create(plan, _session.Library, cutting, purchase, flow), [], []));
                }

                return all;
            }, running.Token);
            if (_running == running)
            {
                Variants.ItemsSource = variants.Select(v => new Row(v, v.Name, v.Figures.ToText(), PlanVariants.Reason(v, variants[0]))).ToList();
                Variants.SelectedIndex = 0;
            }
        }
        catch (OperationCanceledException)
        {
            // Another option was chosen or the window was closed.
        }
        catch (PlanException exception) when (_running == running)
        {
            ProblemText.Text = exception.Message;
            Problem.Visibility = Visibility.Visible;
            ShowPlan(plan);
        }
        finally
        {
            if (_running == running)
            {
                _running = null;
                Progress.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void OnOption(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            Calculate();
        }
    }

    private void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        if (Variants.SelectedItem is Row row)
        {
            Accept.IsEnabled = !ReferenceEquals(row.Variant.Plan, _session.Plan);
            ShowPlan(row.Variant.Plan);
        }
    }

    private void ShowPlan(RoomPlan plan)
    {
        var preview = new PlanSession(_session.Library, _session.FlowSettings);
        preview.Open(plan, null);
        try
        {
            Scene.Show(SceneBuilder.Create(preview), _shown);
            _shown = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ProblemText.Text = exception.Message;
            Problem.Visibility = Visibility.Visible;
        }
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        Chosen = ((Row)Variants.SelectedItem).Variant.Plan;
        DialogResult = true;
    }

    private sealed record Row(PlanVariant Variant, string Name, string Figures, string Reason);
}
