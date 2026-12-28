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
public sealed record PurchaseRow(Part Part, Article Article, int Quantity, DateOnly PriceDate)
{
    public decimal Total => Quantity * Article.Price;
}

/// <summary>What has to be sawn and bought for a plan.</summary>
public sealed class PurchasePlan
{
    private const string Cement = "AZ0HTC.KLE";
    private const string Cleaner = "AZ0HTC.REI";
    private const string HoseCement = "AZ0HTC.GEL";

    /// <summary>Assumed use for one 50 mm joint in millilitres.</summary>
    private const double CementPerJoint = 12;

    private const double CleanerPerJoint = 8;

    private PurchasePlan(IReadOnlyList<ToleranceChain> chains, IReadOnlyList<CutPiece> pieces, CuttingPlan cutting, IReadOnlyList<PurchaseRow> rows, int joints)
    {
        Chains = chains;
        Pieces = pieces;
        Cutting = cutting;
        Rows = rows;
        Joints = joints;
    }

    public IReadOnlyList<ToleranceChain> Chains { get; }

    public IReadOnlyList<CutPiece> Pieces { get; }

    public CuttingPlan Cutting { get; }

    public IReadOnlyList<PurchaseRow> Rows { get; }

    /// <summary>Number of glued joints.</summary>
    public int Joints { get; }

    public decimal Total => Rows.Sum(r => r.Total);

    public static PurchasePlan Create(RoomPlan plan, PlanModel model, PartLibrary library, CuttingSettings settings, PurchaseOptions options)
    {
        IReadOnlyList<ToleranceChain> chains = ToleranceChain.Create(model, plan, settings);
        Dictionary<int, double> ranges = chains.Where(c => c.FitPipe is not null).GroupBy(c => c.FitPipe!.Value).ToDictionary(g => g.Key, g => g.Max(c => c.FitRange));
        for (int i = 0; i < model.Pipes.Count; i++)
        {
            if (model.Pipes[i].Pipe.IsHose)
            {
                ranges[i] = PlanModel.HoseReserve;
            }
        }

        double[] lengths = [.. model.Pipes.Select(p => p.Pipe.Length.Cut)];
        double[] reserved = new double[lengths.Length];
        int[] stock = new int[lengths.Length];
        var cutting = new CuttingPlan([], 0, true);
        foreach (string id in new[] { PlanParts.Pipe, PlanParts.Hose })
        {
            // The numbers of the hose rolls follow those of the pipes.
            Part part = library.Standard(id);
            int[] own = [.. Enumerable.Range(0, lengths.Length).Where(i => model.Pipes[i].Pipe.Pipe == part)];
            IReadOnlyList<Article> articles = Articles(plan, part);
            double longest = articles.Max(a => a.UsableLengthMm ?? a.LengthMm ?? 0);
            foreach (int i in own)
            {
                reserved[i] = Math.Max(lengths[i], Math.Min(longest, lengths[i] + ranges.GetValueOrDefault(i)));
            }

            var single = CuttingPlan.Create([.. own.Select(i => reserved[i])], articles, settings.Kerf);
            StockPipe[] pipes = [.. single.Pipes.Select(p => p with { Pieces = [.. p.Pieces.Select(piece => own[piece])] })];
            for (int i = 0; i < pipes.Length; i++)
            {
                foreach (int piece in pipes[i].Pieces)
                {
                    stock[piece] = cutting.Pipes.Count + i + 1;
                }
            }

            cutting = new CuttingPlan([.. cutting.Pipes, .. pipes], cutting.Cost + single.Cost, cutting.IsProven && single.IsProven);
        }

        CutPiece[] pieces = [.. lengths.Select((length, i) => new CutPiece(i + 1, i, length, ranges.GetValueOrDefault(i), reserved[i], stock[i]))];
        (int pipeJoints, int hoseJoints) = CountJoints(model);
        return new PurchasePlan(chains, pieces, cutting, Buy(plan, model, library, cutting, options), pipeJoints + hoseJoints);
    }

    private static List<PurchaseRow> Buy(RoomPlan plan, PlanModel model, PartLibrary library, CuttingPlan cutting, PurchaseOptions options)
    {
        List<PurchaseRow> rows = [.. cutting.Pipes.GroupBy(p => p.Article).Select(group => Row(library.Parts.First(p => p.Data.Articles.Any(a => a.Number == group.Key.Number)), group.Key, group.Count()))];
        foreach (IGrouping<Part, Part> group in model.Fittings.Select(f => f.Fitting.Fitting).GroupBy(p => p).OrderBy(g => g.Key.Data.Category).ThenBy(g => g.Key.Id, StringComparer.Ordinal))
        {
            Article article = Articles(plan, group.Key)[0];
            int spare = options.Spares && group.Key.Data.Category == PartCategory.Fitting ? 1 : 0;
            rows.Add(Row(group.Key, article, Math.Max(article.MinimumOrder, group.Count() + spare)));
        }

        if (options.Glue)
        {
            rows.AddRange(Consumables(plan, model, library));
        }

        return rows;

        PurchaseRow Row(Part part, Article article, int quantity) => PurchasePlan.Row(plan, part, article, quantity);
    }

    /// <summary>Cement and cleaner for all glued joints; they are needed for the work and stay in no place of the plan.</summary>
    public static IReadOnlyList<PurchaseRow> Consumables(RoomPlan plan, PlanModel model, PartLibrary library)
    {
        List<PurchaseRow> rows = [];
        (int joints, int hoseJoints) = CountJoints(model);
        Add(Cement, joints * CementPerJoint);
        Add(HoseCement, hoseJoints * CementPerJoint);
        Add(Cleaner, (joints + hoseJoints) * CleanerPerJoint);
        return rows;

        void Add(string id, double volume)
        {
            if (volume > 0)
            {
                Part part = library.Standard(id);
                rows.Add(Articles(plan, part).Where(a => a.VolumeMl is not null)
                    .Select(a => Row(plan, part, a, Math.Max(a.MinimumOrder, (int)Math.Ceiling(volume / a.VolumeMl!.Value)))).MinBy(r => r.Total)!);
            }
        }
    }

    private static PurchaseRow Row(RoomPlan plan, Part part, Article article, int quantity) =>
        new(part, article, quantity, plan.Prices?.Articles.TryGetValue(article.Number, out KnownPrice? known) == true ? known.Date : part.PriceDate);

    /// <summary>The articles of a part with the prices that the plan has fixed.</summary>
    private static IReadOnlyList<Article> Articles(RoomPlan plan, Part part) =>
        plan.Prices is { } prices ? [.. part.Data.Articles.Select(prices.Apply)] : part.Data.Articles;

    /// <summary>The glued joints of pipes and hoses: every pipe is glued at both ends, a hose only where it is not clamped.</summary>
    private static (int Pipe, int Hose) CountJoints(PlanModel model) =>
        (model.Pipes.Count(p => !p.Pipe.IsHose) * 2,
        model.Pipes.Where(p => p.Pipe.IsHose).SelectMany(p => new[] { p.Pipe.StartFitting, p.Pipe.EndFitting })
            .Count(f => f < 0 || model.Fittings[f].Fitting.Fitting.Data.Kind is not (PartKind.ClampSpigot or PartKind.ClampThread)));
}
