using System.Net;

using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Reports;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

/// <summary>Own parts, other suppliers and newer prices.</summary>
public class CatalogTests
{
    private static readonly DateOnly s_later = new(2027, 3, 1);

    private static PartData OwnElbow => TestParts.Elbow.Data with
    {
        Id = "X-90",
        Supplier = "Baumarkt",
        PriceDate = s_later,
        Url = null,
        BasedOn = PlanParts.Elbow,
        IsStandard = true,
        Articles = [new Article("X-90", 0.99m)],
        Dimensions = new Dictionary<string, Dimension>(TestParts.Elbow.Dimensions) { ["stopDistance"] = new(30, DimensionSource.Measured) }
    };

    [Fact]
    public void OwnPartReplacesTheLibraryPartInPlans()
    {
        RoomPlan plan = PlanTemplates.Example();
        PartLibrary library = TestParts.Library.With([OwnElbow]);
        Assert.Empty(library.Problems);

        var before = PlanModel.Create(plan, TestParts.Library);
        var after = PlanModel.Create(plan, library);
        Assert.DoesNotContain(after.Fittings, f => f.Fitting.Fitting.Id == PlanParts.Elbow);
        Assert.Equal(before.Fittings.Count(f => f.Fitting.Fitting.Id == PlanParts.Elbow), after.Fittings.Count(f => f.Fitting.Fitting.Id == "X-90"));

        // A pipe between two elbows is shorter by twice the longer way to the stop.
        int pipe = Enumerable.Range(0, before.Pipes.Count).First(i => Ends(before, i).All(f => f == PlanParts.Elbow));
        Assert.Equal(before.Pipes[pipe].Pipe.Length.Cut - 6, after.Pipes[pipe].Pipe.Length.Cut, 6);

        var purchase = PurchasePlan.Create(plan, after, library, new CuttingSettings(), new PurchaseOptions());
        PurchaseRow row = Assert.Single(purchase.Rows, r => r.Part.Id == "X-90");
        Assert.Equal(("Baumarkt", 0.99m, s_later), (row.Part.Supplier, row.Article.Price, row.PriceDate));
        Report report = PlanReport.Create(plan, after, purchase, PlanCheck.Create(plan, after, library, new FlowSettings()));
        Assert.Contains(report.Notes, n => n.Contains("Baumarkt", StringComparison.Ordinal));

        static IEnumerable<string> Ends(PlanModel model, int i) =>
            new[] { model.Pipes[i].Pipe.StartFitting, model.Pipes[i].Pipe.EndFitting }.Select(f => f < 0 ? string.Empty : model.Fittings[f].Fitting.Fitting.Id);
    }

    [Fact]
    public void OwnPartThatDoesNotFitIsReportedAndLeftOut()
    {
        Dictionary<string, Dimension> other = new(TestParts.Elbow.Dimensions) { ["pipeDiameter"] = new(40, DimensionSource.Shop) };
        PartData[] wrong =
        [
            OwnElbow with { Dimensions = other },
            OwnElbow with { Supplier = " " },
            OwnElbow with { BasedOn = "unknown" },
            OwnElbow with { Kind = PartKind.Cap },
            OwnElbow with { Id = PlanParts.Tee },
            OwnElbow with { Articles = [new Article(PlanParts.Elbow, 1)] },
            OwnElbow with { Url = "http://example.test" }
        ];
        foreach (PartData part in wrong)
        {
            PartLibrary library = TestParts.Library.With([part]);
            Assert.Single(library.Problems);
            Assert.Equal(TestParts.Library.Parts.Count, library.Parts.Count);
        }

        // Another size can be in the library, but it cannot take the place of the 50 mm part.
        Assert.Empty(TestParts.Library.With([OwnElbow with { Dimensions = other, IsStandard = false }]).Problems);
    }

    [Fact]
    public void EveryPartCanBeCopiedAndUsedAsStandard()
    {
        foreach (Part part in TestParts.Library.Parts)
        {
            PartData copy = part.Data with
            {
                Id = $"copy {part.Id}",
                Supplier = "S",
                BasedOn = part.Id,
                IsStandard = true,
                Articles = [.. part.Data.Articles.Select(a => a with { Number = $"copy {a.Number}" })]
            };
            PartLibrary library = TestParts.Library.With([copy]);
            Assert.Empty(library.Problems);
            Assert.Equal(copy.Id, library.Standard(part.Id).Id);
        }
    }

    [Fact]
    public void OnlyOneOwnPartIsTheStandard()
    {
        UserCatalog catalog = UserCatalog.Empty.Set(OwnElbow).Set(OwnElbow with { Id = "Y", Articles = [new Article("Y", 1)] });
        Assert.Equal(["Y"], catalog.Parts.Where(p => p.IsStandard).Select(p => p.Id));

        catalog = catalog.Set(OwnElbow with { Id = "Z", Articles = [new Article("Z", 1)] }, "X-90");
        Assert.Equal(["Z", "Y"], catalog.Parts.Select(p => p.Id));
        Assert.Equal(["Y"], catalog.Remove("Z").Parts.Select(p => p.Id));
    }

    [Fact]
    public void ImportKeepsWhatExistsAndDoesNotChangePlans()
    {
        UserCatalog catalog = UserCatalog.Empty.Set(OwnElbow);
        PartLibrary library = TestParts.Library.With(catalog);
        (UserCatalog result, int added, IReadOnlyList<PartProblem> left) = catalog.Import(library, [OwnElbow, OwnElbow with { Id = "N", Articles = [new Article("N", 2)] }]);

        Assert.Equal((1, "X-90"), (added, Assert.Single(left).PartId));
        Assert.Equal(["X-90"], result.Parts.Where(p => p.IsStandard).Select(p => p.Id));
    }

    [Fact]
    public void CatalogIsSavedAndDamagedFilesAreKept()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new CatalogStore(folder.FullName);
            List<PartProblem> problems = [];
            Assert.Empty(store.Load(problems).Parts);
            store.Save([OwnElbow]);
            store.Save(new PriceBook(new Dictionary<string, KnownPrice> { [PlanParts.Tee] = new(9.5m, s_later) }));
            UserCatalog loaded = store.Load(problems);
            Assert.Empty(problems);
            PartLibrary library = TestParts.Library.With(loaded);
            Assert.Empty(library.Problems);
            Assert.Equal(30, library.Standard(PlanParts.Elbow)["stopDistance"]);
            Assert.Equal((9.5m, s_later), (library[PlanParts.Tee].Data.Articles[0].Price, library[PlanParts.Tee].PriceDate));

            string file = Path.Combine(folder.FullName, CatalogStore.PartsFile);
            File.WriteAllText(file, "{");
            Assert.Empty(store.Load(problems).Parts);
            Assert.Equal(CatalogStore.PartsFile, Assert.Single(problems).File);
            Assert.Equal("{", File.ReadAllText(file));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void OlderPriceDoesNotReplaceANewerOneOfTheDataFiles()
    {
        var old = new PriceBook(new Dictionary<string, KnownPrice> { [PlanParts.Tee] = new(9.5m, new DateOnly(2020, 1, 1)) });
        Assert.Equal(TestParts.Tee.Data.Articles[0].Price, TestParts.Library.With(old)[PlanParts.Tee].Data.Articles[0].Price);
    }

    [Fact]
    public void PlanKeepsItsFixedPrices()
    {
        RoomPlan plan = PlanTemplates.Example();
        Assert.Contains("\"version\": 3", PlanFile.Write(plan), StringComparison.Ordinal);
        RoomPlan fixedPlan = PlanFile.Read(PlanFile.Write(plan with { Prices = PriceBook.Of(TestParts.Library) }));
        Assert.Contains("\"version\": 4", PlanFile.Write(fixedPlan), StringComparison.Ordinal);

        PriceBook dearer = new(TestParts.Library.Parts.SelectMany(p => p.Data.Articles).ToDictionary(a => a.Number, a => new KnownPrice(a.Price * 2, s_later)));
        PartLibrary library = TestParts.Library.With(dearer);
        decimal before = Total(plan, TestParts.Library);
        Assert.Equal(before * 2, Total(plan, library));
        Assert.Equal(before, Total(fixedPlan, library));

        static decimal Total(RoomPlan plan, PartLibrary library) =>
            PurchasePlan.Create(plan, PlanModel.Create(plan, library), library, new CuttingSettings(), new PurchaseOptions()).Total;
    }

    [Fact]
    public void PriceIsFoundInATableOfVariants()
    {
        const string Page = """
            <div class="col matrix-list__product_number"> A.1 <i></i></div><div class="col matrix-list__price"> 1.234,50 &euro;<sup>*</sup><br></div>
            <div class="col matrix-list__product_number"> A.2 </div><div class="matrix-list__price"><del>9,00 €</del> 8,10 €</div>
            <div class="col matrix-list__product_number"> A.3 </div><div class="matrix-list__price">9,00 € ab 10 Stück 8,00 €</div>
            <div class="col matrix-list__product_number"> A.4 </div>
            <div class="col matrix-list__product_number"> A.5 </div><div class="matrix-list__price">5,00 €</div>
            """;
        Assert.Equal([1234.5m, 8.1m, null, null, 5m, null], new[] { "A.1", "A.2", "A.3", "A.4", "A.5", "A" }.Select(n => PriceReader.Find(Page, n)));
    }

    [Fact]
    public void PriceIsFoundInProductData()
    {
        const string Page = """
            <script type="application/ld+json">{ broken</script>
            <script type="application/ld+json">{"@graph":[{"@type":"Product","sku":"B-1","offers":{"price":"12.90","priceCurrency":"EUR"}},
              {"sku":"B-2","offers":[{"price":3.5,"priceCurrency":"USD"}]}]}</script>
            """;
        Assert.Equal(12.9m, PriceReader.Find(Page, "B-1"));
        Assert.Null(PriceReader.Find(Page, "B-2"));
    }

    [Fact]
    public async Task UpdateReadsEveryPageOnceAndReportsWhatIsMissing()
    {
        var shop = new Shop();
        using var client = new HttpClient(shop);
        Part withoutLink = TestParts.Library.With([OwnElbow])["X-90"];
        IReadOnlyList<PriceResult> results = await new PriceUpdate(client, TimeSpan.Zero).ReadAsync([.. TestParts.Library.Parts, withoutLink], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(TestParts.Library.Parts.Sum(p => p.Data.Articles.Count) + 1, results.Count);
        Assert.Equal(shop.Pages.Distinct(), shop.Pages);
        PriceResult elbow = Assert.Single(results, r => r.Article.Number == PlanParts.Elbow);
        Assert.Equal((2.5m, true, false), (elbow.Price, elbow.IsChanged, elbow.IsUnusual));
        Assert.All(results.Where(r => r != elbow), r => Assert.True(r.Price is null && r.Problem is not null));
    }

    private sealed class Shop : HttpMessageHandler
    {
        public List<Uri> Pages { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pages.Add(request.RequestUri!);
            return Task.FromResult(request.RequestUri!.ToString().Contains("Winkel-90", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"<div> {PlanParts.Elbow} </div><div class=\"matrix-list__price\">2,50 €</div>") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
