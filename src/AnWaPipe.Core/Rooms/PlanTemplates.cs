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
        int pump = Add(BaduMagic() with { Position = new Vec3(1000, 1400, 0) });
        int filter = Add(BaliFilter() with { Position = new Vec3(2000, 1500, 0) });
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

    /// <summary>
    /// Speck BADU Magic II 6, data sheet D91.40.018-P and drawing D91.40.013. The ports are the unions with a 50 mm
    /// glue socket that belong to the pump; the depth of these sockets is not stated.
    /// </summary>
    private static Device BaduMagic() => new(
        0, "BADU Magic II 6", DeviceShape.Box, new Vec3(473, 184, 278), Vec3.Zero, 0,
        [
            new Port(L.T("Suction"), new Vec3(-236.5, 0, 159), -Vec3.UnitX, PortType.Socket),
            new Port(L.T("Pressure"), new Vec3(243 - 236.5, 0, 278), Vec3.UnitZ, PortType.Socket)
        ],
        IsPlaceholder: false);

    /// <summary>
    /// OKU Bali filter 400 with the 6-way valve 300919SET on top. Diameter, valve height and the distance of the
    /// threads from the axis are stated; the height of the tank is estimated from a photo and the places of the
    /// threads on the valve are taken from its drawing, so the device stays unconfirmed.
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
                new Port(L.T("From the pump"), new Vec3(-37, -Face, Upper), -Vec3.UnitY, PortType.Thread112),
                new Port(L.T("To the pool"), new Vec3(37, -Face, Lower), -Vec3.UnitY, PortType.Thread112),
                new Port(L.T("Backwash"), new Vec3(-32, Face, Lower), Vec3.UnitY, PortType.Thread112)
            ],
            Head: new DeviceHead(2 * Face, Valve));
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
