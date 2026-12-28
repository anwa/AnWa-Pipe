using System.IO.Compression;
using System.Xml.Linq;

using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Reports;
using AnWaPipe.Core.Rooms;

using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AnWaPipe.Core.Tests;

public sealed class PurchasingTests
{
    private static readonly PartLibrary s_library = TestParts.Library;
    private static readonly IReadOnlyList<Article> s_pipes = TestParts.Pipe.Data.Articles;

    /// <summary>Two sockets that face each other along X with a straight pipe between them.</summary>
    private static RoomPlan Straight(double length)
    {
        Device[] devices =
        [
            new(1, "A", DeviceShape.Box, new Vec3(10, 10, 10), new Vec3(0, 100, 100), 0, [new Port("P", new Vec3(5, 0, 5), Vec3.UnitX, PortType.Socket, 31)], false),
            new(2, "B", DeviceShape.Box, new Vec3(10, 10, 10), new Vec3(length + 10, 100, 100), 0, [new Port("P", new Vec3(-5, 0, 5), -Vec3.UnitX, PortType.Socket, 31)], false)
        ];
        return new RoomPlan("Test", new Room(length + 10, 300, 300, []), devices,
            [new PipeRoute(1, "Run", new PortEnd(1, 0), new PortEnd(2, 0), [new Vec3(5, 100, 105), new Vec3(length + 5, 100, 105)], [])]);
    }

    private static PurchasePlan Purchase(RoomPlan plan, PurchaseOptions? options = null) =>
        PurchasePlan.Create(plan, PlanModel.Create(plan, s_library), s_library, new CuttingSettings(), options ?? new PurchaseOptions());

    [Fact]
    public void Short_pieces_come_from_the_cheap_one_metre_pipes()
    {
        // 2 x 490 mm and one cut need 983 of 990 mm.
        var plan = CuttingPlan.Create([490, 490, 490, 490], s_pipes, 3);

        Assert.Equal(5.64m, plan.Cost);
        Assert.True(plan.IsProven);
        Assert.All(plan.Pipes, p => Assert.Equal((1000, 7), (p.Article.LengthMm, Math.Round(p.Rest))));
    }

    [Fact]
    public void The_saw_cut_decides_how_many_pieces_fit()
    {
        Assert.Single(CuttingPlan.Create([495, 492], s_pipes, 3).Pipes);
        Assert.Equal(2, CuttingPlan.Create([495, 493], s_pipes, 3).Pipes.Count);
    }

    [Fact]
    public void A_long_pipe_replaces_short_ones_when_it_is_cheaper()
    {
        // Six pieces of 600 mm: six pipes of 1 m cost 16.92, one of 5 m 14.74.
        var plan = CuttingPlan.Create([600, 600, 600, 600, 600, 600], s_pipes, 3);

        StockPipe pipe = Assert.Single(plan.Pipes);
        Assert.Equal((5000, 14.74m), (pipe.Article.LengthMm, plan.Cost));

        // Five cuts between the pieces and one before the rest.
        Assert.Equal(4890 - 3600 - 15, pipe.Rest, 3);
    }

    [Fact]
    public void The_minimum_order_of_the_two_metre_pipe_counts()
    {
        // One piece of 1.5 m: six pipes of 2 m would cost 36.84.
        Assert.Equal(14.74m, CuttingPlan.Create([1500], s_pipes, 3).Cost);

        // Eleven of them: six pipes of 2 m and two of 5 m, where three pieces fit into each.
        double[] pieces = [.. Enumerable.Repeat(1500.0, 11)];
        var plan = CuttingPlan.Create(pieces, s_pipes, 3);
        Assert.Equal(Cheapest(11), plan.Cost);
        Assert.Equal(11, plan.Pipes.Sum(p => p.Pieces.Count));

        static decimal Cheapest(int pieces) => Enumerable.Range(0, pieces + 1)
            .Min(two => (two == 0 ? 0 : Math.Max(two, 6) * 6.14m) + ((pieces - two + 2) / 3 * 14.74m));
    }

    [Fact]
    public void Every_piece_is_cut_once_and_fits_its_pipe()
    {
        var random = new Random(7);
        for (int run = 0; run < 6; run++)
        {
            double[] pieces = [.. Enumerable.Range(0, 30).Select(_ => (double)random.Next(80, 2400))];

            var plan = CuttingPlan.Create(pieces, s_pipes, 3);

            Assert.Equal(Enumerable.Range(0, 30), plan.Pipes.SelectMany(p => p.Pieces).Order());
            Assert.All(plan.Pipes.Where(p => p.Pieces.Count > 0), p =>
                Assert.True(p.Pieces.Sum(i => pieces[i]) + (3 * (p.Pieces.Count - 1)) <= p.Article.UsableLengthMm + 1e-6));
            Assert.Equal(plan.Cost, plan.Pipes.Sum(p => p.Article.Price));
        }
    }

    [Fact]
    public void A_piece_that_no_pipe_is_long_enough_for_is_refused() =>
        Assert.Throws<ArgumentException>(() => CuttingPlan.Create([4900], s_pipes, 3));

    [Fact]
    public void Deviations_of_a_run_add_up_along_each_axis()
    {
        RoomPlan plan = Straight(1000);

        ToleranceChain chain = Assert.Single(ToleranceChain.Create(PlanModel.Create(plan, s_library), plan, new CuttingSettings()));

        // One saw cut, two glued ends, two stops of 1 mm each.
        Assert.Equal((0, 5, 0, 4), (chain.Axis, chain.Worst, chain.FitPipe, chain.FitRange));
        Assert.Equal(Math.Sqrt(5), chain.Typical, 6);
    }

    [Fact]
    public void Every_run_of_the_example_has_a_piece_to_measure_on_site()
    {
        var plan = PlanTemplates.Example();
        PurchasePlan purchase = Purchase(plan);

        Assert.All(plan.Routes, r => Assert.Contains(purchase.Chains, c => c.Route == r.Id && c.FitPipe is not null));
        Assert.True(purchase.Cutting.IsProven);
        Assert.All(purchase.Pieces.Where(p => p.IsCutToFit), p => Assert.True(p.StockLength > p.Length));
        Assert.All(purchase.Pieces, p => Assert.Contains(p.Pipe, purchase.Cutting.Pipes[p.StockPipe - 1].Pieces));
    }

    [Fact]
    public void A_long_pipe_is_joined_with_couplings()
    {
        // 12 m between the port faces; both ends go 31 mm into their sockets.
        var plan = Straight(12_000);
        var model = PlanModel.Create(plan, s_library);

        Assert.DoesNotContain(model.Problems, p => p.IsError);
        Assert.Equal(2, model.Fittings.Count(f => f.Fitting.Fitting.Id == PlanParts.Coupling));

        // A coupling keeps the pipes 66 - 2 x 32 = 2 mm apart.
        Assert.Equal([4840, 4840, 12_062 - 9680 - 4], model.Pipes.Select(p => Math.Round(p.Pipe.Length.Cut, 3)));
        Assert.Equal(new Vec3(12_036, 100, 105), model.Pipes[^1].Pipe.Placement.Point(new Vec3(model.Pipes[^1].Pipe.Length.Cut, 0, 0)));
    }

    [Fact]
    public void No_piece_next_to_a_coupling_becomes_too_short()
    {
        var model = PlanModel.Create(Straight(4840 + 2 + 10 - 62), s_library);

        Assert.DoesNotContain(model.Problems, p => p.IsError);
        Assert.Equal([4640, 210], model.Pipes.Select(p => Math.Round(p.Pipe.Length.Cut, 3)));
    }

    [Fact]
    public void The_shopping_list_has_all_parts_and_their_sum()
    {
        var plan = PlanTemplates.Example();
        var model = PlanModel.Create(plan, s_library);

        PurchasePlan bare = Purchase(plan, new PurchaseOptions(Glue: false));
        PurchasePlan spares = Purchase(plan, new PurchaseOptions(Spares: true, Glue: false));

        Assert.Equal(model.Fittings.Count, bare.Rows.Where(r => r.Part?.Id != PlanParts.Pipe).Sum(r => r.Quantity));
        Assert.Equal(bare.Cutting.Cost, bare.Rows.Where(r => r.Part?.Id == PlanParts.Pipe).Sum(r => r.Total));
        Assert.Equal(bare.Total, bare.Rows.Sum(r => r.Quantity * r.Article.Price));
        Part[] fittings = [.. bare.Rows.Select(r => r.Part!).Where(p => p.Data.Category == PartCategory.Fitting)];
        Assert.Equal(bare.Total + fittings.Sum(p => p.Data.Articles[0].Price), spares.Total);
        Assert.Contains(Purchase(plan).Rows, r => r.Part?.Id == "AZ0HTC.KLE");
    }

    [Fact]
    public void An_empty_plan_needs_nothing()
    {
        PurchasePlan purchase = Purchase(PlanTemplates.Empty());

        Assert.Empty(purchase.Rows);
        Assert.Equal(0, purchase.Total);
    }

    [Fact]
    public void Measured_dimensions_replace_those_of_the_shop()
    {
        Measurements measurements = Measurements.None.Set(PlanParts.Elbow, new Dictionary<string, double> { ["stopDistance"] = 28.5 });
        Part elbow = s_library.With(measurements)[PlanParts.Elbow];

        Assert.Equal(new Dimension(28.5, DimensionSource.Measured), elbow.Dimensions["stopDistance"]);
        Assert.All(elbow.Connections, c => Assert.Equal(28.5, c.StopDistance));
        Assert.Equal(27, s_library[PlanParts.Elbow]["stopDistance"]);
        Assert.Empty(measurements.Set(PlanParts.Elbow, new Dictionary<string, double>()).Parts);
    }

    [Fact]
    public void Measuring_all_deciding_dimensions_confirms_a_part()
    {
        Part tee = s_library.With(Measurements.None.Set(PlanParts.Tee, new Dictionary<string, double> { ["length"] = 116, ["socketDepth"] = 31, ["branchLength"] = 58 }))[PlanParts.Tee];

        Assert.True(TestParts.Tee.CutLengthIsUnconfirmed);
        Assert.False(tee.CutLengthIsUnconfirmed);
    }

    [Theory]
    [InlineData("socketDepth", 90)]
    [InlineData("length", -1)]
    [InlineData("height", 20)]
    public void A_measurement_that_does_not_fit_the_part_is_reported(string dimension, double value)
    {
        PartLibrary library = s_library.With(Measurements.None.Set(PlanParts.Coupling, new Dictionary<string, double> { [dimension] = value }));

        Assert.Equal(PlanParts.Coupling, Assert.Single(library.Problems).PartId);
        Assert.Equal(TestParts.Coupling["length"], library[PlanParts.Coupling]["length"]);
    }

    [Fact]
    public void Measurements_are_kept_in_a_file()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("anwapipe");
        try
        {
            var store = new MeasurementStore(Path.Combine(folder.FullName, "new"));
            Assert.Empty(store.Load().Parts);

            store.Save(Measurements.None.Set(PlanParts.Tee, new Dictionary<string, double> { ["length"] = 115.8 }));

            Assert.Equal(115.8, store.Load().Of(PlanParts.Tee)["length"]);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void Csv_uses_german_separators_and_quotes()
    {
        var table = new ReportTable("T", [new("A;B", ColumnKind.Text, 1), new("C", ColumnKind.Money, 1), new("D", ColumnKind.Length, 1)],
            [new(["say \"x\"", 1234.5m, 446.5]), new(["=1+1", null, 3])]);

        Assert.Equal("\"A;B\";C;D\r\n\"say \"\"x\"\"\";1234,50;446,5\r\n'=1+1;;3\r\n", CsvWriter.Write(table));
    }

    [Fact]
    public void The_workbook_has_a_sheet_for_each_table_with_links_and_a_sum()
    {
        Report report = ExampleReport();
        using var stream = new MemoryStream();
        XlsxWriter.Write(report, stream);

        using var archive = new ZipArchive(stream);
        Assert.All(archive.Entries, e =>
        {
            using Stream content = e.Open();
            Assert.NotNull(XDocument.Load(content).Root);
        });
        Assert.Equal(report.Tables.Count, archive.Entries.Count(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal)));
        using Stream first = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        string sheet = XDocument.Load(first).ToString();
        Assert.Contains("SUM(F", sheet, StringComparison.Ordinal);
        Assert.Contains("hyperlink", sheet, StringComparison.Ordinal);
    }

    [Fact]
    public void The_pdf_is_a4_landscape()
    {
        using var stream = new MemoryStream();
        PdfWriter.Write(ExampleReport(), new DateOnly(2026, 12, 28), stream);

        using PdfDocument document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        Assert.Equal((842, 595), (Math.Round(document.Pages[0].Width.Point), Math.Round(document.Pages[0].Height.Point)));
    }

    [Fact]
    public void Lists_can_be_written_for_a_look()
    {
        // Set the variable to a folder to look at the files; without it nothing is written.
        if (Environment.GetEnvironmentVariable("ANWAPIPE_LISTS") is not { Length: > 0 } folder)
        {
            return;
        }

        Report report = ExampleReport();
        PdfWriter.Save(report, new DateOnly(2026, 12, 28), Path.Combine(folder, "lists.pdf"));
        XlsxWriter.Save(report, Path.Combine(folder, "lists.xlsx"));
        CsvWriter.Save(report.Tables[0], Path.Combine(folder, "lists.csv"));
    }

    private static Report ExampleReport()
    {
        var plan = PlanTemplates.Example();
        return PlanReport.Create(plan, PlanModel.Create(plan, s_library), Purchase(plan), PlanCheck.Create(plan, PlanModel.Create(plan, s_library), s_library, new FlowSettings()));
    }
}
