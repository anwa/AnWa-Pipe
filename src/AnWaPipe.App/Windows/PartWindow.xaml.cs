using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

using AnWaPipe.Core.Parts;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

using MaterialDesignThemes.Wpf;

namespace AnWaPipe.Windows;

/// <summary>Creates an own part as a copy of a library part, or changes one.</summary>
public partial class PartWindow : ChromeWindow
{
    private readonly Part _part;
    private readonly Part _original;
    private readonly bool _isPriced;
    private readonly List<ArticleFields> _articles = [];
    private readonly Dictionary<string, (TextBox Value, ComboBox Source)> _dimensions = [];

    /// <param name="part">The own part to change, or the part to copy.</param>
    public PartWindow(Part part)
    {
        InitializeComponent();
        var app = (App)Application.Current;
        _part = app.ShopLibrary![part.Id];
        _original = _part.IsOwn ? app.ShopLibrary[_part.Data.BasedOn!] : _part;
        _isPriced = _part.IsOwn;

        Origin.Text = _part.IsOwn
            ? L.F($"Based on {_original.Name}, {_original.Id}. The part keeps its type and its connections.")
            : L.F($"Copy of {_original.Name}, {_original.Id}. Enter the data of your part; it keeps the type and the connections.");
        PartName.Text = _part.Name;
        Supplier.Text = _part.IsOwn ? _part.Supplier : string.Empty;
        Link.Text = _part.IsOwn ? _part.Data.Url : string.Empty;
        PartColors.ItemsSource = new Dictionary<PartColor, string>
        {
            [PartColor.Black] = L.T("Black"),
            [PartColor.Grey] = L.T("Grey"),
            [PartColor.Transparent] = L.T("Transparent")
        };
        PartColors.SelectedValue = _part.Data.Color;
        StandardText.Text = L.F($"Use this part in all plans instead of {_original.Name}");
        Standard.IsChecked = _part.Data.IsStandard;

        foreach (Article article in _part.IsOwn || HasSize ? _part.Data.Articles : _part.Data.Articles.Take(1))
        {
            Add(_part.IsOwn ? article : article with { Number = string.Empty });
        }

        AddArticle.Visibility = HasSize ? Visibility.Visible : Visibility.Collapsed;
        ShowDimensions();
    }

    private bool HasSize => IsLength || _original.Data.Articles[0].VolumeMl is not null;

    private bool IsLength => _original.Data.Articles[0].LengthMm is not null;

    private void OnAddArticle(object sender, RoutedEventArgs e) => Add(null);

    private void Add(Article? article)
    {
        var row = new Grid();
        double? size = IsLength ? article?.LengthMm / 1000 : article?.VolumeMl;
        var fields = new ArticleFields(
            row,
            Field(0, L.T("Article number"), article?.Number, 3),
            HasSize ? Field(1, IsLength ? L.T("Length in m") : L.T("Content in ml"), size?.ToString("0.###", L.Culture), 1.6) : null,
            Field(2, L.T("Price in €"), article is not null && _isPriced ? article.Price.ToString("0.00", L.Culture) : null, 1.6),
            Field(3, L.T("Minimum order"), (article?.MinimumOrder ?? 1).ToString(L.Culture), 1.6));
        _articles.Add(fields);
        if (HasSize)
        {
            string text = L.T("Remove this size");
            var remove = new Button { Content = new PackIcon { Kind = PackIconKind.Close }, Style = (Style)FindResource("MaterialDesignIconButton"), Width = 32, Height = 32, ToolTip = text };
            AutomationProperties.SetName(remove, text);
            remove.Click += (_, _) =>
            {
                _articles.Remove(fields);
                Articles.Children.Remove(row);
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(remove, row.ColumnDefinitions.Count - 1);
            row.Children.Add(remove);
        }

        Articles.Children.Add(row);

        TextBox Field(int index, string label, string? text, double width)
        {
            var box = new TextBox { Text = text ?? string.Empty, Margin = new Thickness(0, 10, 12, 0) };
            Label(box, label, $"article{_articles.Count}.{index}");
            Grid.SetColumn(box, row.ColumnDefinitions.Count);
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
            row.Children.Add(box);
            return box;
        }
    }

    private void ShowDimensions()
    {
        var sources = new Dictionary<DimensionSource, string>
        {
            [DimensionSource.Shop] = L.T("shop or data sheet"),
            [DimensionSource.Measured] = L.T("measured"),
            [DimensionSource.Doubtful] = L.T("doubtful"),
            [DimensionSource.Estimated] = L.T("estimated")
        };
        foreach (IGrouping<bool, KeyValuePair<string, Dimension>> group in _part.Dimensions.GroupBy(d => Part.IsCutRelevant(d.Key)).OrderByDescending(g => g.Key))
        {
            Dimensions.Children.Add(new TextBlock
            {
                Text = group.Key ? L.T("Decide the cut lengths") : L.T("Other dimensions"),
                Style = (Style)FindResource("AnWaSoft.Text.SectionLabel"),
                Margin = new Thickness(0, 20, 0, 0)
            });
            foreach ((string name, Dimension dimension) in group)
            {
                var row = new Grid { Margin = new Thickness(0, 8, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
                string label = $"{DimensionTexts.Name(name)} ({(name == "angle" ? "°" : "mm")})";
                var box = new TextBox { Text = dimension.Value.ToString("0.##", L.Culture), Margin = new Thickness(0, 0, 12, 0) };
                Label(box, label, name);

                // The dimensions of another product are only a guess for this one.
                bool isKnown = _part.IsOwn || name is "angle" or "pipeDiameter" or "hoseDiameter";
                var source = new ComboBox { ItemsSource = sources, DisplayMemberPath = "Value", ItemContainerStyle = (Style)FindResource("ComboBoxRow.Value"), SelectedValuePath = "Key", SelectedValue = isKnown ? dimension.Source : DimensionSource.Estimated, VerticalAlignment = VerticalAlignment.Bottom };
                AutomationProperties.SetName(source, $"{L.T("Source")}: {DimensionTexts.Name(name)}");
                Grid.SetColumn(source, 1);
                row.Children.Add(box);
                row.Children.Add(source);
                Dimensions.Children.Add(row);
                _dimensions[name] = (box, source);
            }
        }
    }

    private static void Label(TextBox box, string label, string id)
    {
        HintAssist.SetHint(box, label);
        HintAssist.SetIsFloating(box, true);
        AutomationProperties.SetName(box, label);
        AutomationProperties.SetAutomationId(box, id);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (Read() is not { } data)
        {
            return;
        }

        var app = (App)Application.Current;
        try
        {
            PartLibrary.CreateOwn(data, [.. app.ShopLibrary!.Parts.Where(p => !_part.IsOwn || p.Id != _part.Id)]);
        }
        catch (PartDataException exception)
        {
            ShowError(L.T(exception.Message), null);
            return;
        }

        try
        {
            app.Update(app.Catalog.Set(data, _part.IsOwn ? _part.Id : null));
            SavedId = data.Id;
            Close();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(this, exception.Message, L.T("The own parts could not be saved"), StatusKind.Error, L.T("OK"));
        }
    }

    /// <summary>Id of the part after it was saved.</summary>
    public string? SavedId { get; private set; }

    private PartData? Read()
    {
        if (Missing(PartName) || Missing(Supplier))
        {
            return null;
        }

        string link = Link.Text.Trim();
        if (link.Length > 0 && (!Uri.TryCreate(link, UriKind.Absolute, out Uri? address) || address.Scheme != Uri.UriSchemeHttps))
        {
            ShowError(L.T("The link must start with https://."), Link);
            return null;
        }

        List<Article> articles = [];
        foreach (ArticleFields fields in _articles)
        {
            if (Missing(fields.Number) || !TryNumber(fields.Price, out double price) || !TryNumber(fields.Minimum, out double minimum))
            {
                return null;
            }

            double size = 0;
            if (fields.Size is not null && !TryNumber(fields.Size, out size))
            {
                return null;
            }

            double? length = HasSize && IsLength ? size * 1000 : null;
            articles.Add(new Article(fields.Number.Text.Trim(), Math.Round((decimal)price, 2), length, HasSize && !IsLength ? size : null, Math.Max(1, (int)Math.Round(minimum)), Usable(length)));
        }

        if (articles.Count == 0)
        {
            ShowError(L.T("Enter at least one article."), null);
            return null;
        }

        var dimensions = new Dictionary<string, Dimension>();
        foreach ((string name, (TextBox box, ComboBox source)) in _dimensions)
        {
            if (!TryNumber(box, out double value))
            {
                return null;
            }

            dimensions[name] = new Dimension(value, (DimensionSource)source.SelectedValue);
        }

        // The date stays while the prices are the same.
        bool samePrices = _part.IsOwn && articles.Select(a => (a.Number, a.Price)).SequenceEqual(_part.Data.Articles.Select(a => (a.Number, a.Price)));
        string partName = PartName.Text.Trim();
        return _part.Data with
        {
            Id = articles[0].Number,
            Name = _part.IsOwn && partName == _part.Name ? _part.Data.Name : new LocalText(partName, partName),
            Supplier = Supplier.Text.Trim(),
            Url = link.Length > 0 ? link : null,
            Color = (PartColor)PartColors.SelectedValue,
            Articles = articles,
            Dimensions = dimensions.Count > 0 ? dimensions : null,
            PriceDate = samePrices ? _part.PriceDate : DateOnly.FromDateTime(DateTime.Today),
            BasedOn = _original.Id,
            IsStandard = Standard.IsChecked == true
        };
    }

    /// <summary>What can be cut from a pipe for certain: the same share as of the library part with the largest loss.</summary>
    private double? Usable(double? length)
    {
        double share = _original.Data.Articles.Min(a => (a.UsableLengthMm ?? a.LengthMm) / a.LengthMm) ?? 1;
        return length is double known && share < 1 ? Math.Floor(known * share) : null;
    }

    private bool Missing(TextBox box)
    {
        if (!string.IsNullOrWhiteSpace(box.Text))
        {
            return false;
        }

        ShowError(L.F($"{AutomationProperties.GetName(box)} is missing."), box);
        return true;
    }

    private bool TryNumber(TextBox box, out double value)
    {
        if (double.TryParse(box.Text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && value is > 0 and < 100_000)
        {
            return true;
        }

        ShowError(L.F($"{AutomationProperties.GetName(box)}: enter a number greater than zero."), box);
        return false;
    }

    private void ShowError(string message, TextBox? box)
    {
        ErrorText.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
        box?.Focus();
    }

    private sealed record ArticleFields(Grid Row, TextBox Number, TextBox? Size, TextBox Price, TextBox Minimum);
}
