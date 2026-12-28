using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Planning;

/// <summary>The small pipe run of the technical proof (milestone M1), with pipes in two directions.</summary>
public static class ProofAssembly
{
    public static PipeAssembly Create()
    {
        var assembly = new PipeAssembly(ProofParts.Elbow, new Placement(Vec3.Zero, Vec3.UnitX, Vec3.UnitZ));
        int tee = assembly.Connect(0, 0, ProofParts.Pipe50, 500, ProofParts.Tee, 0, new Placement(Vec3.Zero, Vec3.UnitX, Vec3.UnitZ));
        assembly.Connect(tee, 1, ProofParts.Pipe50, 700, ProofParts.Elbow, 0, new Placement(Vec3.Zero, -Vec3.UnitX, Vec3.UnitY));
        assembly.Connect(tee, 2, ProofParts.Pipe50, 400, ProofParts.Coupling, 0, new Placement(Vec3.Zero, Vec3.UnitZ, Vec3.UnitX));
        return assembly;
    }
}
