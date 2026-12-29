using System.Text.Json.Serialization;

using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Rooms;

public enum PoolShape
{
    Rectangle,

    /// <summary>A circle; built-in parts sit in the middle of its four sides.</summary>
    Round
}

/// <summary>The basin of the pool with its inner dimensions, in the coordinates of the room.</summary>
/// <param name="Position">The front left corner of the basin at the height of the rim; negative values are left of, in front of or below the room.</param>
/// <param name="SupportX">How far the supports of a frame pool stand out on the left and the right, or 0 without any.</param>
/// <param name="SupportY">How far the supports stand out at the front and the back.</param>
/// <param name="WaterBelowRim">Distance from the rim down to the water.</param>
public sealed record Pool(
    PoolShape Shape, Vec3 Position, double Length, double Width, double Depth, double SupportX = 0, double SupportY = 0, double WaterBelowRim = Pool.UsualWaterBelowRim)
{
    public const double UsualWaterBelowRim = 100;

    [JsonIgnore]
    public bool HasSupports => SupportX > 0 || SupportY > 0;

    /// <summary>The basin with the area around it where its supports stand.</summary>
    [JsonIgnore]
    public Box3 Footprint => new(Bounds.Min - new Vec3(SupportX, SupportY, 0), Bounds.Max + new Vec3(SupportX, SupportY, 0));

    /// <summary>The water in cubic metres.</summary>
    [JsonIgnore]
    public double Volume => (Shape == PoolShape.Round ? Math.PI * Math.Pow(Math.Min(Length, Width), 2) / 4 : Length * Width) * Math.Max(0, Depth - WaterBelowRim) / 1e9;

    [JsonIgnore]
    public Box3 Bounds => new(Position - new Vec3(0, 0, Depth), Position + new Vec3(Length, Width, 0));

    /// <summary>The basin and the space above it, where nobody wants a pipe.</summary>
    [JsonIgnore]
    public Box3 FreeSpace => Bounds with { Max = Bounds.Max + new Vec3(0, 0, 3000) };
}

public enum MountSide
{
    Front,
    Back,
    Left,
    Right,

    /// <summary>The floor of the pool.</summary>
    Floor
}

/// <summary>The place of a device that is built into a wall of the room or the pool. It follows the wall.</summary>
/// <param name="OnPool">True for the pool, false for the room.</param>
/// <param name="Along">Distance of its centre from the left or front end of the wall; for the floor from the left side.</param>
/// <param name="Offset">Height of its centre above the floor of the room, or below the rim of the pool; for the floor the distance from the front side.</param>
/// <param name="Angle">Degrees by which it is turned around the axis across its wall, clockwise seen from inside; in the floor they are added to the quarter turns, counter-clockwise seen from above.</param>
public sealed record Mount(bool OnPool, MountSide Side, double Along, double Offset, double Angle = 0)
{
    /// <summary>The device with its position and direction in the plan. Its Y axis points out of the room or the pool.</summary>
    internal static Device Apply(RoomPlan plan, Device device)
    {
        if (device.Mount is not { } mount || (mount.OnPool && plan.Pool is null))
        {
            return device;
        }

        Box3 box = mount.OnPool ? plan.Pool!.Bounds : plan.Room.Bounds;
        Vec3 size = box.Max - box.Min;
        if (!mount.OnPool)
        {
            device = Lengthen(device, plan.Room.WallThickness);
        }

        if (mount.Side == MountSide.Floor)
        {
            device = Turned(device, Vec3.UnitZ);
            Vec3 extent = device.Bounds.Max - device.Bounds.Min;
            mount = mount with { Along = Within(mount.Along, extent.X / 2, size.X), Offset = Within(mount.Offset, extent.Y / 2, size.Y) };
            return device with { Mount = mount, Position = box.Min + new Vec3(mount.Along, mount.Offset, -device.Size.Z) };
        }

        (double sin, double cos) = Math.SinCos(double.DegreesToRadians(mount.Angle));
        (sin, cos) = mount.Angle == 0 ? (0, 1) : (Math.Abs(sin), Math.Abs(cos));
        double half = ((device.Size.X * cos) + (device.Size.Z * sin)) / 2;
        double halfHeight = ((device.Size.X * sin) + (device.Size.Z * cos)) / 2;
        int axis = mount.Side is MountSide.Front or MountSide.Back ? 0 : 1;
        bool round = mount.OnPool && plan.Pool!.Shape == PoolShape.Round;
        mount = mount with
        {
            Along = round ? size[axis] / 2 : Within(mount.Along, half, size[axis]),
            Offset = Within(mount.Offset, halfHeight, size.Z)
        };
        double height = mount.OnPool ? box.Max.Z - mount.Offset : box.Min.Z + mount.Offset;
        double depth = device.Size.Y / 2;
        Vec3 position = Vec3.Zero.With(axis, box.Min[axis] + mount.Along) with { Z = height - (device.Size.Z / 2) };
        (int turns, position) = mount.Side switch
        {
            MountSide.Front => (2, position with { Y = box.Min.Y - depth }),
            MountSide.Back => (0, position with { Y = box.Max.Y + depth }),
            MountSide.Left => (1, position with { X = box.Min.X - depth }),
            _ => (3, position with { X = box.Max.X + depth })
        };
        device = device with { Mount = mount, Position = position, Turns = turns };
        return Turned(device, device.Turn(Vec3.UnitY));
    }

    /// <summary>The device turned out of its quarter turns by the angle of its mount.</summary>
    private static Device Turned(Device device, Vec3 axis)
    {
        if (device.Mount!.Angle == 0)
        {
            return device with { Attitude = null };
        }

        var rotation = Rotation.Around(axis, device.Mount.Angle);
        return device with { Attitude = new Attitude(rotation.Apply(device.Turn(Vec3.UnitX)).Normalized().Snapped(), rotation.Apply(Vec3.UnitZ).Normalized().Snapped()) };
    }

    /// <summary>The place on the same wall for a device that was moved freely.</summary>
    internal Mount At(RoomPlan plan, Device device, Vec3 position)
    {
        Box3 box = OnPool ? plan.Pool!.Bounds : plan.Room.Bounds;
        if (Side == MountSide.Floor)
        {
            return this with { Along = position.X - box.Min.X, Offset = position.Y - box.Min.Y };
        }

        int axis = Side is MountSide.Front or MountSide.Back ? 0 : 1;
        double centre = position.Z + (device.Size.Z / 2);
        return this with { Along = position[axis] - box.Min[axis], Offset = OnPool ? box.Max.Z - centre : centre - box.Min.Z };
    }

    private static double Within(double value, double half, double size) => half * 2 >= size ? size / 2 : Math.Clamp(value, half, size - half);

    /// <summary>A passage is as long as the wall is thick.</summary>
    private static Device Lengthen(Device device, double length)
    {
        double factor = length / device.Size.Y;
        return factor == 1 ? device : device with
        {
            Size = device.Size with { Y = length },
            Ports = [.. device.Ports.Select(p => p with { Position = p.Position with { Y = p.Position.Y * factor } })]
        };
    }
}
