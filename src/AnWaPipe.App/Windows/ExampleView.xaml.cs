using System.Windows;
using System.Windows.Controls;

using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.SolidCraft;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

namespace AnWaPipe.Windows;

/// <summary>The example pipe run in 3D with its parts list and the drawing export.</summary>
public partial class ExampleView : UserControl
{
    private readonly SolidCraftCli _cli = new(SolidCraftCli.DefaultExecutable);
    private readonly CancellationTokenSource _closing = new();
    private PipeAssembly? _assembly;

    public ExampleView() => InitializeComponent();

    public PartScene View => Scene;

    public void Show(PartLibrary library)
    {
        _assembly = ProofAssembly.Create(library);
        Scene.Show(SceneBuilder.Create(_assembly));
        Parts.ItemsSource = PartsList.Create(_assembly);
        Unconfirmed.Visibility = _assembly.Fittings.Any(f => f.Fitting.CutLengthIsUnconfirmed) ? Visibility.Visible : Visibility.Collapsed;
        if (!_cli.IsAvailable)
        {
            DrawingButton.IsEnabled = false;
            StatusText.Text = L.T("SolidCraft is not installed. The drawing needs it.");
        }
    }

    /// <summary>Stops a running export when the window closes.</summary>
    public void Stop() => _closing.Cancel();

    private async void OnCreateDrawing(object sender, RoutedEventArgs e)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AnWa-Pipe");
        DrawingButton.IsEnabled = false;
        Progress.Visibility = Visibility.Visible;
        StatusText.Text = L.T("Creating the drawing …");
        try
        {
            ExportResult result = await new SolidCraftExporter(_cli).ExportAsync(_assembly!, L.T("Example pipe run"), folder, "example", _closing.Token);
            StatusText.Text = L.F($"Drawing saved: {result.Drawing}");
        }
        catch (OperationCanceledException)
        {
            // The window was closed.
        }
        catch (Exception exception) when (exception is SolidCraftException or IOException or UnauthorizedAccessException)
        {
            StatusText.Text = string.Empty;
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The drawing could not be created"), StatusKind.Error, L.T("OK"));
        }
        finally
        {
            Progress.Visibility = Visibility.Hidden;
            DrawingButton.IsEnabled = true;
        }
    }
}
