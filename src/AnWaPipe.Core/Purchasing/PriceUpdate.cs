using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Purchasing;

/// <summary>The result for one article.</summary>
/// <param name="Price">The price on the page of the shop, or null when it was not found.</param>
/// <param name="Problem">Why there is no price; for the user.</param>
public sealed record PriceResult(Part Part, Article Article, decimal? Price, string? Problem = null)
{
    public bool IsChanged => Price is not null && Price != Article.Price;

    /// <summary>True for a difference that is more likely a mistake than a new price.</summary>
    public bool IsUnusual => Price is decimal price && (price > Article.Price * 1.5m || price < Article.Price / 1.5m);
}

/// <summary>Reads the current prices from the product pages of the parts. It only runs when the user starts it.</summary>
public sealed class PriceUpdate(HttpClient client, TimeSpan pause)
{
    private const int LargestPage = 8_000_000;

    /// <summary>A client that sends nothing about the user or the plan.</summary>
    public static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = LargestPage };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; price check)");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("de");
        return client;
    }

    /// <summary>Reads every page once, one after the other with a pause, to keep the load of the shop low.</summary>
    /// <param name="progress">Gets the pages that are done and the number of all pages.</param>
    public async Task<IReadOnlyList<PriceResult>> ReadAsync(IEnumerable<Part> parts, IProgress<(int Done, int All)>? progress = null, CancellationToken cancellationToken = default)
    {
        Part[] all = [.. parts];
        List<PriceResult> results = [.. all.Where(p => p.Data.Url is null).SelectMany(p => p.Data.Articles.Select(a => new PriceResult(p, a, null, L.T("The part has no link."))))];
        IGrouping<string, Part>[] pages = [.. all.Where(p => p.Data.Url is not null).GroupBy(p => p.Data.Url!)];
        for (int i = 0; i < pages.Length; i++)
        {
            progress?.Report((i, pages.Length));
            if (i > 0)
            {
                await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
            }

            string? html = null;
            string? problem = null;
            try
            {
                html = await client.GetStringAsync(new Uri(pages[i].Key), cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException exception)
            {
                problem = L.F($"The page could not be read: {exception.Message}");
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                problem = L.T("The shop did not answer in time.");
            }

            foreach (Part part in pages[i])
            {
                foreach (Article article in part.Data.Articles)
                {
                    decimal? price = html is null ? null : PriceReader.Find(html, article.Number);
                    results.Add(new PriceResult(part, article, price, price is null ? problem ?? L.T("The page states no clear price for this article number.") : null));
                }
            }
        }

        progress?.Report((pages.Length, pages.Length));
        return results;
    }
}
