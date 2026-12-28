using System.Reflection;
using System.Windows;

using AnWaPipe.Core.Parts;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Theming;

using HelixToolkit.SharpDX;

namespace AnWaPipe.Windows;

/// <summary>Main window with the parts library and the example pipe run.</summary>
public partial class MainWindow : ChromeWindow
{
    private readonly ThemeService _themes;
    private readonly DefaultEffectsManager _effects = new();

    public MainWindow(ThemeService themes, PartLibrary library)
    {
        _themes = themes;
        InitializeComponent();
        Subtitle = $"v{Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion}";

        Library.View.Start(_effects);
        Example.View.Start(_effects);
        ApplyTheme(_themes.IsDark);
        _themes.EffectiveThemeChanged += OnEffectiveThemeChanged;

        Library.Show(library);
        try
        {
            Example.Show(library);
        }
        catch (Exception exception) when (exception is KeyNotFoundException or IOException)
        {
            // The library page reports the missing or damaged part.
            ExamplePage.IsEnabled = false;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        Example.Stop();
        _themes.EffectiveThemeChanged -= OnEffectiveThemeChanged;
        _effects.Dispose();
        base.OnClosed(e);
    }

    private void OnEffectiveThemeChanged(object? sender, bool dark) => ApplyTheme(dark);

    private void ApplyTheme(bool dark)
    {
        Library.View.ApplyTheme(dark);
        Example.View.ApplyTheme(dark);
    }

    private void OnSettings(object sender, RoutedEventArgs e) => new SettingsWindow { Owner = this }.ShowDialog();
}
