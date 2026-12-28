using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;

namespace AnWaPipe.Core.Tests;

public class PlanningTests
{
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
}
