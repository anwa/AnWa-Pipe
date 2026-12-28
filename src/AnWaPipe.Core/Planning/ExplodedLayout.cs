using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Planning;

/// <summary>Displacement of every part in the exploded view: parts move apart along the pipe that connects them.</summary>
public sealed record ExplodedLayout(IReadOnlyList<Vec3> Fittings, IReadOnlyList<Vec3> Pipes)
{
    /// <param name="gap">Additional distance at every joint in millimetres.</param>
    public static ExplodedLayout Create(PipeAssembly assembly, double gap)
    {
        var fittings = new Vec3[assembly.Fittings.Count];
        var pipes = new Vec3[assembly.Pipes.Count];

        // A pipe always starts at a fitting that was placed before, so one pass is enough.
        for (int i = 0; i < pipes.Length; i++)
        {
            PlacedPipe pipe = assembly.Pipes[i];
            Vec3 step = pipe.Placement.XAxis * gap;
            pipes[i] = fittings[pipe.StartFitting] + step;
            fittings[pipe.EndFitting] = pipes[i] + step;
        }

        return new ExplodedLayout(fittings, pipes);
    }
}
