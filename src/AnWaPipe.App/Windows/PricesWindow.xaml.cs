using System.Net.Http;
using System.Windows;

using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Purchasing;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

namespace AnWaPipe.Windows;

/// <summary>Reads the prices from the pages of the shops and shows the differences before anything changes.</summary>
public partial class PricesWindow : ChromeWindow
{
    private static readonly TimeSpan s_pause = TimeSpan.FromMilliseconds(500);

    private readonly CancellationTokenSource _cancellation = new();
    private IReadOnlyList<PriceResult> _results = [];
    private List<PriceRow> _rows = [];

    public PricesWindow()
    {
        InitializeComponent();
        PartLibrary library = ((App)Application.Current).ShopLibrary!;
        string hosts = string.Join(", ", library.Parts.Where(p => p.Data.Url is not null).Select(p => new Uri(p.Data.Url!).Host).Distinct().Order());
        Info.Text = L.F($"AnWa-Pipe opens the product pages of the parts at {hosts} and reads the prices there. It sends nothing about you or your plan. You see the differences before you use them.");
    }

    protected override void OnClosed(EventArgs e)
    {
        _cancellation.Cancel();
        base.OnClosed(e);
    }

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        Start.IsEnabled = false;
        Progress.Visibility = Visibility.Visible;
        var progress = new Progress<(int Done, int All)>(p => (Progress.Value, Progress.Maximum) = (p.Done, p.All));
        PartLibrary library = ((App)Application.Current).ShopLibrary!;
        try
        {
            using HttpClient client = PriceUpdate.CreateClient();
            _results = await new PriceUpdate(client, s_pause).ReadAsync(library.Parts, progress, _cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            // The window was closed.
            return;
        }

        ShowResults();
    }

    private void ShowResults()
    {
        _rows =
        [
            .. _results.Where(r => r.IsChanged || r.Price is null).OrderBy(r => r.Price is null).Select(r => new PriceRow(r)
            {
                IsUsed = r.IsChanged && !r.IsUnusual
            })
        ];
        int changed = _results.Count(r => r.IsChanged);
        int same = _results.Count(r => r.Price is not null && !r.IsChanged);
        int missing = _results.Count(r => r.Price is null);
        Info.Text = L.F($"Changed: {changed}. The same: {same}. Not found, the previous price stays: {missing}.");
        Progress.Visibility = Visibility.Collapsed;
        Rows.ItemsSource = _rows;
        Rows.Visibility = _rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Start.Visibility = Visibility.Collapsed;
        Use.Visibility = changed + same > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnUse(object sender, RoutedEventArgs e)
    {
        // Prices that are the same get the new date, because they were confirmed today.
        var today = DateOnly.FromDateTime(DateTime.Today);
        IEnumerable<PriceResult> used = _results.Where(r => r.Price is not null && !r.IsChanged).Concat(_rows.Where(r => r.IsUsed && r.CanUse).Select(r => r.Result));
        var app = (App)Application.Current;
        try
        {
            app.Update(app.Catalog with { Prices = app.Catalog.Prices.Set(used.Select(r => KeyValuePair.Create(r.Article.Number, new KnownPrice(r.Price!.Value, today)))) });
            Close();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(this, exception.Message, L.T("The prices could not be saved"), StatusKind.Error, L.T("OK"));
        }
    }

    private sealed class PriceRow(PriceResult result)
    {
        public PriceResult Result { get; } = result;

        public bool IsUsed { get; set; }

        public bool CanUse => Result.Price is not null;

        public bool NeedsAttention => Result.IsUnusual;

        public string Number => Result.Article.Number;

        public string Name => $"{Result.Part.Name}, {Result.Article.Number}";

        public string Old => PartDetails.Price(Result.Article.Price);

        public string New => Result.Price is decimal price ? PartDetails.Price(price) : "–";

        public string Note => Result.Problem ?? (Result.IsUnusual ? L.T("Large difference. Check it in the shop.") : string.Empty);
    }
}
