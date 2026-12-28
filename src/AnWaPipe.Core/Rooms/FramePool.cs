using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Rooms;

/// <summary>
/// A size of a rectangular frame pool that stands on the ground. The values are those of the table "Quadra Pools": A x B
/// is the basin, H its height, D x C the area with the supports and W the depth of the water.
/// </summary>
public sealed record FramePool(double Length, double Width, double Height, double FootLength, double FootWidth, double WaterDepth)
{
    /// <summary>Distance between the supports and the wall of the room, so that a person can walk between them.</summary>
    private const double Gap = 1000;

    public static IReadOnlyList<FramePool> All { get; } =
    [
        new(3000, 1750, 800, 3400, 2080, 620),
        new(4000, 2000, 1000, 4650, 2590, 840),
        new(4570, 2740, 1220, 5130, 3300, 1040),
        new(4880, 2440, 1070, 5400, 2980, 890),
        new(5490, 2740, 1320, 6050, 3300, 1140),
        new(7320, 3660, 1320, 7870, 4220, 1140),
        new(9750, 4880, 1320, 10360, 5440, 1140)
    ];

    /// <summary>The size in centimetres, as shops state it.</summary>
    public string Name => FormattableString.Invariant($"{Length / 10} x {Width / 10} x {Height / 10}");

    /// <summary>The pool on the left of a room, standing on the height of its floor.</summary>
    public Pool Beside(Room room)
    {
        double side = (FootLength - Length) / 2;
        return new Pool(
            PoolShape.Rectangle, new Vec3(-room.WallThickness - Gap - side - Length, (room.Width - Width) / 2, Height), Length, Width, Height,
            side, (FootWidth - Width) / 2, Height - WaterDepth);
    }

    /// <summary>The size that a pool has, or null for own dimensions.</summary>
    public static FramePool? Of(Pool pool) => All.FirstOrDefault(p =>
        pool.Shape == PoolShape.Rectangle && (pool.Length, pool.Width, pool.Depth) == (p.Length, p.Width, p.Height)
        && (pool.SupportX, pool.SupportY) == ((p.FootLength - p.Length) / 2, (p.FootWidth - p.Width) / 2));
}
