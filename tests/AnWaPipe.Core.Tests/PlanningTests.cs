using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.SolidCraft;

namespace AnWaPipe.Core.Tests;

public class PlanningTests
{
    private static readonly Placement s_straight = new(Vec3.Zero, Vec3.UnitX, Vec3.UnitZ);

    [Fact]
    public void CutLengthSubtractsTheStopDistancesOnly()
    {
        // Worked example of docs/CONCEPT.md: two elbows 500 mm apart.
        Connection socket = TestParts.Elbow.Connections[0];

        Assert.Equal(new CutLength(446, 384), CutLength.Between(500, socket, socket));
    }

    [Fact]
    public void FittingsWithTouchingRimsAreTheShortestPossibleJoint()
    {
        Connection socket = TestParts.Elbow.Connections[0];

        Assert.Equal(new CutLength(62, 0), CutLength.Between(116, socket, socket));
        Assert.Throws<ArgumentOutOfRangeException>(() => CutLength.Between(115.9, socket, socket));
        Assert.Throws<ArgumentOutOfRangeException>(() => CutLength.Between(double.NaN, socket, socket));
    }

    [Fact]
    public void PipesReachTheStopsOfBothFittings()
    {
        PipeAssembly assembly = ProofAssembly.Create(TestParts.Library);

        Assert.Equal([451, 651, 377], assembly.Pipes.Select(p => p.Length.Cut));
        foreach (PlacedPipe pipe in assembly.Pipes)
        {
            Vec3 end = pipe.Placement.Point(Vec3.UnitX * pipe.Length.Cut);
            AssertIsStop(assembly.Fittings[pipe.StartFitting], pipe.Placement.Origin);
            AssertIsStop(assembly.Fittings[pipe.EndFitting], end);
        }

        static void AssertIsStop(PlacedFitting fitting, Vec3 point) =>
            Assert.Contains(Enumerable.Range(0, fitting.Fitting.Connections.Count), i => (fitting.StopPoint(i) - point).Length < 1e-6);
    }

    [Fact]
    public void WrongConnectionsAreRefused()
    {
        var assembly = new PipeAssembly(TestParts.Elbow, s_straight);

        Assert.Throws<ArgumentException>(() => assembly.Connect(0, 0, TestParts.Pipe, 500, TestParts.Tee, 1, s_straight));
        Assert.Throws<ArgumentException>(() => assembly.Connect(0, 0, TestParts.Library["SC0301.050"], 500, TestParts.Tee, 0, s_straight));
        assembly.Connect(0, 0, TestParts.Pipe, 500, TestParts.Tee, 0, s_straight);
        Assert.Throws<InvalidOperationException>(() => assembly.Connect(0, 0, TestParts.Pipe, 500, TestParts.Tee, 0, s_straight));
        Assert.Equal(2, assembly.Fittings.Count);
    }

    [Fact]
    public void PartsListKeepsPipesOfDifferentLengthApart()
    {
        IReadOnlyList<PartsListRow> rows = PartsList.Create(ProofAssembly.Create(TestParts.Library));

        Assert.Equal(6, rows.Count);
        Assert.Equal(3, rows.Count(r => r.ArticleNumber == TestParts.Pipe.Id));
        Assert.Equal(2, rows.Single(r => r.ArticleNumber == TestParts.Elbow.Id).Quantity);
    }

    [Fact]
    public void ExplodedPartsMoveApartByTheGapAtEveryJoint()
    {
        PipeAssembly assembly = ProofAssembly.Create(TestParts.Library);
        ExplodedLayout exploded = ExplodedLayout.Create(assembly, 60);

        Assert.Equal(Vec3.Zero, exploded.Fittings[0]);
        for (int i = 0; i < assembly.Pipes.Count; i++)
        {
            PlacedPipe pipe = assembly.Pipes[i];
            Assert.Equal(60, (exploded.Pipes[i] - exploded.Fittings[pipe.StartFitting]).Length, 6);
            Assert.Equal(60, (exploded.Fittings[pipe.EndFitting] - exploded.Pipes[i]).Length, 6);
        }
    }

    [Fact]
    public void EveryLineOfThePartsListGetsOneSeparateBalloon()
    {
        PipeAssembly assembly = ProofAssembly.Create(TestParts.Library);
        DrawingLayout layout = DrawingLayout.Create(assembly, ExplodedLayout.Create(assembly, 60));

        Assert.Equal(5, layout.Scale);
        Assert.Equal(PartsList.Create(assembly).Count, layout.Balloons.Count);
        for (int i = 0; i < layout.Balloons.Count; i++)
        {
            for (int j = 0; j < i; j++)
            {
                // SolidCraft draws the circles with a diameter of 10 mm.
                Assert.True((layout.Balloons[i].Circle - layout.Balloons[j].Circle).Length > 11);
            }
        }
    }
}
