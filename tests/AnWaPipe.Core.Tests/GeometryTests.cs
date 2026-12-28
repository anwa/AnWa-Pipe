using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.SolidCraft;

namespace AnWaPipe.Core.Tests;

public class GeometryTests
{
    public static TheoryData<string> ArticleNumbers => [.. TestParts.Library.Parts.Where(p => p.Model.Count > 0).Select(p => p.Id)];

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
    public void ShippedMeshBelongsToThePart(string id)
    {
        // Fails when a dimension or template changes and the meshes were not written again with AnWaPipe.ModelBuilder.
        Part part = TestParts.Library[id];
        string path = ModelFiles.ShippedPath(part);

        Assert.Equal(PartModel.Fingerprint(PartModel.Create(part)), StlHeader.Read(path));
        TriangleMesh mesh = StlReader.Read(path);

        // Every socket is open and has its floor at the stop; every connection reaches exactly to its rim.
        Assert.All(part.Connections.Where(c => c.Type != ConnectionType.Saddle), c =>
        {
            Assert.True(HasRing(mesh, c, c.RimDistance, c.RimDiameter / 2), $"{c.Type} {c.End}: rim");
            if (c.Type is ConnectionType.Socket or ConnectionType.Clamp)
            {
                Assert.True(HasRing(mesh, c, c.StopDistance, c.Diameter / 2), $"{c.Type} {c.End}: stop");
            }
        });
    }

    [Fact]
    public void NormalsAreSmoothOnCurvesAndSharpAtEdges()
    {
        TriangleMesh mesh = StlReader.Read(ModelFiles.ShippedPath(TestParts.Coupling));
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
    public void RimPointsLieOnTheOutlineOfACircle()
    {
        var centre = new Vec3(100, 200, 300);
        foreach (ViewDirection view in new[] { ViewDirection.Isometric, ViewDirection.FromTop, ViewDirection.FromFront, ViewDirection.FromRight })
        {
            foreach (Vec3 axis in new[] { Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ })
            {
                Vec3[] rim = [.. view.Rim(centre, axis, 50)];

                Assert.Equal(view.IsEndOn(axis) ? 4 : 2, rim.Length);
                Assert.All(rim, p => Assert.Equal(25, (p - centre).Length, 9));
                Assert.All(rim, p => Assert.Equal(0, (p - centre).Dot(axis), 9));
                Assert.All(rim, p => Assert.Equal(25, (view.Project(p) - view.Project(centre)).Length, 9));
            }
        }
    }

    [Theory]
    [InlineData(-5, 5, 15, 5, true)]
    [InlineData(5, 5, 6, 6, true)]
    [InlineData(-5, 11, 15, 11, false)]
    [InlineData(-5, 4, 4, -5, false)]
    [InlineData(-1, 5, -9, 5, false)]
    public void ALineThroughARectangleIsFound(double x1, double y1, double x2, double y2, bool expected) =>
        Assert.Equal(expected, new PaperRect(default, new PaperPoint(10, 10)).Intersects(new PaperPoint(x1, y1), new PaperPoint(x2, y2)));

    private static bool HasRing(TriangleMesh mesh, Connection connection, double distance, double radius) =>
        mesh.Vertices.Any(v =>
        {
            Vec3 local = v - connection.Base;
            double along = local.Dot(connection.Direction);
            return Math.Abs(along - distance) < 0.05 && Math.Abs((local - (connection.Direction * along)).Length - radius) < 0.05;
        });
}
