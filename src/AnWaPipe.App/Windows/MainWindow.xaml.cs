using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Windows;

using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Settings;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;
using AnWaSoft.Design.Wpf.Theming;

using HelixToolkit.SharpDX;

namespace AnWaPipe.Windows;

/// <summary>Main window with the planning, the lists, the drawings and the library.</summary>
public partial class MainWindow : ChromeWindow
{
    private readonly ThemeService _themes;
    private readonly DefaultEffectsManager _effects = new();

    public MainWindow(ThemeService themes, PartLibrary library, PlanSession session)
    {
        _themes = themes;
        InitializeComponent();
        Subtitle = $"v{Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion}";

        Planning.View.Start(_effects);
        Library.View.Start(_effects);
        ApplyTheme(_themes.IsDark);
        _themes.EffectiveThemeChanged += OnEffectiveThemeChanged;

        Planning.Show(session);
        Purchase.Show(session);
        Drawings.Show(session);
        Library.Start(session);
        ShowParts(library);
    }

    /// <summary>Shows the parts, also again after their dimensions have changed.</summary>
    public void ShowParts(PartLibrary library) => Library.Show(library, ((App)Application.Current).Catalog.Devices);

    protected override void OnClosing(CancelEventArgs e)
    {
        // After a change of the language the plan stays open in the new main window.
        e.Cancel = ReferenceEquals(Application.Current.MainWindow, this) && !Planning.ConfirmDiscard();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        Planning.Stop();
        Purchase.Stop();
        Drawings.Stop();
        Library.Stop();
        _themes.EffectiveThemeChanged -= OnEffectiveThemeChanged;
        _effects.Dispose();
        base.OnClosed(e);
    }

    private void OnEffectiveThemeChanged(object? sender, bool dark) => ApplyTheme(dark);

    private void ApplyTheme(bool dark)
    {
        Planning.ApplyTheme(dark);
        Library.View.ApplyTheme(dark);
        UpdateThemeButton();
    }

    private void UpdateThemeButton()
    {
        ThemeIcon.Kind = ThemeService.IconFor(_themes.Preference);
        ThemeButton.ToolTip = _themes.Preference switch
        {
            ThemePreference.Light => L.T("Theme: light (click for dark)"),
            ThemePreference.Dark => L.T("Theme: dark (click for the theme of Windows)"),
            _ => _themes.IsDark ? L.T("Theme: like Windows, now dark (click for light)") : L.T("Theme: like Windows, now light (click for light)")
        };
    }

    private void OnTheme(object sender, RoutedEventArgs e)
    {
        var app = (App)Application.Current;
        try
        {
            app.Apply(app.Settings with { Theme = Enum.Parse<ThemeChoice>(ThemeService.Next(_themes.Preference).ToString()) });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(this, exception.Message, L.T("The settings could not be saved"), StatusKind.Error, L.T("OK"));
        }

        UpdateThemeButton();
    }

    private void OnAbout(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();

    /// <summary>Opens the manual that comes with the program in the browser.</summary>
    private void OnManual(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Manual", $"manual.{L.Language}.html")) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception exception) when (exception is Win32Exception or FileNotFoundException)
        {
            MessageDialog.Show(this, exception.Message, L.T("The manual could not be opened"), StatusKind.Error, L.T("OK"));
        }
    }

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        new SettingsWindow { Owner = this }.ShowDialog();
        UpdateThemeButton();
    }
}
