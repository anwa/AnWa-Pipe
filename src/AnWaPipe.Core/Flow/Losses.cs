using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Flow;

/// <summary>
/// Losses of head in metres of water for flows in m³/h. The coefficients come from the table of the Engineering ToolBox
/// for threaded fittings, which is on the safe side for glued ones; sources and assumptions are in docs/CONCEPT.md.
/// </summary>
internal static class Losses
{
    public const double MetresPerBar = 10.2;

    /// <summary>A tee costs this much straight on, shared by both sides, and the rest of 2.0 in the branch.</summary>
    public const double TeeSide = 0.45;
    public const double TeeBranch = 2.0 - TeeSide;

    /// <summary>A bend of a hose by 90° with a large radius.</summary>
    public const double HoseBend = 0.2;

    public const double IntoPipe = 0.5;
    public const double IntoPool = 1.0;

    private const double Gravity = 9.81;

    /// <summary>Kinematic viscosity of water at 25 °C in m²/s.</summary>
    private const double Viscosity = 0.89e-6;

    /// <summary>Roughness in millimetres, assumed for glued pipe and for the spiral of a hose.</summary>
    private const double PipeRoughness = 0.01;
    private const double HoseRoughness = 0.1;

    public static double Coefficient(Part part) => part.Data.Kind switch
    {
        PartKind.Elbow => part["angle"] > 60 ? 1.5 : 0.4,
        PartKind.CheckValve => 2,
        PartKind.BallValve => 0.05,
        PartKind.PipeClip or PartKind.Saddle => 0,
        _ => 0.08
    };

    /// <summary>In m/s, for a bore in millimetres.</summary>
    public static double Velocity(double flow, double bore) => flow / 3600 / (Math.PI * bore * bore / 4e6);

    /// <param name="length">In millimetres.</param>
    /// <param name="coefficient">Sum of the coefficients of the fittings.</param>
    public static (double Loss, double Slope) Pipe(double flow, double length, double coefficient, double bore, bool isHose)
    {
        double velocity = Math.Abs(Velocity(flow, bore));

        // Below the turbulent range the formula of Haaland is kept at its limit; such small flows do not matter here.
        double reynolds = Math.Max(velocity * bore / 1000 / Viscosity, 4000);
        double roughness = (isHose ? HoseRoughness : PipeRoughness) / bore;
        double root = -1.8 * Math.Log10(Math.Pow(roughness / 3.7, 1.11) + (6.9 / reynolds));
        double friction = 1 / (root * root);
        double loss = ((friction * length / bore) + coefficient) * velocity * velocity / (2 * Gravity);
        return Signed(flow, loss);
    }

    public static (double Loss, double Slope) Valve(double flow, double kv) => Signed(flow, MetresPerBar * (flow / kv) * (flow / kv));

    /// <summary>The negative head of a pump between the points of its curve; beyond them the curve goes on in a straight line.</summary>
    public static (double Loss, double Slope) Pump(double flow, IReadOnlyList<CurvePoint> curve)
    {
        int i = 1;
        while (i < curve.Count - 1 && flow > curve[i].Flow)
        {
            i++;
        }

        CurvePoint a = curve[i - 1];
        CurvePoint b = curve[i];
        double slope = (a.Head - b.Head) / (b.Flow - a.Flow);
        return (-(a.Head - ((flow - a.Flow) * slope)), slope);
    }

    private static (double Loss, double Slope) Signed(double flow, double loss) =>
        (Math.Sign(flow) * loss, flow == 0 ? 0 : 2 * loss / Math.Abs(flow));
}
