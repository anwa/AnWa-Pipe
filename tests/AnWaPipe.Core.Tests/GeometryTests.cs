using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Tests;

public class GeometryTests
{
    public static TheoryData<string> ArticleNumbers => [.. ProofParts.Fittings.Select(f => f.ArticleNumber)];

    [Fact]
    public void PlacementIsRightHanded()
    {
        var placement = new Placement(new Vec3(10, 0, 0), Vec3.UnitZ, Vec3.UnitX);

        Assert.Equal(-Vec3.UnitY, placement.YAxis);
        Assert.Equal(new Vec3(13, -2, 1), placement.Point(new Vec3(1, 2, 3)));
        Assert.Throws<ArgumentException>(() => new Placement(Vec3.Zero, Vec3.UnitX, new Vec3(1, 0, 1)));
    }

    [Theory]
    [MemberData(nameof(ArticleNumbers))]
    public void ShippedMeshHasTheDimensionsOfThePart(string articleNumber)
    {
        // Fails when a dimension changes and the meshes were not written again with AnWaPipe.ModelBuilder.
        Fitting fitting = ProofParts.Fittings.Single(f => f.ArticleNumber == articleNumber);
        TriangleMesh mesh = StlReader.Read(ModelFiles.ShippedPath(fitting));
        (Vec3 min, Vec3 max) = mesh.Bounds();
        double radius = fitting.OuterDiameter / 2;

        AssertExtent(max.X, Vec3.UnitX);
        AssertExtent(-min.X, -Vec3.UnitX);
        AssertExtent(max.Z, Vec3.UnitZ);
        AssertExtent(-min.Z, -Vec3.UnitZ);
        AssertExtent(max.Y, Vec3.UnitY);
        Assert.All(fitting.Sockets, socket => Assert.True(HasSocketFloor(mesh, socket, fitting.PipeDiameter / 2)));

        void AssertExtent(double actual, Vec3 direction)
        {
            double expected = fitting.Sockets.Where(s => s.Direction == direction).Select(s => s.RimDistance).DefaultIfEmpty(radius).Max();
            Assert.Equal(expected, actual, 0.3);
        }
    }

    [Fact]
    public void NormalsAreSmoothOnCurvesAndSharpAtEdges()
    {
        TriangleMesh mesh = StlReader.Read(ModelFiles.ShippedPath(ProofParts.Coupling));
        IReadOnlyList<Vec3> normals = MeshNormals.Create(mesh);

        Assert.All(normals, n => Assert.Equal(1, n.Length, 6));

        // Normals are perpendicular to the axis on the cylinders (within 3 degrees, as the mesh is coarse) and parallel
        // to it on the end faces; anything between would be a rounded edge.
        Assert.All(mesh.Vertices.Zip(normals), pair => Assert.True(Math.Abs(pair.Second.X) < 0.05 || Math.Abs(pair.Second.X) > 0.99));
    }

    [Fact]
    public void IncompleteStlFileIsRefused()
    {
        byte[] file = new byte[84];
        file[80] = 1;

        Assert.Throws<InvalidDataException>(() => StlReader.Read(new MemoryStream(file)));
        Assert.Throws<InvalidDataException>(() => StlReader.Read(new MemoryStream(new byte[10])));
    }

    [Fact]
    public void BalloonsStandBelowHorizontalAndLeftOfVerticalPipes()
    {
        Assert.True(IsometricView.Beside(Vec3.UnitX).Y < 0);
        Assert.True(IsometricView.Beside(-Vec3.UnitX).Y < 0);
        Assert.Equal(-1, IsometricView.Beside(Vec3.UnitZ).X, 9);
        Assert.Equal(-1, IsometricView.Beside(-Vec3.UnitZ).X, 9);
        PaperPoint side = IsometricView.Beside(Vec3.UnitX);
        Assert.Equal(0, IsometricView.Unproject(side).Dot(Vec3.UnitX), 9);
    }

    private static bool HasSocketFloor(TriangleMesh mesh, Socket socket, double pipeRadius) =>
        mesh.Vertices.Any(v =>
        {
            double along = v.Dot(socket.Direction);
            return Math.Abs(along - socket.StopDistance) < 0.05 && Math.Abs((v - (socket.Direction * along)).Length - pipeRadius) < 0.05;
        });
}
