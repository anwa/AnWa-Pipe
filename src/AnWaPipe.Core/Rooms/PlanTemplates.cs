using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Rooms;

/// <summary>
/// Devices and an example room. The dimensions of the placeholders are assumptions in the usual size of such devices;
/// the user replaces them. Devices of a manufacturer name their sources in docs/PARTS_SURVEY.md.
/// </summary>
public static class PlanTemplates
{
    public static RoomPlan Empty() => new(L.T("New plan"), new Room(3000, 2000, 2200, []), [], []);

    public static IReadOnlyList<Device> Devices() =>
    [
        BaduMagic(),
        BaliFilter(),
        Pump(),
        Filter(),
        Uv(),
        Cell(),
        Passage(),
        new Device(0, L.T("Free space"), DeviceShape.FreeSpace, new Vec3(800, 800, 2000), Vec3.Zero, 0, [])
    ];

    /// <summary>Parts that are built into the pool or lead through a wall of the room. They need a plan with a pool.</summary>
    public static IReadOnlyList<Device> PoolDevices() => [Skimmer(), MakerDevices.AstralSkimmer(), Inlet(), Drain(), WallPassage()];

    /// <summary>A pool on the left of an empty room, with its rim a little above the floor of the room.</summary>
    public static Pool PoolBeside(Room room) => new(PoolShape.Rectangle, new Vec3(-9000, (room.Width / 2) - 2000, 200), 7000, 4000, 1500);

    /// <summary>
    /// The example room with the pool beside it: hoses lead from the skimmer, two floor drains and two inlets to the
    /// passages in the left wall.
    /// </summary>
    public static RoomPlan ExampleWithPool()
    {
        var room = new Room(3000, 2600, 2200, [new Opening(Wall.Front, 2000, 800, 0, 2000)]);
        RoomPlan plan = Empty() with { Name = L.T("Example with pool"), Room = room, Pool = PoolBeside(room) };
        int skimmer = Add(Skimmer() with { Mount = new Mount(true, MountSide.Right, 3000, 170) });
        int near = Add(Drain() with { Name = L.T("Floor drain 1"), Mount = new Mount(true, MountSide.Floor, 4500, 2200), Turns = 3 });
        int far = Add(Drain() with { Name = L.T("Floor drain 2"), Mount = new Mount(true, MountSide.Floor, 2500, 800), Turns = 3 });
        int inlet = Add(Inlet() with { Name = L.T("Inlet 1"), Mount = new Mount(true, MountSide.Front, 2500, 400) });
        int second = Add(Inlet() with { Name = L.T("Inlet 2"), Mount = new Mount(true, MountSide.Front, 5500, 400) });
        int fromSkimmer = Add(WallPassage() with { Name = L.T("Passage skimmer"), Mount = new Mount(false, MountSide.Left, 2300, 400) });
        int fromDrains = Add(WallPassage() with { Name = L.T("Passage floor drains"), Mount = new Mount(false, MountSide.Left, 1500, 400) });
        int toInlets = Add(WallPassage() with { Name = L.T("Passage inlets"), Mount = new Mount(false, MountSide.Left, 300, 300) });
        int pump = Add(BaduMagic() with { Position = new Vec3(1300, 2000, 0) });
        int filter = Add(BaliFilter() with { Position = new Vec3(2300, 2100, 0) });

        // Clamps are used where the thread of a built-in part takes them directly, glue everywhere else.
        var hose = new HoseRun();
        Connect(new PortTarget(skimmer, 0), new PortTarget(fromSkimmer, 1), hose with { ClampStart = true });
        Connect(new PortTarget(near, 0), new PortTarget(fromDrains, 1), hose);
        Connect(new PortTarget(far, 0), OnLongest(plan.Routes[^1]), hose);
        Connect(new PortTarget(inlet, 0), new PortTarget(toInlets, 1), hose);
        PipeRoute inlets = plan.Routes[^1];
        Connect(new PortTarget(second, 0), new PipeTarget(inlets.Id, Longest(inlets), plan.FindDevice(second)!.Position.X), hose);

        Connect(new PortTarget(fromSkimmer, 0), new PortTarget(pump, 0));
        Connect(new PortTarget(fromDrains, 0), OnLongest(plan.Routes[^1]));
        Connect(new PortTarget(pump, 1), new PortTarget(filter, 0));
        Connect(new PortTarget(filter, 1), new PortTarget(toInlets, 0));
        PipeRoute back = plan.Routes[^1];
        return Enumerable.Range(1, back.SectionCount - 1).Aggregate(plan, (changed, corner) => PlanEditor.SetBevel(changed, back.Id, corner, 100));

        void Connect(PlanTarget from, PlanTarget to, HoseRun? with = null) => plan = PlanEditor.Connect(plan, from, to, with);

        static int Longest(PipeRoute route) => Enumerable.Range(0, route.SectionCount).MaxBy(route.Length);

        static PipeTarget OnLongest(PipeRoute route) => new(route.Id, Longest(route), Middle(route, Longest(route)));

        int Add(Device device)
        {
            plan = PlanEditor.Add(plan, device);
            return plan.Devices[^1].Id;
        }
    }

    /// <summary>A room with one circuit: skimmer and floor drain, pump, filter, UV lamp, electrolysis cell, inlet.</summary>
    public static RoomPlan Example()
    {
        RoomPlan plan = Empty() with
        {
            Name = L.T("Example room"),
            Room = new Room(3000, 2000, 2200, [new Opening(Wall.Front, 2000, 800, 0, 2000)])
        };
        int skimmer = Add(Passage() with { Name = L.T("Skimmer"), Position = new Vec3(10, 1400, 1100), Turns = 3, Hydraulics = new DeviceHydraulics(DeviceFunction.Source) });
        int drain = Add(Passage() with { Name = L.T("Floor drain"), Position = new Vec3(10, 1000, 1100), Turns = 3, Hydraulics = new DeviceHydraulics(DeviceFunction.Source) });
        int pump = Add(BaduMagic() with { Position = new Vec3(1000, 1400, 0) });
        int filter = Add(BaliFilter() with { Position = new Vec3(2000, 1500, 0) });
        int uv = Add(Uv() with { Position = new Vec3(800, 1900, 1650) });
        int inlet = Add(Passage() with { Name = L.T("Inlet"), Position = new Vec3(10, 500, 1700), Turns = 3, Hydraulics = new DeviceHydraulics(DeviceFunction.Return) });
        int cell = Add(Cell() with { Position = new Vec3(900, 1000, 1700), Turns = 2 });

        plan = PlanEditor.Connect(plan, new PortTarget(skimmer, 0), new PortTarget(pump, 0));
        PipeRoute suction = plan.Routes[^1];
        int horizontal = Enumerable.Range(0, suction.SectionCount).Where(s => suction.Axis(s) != 2).MaxBy(suction.Length);
        plan = PlanEditor.Connect(plan, new PortTarget(drain, 0), new PipeTarget(suction.Id, horizontal, Middle(suction, horizontal)));
        plan = PlanEditor.Connect(plan, new PortTarget(pump, 1), new PortTarget(filter, 0));
        plan = PlanEditor.Connect(plan, new PortTarget(filter, 1), new PortTarget(uv, 0));
        plan = PlanEditor.Connect(plan, new PortTarget(uv, 1), new PortTarget(cell, 0));
        plan = PlanEditor.Connect(plan, new PortTarget(cell, 1), new PortTarget(inlet, 0));
        PipeRoute pressure = plan.Routes[2];
        int longest = Enumerable.Range(0, pressure.SectionCount).MaxBy(pressure.Length);
        return PlanEditor.AddPart(plan, pressure.Id, new InlinePart("AK0950.000.050", longest, Middle(pressure, longest)));

        int Add(Device device)
        {
            plan = PlanEditor.Add(plan, device);
            return plan.Devices[^1].Id;
        }
    }

    private static double Middle(PipeRoute route, int section) => ((route.Points[section] + route.Points[section + 1]) * 0.5)[route.Axis(section)];

    /// <summary>The sources of a shipped device; placeholders have usual sizes without any source.</summary>
    internal static IReadOnlyList<SourceNote> Sources(string name) =>
        name == BaduMagic().Name
            ?
            [
                new(L.T("Size and connections"), DimensionSource.DataSheet, "Speck D91.40.018-P, D91.40.013"),
                new(L.T("Curve of the pump"), DimensionSource.DataSheet, "Speck KL91.40.021")
            ]
            : name == BaliFilter().Name
            ?
            [
                new(L.T("Diameter and height of the valve"), DimensionSource.DataSheet, "OKU 300919SET"),
                new(L.T("Height of the tank, places of the threads, Kv value"), DimensionSource.Estimated)
            ]
            : MakerDevices.Sources(name) ?? [new(L.T("All dimensions"), DimensionSource.Estimated, L.T("placeholder with usual sizes"))];

    /// <summary>
    /// Speck BADU Magic II 6, data sheet D91.40.018-P and drawing D91.40.013. The ports are the unions with a 50 mm
    /// glue socket that belong to the pump; the depth of these sockets is not stated.
    /// </summary>
    private static Device BaduMagic() => new(
        0, "BADU Magic II 6", DeviceShape.Box, new Vec3(473, 184, 278), Vec3.Zero, 0,
        [
            new Port(L.T("Suction"), new Vec3(-236.5, 0, 159), -Vec3.UnitX, PortType.Socket, Flow: PortFlow.In, HasUnion: true),
            new Port(L.T("Pressure"), new Vec3(243 - 236.5, 0, 278), Vec3.UnitZ, PortType.Socket, Flow: PortFlow.Out, HasUnion: true)
        ],
        IsPlaceholder: false,
        Hydraulics: new DeviceHydraulics(DeviceFunction.Pump, s_baduMagic6),
        Space: new ServiceSpace(Right: 90, Above: 140));

    /// <summary>Read from the curve KL91.40.021 of the manufacturer, to about 0.1 m.</summary>
    private static readonly CurvePoint[] s_baduMagic6 =
    [
        new(0, 10.6), new(1, 10.3), new(2, 9.9), new(3, 9.5), new(4, 9), new(5, 8.4), new(6, 7.8), new(7, 7.1),
        new(8, 6.3), new(9, 5.5), new(10, 4.7), new(11, 3.7), new(12, 2.7), new(13.2, 1.4)
    ];

    /// <summary>
    /// OKU Bali filter 400 with the 6-way valve 300919SET on top. Diameter, valve height and the distance of the
    /// threads from the axis are stated; the height of the tank is estimated from a photo and the places of the
    /// threads on the valve are taken from its drawing, so the device stays unconfirmed. Its Kv is an estimate for clean
    /// sand and the valve, see docs/PARTS_SURVEY.md.
    /// </summary>
    private static Device BaliFilter()
    {
        const double Tank = 575;
        const double Valve = 236;
        const double Face = 88;
        const double Upper = Tank + 104;
        const double Lower = Tank + 47;
        return new Device(
            0, L.T("Bali filter 400"), DeviceShape.Cylinder, new Vec3(400, 400, Tank + Valve), Vec3.Zero, 0,
            [
                new Port(L.T("From the pump"), new Vec3(-37, -Face, Upper), -Vec3.UnitY, PortType.Thread112, Flow: PortFlow.In),
                new Port(L.T("To the pool"), new Vec3(37, -Face, Lower), -Vec3.UnitY, PortType.Thread112, Flow: PortFlow.Out),
                new Port(L.T("Backwash"), new Vec3(-32, Face, Lower), Vec3.UnitY, PortType.Thread112)
            ],
            Head: new DeviceHead(2 * Face, Valve),
            Hydraulics: new DeviceHydraulics(DeviceFunction.Filter, Kv: 12));
    }

    private static Device Pump() => new(
        0, L.T("Pump"), DeviceShape.Box, new Vec3(550, 220, 300), Vec3.Zero, 0,
        [
            new Port(L.T("Suction"), new Vec3(-275, 0, 180), -Vec3.UnitX, PortType.Thread112, Flow: PortFlow.In),
            new Port(L.T("Pressure"), new Vec3(-150, 0, 300), Vec3.UnitZ, PortType.Thread112, Flow: PortFlow.Out)
        ],
        Hydraulics: new DeviceHydraulics(DeviceFunction.Pump));

    private static Device Filter() => new(
        0, L.T("Filter"), DeviceShape.Cylinder, new Vec3(500, 500, 1000), Vec3.Zero, 0,
        [
            new Port(L.T("From the pump"), new Vec3(-250, 0, 850), -Vec3.UnitX, PortType.Thread112, Flow: PortFlow.In),
            new Port(L.T("To the pool"), new Vec3(0, -250, 850), -Vec3.UnitY, PortType.Thread112, Flow: PortFlow.Out),
            new Port(L.T("Backwash"), new Vec3(250, 0, 850), Vec3.UnitX, PortType.Thread112)
        ],
        Hydraulics: new DeviceHydraulics(DeviceFunction.Filter));

    /// <summary>
    /// The lamp is pulled out along its axis, so as much space as its length is assumed at one end. The outlet of a lying
    /// lamp points upwards, so that no air stays in it.
    /// </summary>
    private static Device Uv() => new(
        0, L.T("UV lamp"), DeviceShape.Tube, new Vec3(900, 130, 130), new Vec3(0, 0, 1500), 0,
        [
            new Port(L.T("Inlet"), new Vec3(-350, 0, 0), -Vec3.UnitZ, PortType.Socket, Flow: PortFlow.In),
            new Port(L.T("Outlet"), new Vec3(350, 0, 130), Vec3.UnitZ, PortType.Socket, Flow: PortFlow.Out)
        ],
        Hydraulics: new DeviceHydraulics(DeviceFunction.UvLamp),
        Space: new ServiceSpace(Right: 900));

    private static Device Cell() => new(
        0, L.T("Electrolysis cell"), DeviceShape.Tube, new Vec3(300, 110, 110), new Vec3(0, 0, 1500), 0,
        [
            new Port(L.T("Inlet"), new Vec3(-150, 0, 55), -Vec3.UnitX, PortType.Socket, Flow: PortFlow.In),
            new Port(L.T("Outlet"), new Vec3(150, 0, 55), Vec3.UnitX, PortType.Socket, Flow: PortFlow.Out)
        ],
        Hydraulics: new DeviceHydraulics(DeviceFunction.Cell));

    /// <summary>A skimmer with its connection at the bottom. Its Y axis points out of the pool.</summary>
    private static Device Skimmer() => new(
        0, L.T("Skimmer"), DeviceShape.Box, new Vec3(250, 400, 340), Vec3.Zero, 0,
        [new Port(L.T("Suction"), new Vec3(0, 60, 0), -Vec3.UnitZ, PortType.Thread112)],
        Mount: new Mount(true, MountSide.Right, 500, 170),
        Hydraulics: new DeviceHydraulics(DeviceFunction.Source));

    /// <summary>An inlet nozzle with the passage through the pool wall.</summary>
    private static Device Inlet() => new(
        0, L.T("Inlet"), DeviceShape.Box, new Vec3(100, 250, 100), Vec3.Zero, 0,
        [new Port(L.T("Inlet"), new Vec3(0, 125, 50), Vec3.UnitY, PortType.Socket)],
        Mount: new Mount(true, MountSide.Front, 500, 400),
        Hydraulics: new DeviceHydraulics(DeviceFunction.Return));

    /// <summary>A drain pot under the floor of the pool with its connection at the side.</summary>
    private static Device Drain() => new(
        0, L.T("Floor drain"), DeviceShape.Box, new Vec3(220, 220, 150), Vec3.Zero, 0,
        [new Port(L.T("Suction"), new Vec3(0, 110, 75), Vec3.UnitY, PortType.Thread2)],
        Mount: new Mount(true, MountSide.Floor, 500, 500),
        Hydraulics: new DeviceHydraulics(DeviceFunction.Source));

    /// <summary>A pipe through a wall of the room with a socket on both faces; its length follows the wall.</summary>
    private static Device WallPassage() => new(
        0, L.T("Wall passage"), DeviceShape.Box, new Vec3(100, 240, 100), Vec3.Zero, 0,
        [
            new Port(L.T("Inside"), new Vec3(0, -120, 50), -Vec3.UnitY, PortType.Socket),
            new Port(L.T("Outside"), new Vec3(0, 120, 50), Vec3.UnitY, PortType.Socket)
        ],
        Mount: new Mount(false, MountSide.Left, 300, 500),
        Hydraulics: new DeviceHydraulics(DeviceFunction.Passage));

    /// <summary>The place where a pipe leaves the room, for example towards the skimmer.</summary>
    private static Device Passage() => new(
        0, L.T("Wall passage"), DeviceShape.Box, new Vec3(100, 20, 100), new Vec3(0, 0, 1000), 0,
        [new Port(L.T("Pipe"), new Vec3(0, 10, 50), Vec3.UnitY, PortType.Socket)],
        Hydraulics: new DeviceHydraulics(DeviceFunction.Passage));
}
