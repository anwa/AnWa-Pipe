using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Planning;

/// <summary>A small example pipe run with pipes in two directions for the drawing, until plans have drawings of their own (milestone M5).</summary>
public static class ProofAssembly
{
    public static PipeAssembly Create(PartLibrary library)
    {
        Part pipe = library["AS0050.P10"];
        Part elbow = library["AS0403.000.050"];
        Part teePart = library["AS0502.000.050"];
        var assembly = new PipeAssembly(elbow, new Placement(Vec3.Zero, Vec3.UnitX, Vec3.UnitZ));
        int tee = assembly.Connect(0, 0, pipe, 500, teePart, 0, new Placement(Vec3.Zero, Vec3.UnitX, Vec3.UnitZ));
        assembly.Connect(tee, 1, pipe, 700, elbow, 0, new Placement(Vec3.Zero, -Vec3.UnitX, Vec3.UnitY));
        assembly.Connect(tee, 2, pipe, 400, library["AS0101.000.050"], 0, new Placement(Vec3.Zero, Vec3.UnitZ, Vec3.UnitX));
        return assembly;
    }
}
