using System.Text.Json.Nodes;

using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.SolidCraft;

namespace AnWaPipe.Core.Tests;

public class SolidCraftTests
{
    private const string Integration = "ANWAPIPE_INTEGRATION";

    [Fact]
    public void ScriptContainsTheCommandsInOrder()
    {
        JsonNode script = JsonNode.Parse(SolidCraftCommand.ToScript(PartModel.Create(TestParts.Pipe, 451)))!;

        JsonArray commands = script["commands"]!.AsArray();
        Assert.Equal(["new", "cut"], commands.Select(c => c!["params"]!["operation"]!.GetValue<string>()));
        Assert.Equal(45.2, commands[1]!["params"]!["diameter"]!.GetValue<double>(), 9);
        Assert.All(commands, c => Assert.Equal(451, c!["params"]!["height"]!.GetValue<double>()));
    }

    [Fact]
    public void OnlyTheFirstShapeOfAPartStartsANewBody() =>
        Assert.All(TestParts.Library.Parts.Where(p => p.Model.Count > 0), f => Assert.Single(PartModel.Create(f), c => c.Parameters["operation"]!.GetValue<string>() == "new"));

    [Fact]
    public void ADifferentPartsListIsRefused()
    {
        PipeAssembly assembly = ProofAssembly.Create(TestParts.Library);
        JsonArray rows = [.. PartsList.Create(assembly).Select(r => (JsonNode)new JsonObject
        {
            ["part_number"] = r.ArticleNumber,
            ["description"] = r.Description,
            ["count"] = r.Quantity
        })];
        var bom = new JsonObject { ["rows"] = rows };

        SolidCraftExporter.CheckPartsList(assembly, bom);
        rows[0]!["count"] = 7;
        Assert.Throws<SolidCraftException>(() => SolidCraftExporter.CheckPartsList(assembly, bom));
    }

    [Fact]
    public async Task MissingSolidCraftIsReported()
    {
        var cli = new SolidCraftCli(Path.Combine(AppContext.BaseDirectory, "missing.exe"));

        Assert.False(cli.IsAvailable);
        await Assert.ThrowsAsync<SolidCraftException>(() => cli.RunAsync([], null, [], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ExportWritesTheDrawing()
    {
        // Needs SolidCraft; run with the environment variable ANWAPIPE_INTEGRATION=1.
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Integration) == "1", $"{Integration} is not set.");
        DirectoryInfo folder = Directory.CreateTempSubdirectory("AnWa-Pipe-Test-");
        try
        {
            var exporter = new SolidCraftExporter(new SolidCraftCli(SolidCraftCli.DefaultExecutable));

            ExportResult result = await exporter.ExportAsync(ProofAssembly.Create(TestParts.Library), "Test ä", folder.FullName, "test", TestContext.Current.CancellationToken);

            Assert.All([result.Drawing, result.Design, result.Step], file => Assert.True(new FileInfo(file).Length > 10_000));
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
}
