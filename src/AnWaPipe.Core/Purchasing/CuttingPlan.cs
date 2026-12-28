using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Purchasing;

/// <summary>A stock pipe with the pieces that are cut from it.</summary>
/// <param name="Pieces">Indices of the pieces, the longest first; empty for a pipe that only fills up a minimum order.</param>
/// <param name="Rest">What is left of the usable length after the last cut.</param>
public sealed record StockPipe(Article Article, IReadOnlyList<int> Pieces, double Rest);

/// <summary>Distributes the pieces over the stock lengths of the shop so that the pipes cost as little as possible.</summary>
/// <param name="IsProven">True when no cheaper distribution exists; false when the search was stopped before it was complete.</param>
public sealed record CuttingPlan(IReadOnlyList<StockPipe> Pipes, decimal Cost, bool IsProven)
{
    /// <summary>Steps of the complete search. The count makes the result the same on every computer.</summary>
    private const int StepLimit = 400_000;

    /// <exception cref="ArgumentException">A piece is longer than every stock length.</exception>
    public static CuttingPlan Create(IReadOnlyList<double> pieces, IReadOnlyList<Article> articles, double kerf)
    {
        if (pieces.Count == 0)
        {
            return new CuttingPlan([], 0, true);
        }

        // Between two pieces there is one cut, so with one cut per piece the stock pipe may be one cut longer.
        Stock[] stocks = [.. articles.Where(a => a.LengthMm is not null).Select(a => new Stock(a, (a.UsableLengthMm ?? a.LengthMm!.Value) + kerf)).OrderBy(s => s.Rate)];
        int[] order = [.. Enumerable.Range(0, pieces.Count).OrderByDescending(i => pieces[i])];
        double[] sizes = [.. order.Select(i => pieces[i] + kerf)];
        if (stocks.Length == 0 || sizes[0] > stocks.Max(s => s.Capacity) + Search.Tolerance)
        {
            throw new ArgumentException("A piece is longer than every stock pipe.", nameof(pieces));
        }

        var search = new Search(stocks, sizes);
        search.Run();
        List<StockPipe> pipes =
        [
            .. search.Best.Select(bin => new StockPipe(
                    stocks[bin.Stock].Article,
                    [.. bin.Pieces.Select(i => order[i])],
                    Math.Max(0, stocks[bin.Stock].Capacity - bin.Pieces.Sum(i => sizes[i]))))
                .OrderByDescending(p => p.Article.LengthMm).ThenBy(p => p.Rest)
        ];
        foreach (Article article in pipes.Select(p => p.Article).Distinct().ToList())
        {
            int missing = article.MinimumOrder - pipes.Count(p => p.Article == article);
            pipes.AddRange(Enumerable.Repeat(new StockPipe(article, [], article.UsableLengthMm ?? article.LengthMm!.Value), Math.Max(0, missing)));
        }

        return new CuttingPlan(pipes, pipes.Sum(p => p.Article.Price), search.IsComplete);
    }

    private sealed record Stock(Article Article, double Capacity)
    {
        /// <summary>Price of a millimetre.</summary>
        public double Rate => (double)Article.Price / Capacity;
    }

    private sealed class Bin(int stock, double free)
    {
        public int Stock { get; set; } = stock;

        public double Free { get; set; } = free;

        public List<int> Pieces { get; init; } = [];

        public Bin Copy() => new(Stock, Free) { Pieces = [.. Pieces] };
    }

    /// <summary>
    /// Simple distributions first, then a complete search with branch and bound: every piece goes into each opened stock
    /// pipe and into a new one of each length, as long as the cost can still fall below the best distribution.
    /// </summary>
    private sealed class Search(Stock[] stocks, double[] sizes)
    {
        public const double Tolerance = 1e-6;

        private readonly List<Bin> _open = [];
        private readonly double[] _remaining = Remaining(sizes);
        private readonly double _bestRate = stocks.Min(s => s.Rate);
        private double _bestCost = double.MaxValue;
        private double _lowest;
        private int _steps;

        public IReadOnlyList<Bin> Best { get; private set; } = [];

        public bool IsComplete => _steps <= StepLimit || IsLowest;

        private bool IsLowest => _bestCost <= _lowest + Tolerance;

        public void Run()
        {
            for (int allowed = 1; allowed < 1 << stocks.Length; allowed++)
            {
                Fill(allowed);
            }

            _lowest = Lowest(0, 0, new double[stocks.Length], _bestCost);
            Place(0, 0, 0);
        }

        /// <summary>
        /// The cheapest order that has enough length in total, and also enough in longer stock pipes for the pieces that do
        /// not fit into the shorter ones. No distribution can cost less.
        /// </summary>
        private double Lowest(int stock, double cost, double[] ordered, double limit)
        {
            if (cost >= limit)
            {
                return limit;
            }

            if (stock == stocks.Length)
            {
                IEnumerable<double> smaller = stocks.Select(s => s.Capacity).Append(0);
                return smaller.All(shorter => sizes.Where(s => s > shorter + Tolerance).Sum()
                    <= Enumerable.Range(0, stocks.Length).Where(s => stocks[s].Capacity > shorter).Sum(s => ordered[s]) + Tolerance) ? cost : limit;
            }

            int enough = (int)Math.Ceiling(_remaining[0] / stocks[stock].Capacity);
            for (int count = 0; count <= enough; count++)
            {
                ordered[stock] = count * stocks[stock].Capacity;
                int bought = count == 0 ? 0 : Math.Max(count, stocks[stock].Article.MinimumOrder);
                limit = Lowest(stock + 1, cost + (bought * (double)stocks[stock].Article.Price), ordered, limit);
            }

            ordered[stock] = 0;
            return limit;
        }

        private static double[] Remaining(double[] sizes)
        {
            double[] sums = new double[sizes.Length + 1];
            for (int i = sizes.Length - 1; i >= 0; i--)
            {
                sums[i] = sums[i + 1] + sizes[i];
            }

            return sums;
        }

        /// <summary>Each piece into the fullest pipe where it fits, with a part of the stock lengths only.</summary>
        private void Fill(int allowed)
        {
            List<Bin> bins = [];
            for (int i = 0; i < sizes.Length; i++)
            {
                Bin? bin = bins.Where(b => b.Free >= sizes[i] - Tolerance).MinBy(b => b.Free);
                if (bin is null)
                {
                    int stock = Array.FindIndex(stocks, s => (allowed & (1 << Array.IndexOf(stocks, s))) != 0 && s.Capacity >= sizes[i] - Tolerance);
                    if (stock < 0)
                    {
                        return;
                    }

                    bin = new Bin(stock, stocks[stock].Capacity);
                    bins.Add(bin);
                }

                bin.Pieces.Add(i);
                bin.Free -= sizes[i];
            }

            Offer(bins);

            // A shorter stock pipe can be enough for what ended up in a long one.
            foreach (Bin bin in bins)
            {
                double used = stocks[bin.Stock].Capacity - bin.Free;
                int cheapest = Enumerable.Range(0, stocks.Length).Where(s => stocks[s].Capacity >= used - Tolerance).MinBy(s => stocks[s].Article.Price);
                bin.Stock = cheapest;
                bin.Free = stocks[cheapest].Capacity - used;
            }

            Offer(bins);
        }

        private void Offer(List<Bin> bins)
        {
            double cost = bins.GroupBy(b => b.Stock).Sum(g => Math.Max(g.Count(), stocks[g.Key].Article.MinimumOrder) * (double)stocks[g.Key].Article.Price);
            if (cost < _bestCost - Tolerance || (cost < _bestCost + Tolerance && bins.Count < Best.Count))
            {
                _bestCost = cost;
                Best = [.. bins.Select(b => b.Copy())];
            }
        }

        private void Place(int piece, double cost, double free)
        {
            if (IsLowest || ++_steps > StepLimit)
            {
                return;
            }

            if (piece == sizes.Length)
            {
                Offer(_open);
                return;
            }

            // Even without any waste the remaining pieces cost at least this much.
            if (cost + (Math.Max(0, _remaining[piece] - free) * _bestRate) >= _bestCost - Tolerance)
            {
                return;
            }

            double size = sizes[piece];
            var tried = new HashSet<(int, double)>();
            foreach (Bin bin in _open.Where(b => b.Free >= size - Tolerance).OrderBy(b => b.Free).ToList())
            {
                if (!tried.Add((bin.Stock, Math.Round(bin.Free, 3))))
                {
                    continue;
                }

                bin.Pieces.Add(piece);
                bin.Free -= size;
                Place(piece + 1, cost, free - size);
                bin.Free += size;
                bin.Pieces.RemoveAt(bin.Pieces.Count - 1);
            }

            for (int stock = 0; stock < stocks.Length; stock++)
            {
                if (stocks[stock].Capacity < size - Tolerance)
                {
                    continue;
                }

                var bin = new Bin(stock, stocks[stock].Capacity - size) { Pieces = [piece] };
                _open.Add(bin);
                Place(piece + 1, cost + (double)stocks[stock].Article.Price, free + bin.Free);
                _open.RemoveAt(_open.Count - 1);
            }
        }
    }
}
