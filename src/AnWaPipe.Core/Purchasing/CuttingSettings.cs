namespace AnWaPipe.Core.Purchasing;

/// <summary>Assumptions about sawing and gluing in millimetres.</summary>
/// <param name="Kerf">Width of a saw cut.</param>
/// <param name="SawTolerance">How far a sawn length can be off.</param>
/// <param name="PartTolerance">How far a pipe stop of a fitting with confirmed dimensions can be off.</param>
/// <param name="GlueGap">How far a glued pipe can end before its stop.</param>
/// <param name="ThreadGap">How far a thread can stay out because of its seal.</param>
public sealed record CuttingSettings(double Kerf = 3, double SawTolerance = 1, double PartTolerance = 1, double GlueGap = 1, double ThreadGap = 5)
{
    /// <summary>Assumed for a dimension that is not confirmed. It can be wrong by more, so it has to be measured first.</summary>
    public const double UnconfirmedTolerance = 5;

    public bool IsValid => new[] { Kerf, SawTolerance, PartTolerance, GlueGap, ThreadGap }.All(v => v is >= 0 and <= 20);
}
