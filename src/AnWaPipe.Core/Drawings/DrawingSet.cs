using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Drawings;

/// <summary>All sheets of a plan: the views of the room, then the exploded views of the pipe runs.</summary>
public sealed record DrawingSet(string Name, IReadOnlyList<RoomBody> Bodies, IReadOnlyList<RoomSheet> Rooms, IReadOnlyList<ExplodedSheet> Exploded)
{
    public int SheetCount => Rooms.Count + Exploded.Count;

    /// <param name="pieces">The pieces of the cutting list, so that the drawings use its numbers.</param>
    public static DrawingSet Create(RoomPlan plan, PlanModel model, IReadOnlyList<CutPiece> pieces)
    {
        if (model.Problems.Any(p => p.IsError))
        {
            throw new InvalidOperationException(L.T("The plan has errors. Solve the problems in the planning before you create drawings."));
        }

        IReadOnlyList<RoomBody> bodies = RoomSheet.Bodies(plan, model);
        return new DrawingSet(plan.Name, bodies, RoomSheet.Create(plan, model, bodies), ExplodedSheet.Create(plan, model, pieces));
    }
}
