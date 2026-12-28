using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

public sealed class RoomPlanTests
{
    private static readonly PartLibrary s_library = TestParts.Library;

    /// <summary>A small device with one port on its upper face; its position is the port.</summary>
    private static Device Stub(Vec3 port, Vec3 direction, PortType type = PortType.Socket) =>
        new(0, "Stub", DeviceShape.Box, new Vec3(10, 10, 10), port - new Vec3(0, 0, 5) - (direction * 5), 0, [new Port("P", new Vec3(0, 0, 5) + (direction * 5), direction, type)]);

    private static RoomPlan Plan(params Device[] devices) =>
        devices.Aggregate(new RoomPlan("Test", new Room(4000, 3000, 2500, []), [], []), PlanEditor.Add);

    /// <summary>A run with a fixed course between two stubs.</summary>
    private static RoomPlan Run(IReadOnlyList<Vec3> points, PortType start = PortType.Socket, PortType end = PortType.Socket)
    {
        RoomPlan plan = Plan(
            Stub(points[0], (points[1] - points[0]).Normalized(), start),
            Stub(points[^1], (points[^2] - points[^1]).Normalized(), end));
        return plan with { Routes = [new PipeRoute(1, "Run", new PortEnd(1, 0), new PortEnd(2, 0), points, [])] };
    }

    private static double[] Cuts(PlanModel model) => [.. model.Pipes.Select(p => Math.Round(p.Pipe.Length.Cut, 3))];

    private static RoomPlan UShape() => Run([new(1000, 1000, 1000), new(1000, 1000, 1500), new(1500, 1000, 1500), new(1500, 1000, 1000)]);

    [Fact]
    public void Corners_become_elbows_and_pipes_reach_their_stops()
    {
        PlanModel model = PlanModel.Create(UShape(), s_library);

        Assert.Empty(model.Problems);
        Assert.Equal(2, model.Fittings.Count(f => f.Fitting.Fitting.Id == PlanParts.Elbow));

        // Port face to corner 500: the pipe goes 31 mm into the device and stops 27 mm before the corner.
        Assert.Equal([504, 446, 504], Cuts(model));
        Assert.All(model.Pipes.Skip(1).SkipLast(1), p => Assert.True(p.IsConfirmed));
        Assert.False(model.Pipes[0].IsConfirmed);
    }

    [Fact]
    public void Every_pipe_ends_at_the_stops_of_its_fittings()
    {
        PlanModel model = PlanModel.Create(PlanTemplates.Example(), s_library);

        foreach (PlacedPipe pipe in model.Pipes.Select(p => p.Pipe))
        {
            Vec3 end = pipe.Placement.Point(new Vec3(pipe.Length.Cut, 0, 0));
            AssertAtStop(pipe.StartFitting, pipe.Placement.Origin);
            AssertAtStop(pipe.EndFitting, end);
        }

        void AssertAtStop(int fitting, Vec3 point)
        {
            if (fitting < 0)
            {
                return;
            }

            PlacedFitting placed = model.Fittings[fitting].Fitting;
            Assert.Contains(
                Enumerable.Range(0, placed.Fitting.Connections.Count),
                i => placed.Fitting.Connections[i].Type == ConnectionType.Socket && (placed.StopPoint(i) - point).Length < 1e-6);
        }
    }

    [Theory]
    [InlineData(PortType.Thread112, PlanParts.Adapter112, 46.5)]
    [InlineData(PortType.Thread2, PlanParts.Adapter2, 41)]
    public void Threaded_ports_get_an_adapter(PortType type, string adapter, double stop)
    {
        // Stop of the socket above the port: length - thread depth - socket depth = 77.5 - 21 - 31 or 78 - 21 - 37.
        double expected = type == PortType.Thread112 ? 77.5 - 21 - 31 : 78 - 21 - 37;
        Assert.Equal(stop, expected + 21);
        RoomPlan plan = Run([new(1000, 1000, 1000), new(1000, 1000, 2000)], start: type);

        PlanModel model = PlanModel.Create(plan, s_library);

        Assert.Empty(model.Problems);
        PlannedFitting fitting = Assert.Single(model.Fittings);
        Assert.Equal(adapter, fitting.Fitting.Fitting.Id);
        Assert.Equal([1000 - expected + 31], Cuts(model));
        int thread = Enumerable.Range(0, fitting.Fitting.Fitting.Connections.Count).First(i => fitting.Fitting.Fitting.Connections[i].Type == ConnectionType.MaleThread);
        Assert.Equal(0, (fitting.Fitting.StopPoint(thread) - new Vec3(1000, 1000, 1000)).Length, 6);
        Assert.Equal(1000 - 21, fitting.Fitting.RimPoint(thread).Z, 6);
    }

    [Fact]
    public void A_part_in_the_pipe_splits_it_and_a_clip_does_not()
    {
        RoomPlan plan = UShape();
        plan = PlanEditor.AddPart(plan, 1, new InlinePart("AK0950.000.050", 1, 1250));
        plan = PlanEditor.AddPart(plan, 1, new InlinePart("AF0812.000.050", 0, 1200));

        PlanModel model = PlanModel.Create(plan, s_library);

        // Ball valve 144 mm with 32 mm sockets: its stops are 40 mm from the middle.
        Assert.Empty(model.Problems);
        Assert.Equal([504, 183, 183, 504], Cuts(model));
        Assert.Equal(2, model.Fittings.Count(f => f.InlinePart is not null));
    }

    [Fact]
    public void A_section_that_is_too_short_is_reported_with_the_missing_length()
    {
        RoomPlan plan = Run([new(1000, 1000, 1000), new(1000, 1000, 1040), new(1500, 1000, 1040), new(1500, 1000, 1000)]);

        PlanModel model = PlanModel.Create(plan, s_library);

        PlanProblem[] errors = [.. model.Problems.Where(p => p.IsError)];
        Assert.Equal(2, errors.Length);
        Assert.Contains("18 mm", errors[0].Message);
        Assert.Equal([446], Cuts(model));
    }

    [Fact]
    public void A_clip_needs_free_pipe()
    {
        RoomPlan plan = PlanEditor.AddPart(UShape(), 1, new InlinePart("AF0812.000.050", 1, 1030));

        Assert.Contains(PlanModel.Create(plan, s_library).Problems, p => p.IsError && p.Section == 1);
    }

    [Fact]
    public void A_branch_puts_a_tee_into_the_run()
    {
        RoomPlan plan = UShape();
        plan = PlanEditor.Add(plan, Stub(new Vec3(1250, 2000, 1500), -Vec3.UnitY));

        plan = PlanEditor.Connect(plan, new PortTarget(3, 0), new PipeTarget(1, 1, 1250));
        PlanModel model = PlanModel.Create(plan, s_library);

        Assert.Empty(model.Problems);
        Assert.Equal(Vec3.UnitY, Assert.IsType<BranchEnd>(plan.Routes[1].End).Direction);
        Assert.Single(model.Fittings, f => f.Fitting.Fitting.Id == PlanParts.Tee);

        // Tee: 104 / 2 - 30 = 22 mm from the centre to the stops, also in the branch.
        Assert.Equal([504, 201, 201, 504, 1009], Cuts(model));
    }

    [Fact]
    public void Two_branches_at_the_same_place_are_reported()
    {
        RoomPlan plan = UShape();
        plan = PlanEditor.Add(plan, Stub(new Vec3(1250, 2000, 1500), -Vec3.UnitY));
        plan = PlanEditor.Add(plan, Stub(new Vec3(1260, 100, 1500), Vec3.UnitY));
        plan = PlanEditor.Connect(plan, new PortTarget(3, 0), new PipeTarget(1, 1, 1250));
        plan = PlanEditor.Connect(plan, new PortTarget(4, 0), new PipeTarget(1, 1, 1260));

        Assert.Contains(PlanModel.Create(plan, s_library).Problems, p => p.IsError && p.Route == 1);
    }

    [Fact]
    public void Runs_follow_a_moved_device()
    {
        RoomPlan plan = UShape();
        Device device = plan.FindDevice(2)!;

        plan = PlanEditor.Update(plan, device with { Position = device.Position + new Vec3(200, 0, 100) });

        Assert.Equal([new(1000, 1000, 1000), new(1000, 1000, 1500), new(1700, 1000, 1500), new(1700, 1000, 1100)], plan.Routes[0].Points);
        Assert.Equal([504, 646, 404], Cuts(PlanModel.Create(plan, s_library)));
    }

    [Fact]
    public void A_run_gets_a_new_course_when_the_old_one_no_longer_fits()
    {
        RoomPlan plan = UShape();
        Device device = plan.FindDevice(2)!;

        plan = PlanEditor.Update(plan, device with { Position = device.Position + new Vec3(0, 700, 0) });

        PipeRoute route = plan.Routes[0];
        Assert.Equal(new Vec3(1500, 1700, 1000), route.Points[^1]);
        Assert.Empty(PlanModel.Create(plan, s_library).Problems);
    }

    [Fact]
    public void A_branch_follows_its_host_and_disappears_with_it()
    {
        RoomPlan plan = PlanEditor.Add(UShape(), Stub(new Vec3(1250, 2000, 1500), -Vec3.UnitY));
        plan = PlanEditor.Connect(plan, new PortTarget(3, 0), new PipeTarget(1, 1, 1250));

        plan = PlanEditor.MoveSection(plan, 1, 1, 2, 1800);

        Assert.Equal(1800, plan.Routes[1].Points[^1].Z);
        Assert.Empty(PlanModel.Create(plan, s_library).Problems);
        Assert.Empty(PlanEditor.RemoveRoute(plan, 1).Routes);
        Assert.Empty(PlanEditor.RemoveDevice(plan, 1).Routes);
        Assert.Single(PlanEditor.RemoveDevice(plan, 3).Routes);
    }

    [Fact]
    public void A_detour_adds_four_corners_and_keeps_parts_on_the_run()
    {
        RoomPlan plan = PlanEditor.AddPart(UShape(), 1, new InlinePart("AF0812.000.050", 2, 1200));

        plan = PlanEditor.AddDetour(plan, 1, 1, 1, 300);

        PipeRoute route = plan.Routes[0];
        Assert.Equal(8, route.Points.Count);
        Assert.DoesNotContain(PlanModel.Create(plan, s_library).Problems, p => p.IsError);
        Assert.Equal((6, 1200), (route.Parts[0].Section, route.Parts[0].Coordinate));
        Assert.True(PlanEditor.CanMove(plan, route, 3, 1));
        PipeRoute back = PlanEditor.MoveSection(plan, 1, 3, 1, 1000).Routes[0];
        Assert.Equal(4, back.Points.Count);
        Assert.Equal(2, back.Parts[0].Section);
    }

    [Fact]
    public void The_tee_of_a_branch_moves_along_its_host()
    {
        RoomPlan plan = PlanEditor.Add(UShape(), Stub(new Vec3(1250, 2000, 1000), Vec3.UnitZ));
        plan = PlanEditor.Connect(plan, new PortTarget(3, 0), new PipeTarget(1, 1, 1250));
        plan = PlanEditor.Update(plan, plan.FindDevice(3)! with { Position = new Vec3(1600, 2000, 990) });
        int last = plan.Routes[1].SectionCount - 1;
        Assert.True(PlanEditor.CanMove(plan, plan.Routes[1], last, 0));

        plan = PlanEditor.MoveSection(plan, 2, last, 0, 1150);

        Assert.Equal(1150, Assert.IsType<BranchEnd>(plan.Routes[1].End).Coordinate);
        Assert.Equal(1150, plan.Routes[1].Points[^1].X);
        Assert.DoesNotContain(PlanModel.Create(plan, s_library).Problems, p => p.IsError);
    }

    [Fact]
    public void Removing_a_port_keeps_the_other_runs()
    {
        RoomPlan plan = PlanTemplates.Example();
        Device pump = plan.Devices[2];

        plan = PlanEditor.RemovePort(plan, pump.Id, 0);

        // The suction run and the branch on it are gone, the pressure run starts at the remaining port.
        Assert.Equal(4, plan.Routes.Count);
        Assert.Equal(new PortEnd(pump.Id, 0), plan.Routes[0].Start);
    }

    [Fact]
    public void New_devices_do_not_overlap_and_ports_follow_the_size()
    {
        RoomPlan plan = PlanTemplates.Empty();
        foreach (Device device in PlanTemplates.Devices())
        {
            plan = PlanEditor.Place(plan, device);
        }

        Assert.Empty(PlanModel.Create(plan, s_library).Problems);
        Device pump = plan.Devices[2];
        Assert.Equal($"{pump.Name} 2", PlanEditor.Place(plan, PlanTemplates.Devices()[2]).Devices[^1].Name);
        Assert.Equal(-350, PlanEditor.Resize(plan, pump.Id, pump.Size with { X = 700 }).Devices[2].Ports[0].Position.X);
    }

    [Fact]
    public void A_taller_filter_lifts_the_ports_of_its_valve()
    {
        RoomPlan plan = PlanEditor.Add(PlanTemplates.Empty(), PlanTemplates.Devices()[1]);
        Device filter = plan.Devices[0];

        Device taller = PlanEditor.Resize(plan, 1, filter.Size with { Z = filter.Size.Z + 25 }).Devices[0];

        Assert.All(filter.Ports.Zip(taller.Ports), p => Assert.Equal(p.First.Position + new Vec3(0, 0, 25), p.Second.Position));
        Assert.Equal(filter.BodyHeight + 25, taller.BodyHeight);
        Assert.Same(plan, PlanEditor.Resize(plan, 1, filter.Size with { Z = 200 }));
    }

    [Fact]
    public void The_known_depth_of_a_device_socket_decides_the_cut_length()
    {
        RoomPlan plan = Run([new(1000, 1000, 1000), new(1000, 1000, 1500), new(1500, 1000, 1500), new(1500, 1000, 1000)]);
        Device device = plan.Devices[0] with { IsPlaceholder = false };
        plan = PlanEditor.Update(plan, device);
        Assert.False(PlanModel.Create(plan, s_library).Pipes[0].IsConfirmed);

        plan = PlanEditor.Update(plan, device with { Ports = [device.Ports[0] with { SocketDepth = 40 }] });

        PlannedPipe pipe = PlanModel.Create(plan, s_library).Pipes[0];
        Assert.True(pipe.IsConfirmed);
        Assert.Equal(500 - 27 + 40, pipe.Pipe.Length.Cut);
    }

    [Fact]
    public void Ports_take_only_one_pipe()
    {
        RoomPlan plan = PlanEditor.Add(UShape(), Stub(new Vec3(100, 100, 100), Vec3.UnitX));

        Assert.Throws<PlanException>(() => PlanEditor.Connect(plan, new PortTarget(1, 0), new PortTarget(3, 0)));
        Assert.Throws<PlanException>(() => PlanEditor.Connect(plan, new PortTarget(3, 0), new PortTarget(3, 0)));
    }

    [Fact]
    public void Turned_devices_take_their_ports_with_them()
    {
        var device = new Device(1, "D", DeviceShape.Box, new Vec3(400, 200, 300), new Vec3(1000, 1000, 0), 1, [new Port("P", new Vec3(200, 0, 100), Vec3.UnitX, PortType.Socket)]);

        Assert.Equal(new Vec3(1000, 1200, 100), device.PortPoint(0));
        Assert.Equal(Vec3.UnitY, device.PortDirection(0));
        Assert.Equal(new Box3(new Vec3(900, 800, 0), new Vec3(1100, 1200, 300)), device.Bounds);
        Assert.Equal(device.PortPoint(0), device.Placement.Point(device.Ports[0].Position));
    }

    [Fact]
    public void The_example_room_has_no_problems()
    {
        RoomPlan plan = PlanTemplates.Example();
        PlanModel model = PlanModel.Create(plan, s_library);

        Assert.Empty(model.Problems.Select(p => p.Message));
        Assert.Equal(6, plan.Routes.Count);
        Assert.Single(model.Fittings, f => f.Fitting.Fitting.Id == PlanParts.Tee);
        Assert.Single(model.Fittings, f => f.InlinePart is not null);
    }

    [Fact]
    public void Plans_survive_saving_and_loading()
    {
        string json = PlanFile.Write(PlanTemplates.Example());

        Assert.Equal(json, PlanFile.Write(PlanFile.Read(json)));
        Assert.DoesNotContain("\"bounds\"", json);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{"version":1,"plan":{"name":"x"}}""")]
    [InlineData("""{"version":2,"plan":null}""")]
    [InlineData("""{"version":1,"plan":{"name":"x","room":{"length":1,"width":1,"height":1,"openings":[]},"devices":[],"routes":[{"id":1,"name":"r","start":{"$type":"port","device":1,"port":0},"end":{"$type":"port","device":1,"port":0},"points":[[0,0,0],[0,0,1]],"parts":[]}]}}""")]
    public void Damaged_files_are_refused(string json) => Assert.Throws<PlanException>(() => PlanFile.Read(json));

    [Fact]
    public void Changes_can_be_undone_and_repeated()
    {
        var history = new PlanHistory(PlanTemplates.Empty());
        RoomPlan first = history.Current;
        RoomPlan second = PlanTemplates.Example();
        history.Change(second);
        Assert.True(history.IsChanged);

        history.Undo();
        Assert.Same(first, history.Current);
        Assert.False(history.IsChanged);
        history.Redo();
        Assert.Same(second, history.Current);
        history.Saved("x");
        Assert.False(history.IsChanged);
    }
}
