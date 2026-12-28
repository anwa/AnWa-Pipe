using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

using AnWaSoft.Design.Wpf.Controls;

namespace AnWaPipe.Windows;

/// <summary>Version, runtime, folders and project page, also as text for a problem report.</summary>
public partial class AboutWindow : ChromeWindow
{
    private const string ProjectPage = "https://github.com/anwa/AnWa-Pipe";

    private readonly Dictionary<string, string> _sections;

    public AboutWindow()
    {
        InitializeComponent();

        // An image alone would show the smallest picture of the icon.
        Symbol.Source = BitmapDecoder.Create(new Uri("pack://application:,,,/Resources/AppIcon.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth);

        Assembly app = typeof(AboutWindow).Assembly;
        Heading.Text = $"AnWa-Pipe {app.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion}";
        Rights.Text = $"{app.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright} · {L.T("MIT License")}";
        _sections = new Dictionary<string, string>
        {
            [L.T("Build")] = Info("BuildDate") + (Info("SourceCommit") is { Length: > 0 } commit ? $" · Commit {commit}" : ""),
            [L.T("Runtime")] = Lines(RuntimeInformation.FrameworkDescription, $"MaterialDesignThemes {typeof(MaterialDesignThemes.Wpf.PackIcon).Assembly.GetName().Version?.ToString(3)}",
                $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})"),
            [L.T("Installation")] = AppContext.BaseDirectory.TrimEnd('\\'),
            [L.T("Data")] = Lines(((App)Application.Current).DataFolder, L.T("Settings, own parts, prices and measured dimensions")),
            [L.T("Project")] = Lines(L.F($"Author: {app.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company}"), ProjectPage)
        };
        Sections.ItemsSource = _sections;

        string Info(string key) => app.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value ?? "";
    }

    private static string Lines(params string[] lines) => string.Join(Environment.NewLine, lines);

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(Lines([Heading.Text, "", .. _sections.Select(s => Lines(s.Key, s.Value, "")), Rights.Text]));
            Copied.Text = L.T("Copied to the clipboard.");
        }
        catch (ExternalException)
        {
            Copied.Text = L.T("Another program is using the clipboard. Try again.");
        }
    }
}
