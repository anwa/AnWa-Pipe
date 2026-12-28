namespace AnWaPipe.Core.Planning;

/// <summary>One line of the parts list; pipes with different cut lengths are different lines.</summary>
public sealed record PartsListRow(string ArticleNumber, string Description, int Quantity);

public static class PartsList
{
    public static IReadOnlyList<PartsListRow> Create(PipeAssembly assembly) =>
    [
        .. assembly.Pipes.Select(p => (p.Pipe.ArticleNumber, Text: PartTexts.Describe(p.Pipe, p.Length)))
            .Concat(assembly.Fittings.Select(f => (f.Fitting.ArticleNumber, Text: PartTexts.Describe(f.Fitting))))
            .GroupBy(part => part)
            .Select(group => new PartsListRow(group.Key.ArticleNumber, group.Key.Text, group.Count()))
    ];
}
