namespace AnWaPipe.Core.Flow;

/// <summary>Largest velocities in m/s before the plan gives a hint. The defaults are the upper limits of the KSB centrifugal pump lexicon.</summary>
public sealed record FlowSettings(double MostSuction = 1.8, double MostPressure = 2.3)
{
    public bool IsValid => MostSuction is > 0 and <= 10 && MostPressure is > 0 and <= 10;
}
