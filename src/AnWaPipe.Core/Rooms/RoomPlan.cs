using System.Text.Json.Serialization;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Rooms;

/// <summary>Walls of the room. X runs from the left to the right wall, Y from the front to the back wall.</summary>
public enum Wall
{
    Front,
    Back,
    Left,
    Right
}

/// <summary>A door or another opening in a wall.</summary>
/// <param name="Offset">Distance of the opening from the left end of the wall (front, back) or its front end (left, right).</param>
/// <param name="Sill">Height of the lower edge above the floor.</param>
public sealed record Opening(Wall Wall, double Offset, double Width, double Sill, double Height)
{
    /// <summary>The lower corner at the start and the upper corner at the end of the opening.</summary>
    public (Vec3 Low, Vec3 High) Corners(Room room) => (Point(room, Offset, Sill), Point(room, Offset + Width, Sill + Height));

    private Vec3 Point(Room room, double along, double height) => Wall switch
    {
        Wall.Front => new Vec3(along, 0, height),
        Wall.Back => new Vec3(along, room.Width, height),
        Wall.Left => new Vec3(0, along, height),
        _ => new Vec3(room.Length, along, height)
    };
}

/// <param name="WallThickness">Thickness of the walls and the floor, for the drawings and the passages.</param>
public sealed record Room(double Length, double Width, double Height, IReadOnlyList<Opening> Openings, double WallThickness = 240)
{
    [JsonIgnore]
    public Box3 Bounds => new(Vec3.Zero, new Vec3(Length, Width, Height));

    /// <summary>The room with its walls and floor.</summary>
    [JsonIgnore]
    public Box3 Outside => new(new Vec3(-WallThickness, -WallThickness, -WallThickness), new Vec3(Length + WallThickness, Width + WallThickness, Height));
}

public enum DeviceShape
{
    Box,

    /// <summary>An upright cylinder.</summary>
    Cylinder,

    /// <summary>A cylinder along the length.</summary>
    Tube,

    /// <summary>Space that has to stay free, for example for a door or maintenance.</summary>
    FreeSpace
}

public enum PortType
{
    /// <summary>A socket that takes the 50 mm pipe.</summary>
    Socket,

    /// <summary>A female thread of 1 1/2 inch.</summary>
    Thread112,

    /// <summary>A female thread of 2 inch.</summary>
    Thread2,

    /// <summary>A spigot with the diameter of the 50 mm pipe that is glued into a coupling.</summary>
    Spigot,

    /// <summary>A male thread of 1 1/2 inch.</summary>
    MaleThread112,

    /// <summary>A male thread of 2 inch.</summary>
    MaleThread2
}

/// <summary>A connection of a device, in the coordinates of the device.</summary>
/// <param name="Position">Centre of the outer face of the connection.</param>
/// <param name="Direction">Direction in which the pipe leaves, parallel to an axis.</param>
/// <param name="SocketDepth">How far the pipe goes into a socket, or null while it is not known and assumed.</param>
/// <param name="Flow">Whether water enters or leaves the device here in normal operation.</param>
/// <param name="HasUnion">True when a union for the pipe belongs to the device.</param>
public sealed record Port(
    string Name, Vec3 Position, Vec3 Direction, PortType Type, double? SocketDepth = null, PortFlow Flow = PortFlow.None, bool HasUnion = false);

public enum PortFlow
{
    /// <summary>Closed in normal operation, or the direction does not matter.</summary>
    None,

    In,
    Out
}

/// <summary>What a device does with the water.</summary>
public enum DeviceFunction
{
    None,
    Pump,
    Filter,
    UvLamp,
    Cell,
    Heating,

    /// <summary>Takes water from the pool: a skimmer or a floor drain.</summary>
    Source,

    /// <summary>Leads water into the pool.</summary>
    Return,

    Passage
}

/// <param name="Flow">In m³/h.</param>
/// <param name="Head">In metres of water.</param>
public sealed record CurvePoint(double Flow, double Head);

/// <summary>What the calculation of the flow needs to know about a device; flows in m³/h.</summary>
/// <param name="Curve">The curve of a pump with rising flow and falling head.</param>
/// <param name="Kv">Flow at a pressure loss of 1 bar, or null while the loss is not known and not counted.</param>
/// <param name="LeastFlow">Smallest flow that the device needs, or null when it is not known.</param>
/// <param name="MostFlow">Largest flow that it allows, or null when it is not known.</param>
public sealed record DeviceHydraulics(
    DeviceFunction Function, IReadOnlyList<CurvePoint>? Curve = null, double? Kv = null, double? LeastFlow = null, double? MostFlow = null);

/// <summary>Distances that have to stay free around a device for maintenance, before it is turned.</summary>
public sealed record ServiceSpace(double Left = 0, double Right = 0, double Front = 0, double Back = 0, double Above = 0, double Below = 0);

/// <summary>A narrower upright cylinder on top of a device, for example the valve of a filter.</summary>
/// <param name="Height">Its height; it is part of the height of the device.</param>
public sealed record DeviceHead(double Diameter, double Height);

public enum BodyShape
{
    Box,
    Cylinder,
    Ball
}

/// <summary>A simple body of the 3D model of a device, in the coordinates of the device and parallel to its axes.</summary>
/// <param name="Size">Extent along X, Y and Z. A cylinder or ball takes the smallest size across as its diameter.</param>
/// <param name="Axis">Axis of a cylinder: 0 for X, 1 for Y, 2 for Z.</param>
public sealed record DeviceBody(BodyShape Shape, Vec3 Centre, Vec3 Size, int Axis = 2)
{
    [JsonIgnore]
    public Box3 Bounds => new(Centre - (Size * 0.5), Centre + (Size * 0.5));

    internal Solid Solid => Shape switch
    {
        BodyShape.Cylinder => Cylinder(),
        BodyShape.Ball => new Ball(false, Centre, Math.Min(Size.X, Math.Min(Size.Y, Size.Z))),
        _ => new Block(false, Centre, Size)
    };

    private Round Cylinder()
    {
        double diameter = Enumerable.Range(0, 3).Where(a => a != Axis).Min(a => Size[a]);
        return new Round(false, Centre.With(Axis, Bounds.Min[Axis]), Vec3.Along(Axis), Size[Axis], diameter, diameter);
    }
}

/// <summary>What is known about buying a device.</summary>
/// <param name="Price">Gross price in euros, or null when the device is not to be counted.</param>
public sealed record DeviceArticle(string Number, string Supplier, decimal? Price = null, DateOnly? PriceDate = null, string? Url = null);

/// <summary>Something that belongs to the project but has no place yet: either a part of the library or a device.</summary>
/// <param name="Article">Article number of a part that comes in several sizes, or null for the first one.</param>
public sealed record ExtraItem(int Quantity, string? PartId = null, string? Article = null, Device? Device = null);

/// <summary>The directions of the X and the Z axis of a turned device in the room, perpendicular to each other.</summary>
public sealed record Attitude(Vec3 X, Vec3 Z);

/// <summary>
/// A device in the room. Its origin is the centre of its lower face; X is the length, Y the width, Z the height.
/// </summary>
/// <param name="Position">Half its height below its middle: the origin, as long as the device is upright.</param>
/// <param name="Turns">Quarter turns around the vertical axis, counter-clockwise seen from above.</param>
/// <param name="IsPlaceholder">True while the dimensions do not come from a data sheet or a measurement.</param>
/// <param name="Mount">The wall that the device is built into; it decides the position and the turns.</param>
/// <param name="Hydraulics">Its function in the circuit, or null while it is not known.</param>
/// <param name="Space">Free space for maintenance, or null without any.</param>
/// <param name="Bodies">Its 3D model, or null while the shape stands for it.</param>
/// <param name="Article">Supplier and price, or null when they are not known.</param>
/// <param name="Attitude">Its directions when quarter turns do not describe them, otherwise null; it replaces the turns.</param>
public sealed record Device(
    int Id,
    string Name,
    DeviceShape Shape,
    Vec3 Size,
    Vec3 Position,
    int Turns,
    IReadOnlyList<Port> Ports,
    bool IsPlaceholder = true,
    DeviceHead? Head = null,
    Mount? Mount = null,
    DeviceHydraulics? Hydraulics = null,
    ServiceSpace? Space = null,
    IReadOnlyList<DeviceBody>? Bodies = null,
    DeviceArticle? Article = null,
    Attitude? Attitude = null)
{
    [JsonIgnore]
    public DeviceFunction Function => Hydraulics?.Function ?? DeviceFunction.None;

    [JsonIgnore]
    public Placement Placement => Attitude is { } attitude
        ? new(Middle - (attitude.Z * (Size.Z / 2)), attitude.X, attitude.Z)
        : new(Position, Turn(Vec3.UnitX), Vec3.UnitZ);

    /// <summary>The point around which the device turns.</summary>
    [JsonIgnore]
    public Vec3 Middle => Position + new Vec3(0, 0, Size.Z / 2);

    /// <summary>The bodies in the room; for a turned device they are more exact than its <see cref="Boxes"/>.</summary>
    [JsonIgnore]
    public IReadOnlyList<TurnedBody> Shapes
    {
        get
        {
            Placement placement = Placement;
            return [.. Solids.Select(s => TurnedBody.Of(s, placement)!)];
        }
    }

    [JsonIgnore]
    public Box3 Bounds
    {
        get
        {
            if (Attitude is not null)
            {
                Box3[] boxes = [.. Boxes];
                return new Box3(
                    new Vec3(boxes.Min(b => b.Min.X), boxes.Min(b => b.Min.Y), boxes.Min(b => b.Min.Z)),
                    new Vec3(boxes.Max(b => b.Max.X), boxes.Max(b => b.Max.Y), boxes.Max(b => b.Max.Z)));
            }

            var half = new Vec3(Size.X / 2, Size.Y / 2, 0);
            return Box3.Around(Position + Turn(-half), Position + Turn(half) + new Vec3(0, 0, Size.Z));
        }
    }

    /// <summary>The space that the device takes up: its body and the head on top of it. Beside a turned body its box is larger.</summary>
    [JsonIgnore]
    public IReadOnlyList<Box3> Boxes
    {
        get
        {
            if (Attitude is not null)
            {
                return [.. Shapes.Select(s => s.Bounds)];
            }

            if (Bodies is not null)
            {
                return [.. Bodies.Select(b => Upright(b.Bounds))];
            }

            Box3 bounds = Bounds;
            if (Head is null)
            {
                return [bounds];
            }

            double top = Position.Z + BodyHeight;
            double radius = Head.Diameter / 2;
            return
            [
                bounds with { Max = bounds.Max with { Z = top } },
                new Box3(new Vec3(Position.X - radius, Position.Y - radius, top), new Vec3(Position.X + radius, Position.Y + radius, bounds.Max.Z))
            ];
        }
    }

    /// <summary>Height without the head.</summary>
    [JsonIgnore]
    public double BodyHeight => Size.Z - (Head?.Height ?? 0);

    /// <summary>The bodies that all views and drawings show, in the coordinates of the device.</summary>
    [JsonIgnore]
    public IReadOnlyList<Solid> Solids
    {
        get
        {
            if (Bodies is not null)
            {
                return [.. Bodies.Select(b => b.Solid)];
            }

            double upright = Math.Min(Size.X, Size.Y);
            double lying = Math.Min(Size.Y, Size.Z);
            Solid body = Shape switch
            {
                DeviceShape.Cylinder => new Round(false, Vec3.Zero, Vec3.UnitZ, BodyHeight, upright, upright),
                DeviceShape.Tube => new Round(false, new Vec3(-Size.X / 2, 0, Size.Z / 2), Vec3.UnitX, Size.X, lying, lying),
                _ => new Block(false, new Vec3(0, 0, BodyHeight / 2), new Vec3(Size.X, Size.Y, BodyHeight))
            };
            return Head is null ? [body] : [body, new Round(false, new Vec3(0, 0, BodyHeight), Vec3.UnitZ, Head.Height, Head.Diameter, Head.Diameter)];
        }
    }

    /// <summary>A box in the coordinates of the device, turned and moved to its place.</summary>
    public TurnedBody ToRoom(Box3 local) => Attitude is null
        ? TurnedBody.Of(Upright(local))
        : TurnedBody.Of(new Block(false, (local.Min + local.Max) * 0.5, local.Max - local.Min), Placement)!;

    private Box3 Upright(Box3 local) => Box3.Around(Position + Turn(local.Min), Position + Turn(local.Max));

    public Vec3 PortPoint(int port) => Attitude is null ? Position + Turn(Ports[port].Position) : Placement.Point(Ports[port].Position);

    public Vec3 PortDirection(int port) => Attitude is null ? Turn(Ports[port].Direction) : Placement.Direction(Ports[port].Direction).Snapped();

    /// <summary>How far another device reaches into this one; 0 when it does not.</summary>
    public double Overlap(Device other) => Attitude is null && other.Attitude is null
        ? Boxes.Max(a => other.Boxes.Max(a.Overlap))
        : Shapes.Max(a => other.Shapes.Max(a.Overlap));

    /// <summary>The same for another body.</summary>
    public double Overlap(TurnedBody body) =>
        Attitude is null ? Boxes.Max(b => TurnedBody.Of(b).Overlap(body)) : Shapes.Max(s => s.Overlap(body));

    /// <summary>Turns a vector without rounding errors by the quarter turns.</summary>
    internal Vec3 Turn(Vec3 v) => (((Turns % 4) + 4) % 4) switch
    {
        1 => new Vec3(0 - v.Y, v.X, v.Z),
        2 => new Vec3(0 - v.X, 0 - v.Y, v.Z),
        3 => new Vec3(v.Y, 0 - v.X, v.Z),
        _ => v
    };
}

/// <summary>Where a pipe run begins or ends.</summary>
[JsonDerivedType(typeof(PortEnd), "port")]
[JsonDerivedType(typeof(BranchEnd), "branch")]
[JsonDerivedType(typeof(OpenEnd), "open")]
public abstract record RouteEnd;

public sealed record PortEnd(int Device, int Port) : RouteEnd;

/// <summary>A tee in another pipe run.</summary>
/// <param name="Coordinate">Position of the tee: the world coordinate along the axis of the section.</param>
/// <param name="Direction">Direction of the branch.</param>
public sealed record BranchEnd(int Route, int Section, double Coordinate, Vec3 Direction) : RouteEnd;

public enum OpenEndKind
{
    /// <summary>The run ends with a pipe that is cut at the point.</summary>
    Pipe,

    /// <summary>The run ends with a fitting; the point is the rim of its free socket.</summary>
    Fitting,

    /// <summary>The run ends with a pipe that is closed by a cap; the point is the end of the pipe.</summary>
    Cap
}

/// <summary>An end that is not connected to anything.</summary>
/// <param name="Direction">Direction from the end into the pipe run.</param>
public sealed record OpenEnd(Vec3 Point, Vec3 Direction, OpenEndKind Kind = OpenEndKind.Pipe) : RouteEnd;

/// <summary>A part in a straight section, for example a ball valve.</summary>
/// <param name="Coordinate">Position of its centre: the world coordinate along the axis of the section.</param>
/// <param name="Turns">Quarter turns around the pipe.</param>
/// <param name="Reversed">True when the part looks against the direction of the pipe run.</param>
/// <param name="IsClosed">True for a valve that is closed in normal operation.</param>
/// <param name="Angle">Degrees that are added to the quarter turns.</param>
/// <param name="FixedTo">The face of the room that a pipe clip is screwed to, or null while it has none.</param>
/// <remarks>A tee among these parts has a branch that is not connected yet; with a pipe it becomes a <see cref="BranchEnd"/>.</remarks>
public sealed record InlinePart(string PartId, int Section, double Coordinate, int Turns = 0, bool Reversed = false, bool IsClosed = false,
    double Angle = 0, Surface? FixedTo = null)
{
    /// <summary>The Z axis of a part in a pipe: as far upwards as the pipe allows, and to the front for a vertical one.</summary>
    /// <param name="x">Direction in which the part looks along the pipe.</param>
    public static Vec3 Up(Vec3 x, int turns, double angle = 0)
    {
        Vec3 up = 1 - Math.Abs(x.Z) < 1e-9 ? -Vec3.UnitY : Vec3.UnitZ.Across(x).Normalized();
        for (int i = 0; i < ((turns % 4) + 4) % 4; i++)
        {
            up = x.Cross(up);
        }

        return (angle == 0 ? up : Rotation.Around(x, angle).Apply(up)).Snapped();
    }

    /// <summary>The angle from 0 to 360° around the pipe at which a direction across it lies, clockwise seen along the pipe.</summary>
    public static double AngleOf(Vec3 x, Vec3 up)
    {
        Vec3 start = Up(x, 0);
        double degrees = Math.Round(double.RadiansToDegrees(Math.Atan2(up.Dot(x.Cross(start)), up.Dot(start))), 9);
        return degrees < 0 ? degrees + 360 : degrees;
    }

    /// <summary>The part with its Z axis in a direction across the pipe.</summary>
    /// <param name="direction">Direction of the pipe run in its section.</param>
    public InlinePart Towards(Vec3 direction, Vec3 up)
    {
        double angle = AngleOf(Reversed ? -direction : direction, up);
        int turns = (int)(angle / 90);
        return this with { Turns = turns % 4, Angle = Math.Round(angle - (turns * 90), 9) };
    }

    /// <summary>The Z axis of this part in its pipe run; for a tee the direction of its branch.</summary>
    public Vec3 UpIn(PipeRoute route)
    {
        Vec3 direction = route.Direction(Section);
        return Up(Reversed ? -direction : direction, Turns, Angle);
    }
}

/// <summary>Two 45° elbows with a diagonal pipe between them, in place of a 90° elbow.</summary>
/// <param name="Corner">Index of the corner in the points of the pipe run.</param>
/// <param name="Setback">Distance of both elbows from the corner.</param>
public sealed record Bevel(int Corner, double Setback);

/// <summary>A pipe run made of flexible hose, which bends around the corners.</summary>
/// <param name="ClampStart">True to clamp the hose at the start, false to glue it.</param>
/// <param name="ClampEnd">The same for the end.</param>
public sealed record HoseRun(double BendRadius = HoseRun.UsualRadius, bool ClampStart = false, bool ClampEnd = false)
{
    /// <summary>More than the 215 mm that the shop allows for the 50 mm hose.</summary>
    public const double UsualRadius = 250;
}

/// <summary>
/// A pipe run between two ends. Its points are the ends and the corners on the pipe axis. The sections between them are
/// parallel to an axis of the room or slanted; at every corner the run turns by 90° or 45°. The fittings follow from the
/// points and are not stored.
/// </summary>
/// <param name="Bevels">The corners with 45° elbows; all others get a 90° elbow.</param>
/// <param name="Hose">Not null when the run is made of hose, which has no elbows.</param>
public sealed record PipeRoute(
    int Id,
    string Name,
    RouteEnd Start,
    RouteEnd End,
    IReadOnlyList<Vec3> Points,
    IReadOnlyList<InlinePart> Parts,
    IReadOnlyList<Bevel>? Bevels = null,
    HoseRun? Hose = null)
{
    [JsonIgnore]
    public int SectionCount => Points.Count - 1;

    /// <summary>The axis of a section, or the one that a slanted section is nearest to. It counts the coordinates in the section.</summary>
    public int Axis(int section) => (Points[section + 1] - Points[section]).MainAxis();

    /// <summary>True for a section that is not parallel to an axis of the room.</summary>
    public bool IsSlanted(int section) => IsSlanted(Points[section], Points[section + 1]);

    internal static bool IsSlanted(Vec3 from, Vec3 to) => (to - from) is var line && line.Length - Math.Abs(line[line.MainAxis()]) > 1e-6;

    /// <summary>True for a direction of length 1 along an axis of the room.</summary>
    public static bool IsAlongAxis(Vec3 direction) => !IsSlanted(Vec3.Zero, direction);

    /// <summary>True for a section that is parallel to an axis of the room.</summary>
    public bool IsOn(int section, int axis) => Axis(section) == axis && !IsSlanted(section);

    /// <summary>The direction of a section with the length 1.</summary>
    public Vec3 Direction(int section) => Direction(Points[section], Points[section + 1]);

    internal static Vec3 Direction(Vec3 from, Vec3 to)
    {
        Vec3 line = to - from;
        int axis = line.MainAxis();
        return IsSlanted(from, to) ? line.Normalized().Snapped() : Vec3.Along(axis, line[axis]);
    }

    public double Length(int section) => (Points[section + 1] - Points[section]).Length;

    /// <summary>True when one of its ends is not connected.</summary>
    [JsonIgnore]
    public bool HasOpenEnd => Start is OpenEnd || End is OpenEnd;

    /// <summary>The way that the run really takes, with diagonals and bends as short lines, and the section of each line.</summary>
    public IEnumerable<(Vec3 From, Vec3 To, int Section)> Course() => PipeCourse.Lines(this);

    /// <summary>Distance of the 45° elbows from a corner, or 0 for a 90° elbow.</summary>
    public double Setback(int corner) => Bevels?.FirstOrDefault(b => b.Corner == corner)?.Setback ?? 0;

    /// <summary>The point of a section with a world coordinate along its axis.</summary>
    public Vec3 PointAt(int section, double coordinate) => PointAt(Points[section], Points[section + 1], coordinate);

    internal static Vec3 PointAt(Vec3 from, Vec3 to, double coordinate)
    {
        int axis = (to - from).MainAxis();
        return IsSlanted(from, to) ? from + ((to - from) * ((coordinate - from[axis]) / (to[axis] - from[axis]))) : from.With(axis, coordinate);
    }
}

/// <summary>A technical room with devices and pipe runs. Plans are immutable; <see cref="PlanEditor"/> creates changed ones.</summary>
/// <param name="Prices">Prices that the user has fixed for this plan; without them the prices of the library apply.</param>
/// <param name="Extras">Parts and devices that belong to the project but are not installed yet, or null without any.</param>
public sealed record RoomPlan(
    string Name,
    Room Room,
    IReadOnlyList<Device> Devices,
    IReadOnlyList<PipeRoute> Routes,
    Pool? Pool = null,
    PriceBook? Prices = null,
    IReadOnlyList<ExtraItem>? Extras = null)
{
    /// <summary>Everything that the plan shows: only the room, or the room with its walls, the pool and all between them.</summary>
    [JsonIgnore]
    public Box3 Site
    {
        get
        {
            if (Pool is null)
            {
                return Room.Bounds;
            }

            Box3 site = Room.Outside;
            foreach (Box3 box in Devices.Select(d => d.Bounds).Concat(Routes.SelectMany(r => r.Points).Select(p => Box3.Around(p, p, 40))).Append(Pool.Footprint))
            {
                site = Box3.Around(
                    new Vec3(Math.Min(site.Min.X, box.Min.X), Math.Min(site.Min.Y, box.Min.Y), Math.Min(site.Min.Z, box.Min.Z)),
                    new Vec3(Math.Max(site.Max.X, box.Max.X), Math.Max(site.Max.Y, box.Max.Y), Math.Max(site.Max.Z, box.Max.Z)));
            }

            return site;
        }
    }

    /// <summary>True for something outside the walls of the room.</summary>
    public bool IsOutside(Box3 box) => Pool is not null && !Room.Outside.Intersects(box);

    public Device? FindDevice(int id) => Devices.FirstOrDefault(d => d.Id == id);

    public PipeRoute? FindRoute(int id) => Routes.FirstOrDefault(r => r.Id == id);

    /// <summary>The point and direction in which a pipe leaves an end, or null when the end does not exist.</summary>
    public (Vec3 Point, Vec3 Direction)? Locate(RouteEnd end) => end switch
    {
        PortEnd port when FindDevice(port.Device) is { } device && port.Port >= 0 && port.Port < device.Ports.Count =>
            (device.PortPoint(port.Port), device.PortDirection(port.Port)),
        BranchEnd branch when FindRoute(branch.Route) is { } host && branch.Section >= 0 && branch.Section < host.SectionCount =>
            (host.PointAt(branch.Section, branch.Coordinate), branch.Direction),
        OpenEnd open => (open.Point, open.Direction),
        _ => null
    };
}
