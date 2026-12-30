using System.Collections.Concurrent;

using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Automation;

/// <summary>What the comparison of plans is based on.</summary>
/// <param name="Price">Of all pipes and parts without devices and shipping.</param>
/// <param name="Joints">Number of glued joints.</param>
/// <param name="PipeLength">Pipe and hose in metres.</param>
/// <param name="Flow">Flow of the pump in m³/h, or null when it cannot be calculated.</param>
/// <param name="Head">Head of the pump at this flow in metres.</param>
/// <param name="Hints">Number of hints of the check.</param>
public sealed record PlanFigures(decimal Price, int Joints, double PipeLength, double? Flow, double? Head, int Errors, int Hints)
{
    public static PlanFigures Create(RoomPlan plan, PartLibrary library, CuttingSettings cutting, PurchaseOptions purchase, FlowSettings flow)
    {
        var model = PlanModel.Create(plan, library);
        var check = PlanCheck.Create(plan, model, library, flow);
        var bought = PurchasePlan.Create(plan, model, library, cutting, purchase);
        PumpPoint? pump = check.Flow.Pumps.Count == 1 ? check.Flow.Pumps[0] : null;
        return new PlanFigures(
            bought.Total, bought.Joints, model.Pipes.Sum(p => p.Pipe.Length.Cut) / 1000, pump?.Flow, pump?.Head,
            model.Problems.Count(p => p.IsError), model.Problems.Count(p => !p.IsError) + check.Problems.Count);
    }

    /// <summary>The figures for the user.</summary>
    public string ToText()
    {
        string flow = Flow is { } value ? L.F($"{value:0.0} m³/h at {Head:0.0} m head") : L.T("No flow");
        string problems = Errors + Hints == 0 ? L.T("No problems found") : L.F($"Errors {Errors}, hints {Hints}");
        return $"{L.F($"{Price:0.00} €, glued joints {Joints}, pipe and hose {PipeLength:0.0} m")}{Environment.NewLine}{flow}, {problems}";
    }
}

public enum VariantMerit
{
    /// <summary>The best mean of price, joints and flow.</summary>
    Balanced,

    Cheapest,
    FewestJoints,
    MostFlow
}

/// <param name="Missing">What the automatic routing could not do.</param>
/// <param name="Merits">In what the variant is the best one; empty for the plan as it was.</param>
public sealed record PlanVariant(RoomPlan Plan, PlanFigures Figures, IReadOnlyList<string> Missing, IReadOnlyList<VariantMerit> Merits)
{
    public string Name => Merits.Count == 0 ? L.T("Current plan") : string.Join(", ", Merits.Select(Title));

    public static string Title(VariantMerit merit) => merit switch
    {
        VariantMerit.Balanced => L.T("Balanced"),
        VariantMerit.Cheapest => L.T("Lowest price"),
        VariantMerit.FewestJoints => L.T("Fewest joints"),
        _ => L.T("Most flow")
    };
}

/// <summary>Lays the pipes of a plan in several ways and picks the ones that are the best in something.</summary>
public static class PlanVariants
{
    private static readonly AutoStrategy[] s_strategies =
    [
        .. from returnsFirst in new[] { false, true }
           from style in new RouteStyle[] { new(), new(1000), new(300, PipeLevel.Low), new(300, PipeLevel.High), new(Lead: 300) }
           select new AutoStrategy(style, returnsFirst)
    ];

    /// <summary>
    /// The balanced variant comes first; a plan that is the best in several ways appears once. All variants have the
    /// same devices and valves, so the figures can be compared.
    /// </summary>
    /// <exception cref="PlanException">The devices do not form a circuit.</exception>
    public static IReadOnlyList<PlanVariant> Create(
        RoomPlan plan, PartLibrary library, AutoOptions options, CuttingSettings cutting, PurchaseOptions purchase, FlowSettings flow,
        IProgress<double>? progress = null, CancellationToken cancellation = default)
    {
        var results = new ConcurrentBag<(int Number, PlanVariant Variant)>();
        PlanException? problem = null;
        int done = 0;
        var parallel = new ParallelOptions { CancellationToken = cancellation, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
        Parallel.For(0, s_strategies.Length, parallel, i =>
        {
            try
            {
                foreach ((int elbows, AutoResult result) in AutoPlanner.Create(plan, library, options, s_strategies[i], [false, true]).Index())
                {
                    results.Add(((elbows * s_strategies.Length) + i, new PlanVariant(result.Plan, PlanFigures.Create(result.Plan, library, cutting, purchase, flow), result.Missing, [])));
                }
            }
            catch (PlanException exception)
            {
                problem = exception;
            }

            progress?.Report((double)Interlocked.Increment(ref done) / s_strategies.Length);
        });
        return results.IsEmpty ? throw problem! : Choose([.. results.OrderBy(r => r.Number).Select(r => r.Variant)]);
    }

    /// <summary>What speaks for a variant in comparison with the balanced one, and what is missing in it.</summary>
    public static string Reason(PlanVariant variant, PlanVariant balanced)
    {
        List<string> texts = [];
        if (variant.Merits.Contains(VariantMerit.Balanced))
        {
            texts.Add(variant.Merits.Count > 1 ? L.T("Recommended: the best one in these points.") : L.T("Recommended: the best mean of price, joints and flow."));
        }
        else
        {
            PlanFigures a = variant.Figures;
            PlanFigures b = balanced.Figures;
            string difference = string.Join(", ", new[]
            {
                a.Price == b.Price ? null : string.Create(L.Culture, $"{a.Price - b.Price:+0.00;-0.00} €"),
                a.Joints == b.Joints ? null : L.F($"joints {a.Joints - b.Joints:+0;-0}"),
                a.Flow is not { } flow || b.Flow is not { } other || Math.Abs(flow - other) < 0.05 ? null : string.Create(L.Culture, $"{flow - other:+0.0;-0.0} m³/h")
            }.OfType<string>());
            texts.Add(difference.Length == 0 ? L.T("Nearly the same figures as the recommended variant.") : L.F($"Compared with the recommended variant: {difference}"));
        }

        return string.Join(Environment.NewLine, texts.Concat(variant.Missing));
    }

    /// <summary>The same comparison for given plans.</summary>
    internal static IReadOnlyList<PlanVariant> Choose(IReadOnlyList<PlanVariant> variants)
    {
        // Only the plans with the fewest problems compete.
        (int, int, int) Problems(PlanVariant v) => (v.Missing.Count, v.Figures.Errors, v.Figures.Hints);
        (int, int, int) least = variants.Min(Problems);
        PlanVariant[] good = [.. variants.Where(v => Problems(v) == least)];
        decimal price = good.Min(v => v.Figures.Price);
        int joints = good.Min(v => v.Figures.Joints);
        double? flow = good.Max(v => v.Figures.Flow);

        // The sum of what each figure is worse than the best one, as shares.
        double Distance(PlanVariant v) =>
            (double)(v.Figures.Price / Math.Max(price, 1)) + ((double)v.Figures.Joints / Math.Max(joints, 1)) + (flow is { } most ? most / (v.Figures.Flow ?? 0.1) : 0);

        var chosen = new List<(VariantMerit Merit, PlanVariant Variant)>
        {
            (VariantMerit.Balanced, good.MinBy(Distance)!),
            (VariantMerit.Cheapest, good.OrderBy(v => v.Figures.Price).ThenBy(Distance).First()),
            (VariantMerit.FewestJoints, good.OrderBy(v => v.Figures.Joints).ThenBy(Distance).First())
        };
        if (flow is not null)
        {
            chosen.Add((VariantMerit.MostFlow, good.OrderByDescending(v => v.Figures.Flow).ThenBy(Distance).First()));
        }

        return [.. chosen.GroupBy(c => c.Variant, ReferenceEqualityComparer.Instance).Select(g => g.First().Variant with { Merits = [.. g.Select(c => c.Merit)] })];
    }
}
