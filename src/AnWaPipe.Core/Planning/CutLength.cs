using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Planning;

/// <summary>
/// Length of a pipe between two sockets and the only place where it is calculated. The 3D view, the parts list and
/// the SolidCraft export use this result.
/// </summary>
/// <param name="Cut">Length to saw: the pipe reaches the stop in both sockets.</param>
/// <param name="Visible">Length that stays visible between the socket rims.</param>
public sealed record CutLength(double Cut, double Visible)
{
    /// <summary>Calculates the length for the distance between the origins of the two fittings.</summary>
    public static CutLength Between(double distance, Connection start, Connection end)
    {
        double visible = distance - start.RimDistance - end.RimDistance;
        if (!double.IsFinite(distance) || visible < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(distance), distance, "The fittings are too close to each other: their sockets would overlap.");
        }

        return new CutLength(distance - start.StopDistance - end.StopDistance, visible);
    }
}
