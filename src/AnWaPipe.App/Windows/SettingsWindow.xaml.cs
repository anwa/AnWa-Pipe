using System.Windows;

using AnWaPipe.Core.Settings;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

namespace AnWaPipe.Windows;

/// <summary>Language and theme.</summary>
public partial class SettingsWindow : ChromeWindow
{
    public SettingsWindow()
    {
        InitializeComponent();

        // Languages are named in their own language, so that everybody finds the way back.
        LanguageBox.ItemsSource = new Dictionary<string, string> { [L.German] = "Deutsch", [L.English] = "English" };
        ThemeBox.ItemsSource = new Dictionary<ThemeChoice, string>
        {
            [ThemeChoice.System] = L.T("Like Windows"),
            [ThemeChoice.Light] = L.T("Light"),
            [ThemeChoice.Dark] = L.T("Dark")
        };
        AppSettings settings = ((App)Application.Current).Settings;
        LanguageBox.SelectedValue = settings.Language;
        ThemeBox.SelectedValue = settings.Theme;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        AppSettings settings = ((App)Application.Current).Settings with { Language = (string)LanguageBox.SelectedValue, Theme = (ThemeChoice)ThemeBox.SelectedValue };

        // Closed first: a new language replaces the main window that owns this dialog.
        Close();
        try
        {
            ((App)Application.Current).Apply(settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(Application.Current.MainWindow, exception.Message, L.T("The settings could not be saved"), StatusKind.Error, L.T("OK"));
        }
    }
}
