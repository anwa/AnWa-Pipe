using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Planning;

/// <summary>One single pipe or fitting of a plan. Two pieces are equal when they sit at the same place.</summary>
/// <param name="InlinePart">Index in the parts of the pipe run, or null for a piece that follows from the course.</param>
public sealed record PlanPiece(string Article, string Description, bool IsPipe, int Route, int Section, int? InlinePart, Vec3 Place)
{
    /// <summary>True for a part that the user has put into the pipe run and can take out again.</summary>
    public bool CanRemove => InlinePart is not null;
}

/// <summary>Equal pieces of the parts list.</summary>
public sealed record PieceGroup(string Article, string Description, IReadOnlyList<PlanPiece> Pieces);

/// <summary>The parts list with its single pieces.</summary>
public static class PlanPieces
{
    public static PlanPiece Of(PlannedPipe pipe) => new(
        pipe.Pipe.Pipe.Id, PartTexts.Describe(pipe.Pipe.Pipe, pipe.Pipe.Length), true, pipe.Route, pipe.Section, null, Rounded(pipe.Pipe.Placement.Origin));

    public static PlanPiece Of(PlannedFitting fitting) => new(
        fitting.Fitting.Fitting.Id, PartTexts.Describe(fitting.Fitting.Fitting), false, fitting.Route, fitting.Section, fitting.InlinePart, Rounded(fitting.Fitting.Placement.Origin));

    /// <summary>The same rows in the same order as <see cref="PartsList"/>.</summary>
    public static IReadOnlyList<PieceGroup> Create(PlanModel model) =>
    [
        .. model.Pipes.Select(Of).Concat(model.Fittings.Select(Of))
            .GroupBy(p => (p.Article, p.Description))
            .Select(g => new PieceGroup(g.Key.Article, g.Key.Description, [.. g]))
    ];

    /// <summary>Takes parts out of their pipe runs. The pipe on both sides becomes one piece again.</summary>
    public static RoomPlan Remove(RoomPlan plan, IEnumerable<PlanPiece> pieces)
    {
        foreach (PlanPiece piece in pieces.Where(p => p.CanRemove).OrderByDescending(p => p.InlinePart))
        {
            plan = PlanEditor.RemovePart(plan, piece.Route, piece.InlinePart!.Value);
        }

        return plan;
    }

    private static Vec3 Rounded(Vec3 point) => new(Math.Round(point.X, 2), Math.Round(point.Y, 2), Math.Round(point.Z, 2));
}
