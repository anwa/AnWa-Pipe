using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Tests;

/// <summary>The shipped library and the parts that several tests use.</summary>
internal static class TestParts
{
    public static PartLibrary Library { get; } = PartLibrary.Load(PartLibrary.DefaultFolder);

    public static Part Pipe => Library["AS0050.P10"];

    public static Part Elbow => Library["AS0403.000.050"];

    public static Part Tee => Library["AS0502.000.050"];

    public static Part Coupling => Library["AS0101.000.050"];
}
