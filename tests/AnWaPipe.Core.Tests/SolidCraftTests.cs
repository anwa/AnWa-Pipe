using System.Text.Json.Nodes;

using AnWaPipe.Core.Drawings;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.SolidCraft;

using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AnWaPipe.Core.Tests;

public class SolidCraftTests
{
    private const string Integration = "ANWAPIPE_INTEGRATION";

    [Fact]
    public void OnlyTheFirstShapeOfAPartStartsANewBody() =>
        Assert.All(TestParts.Library.Parts.Where(p => p.Model.Count > 0), f => Assert.Single(PartModel.Create(f), c => c.Parameters["operation"]!.GetValue<string>() == "new"));

    [Fact]
    public void ADifferentPartsListIsRefused()
    {
        ExplodedSheet sheet = Example().Exploded[0];
        JsonArray rows = [.. sheet.PartsList.Select(r => (JsonNode)new JsonObject
        {
            ["part_number"] = r.ArticleNumber,
            ["description"] = r.Description,
            ["count"] = r.Quantity
        })];
        var bom = new JsonObject { ["rows"] = rows };

        SolidCraftExporter.CheckPartsList(sheet.PartsList, bom);
        rows[0]!["count"] = 7;
        Assert.Throws<SolidCraftException>(() => SolidCraftExporter.CheckPartsList(sheet.PartsList, bom));
    }

    [Fact]
    public async Task MissingSolidCraftIsReported()
    {
        var cli = new SolidCraftCli(Path.Combine(AppContext.BaseDirectory, "missing.exe"));

        Assert.False(cli.IsAvailable);
        await Assert.ThrowsAsync<SolidCraftException>(() => cli.RunAsync([], null, [], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ExportWritesAllSheetsAndTheModels()
    {
        // Needs SolidCraft; run with the environment variable ANWAPIPE_INTEGRATION=1.
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Integration) == "1", $"{Integration} is not set.");
        DirectoryInfo folder = Directory.CreateTempSubdirectory("AnWa-Pipe-Test-");
        try
        {
            var exporter = new SolidCraftExporter(new SolidCraftCli(SolidCraftCli.DefaultExecutable));
            DrawingSet set = Example() with { Name = "Test ä" };
            double last = 0;
            var progress = new Watch(share => last = Math.Max(last, share));

            ExportResult result = await exporter.ExportAsync(set, Path.Combine(folder.FullName, "test.pdf"), withModels: true, progress, TestContext.Current.CancellationToken);

            Assert.All([result.Drawing, result.Design!, result.Step!], file => Assert.True(new FileInfo(file).Length > 10_000));
            using PdfDocument pdf = PdfReader.Open(result.Drawing, PdfDocumentOpenMode.Import);
            Assert.Equal(set.SheetCount, pdf.PageCount);
            Assert.All(pdf.Pages.Cast<PdfPage>(), page => Assert.Equal((420, 297), (Math.Round(page.Width.Millimeter), Math.Round(page.Height.Millimeter))));
            Assert.Equal(1, last, 9);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ExportWritesOwnPartsWithUnusualArticleNumbers()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Integration) == "1", $"{Integration} is not set.");
        PartData own = TestParts.Elbow.Data with
        {
            Id = "W/90 \"Ü\" #1",
            Name = new LocalText("Bögen 90° & Co.", "Elbow"),
            Supplier = "S",
            Url = null,
            BasedOn = PlanParts.Elbow,
            IsStandard = true,
            Articles = [new Article("W/90 \"Ü\" #1", 1)],
            Dimensions = new Dictionary<string, Dimension>(TestParts.Elbow.Dimensions) { ["stopDistance"] = new(28, DimensionSource.Measured) }
        };
        DrawingSet set = Example(TestParts.Library.With([own]));
        Assert.Contains(set.Exploded.SelectMany(e => e.PartsList), row => row.ArticleNumber == own.Id);
        DirectoryInfo folder = Directory.CreateTempSubdirectory("AnWa-Pipe-Test-");
        try
        {
            var exporter = new SolidCraftExporter(new SolidCraftCli(SolidCraftCli.DefaultExecutable));
            ExportResult result = await exporter.ExportAsync(set, Path.Combine(folder.FullName, "own.pdf"), withModels: false, null, TestContext.Current.CancellationToken);
            using PdfDocument pdf = PdfReader.Open(result.Drawing, PdfDocumentOpenMode.Import);
            Assert.Equal(set.SheetCount, pdf.PageCount);
            if (Environment.GetEnvironmentVariable("ANWAPIPE_KEEP") is { } keep)
            {
                File.Copy(result.Drawing, Path.Combine(keep, "own.pdf"), overwrite: true);
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ARefusedCommandIsReportedWithItsReason()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Integration) == "1", $"{Integration} is not set.");
        var cli = new SolidCraftCli(SolidCraftCli.DefaultExecutable);

        SolidCraftException exception = await Assert.ThrowsAsync<SolidCraftException>(
            () => cli.RunAsync([new SolidCraftCommand("no.such.command", [])], null, [], TestContext.Current.CancellationToken));
        Assert.Contains("no.such.command", exception.Message, StringComparison.Ordinal);
    }

    private static DrawingSet Example(PartLibrary? parts = null)
    {
        RoomPlan plan = PlanTemplates.Example();
        PartLibrary library = parts ?? TestParts.Library;
        var model = PlanModel.Create(plan, library);
        return DrawingSet.Create(plan, model, PurchasePlan.Create(plan, model, library, new CuttingSettings(), new PurchaseOptions()).Pieces);
    }

    private sealed class Watch(Action<double> report) : IProgress<double>
    {
        public void Report(double value)
        {
            lock (this)
            {
                report(value);
            }
        }
    }
}
