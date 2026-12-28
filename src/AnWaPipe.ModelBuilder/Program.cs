using System.Diagnostics;

using AnWaPipe.Core.Drawings;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.SolidCraft;
using AnWaPipe.ModelBuilder;

if (args is ["manual", { } manual])
{
    foreach (string language in new[] { L.German, L.English })
    {
        string page = ManualPage.Create(File.ReadAllText(Path.Combine(manual, $"manual.{language}.md")), language);
        File.WriteAllText(Path.Combine(manual, $"manual.{language}.html"), page);
    }

    return 0;
}

if (args is not ["models" or "drawing", _])
{
    Console.Error.WriteLine("Usage: AnWaPipe.ModelBuilder models <folder>   writes the meshes of the library parts");
    Console.Error.WriteLine("       AnWaPipe.ModelBuilder drawing <folder>  writes the drawings of the example room in German and English");
    Console.Error.WriteLine("       AnWaPipe.ModelBuilder manual <folder>   writes the pages of the manual from its Markdown files");
    return 2;
}

var exporter = new SolidCraftExporter(new SolidCraftCli(SolidCraftCli.DefaultExecutable));
string folder = Path.GetFullPath(args[1]);
Directory.CreateDirectory(folder);
PartLibrary library = PartLibrary.Load(PartLibrary.DefaultFolder);
foreach (PartProblem problem in library.Problems)
{
    Console.Error.WriteLine($"{problem.File}, {problem.PartId}: {problem.Message}");
}

if (library.Problems.Count > 0)
{
    return 1;
}

var watch = Stopwatch.StartNew();
try
{
    if (args[0] == "models")
    {
        await Parallel.ForEachAsync(
            library.Parts.Where(p => p.Model.Count > 0),
            new ParallelOptions { MaxDegreeOfParallelism = 4 },
            async (part, cancellation) =>
            {
                try
                {
                    await exporter.WriteMeshAsync(part, Path.Combine(folder, ModelFiles.FileName(part)), cancellation);
                }
                catch (SolidCraftException exception)
                {
                    throw new SolidCraftException($"{part.Id}: {exception.Message}", exception);
                }
            });
    }
    else
    {
        foreach (string language in args[0] == "drawing" && Environment.GetEnvironmentVariable("ANWAPIPE_LANGUAGE") is { } only ? [only] : new[] { L.German, L.English })
        {
            L.SetLanguage(language);
            RoomPlan plan = PlanTemplates.Example();
            var model = PlanModel.Create(plan, library);
            var purchase = PurchasePlan.Create(plan, model, library, new CuttingSettings(), new PurchaseOptions());
            await exporter.ExportAsync(DrawingSet.Create(plan, model, purchase.Pieces), Path.Combine(folder, $"example.{language}.pdf"), withModels: true);
        }
    }
}
catch (SolidCraftException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

Console.WriteLine($"{folder}: done in {watch.Elapsed.TotalSeconds:F1} s");
return 0;
