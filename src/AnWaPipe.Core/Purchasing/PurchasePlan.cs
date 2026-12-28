using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Purchasing;

/// <param name="Spares">One spare part of every fitting.</param>
/// <param name="Glue">Cement and cleaner for all glued joints.</param>
public sealed record PurchaseOptions(bool Spares = false, bool Glue = true);

/// <summary>A piece of pipe in the cutting list.</summary>
/// <param name="Pipe">Index in the pipes of the plan.</param>
/// <param name="Length">Calculated length.</param>
/// <param name="Range">For a piece that is measured on site: how far its length can differ; otherwise 0.</param>
/// <param name="StockLength">Length that the cutting plan reserves for it.</param>
/// <param name="StockPipe">Number of the stock pipe that it is cut from.</param>
public sealed record CutPiece(int Number, int Pipe, double Length, double Range, double StockLength, int StockPipe)
{
    public bool IsCutToFit => Range > 0;
}

/// <summary>An article to buy.</summary>
public sealed record PurchaseRow(Part Part, Article Article, int Quantity)
{
    public decimal Total => Quantity * Article.Price;
}

/// <summary>What has to be sawn and bought for a plan.</summary>
public sealed class PurchasePlan
{
    private const string Cement = "AZ0HTC.KLE";
    private const string Cleaner = "AZ0HTC.REI";

    /// <summary>Assumed use for one 50 mm joint in millilitres.</summary>
    private const double CementPerJoint = 12;

    private const double CleanerPerJoint = 8;

    private PurchasePlan(IReadOnlyList<ToleranceChain> chains, IReadOnlyList<CutPiece> pieces, CuttingPlan cutting, IReadOnlyList<PurchaseRow> rows)
    {
        Chains = chains;
        Pieces = pieces;
        Cutting = cutting;
        Rows = rows;
    }

    public IReadOnlyList<ToleranceChain> Chains { get; }

    public IReadOnlyList<CutPiece> Pieces { get; }

    public CuttingPlan Cutting { get; }

    public IReadOnlyList<PurchaseRow> Rows { get; }

    public decimal Total => Rows.Sum(r => r.Total);

    public static PurchasePlan Create(RoomPlan plan, PlanModel model, PartLibrary library, CuttingSettings settings, PurchaseOptions options)
    {
        IReadOnlyList<ToleranceChain> chains = ToleranceChain.Create(model, plan, settings);
        Dictionary<int, double> ranges = chains.Where(c => c.FitPipe is not null).ToDictionary(c => c.FitPipe!.Value, c => c.FitRange);
        Part pipe = library[PlanParts.Pipe];
        double longest = pipe.Data.Articles.Max(a => a.UsableLengthMm ?? a.LengthMm ?? 0);
        double[] lengths = [.. model.Pipes.Select(p => p.Pipe.Length.Cut)];
        double[] reserved = [.. lengths.Select((length, i) => Math.Max(length, Math.Min(longest, length + ranges.GetValueOrDefault(i))))];

        var cutting = CuttingPlan.Create(reserved, pipe.Data.Articles, settings.Kerf);
        int[] stock = new int[lengths.Length];
        for (int i = 0; i < cutting.Pipes.Count; i++)
        {
            foreach (int piece in cutting.Pipes[i].Pieces)
            {
                stock[piece] = i + 1;
            }
        }

        CutPiece[] pieces = [.. lengths.Select((length, i) => new CutPiece(i + 1, i, length, ranges.GetValueOrDefault(i), reserved[i], stock[i]))];
        return new PurchasePlan(chains, pieces, cutting, Buy(model, library, cutting, pipe, options));
    }

    private static List<PurchaseRow> Buy(PlanModel model, PartLibrary library, CuttingPlan cutting, Part pipe, PurchaseOptions options)
    {
        List<PurchaseRow> rows = [.. cutting.Pipes.GroupBy(p => p.Article).Select(group => new PurchaseRow(pipe, group.Key, group.Count()))];
        foreach (IGrouping<Part, Part> group in model.Fittings.Select(f => f.Fitting.Fitting).GroupBy(p => p).OrderBy(g => g.Key.Data.Category).ThenBy(g => g.Key.Id, StringComparer.Ordinal))
        {
            Article article = group.Key.Data.Articles[0];
            int spare = options.Spares && group.Key.Data.Category == PartCategory.Fitting ? 1 : 0;
            rows.Add(new PurchaseRow(group.Key, article, Math.Max(article.MinimumOrder, group.Count() + spare)));
        }

        // Every pipe is glued at both ends.
        int joints = model.Pipes.Count * 2;
        if (options.Glue && joints > 0)
        {
            rows.Add(Cheapest(library[Cement], joints * CementPerJoint));
            rows.Add(Cheapest(library[Cleaner], joints * CleanerPerJoint));
        }

        return rows;
    }

    private static PurchaseRow Cheapest(Part part, double volume) =>
        part.Data.Articles
            .Where(a => a.VolumeMl is not null)
            .Select(a => new PurchaseRow(part, a, Math.Max(a.MinimumOrder, (int)Math.Ceiling(volume / a.VolumeMl!.Value))))
            .MinBy(r => r.Total)!;
}
