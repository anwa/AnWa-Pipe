using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AnWaPipe.Core.Purchasing;

/// <summary>
/// Finds the prices of articles in the page of a shop: in a table of variants with article numbers, or in the product
/// data that many shops publish for search engines. A price that is not unique is not used.
/// </summary>
public static partial class PriceReader
{
    private const int LongestRow = 40_000;

    /// <summary>The gross price in euros, or null when the page does not state exactly one for the article number.</summary>
    public static decimal? Find(string html, string number)
    {
        decimal[] prices = [.. FromTable(html, number).Concat(FromProductData(html, number)).Distinct()];
        return prices.Length == 1 && prices[0] > 0 ? prices[0] : null;
    }

    private static IEnumerable<decimal> FromTable(string html, string number)
    {
        foreach (Match cell in Regex.Matches(html, $@">\s*{Regex.Escape(number)}\s*<", RegexOptions.CultureInvariant))
        {
            // The row of an article ends where the number of the next one begins.
            int start = cell.Index + cell.Length;
            int next = html.IndexOf("matrix-list__product_number", start, StringComparison.Ordinal);
            string row = html[start..Math.Min(next < 0 ? html.Length : next, Math.Min(html.Length, start + LongestRow))];
            Match price = PriceCell().Match(row);
            if (!price.Success)
            {
                continue;
            }

            string text = WebUtility.HtmlDecode(Tag().Replace(OldPrice().Replace(price.Groups[1].Value, " "), " "));
            foreach (Match amount in Euros().Matches(text))
            {
                yield return decimal.Parse(amount.Groups[1].Value.Replace(".", string.Empty, StringComparison.Ordinal).Replace(',', '.'), CultureInfo.InvariantCulture);
            }
        }
    }

    private static List<decimal> FromProductData(string html, string number)
    {
        List<decimal> prices = [];
        foreach (Match script in ProductData().Matches(html))
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(script.Groups[1].Value);
                Search(document.RootElement);
            }
            catch (JsonException)
            {
                // Damaged data of the page; there can be another block.
            }
        }

        return prices;

        void Search(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in element.EnumerateArray())
                {
                    Search(item);
                }
            }
            else if (element.ValueKind == JsonValueKind.Object)
            {
                if (Text(element, "sku") == number && element.TryGetProperty("offers", out JsonElement offers))
                {
                    foreach (JsonElement offer in offers.ValueKind == JsonValueKind.Array ? [.. offers.EnumerateArray()] : new[] { offers })
                    {
                        if (Text(offer, "priceCurrency") == "EUR" && decimal.TryParse(Text(offer, "price"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal price))
                        {
                            prices.Add(price);
                        }
                    }
                }

                foreach (JsonProperty property in element.EnumerateObject())
                {
                    Search(property.Value);
                }
            }
        }

        static string? Text(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number ? value.ToString() : null;
    }

    [GeneratedRegex("""class="[^"]*matrix-list__price[^"]*"[^>]*>(.*?)</div>""", RegexOptions.Singleline)]
    private static partial Regex PriceCell();

    [GeneratedRegex("<(del|s)\\b.*?</\\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex OldPrice();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"(\d{1,3}(?:\.\d{3})*,\d{2}|\d+,\d{2})\s*€")]
    private static partial Regex Euros();

    [GeneratedRegex("""<script[^>]*application/ld\+json[^>]*>(.*?)</script>""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ProductData();
}
