using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Rooms;

/// <summary>
/// Devices of certain makers beside the pump and the filter. Their manuals leave out some dimensions, so all of them stay
/// unconfirmed; <see cref="Sources"/> names what is stated and what is estimated.
/// </summary>
internal static class MakerDevices
{
    /// <summary>The dimensions A, B, C, D, F and G of the drawing, the limits of the flow in m³/h.</summary>
    private sealed record HeatPumpSize(int Model, double Length, double Height, double Lower, double Between, double Housing, double Depth, double LeastFlow, double MostFlow);

    private static readonly HeatPumpSize[] s_heatPumps =
    [
        new(70, 865, 656, 103, 260, 829, 343, 2, 4),
        new(90, 865, 656, 103, 260, 829, 343, 3, 4),
        new(120, 865, 656, 103, 260, 829, 343, 4, 6),
        new(150, 945, 656, 93, 330, 909, 343, 5, 7),
        new(200, 1143, 756, 71, 350, 1107, 363, 7, 9)
    ];

    private static readonly string[] s_uvLamps = ["Pool Total Duplex 40 W", "Pool Total Duplex 75 W", "AquaForte Midi Power 40 W", "AquaForte Midi Power 75 W"];

    /// <summary>All devices that are not built into the pool.</summary>
    public static IReadOnlyList<Device> All() => [.. s_heatPumps.Select(HeatPump), .. s_uvLamps.Select(UvLamp), SaltSystem()];

    /// <summary>The sources of one of these devices, or null for another one.</summary>
    public static IReadOnlyList<SourceNote>? Sources(string name)
    {
        if (name == AstralSkimmer().Name)
        {
            return
            [
                new(L.T("Size, opening and threads"), DimensionSource.DataSheet, "AstralPool 11311 (2009)"),
                new(L.T("Places of the threads"), DimensionSource.Estimated, L.T("from the proportions of the drawing")),
                new(L.T("Made for prefabricated pools; whether it suits a pool with a liner is not stated"), DimensionSource.Doubtful)
            ];
        }

        if (name == SaltSystem().Name)
        {
            return
            [
                new(L.T("Limits of the flow, last device before the pool"), DimensionSource.DataSheet, "Intex 329GS, ECO5220G / ECO6220G"),
                new(L.T("Size and places of the connections"), DimensionSource.Estimated, L.T("from the proportions of the drawing")),
                new(L.T("The connections are made for the 38 mm hoses of Intex; a thread of 1 1/2 inch is assumed instead"), DimensionSource.Doubtful)
            ];
        }

        if (s_heatPumps.FirstOrDefault(s => HeatPump(s).Name == name) is not null)
        {
            return
            [
                new(L.T("Size, heights of the connections, limits of the flow, free space"), DimensionSource.DataSheet, "Silverline FI, 2.3, 3.2"),
                new(L.T("Distance of the connections from the side"), DimensionSource.Estimated, L.T("from the proportions of the drawing")),
                new(L.T("Kv value"), DimensionSource.Estimated, L.T("from the stated loss of 1.1 m, assumed at the middle of the flow range"))
            ];
        }

        return s_uvLamps.Any(lamp => UvLamp(lamp).Name == name)
            ?
            [
                new(L.T("Largest flow, free space, unions"), DimensionSource.DataSheet, name.Contains("AquaForte", StringComparison.Ordinal) ? "AquaForte 40/75W UV-C Manual" : "Pool Total UV-C 7651218, 7651220"),
                new(L.T("Length and places of the connections"), DimensionSource.Estimated, L.T("The manual does not state them. Measure the device before you cut pipes for it."))
            ]
            : null;
    }

    /// <summary>
    /// AstralPool 11311 with the shortest neck. The flange of 19 mm lies on the inside of the pool wall and is not part of
    /// the size. The threads are 49 and 50 mm from the axis of the basket in the drawing.
    /// </summary>
    public static Device AstralSkimmer()
    {
        const double Depth = 583;
        const double Basket = 440 - (Depth / 2);
        const double Wall = -Depth / 2;
        return new Device(
            0, L.T("AstralPool skimmer 11311"), DeviceShape.Box, new Vec3(452, Depth, 469), Vec3.Zero, 0,
            [
                new Port(L.T("Suction"), new Vec3(0, Basket + 49, 0), -Vec3.UnitZ, PortType.Thread112),
                new Port(L.T("Suction 2 inch"), new Vec3(0, Basket - 50, 0), -Vec3.UnitZ, PortType.Thread2)
            ],
            Mount: new Mount(true, MountSide.Right, 1000, 290),
            Hydraulics: new DeviceHydraulics(DeviceFunction.Source),
            Bodies:
            [
                Block(new Vec3(-226, Wall, 228), new Vec3(226, Wall + 197, 463)),
                Block(new Vec3(-112, Wall + 197, 250), new Vec3(112, Basket, 440)),
                Upright(Basket, 60, 440, 235),
                Block(new Vec3(-125, Basket - 125, 440), new Vec3(125, Basket + 125, 469)),
                Upright(Basket + 49, 0, 60, 73),
                Upright(Basket - 50, 0, 60, 73),
                new DeviceBody(BodyShape.Cylinder, new Vec3(0, (Basket + (Depth / 2)) / 2, 400), new Vec3(32, (Depth / 2) - Basket, 32), 1)
            ]);

        static DeviceBody Upright(double y, double low, double high, double diameter) =>
            new(BodyShape.Cylinder, new Vec3(0, y, (low + high) / 2), new Vec3(diameter, diameter, high - low));
    }

    /// <summary>
    /// Silverline FI. Both connections are at the back, the outlet above the inlet, 95 mm from the end of the housing in the
    /// drawing. It stands outside; its bypass is prescribed by the manual.
    /// </summary>
    private static Device HeatPump(HeatPumpSize size)
    {
        const double FromSide = 95;
        const double Right = 27;
        const double Feet = 20;
        double end = (size.Length / 2) - Right;
        double back = size.Depth / 2;
        double flow = (size.LeastFlow + size.MostFlow) / 2;
        double loss = 1.1 * 0.0981;
        return new Device(
            0, L.F($"Heat pump Silverline FI {size.Model}"), DeviceShape.Box, new Vec3(size.Length, size.Depth, size.Height), Vec3.Zero, 0,
            [
                new Port(L.T("Inlet"), new Vec3(end - FromSide, back, size.Lower), Vec3.UnitY, PortType.Socket, Flow: PortFlow.In),
                new Port(L.T("Outlet"), new Vec3(end - FromSide, back, size.Lower + size.Between), Vec3.UnitY, PortType.Socket, Flow: PortFlow.Out)
            ],
            Hydraulics: new DeviceHydraulics(DeviceFunction.Heating, Kv: Math.Round(flow / Math.Sqrt(loss), 1), LeastFlow: size.LeastFlow, MostFlow: size.MostFlow),
            Space: new ServiceSpace(Left: 500, Right: 500, Back: 500, Above: 2500),
            Bodies:
            [
                Block(new Vec3(end - size.Housing, -back, Feet), new Vec3(end, back, size.Height)),
                Block(new Vec3(-size.Length / 2, -60, size.Height * 0.8), new Vec3(end - size.Housing, 60, size.Height * 0.9)),
                Block(new Vec3(end, -60, size.Height * 0.35), new Vec3(size.Length / 2, 60, size.Height * 0.8)),
                Block(new Vec3(end - (size.Housing * 0.85), -back, 0), new Vec3(end - (size.Housing * 0.8), back, Feet)),
                Block(new Vec3(end - (size.Housing * 0.2), -back, 0), new Vec3(end - (size.Housing * 0.15), back, Feet))
            ]);
    }

    /// <summary>
    /// An upright lamp, through which the water flows from below. The manuals of both makers state the same flow, unions of
    /// 63 mm with an insert for 50 mm, 30 cm of space below and 1 m above for the lamp, but neither length nor distances.
    /// </summary>
    private static Device UvLamp(string lamp)
    {
        const double Height = 1000;
        const double Reach = 120;
        const double Low = 120;
        const double High = Height - 120;
        return new Device(
            0, L.F($"UV lamp {lamp}"), DeviceShape.Box, new Vec3(2 * Reach, 90, Height), new Vec3(0, 0, 300), 0,
            [
                new Port(L.T("Inlet"), new Vec3(Reach, 0, Low), Vec3.UnitX, PortType.Socket, Flow: PortFlow.In, HasUnion: true),
                new Port(L.T("Outlet"), new Vec3(-Reach, 0, High), -Vec3.UnitX, PortType.Socket, Flow: PortFlow.Out, HasUnion: true)
            ],
            Hydraulics: new DeviceHydraulics(DeviceFunction.UvLamp, MostFlow: 23),
            Space: new ServiceSpace(Above: 1000, Below: 300),
            Bodies:
            [
                new DeviceBody(BodyShape.Cylinder, new Vec3(0, 0, Height / 2), new Vec3(75, 75, Height)),
                new DeviceBody(BodyShape.Cylinder, new Vec3(Reach / 2, 0, Low), new Vec3(Reach, 90, 90), 0),
                new DeviceBody(BodyShape.Cylinder, new Vec3(-Reach / 2, 0, High), new Vec3(Reach, 90, 90), 0)
            ]);
    }

    /// <summary>Intex QS1200. The cells lie on top of the housing, with both connections above them.</summary>
    private static Device SaltSystem() => new(
        0, L.T("Intex salt system QS1200"), DeviceShape.Box, new Vec3(350, 250, 320), Vec3.Zero, 0,
        [
            new Port(L.T("Inlet"), new Vec3(65, 0, 320), Vec3.UnitZ, PortType.MaleThread112, Flow: PortFlow.In),
            new Port(L.T("Outlet"), new Vec3(-65, 0, 320), Vec3.UnitZ, PortType.MaleThread112, Flow: PortFlow.Out)
        ],
        Hydraulics: new DeviceHydraulics(DeviceFunction.Cell, LeastFlow: 2.65, MostFlow: 12.1),
        Bodies:
        [
            Block(new Vec3(-175, -125, 0), new Vec3(175, 125, 210)),
            new DeviceBody(BodyShape.Cylinder, new Vec3(0, 0, 245), new Vec3(330, 70, 70), 0),
            new DeviceBody(BodyShape.Cylinder, new Vec3(65, 0, 295), new Vec3(55, 55, 50)),
            new DeviceBody(BodyShape.Cylinder, new Vec3(-65, 0, 295), new Vec3(55, 55, 50))
        ]);

    private static DeviceBody Block(Vec3 low, Vec3 high) => new(BodyShape.Box, (low + high) * 0.5, high - low);
}
