using System.ComponentModel;
using System.Globalization;

using AnWaPipe.Core.Automation;
using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Drawings;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Reports;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.SolidCraft;

using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AnWaPipe.Mcp;

/// <summary>What a new plan begins with.</summary>
public enum PlanTemplate
{
    Empty,
    ExampleRoom,
    ExampleWithPool
}

public enum PlanModule
{
    /// <summary>Ball valves at all connections of a device.</summary>
    ShutOffValves,

    /// <summary>A bypass with three ball valves around a device.</summary>
    Bypass,

    /// <summary>An electrode holder and a dosing point in a pipe run.</summary>
    Measuring,

    /// <summary>Connects all free inlets to a pipe run.</summary>
    ConnectInlets,

    /// <summary>Connects all free skimmers and floor drains to a pipe run.</summary>
    ConnectDrains
}

/// <summary>The functions of AnWa-Pipe for a language model. Lengths, prices and article numbers always come from the program.</summary>
[McpServerToolType]
public sealed class PlanTools(PlanStore store)
{
    private const string FileText = "Absolute path of the plan (.anwapipe).";

    [McpServerTool(Name = "read_plan", ReadOnly = true)]
    [Description("Reads a plan with the ids of all devices, ports, pipe runs, sections and parts, its figures and its problems.")]
    public string ReadPlan([Description(FileText)] string file) => PlanText.Plan(PlanStore.Load(file), store);

    [McpServerTool(Name = "check_plan", ReadOnly = true)]
    [Description("Price, glued joints, flow of the pump, errors, hints and notes of a plan.")]
    public string CheckPlan([Description(FileText)] string file) => PlanText.Check(PlanStore.Load(file), store);

    [McpServerTool(Name = "create_plan", Destructive = false)]
    [Description("Creates a new plan file. It never replaces an existing file.")]
    public string CreatePlan(
        [Description(FileText)] string file,
        [Description("Empty room, the example room with one circuit, or the example with a pool beside the room.")] PlanTemplate template = PlanTemplate.Empty,
        [Description("Name of the plan.")] string? name = null)
    {
        RoomPlan plan = template switch
        {
            PlanTemplate.ExampleRoom => PlanTemplates.Example(),
            PlanTemplate.ExampleWithPool => PlanTemplates.ExampleWithPool(),
            _ => PlanTemplates.Empty()
        };
        plan = name is null ? plan : plan with { Name = name };
        PlanStore.Create(file, plan);
        return PlanText.Plan(plan, store);
    }

    [McpServerTool(Name = "set_room", Destructive = false)]
    [Description("Changes the technical room. Values that are left out stay. Pipe runs and built-in devices follow.")]
    public string SetRoom(
        [Description(FileText)] string file,
        [Description("Along X, from the left to the right wall, in mm.")] double? length = null,
        [Description("Along Y, from the front to the back wall, in mm.")] double? width = null,
        double? height = null,
        double? wallThickness = null,
        [Description("All doors and windows; replaces the existing ones. Offset counts from the left (front, back) or front (left, right) end of the wall.")] Opening[]? openings = null) =>
        Change(file, plan => PlanEditor.SetRoom(plan, plan.Room with
        {
            Length = Size(length ?? plan.Room.Length),
            Width = Size(width ?? plan.Room.Width),
            Height = Size(height ?? plan.Room.Height),
            WallThickness = Size(wallThickness ?? plan.Room.WallThickness),
            Openings = openings ?? plan.Room.Openings
        }));

    [McpServerTool(Name = "set_pool", Destructive = false)]
    [Description("Adds a pool beside the room or changes it. Values that are left out stay.")]
    public string SetPool(
        [Description(FileText)] string file,
        PoolShape? shape = null,
        [Description("X of the front left corner of the basin; negative values are left of the room.")] double? x = null,
        [Description("Y of the front left corner; negative values are in front of the room.")] double? y = null,
        [Description("Height of the rim above the floor of the room.")] double? rim = null,
        double? length = null,
        double? width = null,
        double? depth = null,
        [Description("Size of a frame pool that stands on the ground, in cm as in the shops: 300 x 175 x 80, 400 x 200 x 100, 457 x 274 x 122, 488 x 244 x 107, 549 x 274 x 132, 732 x 366 x 132 or 975 x 488 x 132. It sets all dimensions with the supports and the water level and places the pool beside the room; the other values change it afterwards.")] string? framePool = null,
        [Description("How far the supports of a frame pool stand out on the left and right side.")] double? supportX = null,
        [Description("How far the supports stand out at the front and back side.")] double? supportY = null,
        [Description("Distance from the rim down to the water.")] double? waterBelowRim = null) =>
        Change(file, plan =>
        {
            Pool pool = framePool is null ? plan.Pool ?? PlanTemplates.PoolBeside(plan.Room) : FrameSize(framePool).Beside(plan.Room);
            return PlanEditor.SetPool(plan, new Pool(
                shape ?? pool.Shape, new Vec3(x ?? pool.Position.X, y ?? pool.Position.Y, rim ?? pool.Position.Z),
                Size(length ?? pool.Length), Size(width ?? pool.Width), Size(depth ?? pool.Depth),
                Distance(supportX ?? pool.SupportX), Distance(supportY ?? pool.SupportY), Distance(waterBelowRim ?? pool.WaterBelowRim)));
        });

    private static double Distance(double value) => value is >= 0 and <= 10_000 ? value : throw new McpException("A distance has to be between 0 and 10000 mm.");

    private static FramePool FrameSize(string name) =>
        FramePool.All.FirstOrDefault(p => Plain(p.Name) == Plain(name))
        ?? throw new McpException($"Unknown size. Available are: {string.Join(", ", FramePool.All.Select(p => p.Name))}.");

    private static string Plain(string size) => size.Replace(" ", string.Empty, StringComparison.Ordinal).Replace('×', 'x').ToUpperInvariant();

    [McpServerTool(Name = "list_device_templates", ReadOnly = true)]
    [Description("Devices that add_device can place: pumps, filters, UV lamp, electrolysis cell, skimmer, inlet, floor drain, wall passages, and the own devices of the user from the library.")]
    public string ListDeviceTemplates() => string.Join('\n', Templates().Select(d => string.Create(
        CultureInfo.InvariantCulture,
        $"{d.Name}: {d.Function}, {d.Size.X} x {d.Size.Y} x {d.Size.Z} mm, ports {string.Join(", ", d.Ports.Select(p => $"{p.Name} ({p.Type})"))}{(d.Mount is null ? string.Empty : d.Mount.OnPool ? ", built into the pool" : ", built into a wall of the room")}")));

    [McpServerTool(Name = "add_device", Destructive = false)]
    [Description("Places a device from list_device_templates. Without a position it gets the first free place. Built-in devices (skimmer, inlet, drain, wall passage) take side, along and offset instead of a position.")]
    public string AddDevice(
        [Description(FileText)] string file,
        [Description("Name from list_device_templates.")] string template,
        string? name = null,
        [Description("Centre of the device in mm.")] double? x = null,
        [Description("Centre of the device in mm.")] double? y = null,
        [Description("Height of the lower face in mm.")] double? z = null,
        [Description("Quarter turns counter-clockwise, seen from above.")] int turns = 0,
        [Description("Wall for a built-in device.")] MountSide? side = null,
        [Description("Distance from the left or front end of the wall.")] double? along = null,
        [Description("Height above the floor of the room, or depth below the rim of the pool.")] double? offset = null) =>
        Change(file, plan =>
        {
            Device device = Templates().FirstOrDefault(d => string.Equals(d.Name, template, StringComparison.OrdinalIgnoreCase))
                ?? throw new McpException($"There is no template \"{template}\". Call list_device_templates.");
            if (device.Mount is { OnPool: true } && plan.Pool is null)
            {
                throw new McpException("This device needs a pool. Call set_pool first.");
            }

            // A piece that waits in the project is used first.
            plan = PlanExtras.TakeDevice(plan, device.Name);
            device = device with { Name = name ?? device.Name, Turns = turns };
            return device.Mount is null && (x is null || y is null) || (device.Mount is not null && side is null && along is null && offset is null)
                ? PlanEditor.Place(plan, device with { Position = device.Position with { Z = z ?? device.Position.Z } })
                : PlanEditor.Add(plan, Placed(device, x, y, z, side, along, offset));
        });

    [McpServerTool(Name = "update_device", Destructive = false)]
    [Description("Moves, turns, renames or resizes a device or changes its hydraulic data. Values that are left out stay; its pipe runs follow.")]
    public string UpdateDevice(
        [Description(FileText)] string file,
        [Description("Id of the device.")] int device,
        string? name = null,
        double? x = null,
        double? y = null,
        [Description("Height of the lower face, or of the lowest point of a device that is turned freely.")] double? z = null,
        [Description("Quarter turns counter-clockwise, seen from above; they put a device upright that was turned freely with turn_device.")] int? turns = null,
        MountSide? side = null,
        double? along = null,
        double? offset = null,
        double? length = null,
        double? width = null,
        double? height = null,
        [Description("What the device does with the water; the automatic routing and the flow need it.")] DeviceFunction? function = null,
        [Description("Flow in m³/h at a pressure loss of 1 bar.")] double? kv = null,
        [Description("Smallest flow in m³/h that the device needs.")] double? leastFlow = null,
        [Description("Largest flow in m³/h that the device allows.")] double? mostFlow = null) =>
        Change(file, plan =>
        {
            Device old = Find(plan, device);
            if (length is not null || width is not null || height is not null)
            {
                plan = PlanEditor.Resize(plan, device, new Vec3(Size(length ?? old.Size.X), Size(width ?? old.Size.Y), Size(height ?? old.Size.Z)));
                old = Find(plan, device);
            }

            DeviceHydraulics? hydraulics = old.Hydraulics;
            if (function is not null || kv is not null || leastFlow is not null || mostFlow is not null)
            {
                hydraulics = (hydraulics ?? new DeviceHydraulics(DeviceFunction.None)) with { Function = function ?? old.Function };
                hydraulics = hydraulics with { Kv = kv ?? hydraulics.Kv, LeastFlow = leastFlow ?? hydraulics.LeastFlow, MostFlow = mostFlow ?? hydraulics.MostFlow };
            }

            return PlanEditor.Update(plan, Placed(old with { Name = name ?? old.Name, Turns = turns ?? old.Turns, Attitude = turns is null ? old.Attitude : null, Hydraulics = hydraulics }, x, y, z, side, along, offset));
        });

    [McpServerTool(Name = "turn_device", Destructive = false)]
    [Description("Turns a device by any angle around an axis of the room; its pipe runs follow and get another course where needed. The lowest point keeps its height. A device in a wall or floor only turns around the axis across it. Usual steps are 15°.")]
    public string TurnDevice(
        [Description(FileText)] string file,
        [Description("Id of the device.")] int device,
        [Description("X, Y or Z.")] string axis,
        [Description("Degrees; positive is clockwise seen in the direction of the axis, so around Z counter-clockwise seen from above.")] double degrees) =>
        Change(file, plan =>
        {
            _ = Find(plan, device);
            int index = axis.Length == 1 ? "XYZ".IndexOf(axis, StringComparison.OrdinalIgnoreCase) : -1;
            return index < 0 ? throw new McpException("The axis is X, Y or Z.") : DeviceTurning.Turn(plan, device, index, degrees);
        });

    [McpServerTool(Name = "set_port_flow", Destructive = false)]
    [Description("Sets whether water flows into a device or out of it at a port. The automatic routing needs this for own devices.")]
    public string SetPortFlow([Description(FileText)] string file, int device, int port, PortFlow flow) =>
        Change(file, plan =>
        {
            Device old = Find(plan, device);
            CheckPort(plan, device, port);
            return PlanEditor.Update(plan, old with { Ports = [.. old.Ports.Select((p, i) => i == port ? p with { Flow = flow } : p)] });
        });

    [McpServerTool(Name = "remove_device")]
    [Description("Removes a device and its pipe runs.")]
    public string RemoveDevice([Description(FileText)] string file, int device) =>
        Change(file, plan => PlanEditor.RemoveDevice(plan, Find(plan, device).Id));

    [McpServerTool(Name = "connect", Destructive = false)]
    [Description("Lays one pipe run between two free ports, or from a port to a tee in an existing pipe run. Give toDevice and toPort, or toRoute with section and coordinate. fromConnection and toConnection take a free connection as read_plan names it, for example \"run 3 end\"; a pipe with an open end gets the length that fits. For the whole circuit use apply_variant.")]
    public string Connect(
        [Description(FileText)] string file,
        int? fromDevice = null,
        int? fromPort = null,
        int? toDevice = null,
        int? toPort = null,
        [Description("Pipe run that gets the tee.")] int? toRoute = null,
        int? section = null,
        [Description("World coordinate in mm of the tee along the axis of the section.")] double? coordinate = null,
        [Description("True for flexible hose, which is usual outside the room.")] bool hose = false,
        string? fromConnection = null,
        string? toConnection = null) =>
        Change(file, plan =>
        {
            PlanTarget from = fromConnection is not null ? Free(plan, fromConnection)
                : fromDevice is int first && fromPort is int firstPort ? Free(plan, $"device {first} port {firstPort}")
                : throw new McpException("Give fromDevice and fromPort, or fromConnection.");
            PlanTarget target;
            if (toConnection is not null)
            {
                target = Free(plan, toConnection);
            }
            else if (toDevice is int device && toPort is int port)
            {
                CheckPort(plan, device, port);
                target = new PortTarget(device, port);
            }
            else if (toRoute is int route && section is int at && coordinate is double place)
            {
                CheckSection(plan, route, at);
                target = new PipeTarget(route, at, place);
            }
            else
            {
                throw new McpException("Give toDevice and toPort, or toRoute, section and coordinate, or toConnection.");
            }

            HoseRun? run = hose ? new HoseRun() : null;
            if (from is not PortTarget || target is OpenTarget or TeeTarget)
            {
                return PlanBuilder.Proposals(plan, store.Library, from, target, run)[0].Plan;
            }

            try
            {
                return PlanEditor.Connect(plan, from, target, run, new RouteStyle());
            }
            catch (PlanException) when (run is null)
            {
                // Simple courses also lead through a wall; the plan then reports where.
                return PlanEditor.Connect(plan, from, target);
            }
        });

    [McpServerTool(Name = "move_section", Destructive = false)]
    [Description("Moves a section of a pipe run across its direction; the neighbouring sections become longer or shorter.")]
    public string MoveSection([Description(FileText)] string file, int route, int section, [Description("Axis along which the section moves: X, Y or Z.")] string axis, [Description("New world coordinate in mm on this axis.")] double coordinate) =>
        Change(file, plan =>
        {
            CheckSection(plan, route, section);
            int index = axis.ToUpperInvariant() switch
            {
                "X" => 0,
                "Y" => 1,
                "Z" => 2,
                _ => throw new McpException("The axis is X, Y or Z.")
            };
            return PlanEditor.CanMove(plan, plan.FindRoute(route)!, section, index)
                ? PlanEditor.MoveSection(plan, route, section, index, coordinate)
                : throw new McpException("This section cannot move along this axis, because it is held by the end of the pipe run.");
        });

    [McpServerTool(Name = "remove_pipe_run")]
    [Description("Removes a pipe run and the runs that branch off from it.")]
    public string RemovePipeRun([Description(FileText)] string file, int route) =>
        Change(file, plan =>
        {
            CheckSection(plan, route, 0);
            return PlanEditor.RemoveRoute(plan, route);
        });

    [McpServerTool(Name = "list_parts", ReadOnly = true)]
    [Description("The parts of the library with article numbers, prices and suppliers, also the own parts of the user. Parts marked with * can be put into a pipe run with add_part.")]
    public string ListParts()
    {
        HashSet<Part> insertable = [.. PlanParts.Insertable(store.Library)];
        return string.Join('\n', store.Library.Parts.Select(p => string.Create(CultureInfo.InvariantCulture, $"{(insertable.Contains(p) ? "*" : " ")} {p.Id}: {p.Name}, {p.Data.Articles[0].Price:0.00} EUR, {p.Supplier}{(p.IsOwn && store.Library.Standard(p.Data.BasedOn!) == p ? $", used instead of {p.Data.BasedOn}" : string.Empty)}")));
    }

    [McpServerTool(Name = "add_part", Destructive = false)]
    [Description("Puts a part, for example a ball valve, into a straight section of a pipe run.")]
    public string AddPart([Description(FileText)] string file, int route, int section, [Description("World coordinate in mm of its centre along the axis of the section.")] double coordinate, [Description("Id from list_parts.")] string part, int turns = 0, bool closed = false) =>
        Change(file, plan =>
        {
            CheckSection(plan, route, section);
            return PlanParts.Insertable(store.Library).Any(p => p.Id == part)
                ? PlanEditor.AddPart(plan, route, new InlinePart(part, section, coordinate, turns, IsClosed: closed))
                : throw new McpException($"{part} is not a part that fits into a pipe. Call list_parts.");
        });

    [McpServerTool(Name = "remove_part")]
    [Description("Removes a part from a pipe run.")]
    public string RemovePart([Description(FileText)] string file, int route, [Description("Number of the part in the pipe run, from read_plan.")] int part) =>
        Change(file, plan =>
        {
            CheckSection(plan, route, 0);
            return part >= 0 && part < plan.FindRoute(route)!.Parts.Count
                ? PlanBuilder.Remove(plan, store.Library, Pieces(plan, route).Where(p => p.InlinePart == part))
                : throw new McpException($"Pipe run {route} has no part {part}.");
        });

    [McpServerTool(Name = "attach_part", Destructive = false)]
    [Description("Builds a pipe run by hand: puts one part to a free connection. Only a part that fits is accepted; the message then names the ones that do. A pipe gets 500 mm cut length unless another one is given. read_plan names the free connections.")]
    public string AttachPart(
        [Description(FileText)] string file,
        [Description("Free connection as read_plan names it, for example \"device 1 port 0\", \"run 3 end\" or \"run 3 part 0\".")] string connection,
        [Description("Id from list_parts.")] string part,
        [Description("Where an elbow or the branch of a tee leads: +X, -X, +Y, -Y, +Z or -Z. An elbow of 45° leads forwards as well.")] string? direction = null,
        [Description("True to put the pipe into the branch of a tee; direction is then the one of its run.")] bool atBranch = false,
        [Description("Cut length of a pipe in mm.")] double length = PlanBuilder.UsualLength,
        [Description("In place of the direction: any angle around the pipe in degrees. 0 is upwards, or to the front at a vertical pipe; clockwise seen along the pipe towards the new part.")] double? angle = null) =>
        Change(file, plan =>
        {
            PlanTarget target = Free(plan, connection);
            IReadOnlyList<PartOffer> offers = PlanBuilder.Offers(plan, store.Library, target);
            string? way = direction?.ToUpperInvariant();
            if (angle is double turned && double.IsFinite(turned) && way is null && offers.FirstOrDefault(o => o.Part.Id == part && o.AtBranch == atBranch && o.Direction is not null) is { } free)
            {
                Vec3 along = PlanBuilder.FreeConnections(plan, store.Library).First(f => f.Target == target).Direction;
                return PlanBuilder.Attach(plan, store.Library, target, free with { Direction = InlinePart.Up(along, 0, turned) }, length).Plan;
            }

            PartOffer offer = offers.FirstOrDefault(o => o.Part.Id == part && o.AtBranch == atBranch && (o.Direction is { } d ? PlanText.Direction(d) == way : way is null))
                ?? throw new McpException($"This does not fit. Possible: {string.Join("; ", offers.GroupBy(o => (o.Part, o.AtBranch)).Select(Describe))}.");
            return PlanBuilder.Attach(plan, store.Library, target, offer, length).Plan;
        });

    [McpServerTool(Name = "list_pieces", ReadOnly = true)]
    [Description("All single pipes and fittings of a pipe run with their numbers, cut lengths and places, also the ones that follow from its course.")]
    public string ListPieces([Description(FileText)] string file, int route)
    {
        RoomPlan plan = PlanStore.Load(file);
        CheckSection(plan, route, 0);
        return string.Join('\n', Pieces(plan, route).Select((p, i) => PlanText.Piece(i, p, PlanBuilder.AngleOf(plan, p))));
    }

    [McpServerTool(Name = "remove_pieces")]
    [Description("Removes single pipes or fittings. Pipes in one line on both sides of a fitting become one pipe; other pipes get an open end.")]
    public string RemovePieces([Description(FileText)] string file, int route, [Description("Numbers from list_pieces.")] int[] pieces) =>
        Change(file, plan =>
        {
            CheckSection(plan, route, 0);
            var model = PlanModel.Create(plan, store.Library);
            PlanPiece[] chosen = [.. pieces.Select(i => Piece(plan, route, i))];
            return chosen.All(p => PlanBuilder.CanRemove(model, p))
                ? PlanBuilder.Remove(plan, store.Library, chosen)
                : throw new McpException("A coupling between two stock pipes follows from their length and cannot be removed.");
        });

    [McpServerTool(Name = "update_part", Destructive = false)]
    [Description("Exchanges a part in a pipe for another one with the same connections, moves it along the pipe as far as there is room, turns or closes it. Values that are left out stay.")]
    public string UpdatePart(
        [Description(FileText)] string file,
        int route,
        [Description("Number of the part in the pipe run, from read_plan.")] int part,
        [Description("Id from list_parts.")] string? newPart = null,
        [Description("World coordinate in mm of its centre along the axis of the section.")] double? coordinate = null,
        [Description("Quarter turns around the pipe.")] int? turns = null,
        [Description("True when the part looks against the direction of the pipe run.")] bool? reversed = null,
        bool? closed = null) =>
        Change(file, plan =>
        {
            CheckSection(plan, route, 0);
            if (part < 0 || part >= plan.FindRoute(route)!.Parts.Count)
            {
                throw new McpException($"Pipe run {route} has no part {part}.");
            }

            plan = newPart is null ? plan : PlanBuilder.Swap(plan, store.Library, route, part, newPart);
            InlinePart old = plan.FindRoute(route)!.Parts[part];
            plan = PlanEditor.UpdatePart(plan, route, part, old with { Turns = turns ?? old.Turns, Reversed = reversed ?? old.Reversed, IsClosed = closed ?? old.IsClosed });
            return coordinate is double place ? PlanBuilder.MovePart(plan, store.Library, route, part, place) : plan;
        });

    [McpServerTool(Name = "turn_piece", Destructive = false)]
    [Description("Turns an elbow, a tee or a part in a pipe around the pipe that holds it, to any angle; steps of 15° are usual. Pipes behind it become slanted and turn along up to the open end. An elbow between two connected ends cannot turn: remove a pipe behind it, turn it, connect again.")]
    public string TurnPiece(
        [Description(FileText)] string file,
        int route,
        [Description("Number from list_pieces, which also names the present angle.")] int piece,
        [Description("New angle in degrees. 0 is upwards, or to the front at a vertical pipe; clockwise seen along the pipe towards the piece.")] double angle) =>
        Change(file, plan =>
        {
            CheckSection(plan, route, 0);
            return PlanBuilder.Turn(plan, Piece(plan, route, piece), angle);
        });

    [McpServerTool(Name = "fix_clip", Destructive = false)]
    [Description("Screws a pipe clip to a wall, the floor or the ceiling. The pipe moves with the clip to its distance from the face. When connected devices hold the pipe, nothing changes and the answer names the devices that could move; ask the user which one, then call again with moveDevices.")]
    public string FixClip(
        [Description(FileText)] string file,
        int route,
        [Description("Number of the clip in the pipe run, from read_plan.")] int part,
        [Description("The face of the room; it has to be parallel to the pipe.")] Surface surface,
        [Description("The devices that the user allows to move, by their numbers.")] int[]? moveDevices = null) =>
        Change(file, plan =>
        {
            CheckSection(plan, route, 0);
            if (part < 0 || part >= plan.FindRoute(route)!.Parts.Count)
            {
                throw new McpException($"Pipe run {route} has no part {part}.");
            }

            IReadOnlyList<ClipOffer> offers = PlanBuilder.ClipOffers(plan, store.Library, route, part, surface);
            return offers.FirstOrDefault(o => o.Devices.Count == 0 || (moveDevices is not null && o.Devices.Order().SequenceEqual(moveDevices.Order())))?.Plan
                ?? throw new McpException($"The connections hold the pipe {offers[0].Movement.Length.ToString("0.#", CultureInfo.InvariantCulture)} mm away. Ask the user what may move: {string.Join("; ", offers.Select(o => "devices " + string.Join(" and ", o.Devices.Select(d => $"{d} \"{plan.FindDevice(d)!.Name}\""))))}.");
        });

    [McpServerTool(Name = "set_pipe_length", Destructive = false)]
    [Description("Changes the cut length of a pipe in a run with an open end. Everything up to the open end moves along. In other runs the length follows from the connections.")]
    public string SetPipeLength([Description(FileText)] string file, int route, [Description("Number from list_pieces.")] int piece, [Description("Cut length in mm.")] double length) =>
        Change(file, plan =>
        {
            CheckSection(plan, route, 0);
            PlanPiece chosen = Piece(plan, route, piece);
            PlannedPipe pipe = PlanModel.Create(plan, store.Library).Pipes.FirstOrDefault(p => PlanPieces.Of(p) == chosen)
                ?? throw new McpException($"Piece {piece} is no pipe.");
            return PlanBuilder.SetLength(plan, pipe, length);
        });

    [McpServerTool(Name = "add_to_project", Destructive = false)]
    [Description("Adds parts or devices to the project that have no place yet. They count in the shopping list and the price. add_part and add_device use such pieces first. A negative quantity takes pieces away.")]
    public string AddToProject(
        [Description(FileText)] string file,
        [Description("Id from list_parts, or nothing for a device.")] string? part = null,
        [Description("Name from list_device_templates, or nothing for a part.")] string? device = null,
        int quantity = 1,
        [Description("Article number, for a part that comes in several sizes.")] string? article = null) =>
        Change(file, plan =>
        {
            if ((part is null) == (device is null) || quantity == 0)
            {
                throw new McpException("Give either a part or a device, and a quantity other than 0.");
            }

            if (device is not null)
            {
                Device found = Templates().FirstOrDefault(d => string.Equals(d.Name, device, StringComparison.OrdinalIgnoreCase))
                    ?? throw new McpException($"There is no device \"{device}\". Call list_device_templates.");
                return PlanExtras.Add(plan, new ExtraItem(quantity, Device: found));
            }

            Part known = store.Library.Parts.FirstOrDefault(p => string.Equals(p.Id, part, StringComparison.OrdinalIgnoreCase)) ?? throw new McpException($"There is no part \"{part}\". Call list_parts.");
            return article is null || known.Data.Articles.Any(a => a.Number == article)
                ? PlanExtras.Add(plan, new ExtraItem(quantity, known.Id, known.Data.Articles.Count > 1 ? article ?? known.Data.Articles[0].Number : null))
                : throw new McpException($"{part} has the articles {string.Join(", ", known.Data.Articles.Select(a => a.Number))}.");
        });

    [McpServerTool(Name = "describe_library_format", ReadOnly = true)]
    [Description("How to turn a data sheet into a new part or device of the library: steps, file format with examples and checklist. Read it before you write a library file.")]
    public string DescribeLibraryFormat() => LibraryPrompt.Create(store.Library, L.English);

    [McpServerTool(Name = "check_library_file", ReadOnly = true)]
    [Description("Checks a library file (.json) with new parts and devices and tells what the program understands: size, connections, sources, errors and hints. Changes nothing; the user imports the file in the window under Library.")]
    public string CheckLibraryFile([Description("Absolute path of the library file (.json).")] string file)
    {
        if (!Path.IsPathFullyQualified(file) || !string.Equals(Path.GetExtension(file), ".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new McpException("A library file needs an absolute path with the extension .json.");
        }

        return File.Exists(file)
            ? string.Join('\n', LibraryCheck.Create(store.Library, CatalogStore.Read(File.ReadAllText(file))).SelectMany(LibraryCheck.Lines))
            : throw new McpException($"{file} does not exist.");
    }

    [McpServerTool(Name = "add_module", Destructive = false)]
    [Description("Adds a ready-made group of parts at a place where it fits. ShutOffValves and Bypass need a device, the others a pipe run.")]
    public string AddModule([Description(FileText)] string file, PlanModule module, int? device = null, int? route = null) =>
        Change(file, plan =>
        {
            if (module is PlanModule.ShutOffValves or PlanModule.Bypass)
            {
                int id = Find(plan, device ?? throw new McpException("This module needs a device.")).Id;
                return module == PlanModule.Bypass ? PlanModules.AddBypass(plan, store.Library, id) : PlanModules.AddShutOffs(plan, store.Library, id);
            }

            int run = route ?? throw new McpException("This module needs a pipe run.");
            CheckSection(plan, run, 0);
            return module switch
            {
                PlanModule.Measuring => PlanModules.AddMeasuring(plan, store.Library, run),
                PlanModule.ConnectInlets => PlanModules.ConnectAll(plan, store.Library, run, DeviceFunction.Return),
                _ => PlanModules.ConnectAll(plan, store.Library, run, DeviceFunction.Source)
            };
        });

    [McpServerTool(Name = "compare_variants", ReadOnly = true)]
    [Description("Lays the pipes of the whole circuit automatically in several ways and compares price, glued joints and flow with the plan as it is. Changes nothing; apply_variant takes one over.")]
    public string CompareVariants(
        [Description(FileText)] string file,
        [Description("True to keep the existing pipe runs and only add what is missing.")] bool keepPipeRuns = false,
        [Description("Ball valves at pump and treatment devices.")] bool shutOffValves = true,
        [Description("A bypass around UV lamp, heating and electrolysis cell.")] bool bypass = false,
        CancellationToken cancellation = default)
    {
        RoomPlan plan = PlanStore.Load(file);
        List<string> lines = [];
        if (plan.Routes.Count > 0)
        {
            lines.Add($"Current plan: {PlanText.Figures(PlanFigures.Create(plan, store.Library, store.Cutting, store.Purchase, store.Flow))}");
        }

        foreach (PlanVariant variant in Variants(plan, keepPipeRuns, shutOffValves, bypass, cancellation))
        {
            lines.Add($"{string.Join(" + ", variant.Merits)}: {PlanText.Figures(variant.Figures)}");
            lines.AddRange(variant.Missing.Select(m => $"  missing: {m}"));
        }

        return string.Join('\n', lines);
    }

    [McpServerTool(Name = "apply_variant")]
    [Description("Lays the pipes of the whole circuit automatically and saves the chosen variant. Without keepPipeRuns all existing pipe runs and their parts are replaced; undo brings them back.")]
    public string ApplyVariant(
        [Description(FileText)] string file,
        VariantMerit variant = VariantMerit.Balanced,
        bool keepPipeRuns = false,
        bool shutOffValves = true,
        bool bypass = false,
        CancellationToken cancellation = default)
    {
        IReadOnlyList<string> missing = [];
        string text = Change(file, plan =>
        {
            PlanVariant chosen = Variants(plan, keepPipeRuns, shutOffValves, bypass, cancellation).FirstOrDefault(v => v.Merits.Contains(variant))
                ?? throw new McpException("The flow cannot be calculated, so there is no variant with the most flow.");
            missing = chosen.Missing;
            return chosen.Plan;
        });
        return missing.Count == 0 ? text : $"Not done:\n{string.Join('\n', missing)}\n\n{text}";
    }

    [McpServerTool(Name = "find_offsets", ReadOnly = true)]
    [Description("Finds small offsets between connections that cost extra elbows, and which device would have to move. Ask the user before moving a device with update_device.")]
    public string FindOffsets([Description(FileText)] string file)
    {
        RoomPlan plan = PlanStore.Load(file);
        IReadOnlyList<AlignmentOffer> offers = Alignment.BestOffers(plan, store.Library, 10);
        return offers.Count == 0 ? "No small offset costs extra elbows." : string.Join('\n', offers.Select(o =>
        {
            Device moved = Find(o.Plan, o.Device);
            string place = moved.Mount is { } mount
                ? string.Create(CultureInfo.InvariantCulture, $"along {mount.Along:0.#}, offset {mount.Offset:0.#}")
                : string.Create(CultureInfo.InvariantCulture, $"{"xyz"[o.Axis]} {moved.Position[o.Axis]:0.#}");
            string others = o.Others.Count == 0 ? "" : $"; also changes {string.Join(", ", o.Others)}";
            return string.Create(CultureInfo.InvariantCulture, $"Device {o.Device} \"{moved.Name}\": {o.Distance:0.#} mm along {"XYZ"[o.Axis]} to {place}, saves {o.Saved} elbows{others}");
        }));
    }

    [McpServerTool(Name = "align_connections", Destructive = false)]
    [Description("Moves a device or pipe run so that two free connections are aligned on one axis; then connect joins them with one straight pipe. Without axis and move it only shows the offsets and what can move. Ask the user what should move.")]
    public string AlignConnections(
        [Description(FileText)] string file,
        [Description("Free connection as read_plan names it, for example \"run 3 end\".")] string fromConnection,
        string toConnection,
        [Description("X, Y or Z.")] string? axis = null,
        [Description("Name of the device or pipe run that moves, as this tool shows it.")] string? move = null)
    {
        ConnectionLink Link(RoomPlan plan) => PlanBuilder.Link(plan, store.Library, Free(plan, fromConnection), Free(plan, toConnection));
        if (axis is null && move is null)
        {
            return Offsets(Link(PlanStore.Load(file)));
        }

        return Change(file, plan =>
        {
            ConnectionLink link = Link(plan);
            return link.Offsets.Where(o => string.Equals($"{"XYZ"[o.Axis]}", axis, StringComparison.OrdinalIgnoreCase)).SelectMany(o => o.Moves).FirstOrDefault(m => m.Name == move)?.Plan
                ?? throw new McpException($"This movement is not possible. {Offsets(link)}");
        });
    }

    private static string Offsets(ConnectionLink link) =>
        (link.Straight is not null ? "Aligned: one straight pipe joins them." : link.Position == LinkPosition.Facing ? "They face each other." : "They do not face each other, so a straight pipe cannot join them.")
        + string.Concat(link.Offsets.Select(o => string.Create(CultureInfo.InvariantCulture, $"\n{"XYZ"[o.Axis]}: ")
            + (o.IsAligned ? "aligned"
                : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(o.Distance):0.##} mm apart, ")
                    + (o.Moves.Count == 0 ? "both are held by their connections" : $"can move: {string.Join(", ", o.Moves.Select(m => $"\"{m.Name}\""))}"))));

    [McpServerTool(Name = "compare_plans", ReadOnly = true)]
    [Description("Compares the figures of several plan files, for example different places for the devices.")]
    public string ComparePlans([Description("Absolute paths of the plans.")] string[] files) =>
        string.Join('\n', files.Select(file => $"{Path.GetFileName(file)}: {PlanText.Figures(PlanFigures.Create(PlanStore.Load(file), store.Library, store.Cutting, store.Purchase, store.Flow))}"));

    [McpServerTool(Name = "read_lists", ReadOnly = true)]
    [Description("Shopping list with prices, cutting list, distribution over the pipes, deviations, water flow and checks of a plan as tables.")]
    public string ReadLists([Description(FileText)] string file, [Description("Number of one table from 0 to 5, 6 for parts that are not installed yet, or nothing for all.")] int? table = null)
    {
        Report report = CreateReport(PlanStore.Load(file));
        IEnumerable<ReportTable> tables = table is int index
            ? [index >= 0 && index < report.Tables.Count ? report.Tables[index] : throw new McpException($"The tables have the numbers 0 to {report.Tables.Count - 1}.")]
            : report.Tables;
        return string.Join('\n', report.Notes.Concat(tables.Select(PlanText.Table)));
    }

    [McpServerTool(Name = "export_lists", Destructive = false)]
    [Description("Saves all lists as PDF or Excel file, depending on the extension of the output.")]
    public string ExportLists([Description(FileText)] string file, [Description("Absolute path ending with .pdf or .xlsx.")] string output, bool overwrite = false)
    {
        Report report = CreateReport(PlanStore.Load(file));
        if (output.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            XlsxWriter.Save(report, PlanStore.Output(output, ".xlsx", overwrite));
        }
        else
        {
            PdfWriter.Save(report, DateOnly.FromDateTime(DateTime.Today), PlanStore.Output(output, ".pdf", overwrite));
        }

        return $"Saved {output}";
    }

    [McpServerTool(Name = "export_drawings", Destructive = false)]
    [Description("Saves the construction drawings and exploded views as PDF with SolidCraft, on request also the 3D model as STEP and SolidCraft file. Takes about half a minute.")]
    public async Task<string> ExportDrawings(
        [Description(FileText)] string file,
        [Description("Absolute path ending with .pdf.")] string output,
        [Description("Also save the 3D model beside the PDF.")] bool withModel = false,
        bool overwrite = false,
        CancellationToken cancellation = default)
    {
        RoomPlan plan = PlanStore.Load(file);
        PlanStore.Output(output, ".pdf", overwrite);
        foreach (string extension in withModel ? [".step", ".sc"] : Array.Empty<string>())
        {
            PlanStore.Output(Path.ChangeExtension(output, extension), extension, overwrite);
        }

        var model = PlanModel.Create(plan, store.Library);
        if (model.Problems.Any(p => p.IsError))
        {
            throw new McpException("A plan with errors gets no drawings. Solve them first, see check_plan.");
        }

        var purchase = PurchasePlan.Create(plan, model, store.Library, store.Cutting, store.Purchase);
        var exporter = new SolidCraftExporter(new SolidCraftCli(SolidCraftCli.DefaultExecutable));
        await exporter.ExportAsync(DrawingSet.Create(plan, model, purchase.Pieces), output, withModel, null, cancellation).ConfigureAwait(false);
        return $"Saved {output}";
    }

    [McpServerTool(Name = "undo")]
    [Description("Takes back the last change that this server made to a plan.")]
    public string Undo([Description(FileText)] string file) => PlanText.Plan(store.Undo(file), store);

    private IReadOnlyList<Device> Templates()
    {
        // As in the window, the wall passage is the one with two sides; the other one serves rooms without a pool.
        IReadOnlyList<Device> pool = PlanTemplates.PoolDevices();
        return [.. store.Devices.Select(d => d.ToDevice()), .. PlanTemplates.Devices().Where(d => d.Name != pool[^1].Name), .. pool, .. DeviceLibrary.OfMakers()];
    }

    private IReadOnlyList<PlanVariant> Variants(RoomPlan plan, bool keep, bool valves, bool bypass, CancellationToken cancellation) =>
        PlanVariants.Create(plan, store.Library, new AutoOptions(keep, valves, bypass), store.Cutting, store.Purchase, store.Flow, null, cancellation);

    private Report CreateReport(RoomPlan plan)
    {
        var model = PlanModel.Create(plan, store.Library);
        var purchase = PurchasePlan.Create(plan, model, store.Library, store.Cutting, store.Purchase);
        return PlanReport.Create(plan, model, purchase, PlanCheck.Create(plan, model, store.Library, store.Flow));
    }

    private string Change(string file, Func<RoomPlan, RoomPlan> change) => PlanText.Plan(store.Change(file, change), store);

    private PlanPiece[] Pieces(RoomPlan plan, int route)
    {
        var model = PlanModel.Create(plan, store.Library);
        return [.. model.Pipes.Where(p => p.Route == route).Select(PlanPieces.Of), .. model.Fittings.Where(f => f.Route == route).Select(PlanPieces.Of)];
    }

    private PlanPiece Piece(RoomPlan plan, int route, int number)
    {
        PlanPiece[] pieces = Pieces(plan, route);
        return number >= 0 && number < pieces.Length ? pieces[number] : throw new McpException($"Pipe run {route} has no piece {number}. Call list_pieces.");
    }

    private PlanTarget Free(RoomPlan plan, string connection)
    {
        PlanTarget[] free = [.. PlanBuilder.FreeConnections(plan, store.Library).Select(f => f.Target)];
        return free.FirstOrDefault(t => PlanText.Address(t).Equals(connection.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new McpException($"\"{connection}\" is no free connection. Free are: {string.Join(", ", free.Select(PlanText.Address))}.");
    }

    private static string Describe(IGrouping<(Part Part, bool AtBranch), PartOffer> offers)
    {
        string[] ways = [.. offers.Select(o => o.Direction).OfType<Vec3>().Select(PlanText.Direction)];
        return $"{offers.Key.Part.Id} ({offers.Key.Part.Name}{(offers.Key.AtBranch ? ", atBranch" : string.Empty)}{(ways.Length > 0 ? $", direction {string.Join(" ", ways)}" : string.Empty)})";
    }

    private static Device Placed(Device device, double? x, double? y, double? z, MountSide? side, double? along, double? offset) => device.Mount is { } mount
        ? device with { Mount = mount with { Side = side ?? mount.Side, Along = along ?? mount.Along, Offset = offset ?? mount.Offset } }
        : device with { Position = new Vec3(x ?? device.Position.X, y ?? device.Position.Y, z is { } height ? height + device.Position.Z - device.Bounds.Min.Z : device.Position.Z) };

    private static Device Find(RoomPlan plan, int device) => plan.FindDevice(device) ?? throw new McpException($"There is no device {device}. Call read_plan.");

    private static void CheckPort(RoomPlan plan, int device, int port)
    {
        if (port < 0 || port >= Find(plan, device).Ports.Count)
        {
            throw new McpException($"Device {device} has no port {port}. Call read_plan.");
        }
    }

    private static void CheckSection(RoomPlan plan, int route, int section)
    {
        if (plan.FindRoute(route) is not { } run || section < 0 || section >= run.SectionCount)
        {
            throw new McpException($"There is no pipe run {route} with a section {section}. Call read_plan.");
        }
    }

    private static double Size(double value) => value is > 0 and <= 100_000 ? value : throw new McpException("Sizes are between 0 and 100000 mm.");
}
