using System.Diagnostics.CodeAnalysis;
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
    private CatalogStore _catalogStore = new(SettingsStore.DefaultFolder);
    private PartLibrary? _shipped;
    private PartLibrary? _library;
    private PlanSession? _session;

    public AppSettings Settings { get; private set; } = new();

    /// <summary>Folder of the preferences, own parts, prices and measured dimensions.</summary>
    public string DataFolder { get; private set; } = SettingsStore.DefaultFolder;

    /// <summary>All parts with the dimensions of their suppliers, without what the user has measured.</summary>
    public PartLibrary? ShopLibrary { get; private set; }

    public UserCatalog Catalog { get; private set; } = UserCatalog.Empty;

    /// <summary>The shipped part that an own part was copied from.</summary>
    public Part? Original(Part part) => part.Data.BasedOn is { } id ? _shipped!.Parts.FirstOrDefault(p => p.Id == id) : null;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string folder = Program.SettingsFolder(e.Args);
        DataFolder = folder;
        _store = new SettingsStore(folder);
        _catalogStore = new CatalogStore(folder);
        Settings = _store.Load();
        L.SetLanguage(Settings.Language);
        _themes.Apply(Enum.Parse<ThemePreference>(Settings.Theme.ToString()));
        _shipped = PartLibrary.Load(PartLibrary.DefaultFolder);
        List<PartProblem> problems = [];
        Catalog = _catalogStore.Load(problems);
        Combine();
        _session = new PlanSession(_library, Settings.Flow ?? new FlowSettings());
        ShowMainWindow(atStart: true);
        if (problems.Count > 0)
        {
            string text = $"{L.T("The data of the shop apply. A damaged file is only replaced when you enter new data.")}{Environment.NewLine}{string.Join(Environment.NewLine, problems.Select(p => $"{p.File}: {p.Message}"))}";
            MessageDialog.Show(MainWindow, text, L.T("Your own parts, prices or measured dimensions could not be read"), StatusKind.Error, L.T("OK"));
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

    /// <summary>Saves own parts, devices, prices and measured dimensions, as far as they changed, and calculates everything with them.</summary>
    /// <exception cref="IOException">They could not be saved.</exception>
    public void Update(UserCatalog catalog)
    {
        if (!ReferenceEquals(catalog.Parts, Catalog.Parts))
        {
            _catalogStore.Save(catalog.Parts);
        }

        if (!ReferenceEquals(catalog.Devices, Catalog.Devices))
        {
            _catalogStore.Save(catalog.Devices);
        }

        if (!ReferenceEquals(catalog.Prices, Catalog.Prices))
        {
            _catalogStore.Save(catalog.Prices);
        }

        if (!ReferenceEquals(catalog.Measurements, Catalog.Measurements))
        {
            _catalogStore.Save(catalog.Measurements);
        }

        Catalog = catalog;
        Combine();
        _session!.Use(_library);
        ((MainWindow)MainWindow).ShowParts(_library);
    }

    [MemberNotNull(nameof(_library))]
    private void Combine()
    {
        ShopLibrary = _shipped!.With(Catalog.Parts).With(Catalog.Prices);
        _library = ShopLibrary.With(Catalog.Measurements);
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
