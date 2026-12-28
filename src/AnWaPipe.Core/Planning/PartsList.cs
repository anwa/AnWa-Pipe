namespace AnWaPipe.Core.Planning;

/// <summary>One line of the parts list; pipes with different cut lengths are different lines.</summary>
public sealed record PartsListRow(string ArticleNumber, string Description, int Quantity);

public static class PartsList
{
    public static IReadOnlyList<PartsListRow> Create(PipeAssembly assembly) => Create(assembly.Pipes, assembly.Fittings);

    public static IReadOnlyList<PartsListRow> Create(IEnumerable<PlacedPipe> pipes, IEnumerable<PlacedFitting> fittings) =>
    [
        .. pipes.Select(p => (p.Pipe.Id, Text: PartTexts.Describe(p.Pipe, p.Length)))
            .Concat(fittings.Select(f => (f.Fitting.Id, Text: PartTexts.Describe(f.Fitting))))
            .GroupBy(part => part)
            .Select(group => new PartsListRow(group.Key.Id, group.Key.Text, group.Count()))
    ];
}
