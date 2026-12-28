using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Settings;

namespace AnWaPipe.Core.Tests;

public class LibraryTests
{
    private const string Valid = """
        { "id": "A", "kind": "coupling", "category": "fitting", "name": { "de": "a", "en": "b" }, "url": "https://example.test/a", "color": "black",
          "dimensions": { "pipeDiameter": 50, "outerDiameter": 61, "length": 66, "socketDepth": 32, "bore": { "value": 42, "source": "estimated" } },
          "articles": [ { "number": "A", "price": 1.5 } ] }
        """;

    [Fact]
    public void ShippedLibraryIsCompleteAndValid()
    {
        Assert.Empty(TestParts.Library.Problems);
        Assert.Equal(26, TestParts.Library.Parts.Count);
        Assert.Equal(36, TestParts.Library.Parts.Sum(p => p.Data.Articles.Count));
    }

    [Fact]
    public void ConnectionsFollowFromTheDimensions()
    {
        Connection elbow = TestParts.Library["AS0401.000.050"].Connections[1];
        Assert.Equal(11.5, elbow.StopDistance);
        Assert.Equal(-Math.Sqrt(0.5), elbow.Direction.X, 9);
        Assert.Equal(Math.Sqrt(0.5), elbow.Direction.Z, 9);

        // Length 66 mm, two sockets of 32 mm: the stop ring is 2 mm wide.
        Assert.All(TestParts.Coupling.Connections, c => Assert.Equal(1, c.StopDistance));

        // Length 104 mm, sockets of 30 mm.
        Assert.All(TestParts.Tee.Connections, c => Assert.Equal(22, c.StopDistance));

        // The adapter nipple glues into a 63 mm socket or onto a 50 mm pipe, at the same end.
        Connection[] end = [.. TestParts.Library["AS0302.050.050"].Connections.Where(c => c.End == 0)];
        Assert.Equal([ConnectionType.Socket, ConnectionType.Spigot], end.Select(c => c.Type));
        Assert.All(end, c => Assert.Equal(-Vec3.UnitX, c.Direction));
    }

    [Fact]
    public void PartsWithUncertainCutLengthsAreMarked()
    {
        Assert.False(TestParts.Elbow.CutLengthIsUnconfirmed);
        Assert.False(TestParts.Coupling.CutLengthIsUnconfirmed);
        Assert.True(TestParts.Tee.CutLengthIsUnconfirmed);
        Assert.True(TestParts.Library["AS0601.000.050"].CutLengthIsUnconfirmed);
    }

    [Theory]
    [InlineData("\"length\": 66", "\"length\": 60")]
    [InlineData("\"length\": 66, ", "")]
    [InlineData("\"length\": 66", "\"length\": -66")]
    [InlineData("\"length\": 66", "\"lenght\": 66")]
    [InlineData("\"price\": 1.5", "\"price\": 0")]
    [InlineData("\"price\": 1.5", "\"cost\": 1.5")]
    [InlineData("https:", "file:")]
    [InlineData("coupling", "unknown")]
    [InlineData("\"en\": \"b\"", "\"en\": \"\"")]
    public void InvalidPartIsReportedAndTheOthersAreLoaded(string text, string replacement)
    {
        PartLibrary library = Load(Valid.Replace(text, replacement, StringComparison.Ordinal), Valid.Replace("\"A\"", "\"B\"", StringComparison.Ordinal));

        Assert.Equal("B", Assert.Single(library.Parts).Id);
        Assert.Equal("A", Assert.Single(library.Problems).PartId);
    }

    [Fact]
    public void DuplicateAndDamagedFilesAreReported()
    {
        Assert.Single(Load(Valid, Valid).Problems);
        Assert.Single(Load("{").Problems);
        Assert.Single(PartLibrary.Load(Path.Combine(AppContext.BaseDirectory, "missing")).Problems);
    }

    [Fact]
    public void SearchFindsNamesInBothLanguagesAndArticleNumbers()
    {
        Assert.Equal(TestParts.Tee, Assert.Single(TestParts.Library.Parts, p => PartDetails.Matches(p, "t-stück")));
        Assert.Contains(TestParts.Elbow, TestParts.Library.Parts.Where(p => PartDetails.Matches(p, "50 elbow")));
        Assert.Equal(TestParts.Pipe, Assert.Single(TestParts.Library.Parts, p => PartDetails.Matches(p, "as0050.p10.005")));
        Assert.All(TestParts.Library.Parts, p => Assert.True(PartDetails.Matches(p, " ")));
    }

    [Fact]
    public void DetailsAreInGerman()
    {
        Assert.Equal("ab 2,82 €", PartDetails.PriceSummary(TestParts.Pipe));
        Assert.Equal("mindestens 6 Stück", PartDetails.Articles(TestParts.Pipe)[1].MinimumOrder);
        Assert.Equal(["2 × Klebemuffe 50 mm, 31 mm tief"], PartDetails.Connections(TestParts.Elbow));
        Assert.Contains(new DimensionRow("Rohranschlag bis Achse", "27 mm", DimensionSource.Shop, "Shop", true), PartDetails.Dimensions(TestParts.Elbow));
    }

    [Fact]
    public void SettingsSurviveARestartAndADamagedFile()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("AnWa-Pipe-Test-");
        try
        {
            var store = new SettingsStore(Path.Combine(folder.FullName, "new"));
            Assert.Equal(new AppSettings(L.German, ThemeChoice.System), store.Load());

            var settings = new AppSettings(L.English, ThemeChoice.Dark);
            store.Save(settings);
            Assert.Equal(settings, store.Load());

            string file = Path.Combine(folder.FullName, "new", "settings.json");
            Assert.Equal(file, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(file)!)));
            File.WriteAllText(file, "{ \"language\": \"fr\" }");
            Assert.Equal(new AppSettings(), store.Load());
            File.WriteAllText(file, "{");
            Assert.Equal(new AppSettings(), store.Load());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static PartLibrary Load(params string[] parts)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("AnWa-Pipe-Test-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "parts.json"), $$"""{ "supplier": "s", "priceDate": "2026-12-28", "parts": [ {{string.Join(',', parts)}} ] }""");
            return PartLibrary.Load(folder.FullName);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
