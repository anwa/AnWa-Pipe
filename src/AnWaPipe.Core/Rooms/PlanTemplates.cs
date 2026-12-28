using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Rooms;

/// <summary>
/// Placeholders for devices and an example room. Their dimensions are assumptions in the usual size of such devices,
/// not values of a product; the user replaces them.
/// </summary>
public static class PlanTemplates
{
    public static RoomPlan Empty() => new(L.T("New plan"), new Room(3000, 2000, 2200, []), [], []);

    public static IReadOnlyList<Device> Devices() =>
    [
        Pump(),
        Filter(),
        Uv(),
        Cell(),
        Passage(),
        new Device(0, L.T("Free space"), DeviceShape.FreeSpace, new Vec3(800, 800, 2000), Vec3.Zero, 0, [])
    ];

    /// <summary>A room with one circuit: skimmer and floor drain, pump, filter, UV lamp, electrolysis cell, inlet.</summary>
    public static RoomPlan Example()
    {
        RoomPlan plan = Empty() with
        {
            Name = L.T("Example room"),
            Room = new Room(3000, 2000, 2200, [new Opening(Wall.Front, 2000, 800, 0, 2000)])
        };
        int skimmer = Add(Passage() with { Name = L.T("Skimmer"), Position = new Vec3(10, 1400, 1100), Turns = 3 });
        int drain = Add(Passage() with { Name = L.T("Floor drain"), Position = new Vec3(10, 1000, 1100), Turns = 3 });
        int pump = Add(Pump() with { Position = new Vec3(1000, 1400, 0) });
        int filter = Add(Filter() with { Position = new Vec3(2000, 1500, 0) });
        int uv = Add(Uv() with { Position = new Vec3(800, 1900, 1650), Turns = 2 });
        int inlet = Add(Passage() with { Name = L.T("Inlet"), Position = new Vec3(10, 500, 1700), Turns = 3 });
        int cell = Add(Cell() with { Position = new Vec3(900, 1000, 1700) });

        plan = PlanEditor.Connect(plan, new PortTarget(skimmer, 0), new PortTarget(pump, 0));
        PipeRoute suction = plan.Routes[^1];
        int horizontal = Enumerable.Range(0, suction.SectionCount).Where(s => suction.Axis(s) != 2).MaxBy(suction.Length);
        plan = PlanEditor.Connect(plan, new PortTarget(drain, 0), new PipeTarget(suction.Id, horizontal, Middle(suction, horizontal)));
        plan = PlanEditor.Connect(plan, new PortTarget(pump, 1), new PortTarget(filter, 0));
        plan = PlanEditor.Connect(plan, new PortTarget(filter, 1), new PortTarget(uv, 1));
        plan = PlanEditor.Connect(plan, new PortTarget(uv, 0), new PortTarget(cell, 1));
        plan = PlanEditor.Connect(plan, new PortTarget(cell, 0), new PortTarget(inlet, 0));
        PipeRoute pressure = plan.Routes[2];
        int longest = Enumerable.Range(0, pressure.SectionCount).MaxBy(pressure.Length);
        return PlanEditor.AddPart(plan, pressure.Id, new InlinePart("AK0950.000.050", longest, Middle(pressure, longest)));

        int Add(Device device)
        {
            plan = PlanEditor.Add(plan, device);
            return plan.Devices[^1].Id;
        }

        static double Middle(PipeRoute route, int section) => ((route.Points[section] + route.Points[section + 1]) * 0.5)[route.Axis(section)];
    }

    private static Device Pump() => new(
        0, L.T("Pump"), DeviceShape.Box, new Vec3(550, 220, 300), Vec3.Zero, 0,
        [
            new Port(L.T("Suction"), new Vec3(-275, 0, 180), -Vec3.UnitX, PortType.Thread112),
            new Port(L.T("Pressure"), new Vec3(-150, 0, 300), Vec3.UnitZ, PortType.Thread112)
        ]);

    private static Device Filter() => new(
        0, L.T("Filter"), DeviceShape.Cylinder, new Vec3(500, 500, 1000), Vec3.Zero, 0,
        [
            new Port(L.T("From the pump"), new Vec3(-250, 0, 850), -Vec3.UnitX, PortType.Thread112),
            new Port(L.T("To the pool"), new Vec3(0, -250, 850), -Vec3.UnitY, PortType.Thread112),
            new Port(L.T("Backwash"), new Vec3(250, 0, 850), Vec3.UnitX, PortType.Thread112)
        ]);

    private static Device Uv() => new(
        0, L.T("UV lamp"), DeviceShape.Tube, new Vec3(900, 130, 130), new Vec3(0, 0, 1500), 0,
        [
            new Port(L.T("Inlet"), new Vec3(-350, 0, 0), -Vec3.UnitZ, PortType.Socket),
            new Port(L.T("Outlet"), new Vec3(350, 0, 0), -Vec3.UnitZ, PortType.Socket)
        ]);

    private static Device Cell() => new(
        0, L.T("Electrolysis cell"), DeviceShape.Tube, new Vec3(300, 110, 110), new Vec3(0, 0, 1500), 0,
        [
            new Port(L.T("Inlet"), new Vec3(-150, 0, 55), -Vec3.UnitX, PortType.Socket),
            new Port(L.T("Outlet"), new Vec3(150, 0, 55), Vec3.UnitX, PortType.Socket)
        ]);

    /// <summary>The place where a pipe leaves the room, for example towards the skimmer.</summary>
    private static Device Passage() => new(
        0, L.T("Wall passage"), DeviceShape.Box, new Vec3(100, 20, 100), new Vec3(0, 0, 1000), 0,
        [new Port(L.T("Pipe"), new Vec3(0, 10, 50), Vec3.UnitY, PortType.Socket)]);
}
