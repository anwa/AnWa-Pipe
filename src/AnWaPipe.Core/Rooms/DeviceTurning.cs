using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Rooms;

/// <summary>
/// Turns devices around the axes of the room that are free: all three for a device that stands or hangs in the room, and only the
/// one across the wall or floor for a device that is built into it.
/// </summary>
public static class DeviceTurning
{
    private const double Tolerance = 1e-9;

    /// <summary>The axes of the room around which a device can be turned.</summary>
    public static IReadOnlyList<int> Axes(Device device) => device.Mount switch
    {
        null => [0, 1, 2],
        { Side: MountSide.Floor } => [2],
        { Side: MountSide.Front or MountSide.Back } => [1],
        _ => [0]
    };

    /// <summary>
    /// Turns a device by an angle, clockwise seen in the direction of the axis. Its middle keeps its place seen from above, and
    /// the lowest point of a device without a wall keeps its height.
    /// </summary>
    /// <exception cref="PlanException">The device is built in and cannot turn around this axis.</exception>
    public static RoomPlan Turn(RoomPlan plan, int id, int axis, double degrees)
    {
        Device device = plan.FindDevice(id)!;
        if (!Axes(device).Contains(axis))
        {
            throw new PlanException(L.F($"{device.Name} is built into a wall or the floor. It only turns around the axis across it."));
        }

        if (!double.IsFinite(degrees))
        {
            throw new PlanException(L.T("The angle is not valid."));
        }

        if (device.Mount is { } mount)
        {
            // Out of the front and the left wall the way leads against the axis.
            double sign = mount.Side is MountSide.Front or MountSide.Left ? -1 : 1;
            return SetAngle(plan, id, AngleOf(device) + (degrees * sign));
        }

        Rotation rotation = Rotation.Around(Vec3.Along(axis), degrees);
        Placement now = device.Placement;
        return PlanEditor.Update(plan, OnItsPlace(device, With(device, rotation.Apply(now.XAxis), rotation.Apply(now.ZAxis))));
    }

    /// <summary>
    /// The angle from 0 to 360° of a device that is built in: in a wall clockwise, seen from the room or the pool; in the floor
    /// counter-clockwise, seen from above.
    /// </summary>
    public static double AngleOf(Device device) => device.Mount is not { } mount ? 0 : Within(mount.Angle + (mount.Side == MountSide.Floor ? device.Turns * 90 : 0));

    /// <summary>Turns a device that is built in to an angle.</summary>
    public static RoomPlan SetAngle(RoomPlan plan, int id, double degrees)
    {
        Device device = plan.FindDevice(id)!;
        if (device.Mount is not { } mount || !double.IsFinite(degrees))
        {
            throw new PlanException(L.T("The angle is not valid."));
        }

        double angle = Within(degrees);
        int turns = mount.Side == MountSide.Floor ? (int)(angle / 90) : 0;
        return PlanEditor.Update(plan, device with { Turns = turns, Mount = mount with { Angle = Within(angle - (turns * 90)) } });
    }

    /// <summary>True for a device that does not stand upright, or not parallel to the walls.</summary>
    public static bool IsTurned(Device device) => device.Attitude is not null;

    /// <summary>The angle between the height of a device and the vertical.</summary>
    public static double Inclination(Device device) =>
        Math.Round(double.RadiansToDegrees(Math.Acos(Math.Clamp(device.Placement.ZAxis.Z, -1, 1))), 6);

    /// <summary>Puts a device upright and parallel to the walls again, in the direction that is nearest to its present one.</summary>
    public static RoomPlan Straighten(RoomPlan plan, int id)
    {
        Device device = plan.FindDevice(id)!;
        if (device.Mount is not null)
        {
            return SetAngle(plan, id, Math.Round(AngleOf(device) / 90) * 90);
        }

        Vec3 x = device.Placement.XAxis with { Z = 0 };
        if (x.Length < Tolerance)
        {
            x = -(device.Placement.ZAxis with { Z = 0 }) * device.Placement.XAxis.Z;
        }

        int axis = x.MainAxis();
        return PlanEditor.Update(plan, OnItsPlace(device, With(device, Vec3.Along(axis, x[axis]), Vec3.UnitZ)));
    }

    /// <summary>The device with other directions; quarter turns are used where they are enough.</summary>
    internal static Device With(Device device, Vec3 x, Vec3 z)
    {
        z = z.Normalized().Snapped();
        x = x.Across(z).Normalized().Snapped();
        if (z == Vec3.UnitZ)
        {
            int turns = Array.FindIndex([Vec3.UnitX, Vec3.UnitY, -Vec3.UnitX, -Vec3.UnitY], a => (a - x).Length < Tolerance);
            if (turns >= 0)
            {
                return device with { Turns = turns, Attitude = null };
            }
        }

        return device with { Attitude = new Attitude(x, z) };
    }

    private static Device OnItsPlace(Device old, Device turned)
    {
        // An upright device gets a plain number again; adding zero avoids a negative one.
        double height = Math.Round(turned.Position.Z + old.Bounds.Min.Z - turned.Bounds.Min.Z, turned.Attitude is null ? 4 : 6) + 0.0;
        return turned with { Position = turned.Position with { Z = height } };
    }

    private static double Within(double degrees)
    {
        double angle = Math.Round(degrees % 360, 9);
        return angle < 0 ? angle + 360 : angle;
    }
}
