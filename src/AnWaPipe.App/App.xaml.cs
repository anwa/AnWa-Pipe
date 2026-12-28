using System.Windows;

using AnWaPipe.Windows;

using AnWaSoft.Design.Wpf.Theming;

namespace AnWaPipe;

public partial class App : Application
{
    private ThemeService? _themes;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // German is the default. The language setting follows with milestone M2; until then: AnWa-Pipe.exe --language en
        int option = Array.IndexOf(e.Args, "--language");
        L.SetLanguage(option >= 0 && option + 1 < e.Args.Length ? e.Args[option + 1] : L.German);

        _themes = new ThemeService();
        _themes.Apply(ThemePreference.System);
        MainWindow = new MainWindow(_themes);
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _themes?.Dispose();
        base.OnExit(e);
    }
}
