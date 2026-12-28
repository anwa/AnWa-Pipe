using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Parts;

/// <summary>
/// The parts of the technical proof (milestone M1), with the dimensions from docs/PARTS_SURVEY.md. The parts library
/// of milestone M2 replaces this class with data files.
/// </summary>
public static class ProofParts
{
    // The shop does not state the bore behind the pipe stop. It only affects the picture, not the cut lengths.
    private const double AssumedBore = 42;
    private const string Bore = "Bore behind the pipe stop";

    public static readonly Pipe Pipe50 = new("AS0050.P10", "Pipe 50 x 2.4 PN10", 50, 2.4);

    public static readonly Fitting Elbow = new(
        "AS0403.000.050",
        FittingKind.Elbow90,
        "Elbow 90° 50 mm",
        50,
        62,
        AssumedBore,
        [new Socket(Vec3.UnitX, 27, 31), new Socket(Vec3.UnitZ, 27, 31)],
        [new UnconfirmedDimension(Bore, AssumedBore)]);

    /// <summary>
    /// The shop states the length 104 mm and the socket depth 30 mm; the stop distance 52 - 30 = 22 mm is smaller than
    /// half the pipe diameter and therefore doubtful. The length of the branch is missing and assumed equal.
    /// </summary>
    public static readonly Fitting Tee = new(
        "AS0502.000.050",
        FittingKind.Tee90,
        "Tee 90° 50 mm",
        50,
        62.5,
        AssumedBore,
        [new Socket(-Vec3.UnitX, 22, 30), new Socket(Vec3.UnitX, 22, 30), new Socket(Vec3.UnitZ, 22, 30)],
        [
            new UnconfirmedDimension("Stop distance of the run", 22),
            new UnconfirmedDimension("Stop distance of the branch", 22),
            new UnconfirmedDimension(Bore, AssumedBore)
        ]);

    /// <summary>Length 66 mm with two sockets of 32 mm: a stop ring of 2 mm.</summary>
    public static readonly Fitting Coupling = new(
        "AS0101.000.050",
        FittingKind.Coupling,
        "Coupling 50 mm",
        50,
        61,
        AssumedBore,
        [new Socket(-Vec3.UnitX, 1, 32), new Socket(Vec3.UnitX, 1, 32)],
        [new UnconfirmedDimension(Bore, AssumedBore)]);

    public static IReadOnlyList<Fitting> Fittings { get; } = [Elbow, Tee, Coupling];
}
