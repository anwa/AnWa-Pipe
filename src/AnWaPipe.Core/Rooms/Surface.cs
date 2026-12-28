using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Rooms;

/// <summary>A face of the room to which a pipe clip is screwed.</summary>
public enum Surface
{
    Front,
    Back,
    Left,
    Right,
    Floor,
    Ceiling
}

public static class Surfaces
{
    public static IReadOnlyList<Surface> All { get; } = Enum.GetValues<Surface>();

    /// <summary>The direction from the face into the room.</summary>
    public static Vec3 Normal(this Surface surface) => surface switch
    {
        Surface.Front => Vec3.UnitY,
        Surface.Back => -Vec3.UnitY,
        Surface.Left => Vec3.UnitX,
        Surface.Right => -Vec3.UnitX,
        Surface.Floor => Vec3.UnitZ,
        _ => -Vec3.UnitZ
    };

    /// <summary>Distance of a point in the room from the face; negative behind it.</summary>
    public static double Distance(this Surface surface, Room room, Vec3 point) =>
        (point - (surface is Surface.Back or Surface.Right or Surface.Ceiling ? room.Bounds.Max : room.Bounds.Min)).Dot(surface.Normal());

    public static string Name(this Surface surface) => surface switch
    {
        Surface.Front => L.T("Front wall"),
        Surface.Back => L.T("Back wall"),
        Surface.Left => L.T("Left wall"),
        Surface.Right => L.T("Right wall"),
        Surface.Floor => L.T("Floor"),
        _ => L.T("Ceiling")
    };

    /// <summary>The face beyond which a box reaches farthest, and how far; null for a box inside the room.</summary>
    internal static (Surface Surface, double Missing)? Beyond(Room room, Box3 box, double tolerance)
    {
        (Surface surface, double missing) = All.Select(s => (s, -Math.Min(s.Distance(room, box.Min), s.Distance(room, box.Max)))).MaxBy(s => s.Item2);
        return missing > tolerance ? (surface, missing) : null;
    }
}
