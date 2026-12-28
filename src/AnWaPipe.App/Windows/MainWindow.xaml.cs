using System.Reflection;
using System.Windows;
using System.Windows.Media.Media3D;

using AnWaPipe.Core.Planning;
using AnWaPipe.Core.SolidCraft;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;
using AnWaSoft.Design.Wpf.Theming;

using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;

namespace AnWaPipe.Windows;

/// <summary>Main window of the technical proof: pipe run in 3D, parts list and drawing export.</summary>
public partial class MainWindow : ChromeWindow
{
    private readonly ThemeService _themes;
    private readonly PipeAssembly _assembly = ProofAssembly.Create();
    private readonly SolidCraftCli _cli = new(SolidCraftCli.DefaultExecutable);
    private readonly CancellationTokenSource _closing = new();

    public MainWindow(ThemeService themes)
    {
        _themes = themes;
        InitializeComponent();
        Subtitle = $"v{Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion} · {L.T("Technical proof")}";
        ThemeIcon.Kind = ThemeService.IconFor(_themes.Preference);

        Viewport.EffectsManager = new DefaultEffectsManager();
        ApplyBackground();
        _themes.EffectiveThemeChanged += OnEffectiveThemeChanged;
        foreach (Element3D element in SceneBuilder.Create(_assembly))
        {
            Scene.Children.Add(element);
        }

        Viewport.Loaded += (_, _) => FitView(0);
        Parts.ItemsSource = PartsList.Create(_assembly);
        Unconfirmed.ItemsSource = _assembly.Fittings.Select(f => f.Fitting).Distinct()
            .SelectMany(f => f.Unconfirmed.Select(u => $"{L.T(f.Name)}: {L.T(u.Name)} {u.Value.ToString("0.#", L.Culture)} mm")).ToList();
        if (!_cli.IsAvailable)
        {
            DrawingButton.IsEnabled = false;
            StatusText.Text = L.T("SolidCraft is not installed. The drawing needs it.");
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closing.Cancel();
        _themes.EffectiveThemeChanged -= OnEffectiveThemeChanged;
        Viewport.EffectsManager?.Dispose();
        base.OnClosed(e);
    }

    private void OnEffectiveThemeChanged(object? sender, bool dark) => ApplyBackground();

    // The parts are nearly black, so the dark theme needs a lighter background than its panels.
    private void ApplyBackground() =>
        Viewport.BackgroundColor = _themes.IsDark
            ? System.Windows.Media.Color.FromRgb(0x6B, 0x72, 0x80)
            : ((System.Windows.Media.SolidColorBrush)FindResource("AnWaSoft.Brush.PanelBackground")).Color;

    private void OnFitView(object sender, RoutedEventArgs e) => FitView(300);

    /// <summary>
    /// Shows the whole plan from the current direction. ZoomExtents of the 3D view is not used, because it gave a
    /// wrong distance directly after the window was loaded.
    /// </summary>
    private void FitView(double milliseconds)
    {
        if (Viewport.Camera is not HelixToolkit.Wpf.SharpDX.PerspectiveCamera camera || Viewport.ActualHeight <= 0)
        {
            return;
        }

        (Point3D centre, double radius) = SceneBuilder.BoundingSphere(_assembly);
        double narrowSide = Math.Min(1, Viewport.ActualHeight / Viewport.ActualWidth) * Math.Tan(double.DegreesToRadians(camera.FieldOfView / 2));
        Vector3D direction = camera.LookDirection;
        direction.Normalize();
        direction *= radius / Math.Sin(Math.Atan(narrowSide));
        camera.AnimateTo(centre - direction, direction, new Vector3D(0, 0, 1), milliseconds);
    }

    private void OnChangeTheme(object sender, RoutedEventArgs e)
    {
        _themes.Apply(ThemeService.Next(_themes.Preference));
        ThemeIcon.Kind = ThemeService.IconFor(_themes.Preference);
    }

    private async void OnCreateDrawing(object sender, RoutedEventArgs e)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AnWa-Pipe");
        DrawingButton.IsEnabled = false;
        Progress.Visibility = Visibility.Visible;
        StatusText.Text = L.T("Creating the drawing …");
        try
        {
            ExportResult result = await new SolidCraftExporter(_cli).ExportAsync(_assembly, L.T("Technical proof"), folder, "technical-proof", _closing.Token);
            StatusText.Text = L.F($"Drawing saved: {result.Drawing}");
        }
        catch (OperationCanceledException)
        {
            // The window was closed.
        }
        catch (Exception exception) when (exception is SolidCraftException or IOException or UnauthorizedAccessException)
        {
            StatusText.Text = string.Empty;
            MessageDialog.Show(this, exception.Message, L.T("The drawing could not be created"), StatusKind.Error, L.T("OK"));
        }
        finally
        {
            Progress.Visibility = Visibility.Hidden;
            DrawingButton.IsEnabled = true;
        }
    }
}
