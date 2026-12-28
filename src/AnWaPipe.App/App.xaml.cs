using System.Windows;

using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Settings;
using AnWaPipe.Windows;

using AnWaSoft.Design.Wpf.Theming;

namespace AnWaPipe;

public partial class App : Application
{
    private readonly ThemeService _themes = new();
    private SettingsStore _store = new(SettingsStore.DefaultFolder);
    private PartLibrary? _library;
    private PlanSession? _session;

    public AppSettings Settings { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // For trials: AnWa-Pipe.exe --settings <folder> keeps the preferences of the user untouched.
        int option = Array.IndexOf(e.Args, "--settings");
        if (option >= 0 && option + 1 < e.Args.Length)
        {
            _store = new SettingsStore(e.Args[option + 1]);
        }

        Settings = _store.Load();
        L.SetLanguage(Settings.Language);
        _themes.Apply(Enum.Parse<ThemePreference>(Settings.Theme.ToString()));
        _library = PartLibrary.Load(PartLibrary.DefaultFolder);
        _session = new PlanSession(_library);
        ShowMainWindow(atStart: true);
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
