using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

using Microsoft.Win32;

namespace AnWaPipe.Windows;

/// <summary>The library of parts and devices: list with search, 3D view and data of the selected one.</summary>
public partial class LibraryView : UserControl
{
    private ListCollectionView? _view;
    private PlanSession? _session;

    public LibraryView() => InitializeComponent();

    public PartScene View => Scene;

    /// <summary>The plan that parts and devices are added to.</summary>
    public void Start(PlanSession session)
    {
        _session = session;
        session.Changed += ShowInProject;
    }

    public void Stop()
    {
        if (_session is not null)
        {
            _session.Changed -= ShowInProject;
        }
    }

    /// <summary>Shows parts and devices; filter and selection stay when the same ones come again with other dimensions.</summary>
    /// <param name="own">The devices of the user.</param>
    public void Show(PartLibrary library, IReadOnlyList<DeviceEntry> own)
    {
        string? selected = (Parts.SelectedItem as LibraryItem)?.Key;
        int category = Math.Max(0, Categories.SelectedIndex);
        _view = null;
        Categories.ItemsSource = new[] { new CategoryItem(null, L.T("All categories")), new CategoryItem(null, L.T("Devices"), true) }
            .Concat(library.Parts.Select(p => p.Data.Category).Distinct().Select(c => new CategoryItem(c, PartDetails.Category(c)))).ToList();
        Categories.SelectedIndex = category;

        LibraryItem[] items =
        [
            .. own.Select(d => Item(d, true)),
            .. DeviceLibrary.Shipped().Select(d => Item(d, false)),
            .. library.Parts.Select(p => new LibraryItem(p.Id, p, null, p.Name, PartDetails.PriceSummary(p), PartDetails.Category(p.Data.Category), Origin(library, p)))
        ];
        _view = new ListCollectionView(items) { Filter = item => Matches((LibraryItem)item) };
        _view.GroupDescriptions!.Add(new PropertyGroupDescription(nameof(LibraryItem.Category)));
        Parts.ItemsSource = _view;
        Select(selected);
        if (Parts.SelectedItem is null)
        {
            Parts.SelectedIndex = 0;
        }

        UpdateCount();
        ExportButton.IsEnabled = own.Count > 0 || library.Parts.Any(p => p.IsOwn);

        Problems.Visibility = library.Problems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (library.Problems.Count > 0)
        {
            ProblemText.Text = string.Join(Environment.NewLine, library.Problems.Select(p => $"{p.File}{(p.PartId is null ? string.Empty : $", {p.PartId}")}: {L.T(p.Message)}"));
        }
    }

    private static LibraryItem Item(DeviceEntry device, bool isOwn) => new(
        device.Id, null, device, device.Name.ToString(), device.Article?.Price is decimal price ? PartDetails.Price(price) : string.Empty, L.T("Devices"),
        isOwn ? device.Article?.Supplier is { Length: > 0 } supplier ? L.F($"{supplier}, own device") : L.T("own device") : device.IsConfirmed ? string.Empty : L.T("dimensions not confirmed"),
        isOwn);

    private void Select(string? key)
    {
        if (key is not null && _view!.Cast<LibraryItem>().FirstOrDefault(i => i.Key == key) is { } item)
        {
            Parts.SelectedItem = item;
            Parts.ScrollIntoView(item);
        }
    }

    private static string Origin(PartLibrary library, Part part) =>
        part.IsOwn ? library.Standard(part.Data.BasedOn!) == part ? L.F($"{part.Supplier}, used in plans") : part.Supplier
            : library.Standard(part.Id) is { } standard && standard != part ? L.F($"replaced by {standard.Id}") : string.Empty;

    private bool Matches(LibraryItem item) =>
        (Categories.SelectedItem is not CategoryItem chosen || (chosen.IsDevices ? item.Device is not null : chosen.Category is null || item.Part?.Data.Category == chosen.Category))
        && (item.Part is { } part ? PartDetails.Matches(part, Search.Text) : Matches(item.Device!, Search.Text));

    /// <summary>True when every word of the search is part of the name, the article number or the supplier.</summary>
    private static bool Matches(DeviceEntry device, string search)
    {
        string text = $"{device.Name.De} {device.Name.En} {device.Article?.Number} {device.Article?.Supplier}";
        return search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => text.Contains(word, StringComparison.CurrentCultureIgnoreCase));
    }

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

    private void UpdateCount() => Count.Text = _view!.Count switch
    {
        0 => L.T("Nothing matches the search."),
        1 => L.T("1 entry"),
        _ => L.F($"{_view.Count} entries")
    };

    private void OnPartSelected(object sender, SelectionChangedEventArgs e)
    {
        // The last part stays visible while a search finds nothing.
        if (Parts.SelectedItem is not LibraryItem item)
        {
            return;
        }

        ShowInProject();
        if (item.Part is { } part)
        {
            ShowPart(part);
        }
        else
        {
            ShowDevice(item.Device!, item.IsOwn);
        }

        Details.ScrollToTop();
    }

    private void ShowDevice(DeviceEntry device, bool isOwn)
    {
        PartName.Text = device.Name.ToString();
        PartInfo.Text = device.Id;
        EditButton.Visibility = DeleteButton.Visibility = isOwn ? Visibility.Visible : Visibility.Collapsed;
        CopyButton.Visibility = isOwn ? Visibility.Collapsed : Visibility.Visible;
        CopyButton.Content = L.T("Copy as own device");
        CopyButton.ToolTip = L.T("To enter your supplier and price");
        MeasureButton.Visibility = Visibility.Collapsed;
        IReadOnlyList<string> hints = device.Hints();
        UnconfirmedText.Text = string.Join(Environment.NewLine, hints);
        Unconfirmed.Visibility = hints.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        DeviceArticle? article = device.Article;
        ArticleCard.Visibility = article is null ? Visibility.Collapsed : Visibility.Visible;
        Articles.ItemsSource = article is null ? null : new[] { new ArticleRow(article.Number, string.Empty, article.Price is decimal price ? PartDetails.Price(price) : string.Empty, string.Empty) };
        PriceDate.Text = article?.Price is null ? L.F($"{article?.Supplier}, without a price: the device is not counted in the shopping list")
            : L.F($"Gross prices of {article.Supplier}, {article.PriceDate?.ToString("d", L.Culture)}, without shipping");
        ShopButton.Visibility = article?.Url is null ? Visibility.Collapsed : Visibility.Visible;

        Connections.ItemsSource = device.Ports.Select(p => $"{p.Name}: {PortTexts.Describe(p)}").ToList();
        ConnectionCard.Visibility = Connections.HasItems ? Visibility.Visible : Visibility.Collapsed;
        Sources.ItemsSource = device.Sources?.Select(s => $"{s.What}: {PartDetails.Source(s.Source)}{(s.Where is null ? string.Empty : $", {s.Where}")}").ToList();
        SourceCard.Visibility = Sources.HasItems ? Visibility.Visible : Visibility.Collapsed;
        Dimensions.ItemsSource = new[] { ("length", device.Size.X), ("width", device.Size.Y), ("height", device.Size.Z) }.Select(d => new DimensionRow(
            DimensionTexts.Name(d.Item1), DimensionTexts.Format(d.Item1, d.Item2), DimensionSource.DataSheet, device.IsConfirmed ? string.Empty : L.T("not confirmed"), device.IsConfirmed)).ToList();
        DimensionCard.Visibility = Visibility.Visible;
        Scene.Show(SceneBuilder.Create(device));
    }

    private void ShowPart(Part part)
    {
        CopyButton.Content = L.T("Copy as own part");
        CopyButton.ToolTip = L.T("For the same kind of part from another supplier");
        ArticleCard.Visibility = Visibility.Visible;
        SourceCard.Visibility = Visibility.Collapsed;
        UnconfirmedText.Text = L.T("A dimension that decides the cut length is not confirmed. Measure a sample before cutting pipes.");
        PartName.Text = part.Name;
        PartInfo.Text = part.Data.MaxPressureBar is double pressure ? L.F($"{part.Id} · up to {pressure} bar") : part.Id;
        EditButton.Visibility = DeleteButton.Visibility = part.IsOwn ? Visibility.Visible : Visibility.Collapsed;
        CopyButton.Visibility = part.IsOwn ? Visibility.Collapsed : Visibility.Visible;
        MeasureButton.Visibility = part.IsOwn ? Visibility.Collapsed : Visibility.Visible;
        ShopButton.Visibility = part.Data.Url is null ? Visibility.Collapsed : Visibility.Visible;
        Unconfirmed.Visibility = part.CutLengthIsUnconfirmed ? Visibility.Visible : Visibility.Collapsed;
        Articles.ItemsSource = PartDetails.Articles(part);
        PriceDate.Text = L.F($"Gross prices of {part.Supplier}, {part.PriceDate.ToString("d", L.Culture)}, without shipping");
        Connections.ItemsSource = PartDetails.Connections(part);
        ConnectionCard.Visibility = Connections.HasItems ? Visibility.Visible : Visibility.Collapsed;
        Dimensions.ItemsSource = PartDetails.Dimensions(part);
        DimensionCard.Visibility = Dimensions.HasItems ? Visibility.Visible : Visibility.Collapsed;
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

    /// <summary>How many pieces of the selected part or device wait in the project.</summary>
    private void ShowInProject()
    {
        int count = Parts.SelectedItem is LibraryItem item && _session is not null
            ? PlanExtras.Of(_session.Plan).Where(e => item.Part is { } part ? e.PartId == part.Id : e.Device?.Name == item.Name).Sum(e => e.Quantity) : 0;
        InProject.Text = count == 0 ? string.Empty : L.F($"In the project, not installed yet: {count}");
        InProject.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnAddToProject(object sender, RoutedEventArgs e)
    {
        if (Parts.SelectedItem is not LibraryItem item)
        {
            return;
        }

        if (item.Device is { } device)
        {
            Add(new ExtraItem(1, Device: device.ToDevice()));
        }
        else if (item.Part!.Data.Articles is [_])
        {
            Add(new ExtraItem(1, item.Part.Id));
        }
        else
        {
            // The part comes in several lengths or sizes.
            var menu = new ContextMenu { PlacementTarget = AddButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (Article article in item.Part.Data.Articles)
            {
                var choice = new MenuItem { Header = $"{PartDetails.Name(item.Part, article)} · {PartDetails.Price(article.Price)}" };
                choice.Click += (_, _) => Add(new ExtraItem(1, item.Part.Id, article.Number));
                menu.Items.Add(choice);
            }

            menu.IsOpen = true;
        }

        void Add(ExtraItem extra)
        {
            _session!.CancelProposal();
            _session.Try(() => PlanExtras.Add(_session.Plan, extra));
        }
    }

    private void OnNewPart(object sender, RoutedEventArgs e)
    {
        var window = new NewPartWindow { Owner = Window.GetWindow(this) };
        window.ShowDialog();
        ShowAdded(window.Added);
    }

    /// <summary>Selects a part or device that was just added, also when the filter hides it.</summary>
    private void ShowAdded(string? id)
    {
        if (id is null)
        {
            return;
        }

        Search.Text = string.Empty;
        Categories.SelectedIndex = 0;
        Select(id);
    }

    private void OnMeasure(object sender, RoutedEventArgs e)
    {
        if (Parts.SelectedItem is LibraryItem { Part: Part part })
        {
            new MeasureWindow(part) { Owner = Window.GetWindow(this) }.ShowDialog();
        }
    }

    private void OnUpdatePrices(object sender, RoutedEventArgs e) => new PricesWindow { Owner = Window.GetWindow(this) }.ShowDialog();

    private void OnCopy(object sender, RoutedEventArgs e) => Edit();

    private void OnEdit(object sender, RoutedEventArgs e) => Edit();

    private void Edit()
    {
        if (Parts.SelectedItem is LibraryItem { Part: Part part })
        {
            var window = new PartWindow(part) { Owner = Window.GetWindow(this) };
            window.ShowDialog();
            Select(window.SavedId);
        }
        else if (Parts.SelectedItem is LibraryItem { Device: { } device } item)
        {
            var window = new DeviceWindow(item.IsOwn ? device : device with { Id = string.Empty }) { Owner = Window.GetWindow(this) };
            window.ShowDialog();
            Select(window.SavedId);
        }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (Parts.SelectedItem is LibraryItem { IsOwn: true, Device: { } device })
        {
            if (MessageDialog.Confirm(Window.GetWindow(this), L.T("Plans that contain this device keep it."), L.F($"Delete {device.Name}?"), L.T("Delete"), L.T("Cancel"), StatusKind.Warning))
            {
                LibraryImport.Save(Window.GetWindow(this), ((App)Application.Current).Catalog.RemoveDevice(device.Id));
            }

            return;
        }

        if (Parts.SelectedItem is LibraryItem { Part: { IsOwn: true } part }
            && MessageDialog.Confirm(Window.GetWindow(this), L.T("Plans that contain this part will report it as unknown."), L.F($"Delete {part.Name}?"), L.T("Delete"), L.T("Cancel"), StatusKind.Warning))
        {
            var app = (App)Application.Current;
            LibraryImport.Save(Window.GetWindow(this), app.Catalog.Remove(part.Id));
        }
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = $"{L.T("Parts of AnWa-Pipe")} (*.json)|*.json", DefaultExt = ".json", FileName = L.T("Own library") };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        try
        {
            // With the prices that are shown, also when they were updated since the part was entered.
            var app = (App)Application.Current;
            CatalogStore.WriteLibrary(dialog.FileName, new LibraryFile([.. app.ShopLibrary!.Parts.Where(p => p.IsOwn).Select(p => p.Data with { PriceDate = p.PriceDate })], app.Catalog.Devices));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The own parts could not be saved"), StatusKind.Error, L.T("OK"));
        }
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = $"{L.T("Parts of AnWa-Pipe")} (*.json)|*.json" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        try
        {
            ShowAdded(LibraryImport.Import(Window.GetWindow(this), CatalogStore.Read(File.ReadAllText(dialog.FileName))));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or PartDataException)
        {
            MessageDialog.Show(Window.GetWindow(this), L.T(exception.Message), L.T("The parts could not be read"), StatusKind.Error, L.T("OK"));
        }
    }

    private void OnOpenShop(object sender, RoutedEventArgs e)
    {
        string? address = (Parts.SelectedItem as LibraryItem) is { } item ? item.Part?.Data.Url ?? item.Device?.Article?.Url : null;
        if (address is null)
        {
            return;
        }

        try
        {
            // The library accepts https addresses only.
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception exception)
        {
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The page could not be opened"), StatusKind.Error, L.T("OK"));
        }
    }

    private sealed record CategoryItem(PartCategory? Category, string Text, bool IsDevices = false);

    /// <summary>A part or a device of the list.</summary>
    private sealed record LibraryItem(string Key, Part? Part, DeviceEntry? Device, string Name, string Price, string Category, string Origin, bool IsOwn = false);
}
