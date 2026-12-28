using System.Diagnostics;

using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.SolidCraft;

if (args is not ["models" or "drawing", _])
{
    Console.Error.WriteLine("Usage: AnWaPipe.ModelBuilder models <folder>   writes the meshes of the library parts");
    Console.Error.WriteLine("       AnWaPipe.ModelBuilder drawing <folder>  writes the drawing of the example pipe run in German and English");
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
        foreach (string language in new[] { L.German, L.English })
        {
            L.SetLanguage(language);
            await exporter.ExportAsync(ProofAssembly.Create(library), L.T("Example pipe run"), folder, $"example.{language}");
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
