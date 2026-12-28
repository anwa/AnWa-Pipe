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

/// <summary>An article to buy: a part of the library, or a device whose price is known.</summary>
/// <param name="Part">Null for a device.</param>
public sealed record PurchaseRow(string Name, string Supplier, string? Url, Article Article, int Quantity, DateOnly PriceDate, Part? Part = null)
{
    public decimal Total => Quantity * Article.Price;
}

/// <summary>Something that belongs to the project but is not installed yet.</summary>
/// <param name="Price">Of one piece, or null when it is not known and not counted.</param>
public sealed record WaitingRow(string Name, string Number, int Quantity, decimal? Price);

/// <summary>What has to be sawn and bought for a plan.</summary>
public sealed class PurchasePlan
{
    private const string Cement = "AZ0HTC.KLE";
    private const string Cleaner = "AZ0HTC.REI";
    private const string HoseCement = "AZ0HTC.GEL";

    /// <summary>Assumed use for one 50 mm joint in millilitres.</summary>
    private const double CementPerJoint = 12;

    private const double CleanerPerJoint = 8;

    private PurchasePlan(IReadOnlyList<ToleranceChain> chains, IReadOnlyList<CutPiece> pieces, CuttingPlan cutting, IReadOnlyList<PurchaseRow> rows, IReadOnlyList<WaitingRow> waiting, int joints)
    {
        Chains = chains;
        Pieces = pieces;
        Cutting = cutting;
        Rows = rows;
        Waiting = waiting;
        Joints = joints;
    }

    public IReadOnlyList<ToleranceChain> Chains { get; }

    public IReadOnlyList<CutPiece> Pieces { get; }

    public CuttingPlan Cutting { get; }

    public IReadOnlyList<PurchaseRow> Rows { get; }

    /// <summary>What is not installed yet; <see cref="Rows"/> count it as well.</summary>
    public IReadOnlyList<WaitingRow> Waiting { get; }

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
        (int pipeJoints, int hoseJoints) = CountJoints(plan, model);
        return new PurchasePlan(chains, pieces, cutting, Buy(plan, model, library, cutting, options), Wait(plan, library), pipeJoints + hoseJoints);
    }

    private static List<PurchaseRow> Buy(RoomPlan plan, PlanModel model, PartLibrary library, CuttingPlan cutting, PurchaseOptions options)
    {
        Dictionary<string, (Part Part, Article Article, int Quantity)> extras = [];
        foreach ((ExtraItem item, Part part) in ExtraParts(plan, library))
        {
            Article article = Articles(plan, part).First(a => a.Number == PlanExtras.ArticleOf(part, item.Article).Number);
            extras[article.Number] = (part, article, extras.GetValueOrDefault(article.Number).Quantity + item.Quantity);
        }

        List<PurchaseRow> rows = [.. cutting.Pipes.GroupBy(p => p.Article).Select(group => Row(library.Parts.First(p => p.Data.Articles.Any(a => a.Number == group.Key.Number)), group.Key, group.Count() + Waiting(group.Key)))];
        foreach (IGrouping<Part, Part> group in model.Fittings.Select(f => f.Fitting.Fitting).GroupBy(p => p).OrderBy(g => g.Key.Data.Category).ThenBy(g => g.Key.Id, StringComparer.Ordinal))
        {
            Article article = Articles(plan, group.Key)[0];
            int spare = options.Spares && group.Key.Data.Category == PartCategory.Fitting ? 1 : 0;
            rows.Add(Row(group.Key, article, Math.Max(article.MinimumOrder, group.Count() + spare + Waiting(article))));
        }

        if (options.Glue)
        {
            rows.AddRange(Consumables(plan, model, library).Select(r => r with { Quantity = r.Quantity + Waiting(r.Article) }));
        }

        rows.AddRange(extras.Values.OrderBy(e => e.Part.Data.Category).Select(e => Row(e.Part, e.Article, Math.Max(e.Article.MinimumOrder, e.Quantity))));
        IEnumerable<(DeviceArticle Article, string Name, int Quantity)> devices = plan.Devices.Select(d => (d.Article, d.Name, 1))
            .Concat(PlanExtras.Of(plan).Where(e => e.Device is not null).Select(e => (e.Device!.Article, e.Device.Name, e.Quantity)))
            .Where(d => d.Article?.Price is not null)!;
        rows.AddRange(devices.GroupBy(d => (d.Article.Supplier, d.Article.Number)).Select(group =>
        {
            (DeviceArticle article, string name, _) = group.First();
            return new PurchaseRow(name, article.Supplier, article.Url, new Article(article.Number, article.Price!.Value), group.Sum(d => d.Quantity), article.PriceDate ?? DateOnly.FromDateTime(DateTime.Today));
        }));
        return rows;

        // The pieces of an article that are not installed yet; every article has one row.
        int Waiting(Article article) => extras.Remove(article.Number, out (Part Part, Article Article, int Quantity) extra) ? extra.Quantity : 0;

        PurchaseRow Row(Part part, Article article, int quantity) => PurchasePlan.Row(plan, part, article, quantity);
    }

    private static IEnumerable<(ExtraItem Item, Part Part)> ExtraParts(RoomPlan plan, PartLibrary library) =>
        PlanExtras.Of(plan).Select(e => (e, library.Parts.FirstOrDefault(p => p.Id == e.PartId))).Where(e => e.Item2 is not null)!;

    /// <summary>The items of the plan that are not installed yet, in the order of the plan. An unknown part shows its id.</summary>
    public static IReadOnlyList<WaitingRow> Wait(RoomPlan plan, PartLibrary library) =>
    [
        .. PlanExtras.Of(plan).Select(item =>
        {
            if (item.Device is { } device)
            {
                return new WaitingRow(device.Name, device.Article?.Number ?? string.Empty, item.Quantity, device.Article?.Price);
            }

            if (library.Parts.FirstOrDefault(p => p.Id == item.PartId) is not { } part)
            {
                return new WaitingRow(item.PartId!, item.Article ?? string.Empty, item.Quantity, null);
            }

            Article article = Articles(plan, part).First(a => a.Number == PlanExtras.ArticleOf(part, item.Article).Number);
            return new WaitingRow(PartDetails.Name(part, article), article.Number, item.Quantity, article.Price);
        })
    ];

    /// <summary>Cement and cleaner for all glued joints; they are needed for the work and stay in no place of the plan.</summary>
    public static IReadOnlyList<PurchaseRow> Consumables(RoomPlan plan, PlanModel model, PartLibrary library)
    {
        List<PurchaseRow> rows = [];
        (int joints, int hoseJoints) = CountJoints(plan, model);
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
        new(PartDetails.Name(part, article), part.Supplier, part.Data.Url, article, quantity, plan.Prices?.Articles.TryGetValue(article.Number, out KnownPrice? known) == true ? known.Date : part.PriceDate, part);

    /// <summary>The articles of a part with the prices that the plan has fixed.</summary>
    private static IReadOnlyList<Article> Articles(RoomPlan plan, Part part) =>
        plan.Prices is { } prices ? [.. part.Data.Articles.Select(prices.Apply)] : part.Data.Articles;

    /// <summary>
    /// The glued joints of pipes and hoses: every pipe is glued at both ends, a hose only where it is not clamped. A spigot of a
    /// device is glued into its coupling.
    /// </summary>
    private static (int Pipe, int Hose) CountJoints(RoomPlan plan, PlanModel model) =>
        ((model.Pipes.Count(p => !p.Pipe.IsHose) * 2)
            - plan.Routes.Where(r => r.Hose is null).SelectMany(r => new[] { r.Start, r.End }).Count(e => e is OpenEnd { Kind: OpenEndKind.Pipe })
            + plan.Routes.SelectMany(r => new[] { r.Start, r.End }).OfType<PortEnd>().Count(e => plan.FindDevice(e.Device)?.Ports.ElementAtOrDefault(e.Port)?.Type == PortType.Spigot),
        model.Pipes.Where(p => p.Pipe.IsHose).SelectMany(p => new[] { p.Pipe.StartFitting, p.Pipe.EndFitting })
            .Count(f => f < 0 || model.Fittings[f].Fitting.Fitting.Data.Kind is not (PartKind.ClampSpigot or PartKind.ClampThread)));
}
