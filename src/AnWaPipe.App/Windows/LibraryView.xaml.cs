using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

using AnWaPipe.Core.Parts;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

namespace AnWaPipe.Windows;

/// <summary>The parts library: list with search, 3D view and data of the selected part.</summary>
public partial class LibraryView : UserControl
{
    private ListCollectionView? _view;

    public LibraryView() => InitializeComponent();

    public PartScene View => Scene;

    /// <summary>Shows the parts; filter and selection stay when the same parts come again with other dimensions.</summary>
    public void Show(PartLibrary library)
    {
        string? selected = (Parts.SelectedItem as PartItem)?.Part.Id;
        int category = Math.Max(0, Categories.SelectedIndex);
        _view = null;
        Categories.ItemsSource = new[] { new CategoryItem(null, L.T("All categories")) }
            .Concat(library.Parts.Select(p => p.Data.Category).Distinct().Select(c => new CategoryItem(c, PartDetails.Category(c)))).ToList();
        Categories.SelectedIndex = category;

        _view = new ListCollectionView(library.Parts.Select(p => new PartItem(p, p.Name, PartDetails.PriceSummary(p), PartDetails.Category(p.Data.Category))).ToList())
        {
            Filter = item => Matches((PartItem)item)
        };
        _view.GroupDescriptions!.Add(new PropertyGroupDescription(nameof(PartItem.Category)));
        Parts.ItemsSource = _view;
        Parts.SelectedItem = _view.Cast<PartItem>().FirstOrDefault(p => p.Part.Id == selected) ?? _view.Cast<PartItem>().FirstOrDefault();
        UpdateCount();

        Problems.Visibility = library.Problems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (library.Problems.Count > 0)
        {
            ProblemText.Text = string.Join(Environment.NewLine, library.Problems.Select(p => $"{p.File}{(p.PartId is null ? string.Empty : $", {p.PartId}")}: {p.Message}"));
        }
    }

    private bool Matches(PartItem item) =>
        (Categories.SelectedItem is not CategoryItem { Category: PartCategory category } || item.Part.Data.Category == category)
        && PartDetails.Matches(item.Part, Search.Text);

    private void OnFilterChanged(object sender, RoutedEventArgs e)
    {
        if (_view is null)
        {
            return;
        }

        _view.Refresh();
        if (Parts.SelectedItem is null && !_view.IsEmpty)
        {
            Parts.SelectedIndex = 0;
        }

        UpdateCount();
    }

    private void UpdateCount() => Count.Text = _view!.Count == 0 ? L.T("No part matches the search.") : L.F($"{_view.Count} parts");

    private void OnPartSelected(object sender, SelectionChangedEventArgs e)
    {
        // The last part stays visible while a search finds nothing.
        if (Parts.SelectedItem is not PartItem { Part: Part part })
        {
            return;
        }

        PartName.Text = part.Name;
        PartInfo.Text = part.Data.MaxPressureBar is double pressure ? L.F($"{part.Id} · up to {pressure} bar") : part.Id;
        Unconfirmed.Visibility = part.CutLengthIsUnconfirmed ? Visibility.Visible : Visibility.Collapsed;
        Articles.ItemsSource = PartDetails.Articles(part);
        PriceDate.Text = L.F($"Gross prices of {part.Supplier}, {part.PriceDate.ToString("d", L.Culture)}, without shipping");
        Connections.ItemsSource = PartDetails.Connections(part);
        ConnectionCard.Visibility = Connections.HasItems ? Visibility.Visible : Visibility.Collapsed;
        Dimensions.ItemsSource = PartDetails.Dimensions(part);
        DimensionCard.Visibility = Dimensions.HasItems ? Visibility.Visible : Visibility.Collapsed;
        Details.ScrollToTop();
        try
        {
            Scene.Show(SceneBuilder.Create(part));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Scene.Show(new SceneContent([], default, 0));
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The 3D model could not be read"), StatusKind.Error, L.T("OK"));
        }
    }

    private void OnMeasure(object sender, RoutedEventArgs e)
    {
        if (Parts.SelectedItem is PartItem { Part: Part part })
        {
            new MeasureWindow(part) { Owner = Window.GetWindow(this) }.ShowDialog();
        }
    }

    private void OnOpenShop(object sender, RoutedEventArgs e)
    {
        if (Parts.SelectedItem is not PartItem { Part: Part part })
        {
            return;
        }

        try
        {
            // The library accepts https addresses only.
            Process.Start(new ProcessStartInfo(part.Data.Url) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception exception)
        {
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The page could not be opened"), StatusKind.Error, L.T("OK"));
        }
    }

    private sealed record CategoryItem(PartCategory? Category, string Text);

    private sealed record PartItem(Part Part, string Name, string Price, string Category);
}
