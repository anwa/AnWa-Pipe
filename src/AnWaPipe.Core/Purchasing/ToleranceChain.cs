using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Purchasing;

/// <summary>
/// The pipes of a run that lie along one axis of the room. Both ends of a run are fixed, at a device or at a tee of
/// another run, so the deviations of these pipes and their fittings add up between them. A diagonal pipe belongs to
/// both of its axes; a run of hose gives way and a run with an open end is not held, so they have no chain.
/// </summary>
/// <param name="Axis">0 for X, 1 for Y, 2 for Z.</param>
/// <param name="Pipes">Indices in the pipes of the plan.</param>
/// <param name="Typical">Deviation to expect when single deviations partly cancel each other out (root of the sum of squares).</param>
/// <param name="Worst">Deviation when all of them go in the same direction.</param>
/// <param name="FitPipe">The pipe to measure on site before it is cut, or null when the deviation is small.</param>
/// <param name="FitRange">How far the length of this pipe can differ from the calculated one.</param>
public sealed record ToleranceChain(int Route, int Axis, IReadOnlyList<int> Pipes, double Typical, double Worst, int? FitPipe, double FitRange)
{
    /// <summary>Up to this deviation the pipes and sockets give way without a piece that is cut to fit.</summary>
    public const double Harmless = 5;

    /// <summary>The chains of all runs. Every run has at least one pipe that is cut to fit, in the direction with the largest deviation.</summary>
    public static IReadOnlyList<ToleranceChain> Create(PlanModel model, RoomPlan plan, CuttingSettings settings)
    {
        var chains = new List<ToleranceChain>();
        foreach (PipeRoute route in plan.Routes.Where(r => r.Hose is null && !r.HasOpenEnd))
        {
            ToleranceChain[] own =
            [
                .. Enumerable.Range(0, 3)
                    .Select(axis => (Axis: axis, Pipes: Enumerable.Range(0, model.Pipes.Count).Where(i => model.Pipes[i].Route == route.Id && Share(model, i, axis) > 1e-6).ToArray()))
                    .Where(group => group.Pipes.Length > 0)
                    .Select(group => Create(model, settings, route.Id, group.Axis, group.Pipes))
            ];
            double largest = own.Length == 0 ? 0 : own.Max(c => c.Worst);
            bool chosen = false;
            foreach (ToleranceChain chain in own)
            {
                bool needed = chain.Worst > Harmless || (!chosen && chain.Worst == largest);
                chosen |= needed;
                chains.Add(needed ? chain : chain with { FitPipe = null, FitRange = 0 });
            }
        }

        return chains;
    }

    /// <summary>How much of a change of the length of a pipe acts along an axis.</summary>
    private static double Share(PlanModel model, int pipe, int axis) => Math.Abs(model.Pipes[pipe].Pipe.Placement.XAxis[axis]);

    private static ToleranceChain Create(PlanModel model, CuttingSettings settings, int route, int axis, IReadOnlyList<int> pipes)
    {
        List<double> deviations = [];
        foreach (int i in pipes)
        {
            PlannedPipe pipe = model.Pipes[i];
            double share = Share(model, i, axis);
            deviations.Add(settings.SawTolerance * share);
            AddEnd(pipe.Pipe.StartFitting, pipe.StartIsConfirmed, share);
            AddEnd(pipe.Pipe.EndFitting, pipe.EndIsConfirmed, share);
        }

        // The longest pipe along the axis is the easiest one to measure, and to shorten once more.
        int fit = pipes.OrderByDescending(i => Math.Round(Share(model, i, axis), 6)).ThenByDescending(i => model.Pipes[i].Pipe.Length.Cut).First();
        double worst = deviations.Sum();
        return new ToleranceChain(route, axis, pipes, Math.Sqrt(deviations.Sum(d => d * d)), worst, fit, (worst / Share(model, fit, axis)) - settings.SawTolerance);

        void AddEnd(int fitting, bool isConfirmed, double share)
        {
            deviations.Add(settings.GlueGap * share);
            deviations.Add((isConfirmed ? settings.PartTolerance : CuttingSettings.UnconfirmedTolerance) * share);
            if (fitting >= 0 && model.Fittings[fitting].Fitting.Fitting.Data.Kind is PartKind.MaleAdapter or PartKind.FemaleAdapter)
            {
                deviations.Add(settings.ThreadGap * share);
            }
        }
    }
}
