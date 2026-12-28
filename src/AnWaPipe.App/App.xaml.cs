using System.Text.Json;
using System.Windows;

using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Settings;
using AnWaPipe.Windows;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;
using AnWaSoft.Design.Wpf.Theming;

namespace AnWaPipe;

public partial class App : Application
{
    private readonly ThemeService _themes = new();
    private SettingsStore _store = new(SettingsStore.DefaultFolder);
    private MeasurementStore _measurementStore = new(SettingsStore.DefaultFolder);
    private PartLibrary? _library;
    private PlanSession? _session;

    public AppSettings Settings { get; private set; } = new();

    /// <summary>The parts with the dimensions of the shop.</summary>
    public PartLibrary? ShopLibrary { get; private set; }

    public Measurements Measurements { get; private set; } = Measurements.None;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // For trials: AnWa-Pipe.exe --settings <folder> keeps the preferences of the user untouched.
        int option = Array.IndexOf(e.Args, "--settings");
        if (option >= 0 && option + 1 < e.Args.Length)
        {
            _store = new SettingsStore(e.Args[option + 1]);
            _measurementStore = new MeasurementStore(e.Args[option + 1]);
        }

        Settings = _store.Load();
        L.SetLanguage(Settings.Language);
        _themes.Apply(Enum.Parse<ThemePreference>(Settings.Theme.ToString()));
        ShopLibrary = PartLibrary.Load(PartLibrary.DefaultFolder);
        string? problem = LoadMeasurements();
        _library = ShopLibrary.With(Measurements);
        _session = new PlanSession(_library, Settings.Flow ?? new FlowSettings());
        ShowMainWindow(atStart: true);
        if (problem is not null)
        {
            MessageDialog.Show(MainWindow, problem, L.T("The measured dimensions could not be read"), StatusKind.Error, L.T("OK"));
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _themes.Dispose();
        base.OnExit(e);
    }

    /// <summary>Applies and saves new preferences. A new language needs a new main window.</summary>
    /// <exception cref="IOException">The preferences could not be saved; they are applied nevertheless.</exception>
    public void Apply(AppSettings settings)
    {
        bool language = settings.Language != Settings.Language;
        Settings = settings;
        _themes.Apply(Enum.Parse<ThemePreference>(settings.Theme.ToString()));
        if (language)
        {
            L.SetLanguage(settings.Language);
            Window old = MainWindow;
            ShowMainWindow();
            old.Close();
        }

        _store.Save(settings);
    }

    /// <summary>Saves the measured dimensions of a part and calculates everything with them.</summary>
    /// <exception cref="IOException">They could not be saved; nothing has changed.</exception>
    public void Measure(string partId, IReadOnlyDictionary<string, double> measured)
    {
        Measurements measurements = Measurements.Set(partId, measured);
        _measurementStore.Save(measurements);
        Measurements = measurements;
        _library = ShopLibrary!.With(measurements);
        _session!.Use(_library);
        ((MainWindow)MainWindow).ShowParts(_library);
    }

    private string? LoadMeasurements()
    {
        try
        {
            Measurements = _measurementStore.Load();
            return null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return $"{L.T("The dimensions of the shop apply. The file is only replaced when you enter new measurements.")}{Environment.NewLine}{exception.Message}";
        }
    }

    private static void OnFirstRendered(object? sender, EventArgs e)
    {
        var window = (Window)sender!;
        window.ContentRendered -= OnFirstRendered;
        window.Activate();
        window.Topmost = false;
    }

    private void ShowMainWindow(bool atStart = false)
    {
        // The application ends with its main window, so the new one is set before the old one closes.
        MainWindow = new MainWindow(_themes, _library!, _session!);
        if (atStart)
        {
            // The window brings itself to the front once, also when another process (for example the setup) started it.
            MainWindow.Topmost = true;
            MainWindow.ContentRendered += OnFirstRendered;
        }

        MainWindow.Show();
    }
}
