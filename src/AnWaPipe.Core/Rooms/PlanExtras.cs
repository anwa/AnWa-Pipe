using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Rooms;

/// <summary>Parts and devices that belong to a project but are not installed yet.</summary>
public static class PlanExtras
{
    public const int MostPieces = 10_000;

    public static IReadOnlyList<ExtraItem> Of(RoomPlan plan) => plan.Extras ?? [];

    /// <summary>Adds pieces; the same part or device becomes one item. A negative quantity takes pieces away.</summary>
    /// <exception cref="PlanException">There would be too many pieces.</exception>
    public static RoomPlan Add(RoomPlan plan, ExtraItem item)
    {
        int index = Of(plan).ToList().FindIndex(e => IsSame(e, item));
        if (index >= 0)
        {
            return SetQuantity(plan, index, Of(plan)[index].Quantity + item.Quantity);
        }

        return item.Quantity > 0 ? SetQuantity(plan with { Extras = [.. Of(plan), item] }, Of(plan).Count, item.Quantity) : plan;
    }

    /// <summary>Changes the number of pieces of an item; without any it is removed.</summary>
    /// <exception cref="PlanException">There would be too many pieces.</exception>
    public static RoomPlan SetQuantity(RoomPlan plan, int index, int quantity)
    {
        if (quantity > MostPieces)
        {
            throw new PlanException(L.F($"More than {MostPieces} pieces are not possible."));
        }

        ExtraItem[] items = [.. Of(plan).Select((e, i) => i == index ? e with { Quantity = quantity } : e).Where(e => e.Quantity > 0)];
        return plan with { Extras = items.Length == 0 ? null : items };
    }

    /// <summary>Takes away one piece of a part that was put into a pipe.</summary>
    internal static RoomPlan TakePart(RoomPlan plan, string partId) => Take(plan, e => e.PartId == partId);

    /// <summary>Takes away one piece of a device that is put into the room.</summary>
    public static RoomPlan TakeDevice(RoomPlan plan, string name) => Take(plan, e => e.Device?.Name == name);

    /// <summary>The article that is bought for a part.</summary>
    public static Article ArticleOf(Part part, string? number) => part.Data.Articles.FirstOrDefault(a => a.Number == number) ?? part.Data.Articles[0];

    private static RoomPlan Take(RoomPlan plan, Predicate<ExtraItem> match)
    {
        int index = Of(plan).ToList().FindIndex(match);
        return index < 0 ? plan : SetQuantity(plan, index, plan.Extras![index].Quantity - 1);
    }

    private static bool IsSame(ExtraItem a, ExtraItem b) => a.PartId == b.PartId && a.Article == b.Article && a.Device?.Name == b.Device?.Name;
}
