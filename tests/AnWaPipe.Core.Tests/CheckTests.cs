using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

public sealed class CheckTests
{
    private static readonly PartLibrary s_library = TestParts.Library;

    private static PlanCheck Check(RoomPlan plan) => PlanCheck.Create(plan, PlanModel.Create(plan, s_library), s_library, new FlowSettings());

    private static IReadOnlyList<PlanProblem> Collide(RoomPlan plan) => Collisions.Find(plan, PlanModel.Create(plan, s_library));

    private static Device DeviceOf(RoomPlan plan, DeviceFunction function) => plan.Devices.First(d => d.Function == function);

    /// <summary>Two straight pipe runs that cross at a distance of their heights.</summary>
    private static RoomPlan Crossing(double height, params InlinePart[] parts)
    {
        RoomPlan plan = new("Test", new Room(4000, 4000, 2200, []), [], []);
        plan = Run(plan, new Vec3(500, 2000, 1000), new Vec3(3500, 2000, 1000), parts);
        return Run(plan, new Vec3(2000, 500, 1000 + height), new Vec3(2000, 3500, 1000 + height));

        static RoomPlan Run(RoomPlan plan, Vec3 from, Vec3 to, params InlinePart[] parts)
        {
            Vec3 direction = (to - from).Normalized();
            int id = plan.Routes.Count + 1;
            plan = PlanEditor.Add(PlanEditor.Add(plan, Stub(from, direction)), Stub(to, -direction));
            return plan with { Routes = [.. plan.Routes, new PipeRoute(id, $"Run {id}", new PortEnd(plan.Devices[^2].Id, 0), new PortEnd(plan.Devices[^1].Id, 0), [from, to], parts)] };
        }

        static Device Stub(Vec3 port, Vec3 direction) => new(
            0, "Stub", DeviceShape.Box, new Vec3(10, 10, 10), port - new Vec3(0, 0, 5) - (direction * 5), 0, [new Port("P", new Vec3(0, 0, 5) + (direction * 5), direction, PortType.Socket)]);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(40, 1)]
    [InlineData(50, 0)]
    [InlineData(-45, 1)]
    public void Crossing_pipes_collide_below_their_diameter(double height, int collisions) => Assert.Equal(collisions, Collide(Crossing(height)).Count);

    [Fact]
    public void The_handle_of_a_valve_needs_room()
    {
        // The handle reaches 90 mm above the pipe axis; turned to the side it leaves the other pipe alone.
        Assert.Single(Collide(Crossing(80, new InlinePart(PlanParts.BallValve, 0, 2000))));
        Assert.Empty(Collide(Crossing(80, new InlinePart(PlanParts.BallValve, 0, 2000, Turns: 1))));
    }

    [Fact]
    public void Distances_between_lines_are_exact()
    {
        Assert.Equal(5, Collisions.Distance(new(0, 0, 0), new(10, 0, 0), new(5, -5, 5), new(5, 5, 5)), 9);
        Assert.Equal(3, Collisions.Distance(new(0, 0, 0), new(10, 0, 0), new(2, 3, 0), new(8, 3, 0)), 9);
        Assert.Equal(5, Collisions.Distance(new(0, 0, 0), new(10, 0, 0), new(13, 4, 0), new(20, 4, 0)), 9);
    }

    [Fact]
    public void The_examples_have_no_collisions()
    {
        Assert.Empty(Collide(PlanTemplates.Example()));
        Assert.Empty(Collide(PlanTemplates.ExampleWithPool()));
    }

    [Fact]
    public void A_device_in_the_space_for_maintenance_is_reported_on_the_side_that_is_turned_there()
    {
        RoomPlan plan = new("Test", new Room(4000, 4000, 2200, []), [], []);
        Device first = new(0, "First", DeviceShape.Box, new Vec3(400, 200, 200), new Vec3(2000, 2000, 0), 0, [], Space: new ServiceSpace(Right: 300));
        plan = PlanEditor.Add(plan, first);
        plan = PlanEditor.Add(plan, new Device(0, "Second", DeviceShape.Box, new Vec3(200, 200, 200), new Vec3(2400, 2000, 0), 0, []));

        Assert.Equal(1, Assert.Single(Collide(plan)).Device);
        Assert.Empty(Collide(PlanEditor.Update(plan, plan.Devices[0] with { Turns = 1 })));

        // The wall counts as well.
        Assert.Single(Collide(PlanEditor.Update(plan, plan.Devices[0] with { Position = new Vec3(3700, 1000, 0) })));
    }

    [Fact]
    public void Water_that_flows_backwards_through_a_device_is_reported()
    {
        RoomPlan plan = PlanTemplates.Example();
        Device lamp = DeviceOf(plan, DeviceFunction.UvLamp);
        Assert.DoesNotContain(Check(plan).Problems, p => p.Message.Contains("backwards", StringComparison.Ordinal) || p.Message.Contains("rückwärts", StringComparison.Ordinal));

        Port[] swapped = [lamp.Ports[0] with { Flow = PortFlow.Out }, lamp.Ports[1] with { Flow = PortFlow.In }];
        // The outlet is the lower connection now, so air could stay in the lamp as well.
        int before = Check(plan).Problems.Count(p => p.Device == lamp.Id);
        Assert.Equal(before + 2, Check(PlanEditor.Update(plan, lamp with { Ports = swapped })).Problems.Count(p => p.Device == lamp.Id));
    }

    [Fact]
    public void An_unusual_order_in_the_direction_of_the_water_is_reported()
    {
        // The lamp and the cell exchange their functions, so the cell comes first.
        RoomPlan plan = PlanTemplates.Example();
        Device lamp = DeviceOf(plan, DeviceFunction.UvLamp);
        Device cell = DeviceOf(plan, DeviceFunction.Cell);
        int before = Check(plan).Problems.Count;
        plan = PlanEditor.Update(PlanEditor.Update(plan, lamp with { Hydraulics = cell.Hydraulics }), cell with { Hydraulics = lamp.Hydraulics });

        // The device of the cell is no place for a lamp: its outlet does not point upwards.
        Assert.Equal(before + 2, Check(plan).Problems.Count);
    }

    [Fact]
    public void Dosing_belongs_behind_the_electrodes()
    {
        RoomPlan plan = PlanTemplates.Example();
        int before = Check(plan).Problems.Count;
        PipeRoute route = PlanModules.AddMeasuring(plan, s_library, 5).FindRoute(5)!;
        Assert.Equal([PlanParts.ElectrodeHolder, PlanParts.DosingSaddle], route.Parts.Select(p => p.PartId));
        InlinePart[] parts = [.. route.Parts];

        RoomPlan With(params InlinePart[] added) => plan with { Routes = [.. plan.Routes.Select(r => r.Id == 5 ? r with { Parts = added } : r)] };
        Assert.Equal(before, Check(With(parts)).Problems.Count);
        InlinePart[] reversed = [parts[0] with { PartId = PlanParts.DosingSaddle }, parts[1] with { PartId = PlanParts.ElectrodeSaddle }];

        // The dosing point is beside the lamp now, which is wrong as well.
        Assert.Equal(before + 2, Check(With(reversed)).Problems.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ball_valves_at_all_devices_leave_nothing_to_complain_about(bool withPool)
    {
        RoomPlan plan = withPool ? PlanTemplates.ExampleWithPool() : PlanTemplates.Example();
        Assert.NotEmpty(Check(plan).Problems);
        foreach (Device device in plan.Devices)
        {
            plan = PlanModules.AddShutOffs(plan, s_library, device.Id);
        }

        Assert.Empty(PlanModel.Create(plan, s_library).Problems);
        Assert.Empty(Check(plan).Problems);
    }

    [Fact]
    public void A_bypass_has_three_valves_and_only_its_own_is_closed()
    {
        RoomPlan plan = PlanTemplates.Example();
        Device cell = DeviceOf(plan, DeviceFunction.Cell);
        RoomPlan changed = PlanModules.AddBypass(plan, s_library, cell.Id);
        PipeRoute bypass = changed.Routes[^1];

        Assert.Equal(plan.Routes.Count + 1, changed.Routes.Count);
        Assert.False(PlanModules.CanBypass(changed, cell));
        Assert.True(Assert.Single(bypass.Parts).IsClosed);
        Assert.Equal(2, changed.Routes.SelectMany(r => r.Parts).Count(p => !p.IsClosed) - plan.Routes.Sum(r => r.Parts.Count));
        Assert.Empty(PlanModel.Create(changed, s_library).Problems);
        Assert.Empty(Collide(changed));

        // Closed, all water goes through the cell; open, most of it takes the way around.
        double all = FlowThrough(changed);
        Assert.Equal(Check(changed).Flow.Pumps[0].Flow, all, 4);
        PipeRoute[] opened = [.. changed.Routes.Select(r => r with { Parts = [.. r.Parts.Select(p => p with { IsClosed = false })] })];
        Assert.InRange(FlowThrough(changed with { Routes = opened }), 0.5, all * 0.8);

        double FlowThrough(RoomPlan p) => Check(p).Flow.Devices.Single(d => d.Device == cell.Id).Flow;
    }

    [Fact]
    public void Free_inlets_are_connected_to_one_pipe_run()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();
        Device second = plan.Devices.Last(d => d.Function == DeviceFunction.Return);
        PipeRoute branch = plan.Routes.Single(r => r.Start == new PortEnd(second.Id, 0));
        RoomPlan open = PlanEditor.RemoveRoute(plan, branch.Id);
        Assert.Equal([second], PlanModules.Unconnected(open, DeviceFunction.Return));

        RoomPlan joined = PlanModules.ConnectAll(open, s_library, ((BranchEnd)branch.End).Route, DeviceFunction.Return);

        Assert.Empty(PlanModules.Unconnected(joined, DeviceFunction.Return));
        Assert.Empty(PlanModel.Create(joined, s_library).Problems);
        Assert.True(Check(joined).Flow.Devices.Single(d => d.Device == second.Id).Flow > 0.5);
    }

    [Fact]
    public void A_module_without_room_changes_nothing_and_says_why()
    {
        RoomPlan plan = PlanTemplates.Example();
        Assert.Throws<PlanException>(() => PlanModules.AddMeasuring(plan, s_library, 2));
        Assert.Throws<PlanException>(() => PlanModules.AddBypass(plan, s_library, DeviceOf(plan, DeviceFunction.Pump).Id));
    }

    [Fact]
    public void Functions_curves_and_closed_valves_survive_saving()
    {
        RoomPlan plan = PlanTemplates.Example();
        plan = PlanModules.AddBypass(plan, s_library, DeviceOf(plan, DeviceFunction.Cell).Id);
        string json = PlanFile.Write(plan);

        Assert.Equal(json, PlanFile.Write(PlanFile.Read(json)));
        Assert.Contains("\"version\": 3", json);
        Assert.Equal(Check(plan).Flow.Pumps[0].Flow, Check(PlanFile.Read(json)).Flow.Pumps[0].Flow);
        Assert.Throws<PlanException>(() => PlanFile.Read(json.Replace("\"head\": 10.6", "\"head\": 1", StringComparison.Ordinal)));
        Assert.Throws<PlanException>(() => PlanFile.Read(json.Replace("\"kv\": 12", "\"kv\": -1", StringComparison.Ordinal)));
        Assert.Throws<PlanException>(() => PlanFile.Read(json.Replace("\"above\": 140", "\"above\": -1", StringComparison.Ordinal)));
    }
}
