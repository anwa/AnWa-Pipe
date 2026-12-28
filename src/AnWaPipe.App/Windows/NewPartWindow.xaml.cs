using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

using AnWaPipe.Core.Parts;

using AnWaSoft.Design.Wpf.Controls;

namespace AnWaPipe.Windows;

/// <summary>Gives the instructions for a language model and takes over its answer after a check.</summary>
public partial class NewPartWindow : ChromeWindow
{
    private LibraryFile? _file;

    public NewPartWindow() => InitializeComponent();

    /// <summary>Id of the part or device that was added.</summary>
    public string? Added { get; private set; }

    private static PartLibrary Library => ((App)Application.Current).ShopLibrary!;

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(LibraryPrompt.Create(Library, L.Language));
            Copied.Text = L.T("Copied to the clipboard.");
        }
        catch (ExternalException)
        {
            Copied.Text = L.T("Another program is using the clipboard. Try again.");
        }
    }

    private void OnAnswer(object sender, TextChangedEventArgs e)
    {
        _file = null;
        Result.Text = string.Empty;
        AddButton.IsEnabled = false;
        if (string.IsNullOrWhiteSpace(Answer.Text))
        {
            return;
        }

        try
        {
            _file = CatalogStore.Read(Answer.Text);
            IReadOnlyList<CheckedItem> items = LibraryCheck.Create(Library, _file);
            Result.Text = items.Count == 0 ? L.T("The file contains no parts or devices.") : string.Join(Environment.NewLine, items.SelectMany(LibraryCheck.Lines));
            AddButton.IsEnabled = items.Any(i => i.Error is null);
        }
        catch (JsonException exception)
        {
            Result.Text = L.F($"The answer is not complete or has an error. Send this message to the AI: {exception.Message}");
        }
        catch (PartDataException exception)
        {
            Result.Text = L.T(exception.Message);
        }
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (_file is not null && LibraryImport.Import(this, _file) is { } id)
        {
            Added = id;
            Close();
        }
    }
}
