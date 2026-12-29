using AnWaPipe.Core.Automation;
using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

public sealed class DeviceTurningTests
{
    private static PartLibrary Library => TestParts.Library;

    private static readonly Room s_room = new(6000, 5000, 3000, []);

    private static RoomPlan With(params Device[] devices) => devices.Aggregate(new RoomPlan("Test", s_room, [], []), PlanEditor.Add);

    private static Device At(Device device, double x, double y, double z) => device with { Position = new Vec3(x, y, z), Mount = null };

    private static bool IsClose(Vec3 a, Vec3 b) => (a - b).Length < 1e-6;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_free_device_turns_around_every_axis(int axis)
    {
        RoomPlan plan = With(At(PlanTemplates.Devices()[0], 3000, 2500, 400));
        Device before = plan.Devices[0];
        Vec3 along = Vec3.Along(axis);
        for (int step = 1; step <= 24; step++)
        {
            plan = DeviceTurning.Turn(plan, 1, axis, 15);
            Device turned = plan.Devices[0];
            var rotation = Rotation.Around(along, 15 * step);
            Assert.Equal(400, turned.Bounds.Min.Z, 4);
            for (int port = 0; port < before.Ports.Count; port++)
            {
                Assert.True(IsClose(rotation.Apply(before.PortDirection(port)), turned.PortDirection(port)));
                Assert.True(IsClose(rotation.Apply(before.PortPoint(port) - before.Middle), turned.PortPoint(port) - turned.Middle));
            }

            Assert.Equal(PlanFile.Write(plan), PlanFile.Write(PlanFile.Read(PlanFile.Write(plan))));
        }

        Assert.Null(plan.Devices[0].Attitude);
        Assert.Equal(before.Turns, plan.Devices[0].Turns);
        Assert.True(IsClose(before.Position, plan.Devices[0].Position));
    }

    [Fact]
    public void Turning_back_and_quarter_turns_need_no_new_format()
    {
        RoomPlan plan = With(At(PlanTemplates.Devices()[0], 3000, 2500, 0));
        Assert.Equal(1, DeviceTurning.Turn(plan, 1, 2, 90).Devices[0].Turns);
        Assert.Null(DeviceTurning.Turn(plan, 1, 2, 90).Devices[0].Attitude);
        Assert.DoesNotContain("\"version\": 9", PlanFile.Write(DeviceTurning.Turn(plan, 1, 2, 90)), StringComparison.Ordinal);

        RoomPlan turned = DeviceTurning.Turn(DeviceTurning.Turn(plan, 1, 0, 30), 1, 2, 15);
        Assert.Contains("\"version\": 9", PlanFile.Write(turned), StringComparison.Ordinal);
        Assert.Equal(30, DeviceTurning.Inclination(turned.Devices[0]), 6);
        Assert.Null(DeviceTurning.Straighten(turned, 1).Devices[0].Attitude);
        Assert.Equal(0, DeviceTurning.Straighten(turned, 1).Devices[0].Position.Z, 6);
    }

    [Fact]
    public void A_built_in_device_turns_only_across_its_wall()
    {
        foreach (MountSide side in Enum.GetValues<MountSide>())
        {
            Device template = PlanTemplates.PoolDevices().First(d => d.Mount is { OnPool: true } m && (m.Side == MountSide.Floor) == (side == MountSide.Floor));
            RoomPlan plan = PlanEditor.SetPool(new RoomPlan("Test", s_room, [], []), PlanTemplates.PoolBeside(s_room));
            plan = PlanEditor.Add(plan, template with { Mount = template.Mount! with { Side = side, Along = 1500, Offset = 700 } });
            Device before = plan.Devices[0];
            int axis = Assert.Single(DeviceTurning.Axes(before));
            Assert.Throws<PlanException>(() => DeviceTurning.Turn(plan, 1, (axis + 1) % 3, 15));

            Device turned = DeviceTurning.Turn(plan, 1, axis, 15).Devices[0];
            var rotation = Rotation.Around(Vec3.Along(axis), 15);
            Assert.True(IsClose(before.Middle, turned.Middle));
            Assert.True(IsClose(rotation.Apply(before.PortDirection(0)), turned.PortDirection(0)));
            Assert.True(IsClose(rotation.Apply(before.PortPoint(0) - before.Middle), turned.PortPoint(0) - turned.Middle));
            Assert.Equal(before with { Ports = [] }, DeviceTurning.Straighten(DeviceTurning.Turn(plan, 1, axis, 15), 1).Devices[0] with { Ports = [] });
        }
    }

    [Fact]
    public void Turning_a_round_device_around_its_axis_needs_no_more_space()
    {
        Device round = new(0, "Tank", DeviceShape.Cylinder, new Vec3(600, 600, 900), new Vec3(301, 301, 0), 0, []);
        RoomPlan plan = DeviceTurning.Turn(With(round, round with { Position = new Vec3(902, 301, 0) }), 1, 2, 45);
        Assert.Empty(PlanModel.Create(plan, Library).Problems);
        Assert.Equal(1, plan.Devices[0].Bounds.Min.X, 6);

        RoomPlan leaning = DeviceTurning.Turn(plan, 1, 1, 15);
        Assert.Equal(2, PlanModel.Create(leaning, Library).Problems.Count);
    }

    [Fact]
    public void A_pipe_leaves_every_turned_device_without_a_collision()
    {
        Vec3 middle = new(3000, 2500, 1200);
        foreach (Device template in PlanTemplates.Devices().Concat(DeviceLibrary.OfMakers()).Where(d => d.Mount is null && d.Shape != DeviceShape.FreeSpace))
        {
            RoomPlan plan = With(At(template, middle.X, middle.Y, middle.Z));
            foreach ((int x, int y, int z) in new[] { (15, 0, 0), (0, 15, 0), (0, 0, 15), (30, 45, 15), (90, 15, 0), (0, 0, 45) })
            {
                RoomPlan turned = DeviceTurning.Turn(DeviceTurning.Turn(DeviceTurning.Turn(plan, 1, 0, x), 1, 1, y), 1, 2, z);
                for (int port = 0; port < template.Ports.Count; port++)
                {
                    string where = $"{template.Name}, {x} {y} {z}, {port}";
                    string[] upright = Problems(plan, port);
                    string[] problems = Problems(turned, port);
                    Assert.True(problems.Length <= upright.Length, $"{where}: {string.Join("; ", problems)}");
                }
            }
        }

        static string[] Problems(RoomPlan plan, int port)
        {
            var target = new PortTarget(1, port);
            PlanTarget? next = target;
            for (int i = 0; i < 3 && next is not null; i++)
            {
                PartOffer[] offers = [.. PlanBuilder.Offers(plan, Library, next)];
                PartOffer offer = offers.FirstOrDefault(o => i == 2 && o.Part.Id == PlanParts.Elbow) ?? offers[0];
                (plan, _, next) = PlanBuilder.Attach(plan, Library, next, offer);
            }

            var model = PlanModel.Create(plan, Library);
            return [.. model.Problems.Concat(PlanCheck.Create(plan, model, Library, new Flow.FlowSettings()).Problems).Where(p => p.Route is not null).Select(p => p.Message)];
        }
    }

    [Theory]
    [InlineData(0, 15)]
    [InlineData(1, 15)]
    [InlineData(2, 15)]
    [InlineData(2, -45)]
    [InlineData(0, 90)]
    public void Connected_pipe_runs_reach_a_turned_device(int axis, double degrees)
    {
        RoomPlan plan = PlanTemplates.Example();
        foreach (Device device in plan.Devices.Where(d => d.Mount is null))
        {
            RoomPlan turned = DeviceTurning.Turn(plan, device.Id, axis, degrees);
            Assert.Equal(plan.Routes.Count, turned.Routes.Count);
            foreach (PipeRoute route in turned.Routes)
            {
                Assert.True(IsClose(turned.Locate(route.Start)!.Value.Point, route.Points[0]), $"{device.Name}: {route.Name}");
                Assert.True(IsClose(turned.Locate(route.End)!.Value.Point, route.Points[^1]), $"{device.Name}: {route.Name}");
                Assert.True(IsClose(turned.Locate(route.Start)!.Value.Direction, route.Direction(0)), $"{device.Name}: {route.Name}");
                Assert.True(IsClose(turned.Locate(route.End)!.Value.Direction, -route.Direction(route.SectionCount - 1)), $"{device.Name}: {route.Name}");
            }

            _ = PlanFile.Read(PlanFile.Write(turned));
        }
    }

    [Fact]
    public void Two_turned_devices_can_be_connected()
    {
        Device left = new(0, "Left", DeviceShape.Box, new Vec3(300, 300, 300), new Vec3(1500, 1500, 900), 0, [new Port("P", new Vec3(150, 0, 150), Vec3.UnitX, PortType.Socket)]);
        RoomPlan plan = With(left, left with { Name = "Right", Position = new Vec3(4200, 3300, 1300), Turns = 2 });
        plan = DeviceTurning.Turn(DeviceTurning.Turn(plan, 1, 1, 15), 1, 2, 30);
        plan = DeviceTurning.Turn(DeviceTurning.Turn(plan, 2, 0, 45), 2, 1, -30);
        IReadOnlyList<(RoomPlan Plan, int Route)> proposals = PlanBuilder.Proposals(plan, Library, new PortTarget(1, 0), new PortTarget(2, 0));
        Assert.NotEmpty(proposals);
        Assert.Contains(proposals, p => PlanModel.Create(p.Plan, Library).Problems.Count == 0);
    }

    [Fact]
    public void Facing_connections_of_turned_devices_are_joined_by_one_pipe()
    {
        Device left = new(0, "Left", DeviceShape.Box, new Vec3(300, 300, 300), new Vec3(2000, 2000, 900), 0, [new Port("P", new Vec3(150, 0, 150), Vec3.UnitX, PortType.Socket)]);
        RoomPlan plan = DeviceTurning.Turn(With(left), 1, 2, 15);
        Vec3 way = plan.Devices[0].PortDirection(0);
        plan = PlanEditor.Add(plan, left with { Name = "Right", Position = new Vec3(2000, 2000, 900) + (way * 1300), Turns = 2 });
        plan = DeviceTurning.Turn(plan, 2, 2, 15);
        ConnectionLink link = PlanBuilder.Link(plan, Library, new PortTarget(1, 0), new PortTarget(2, 0));
        RoomPlan joined = link.Straight!.Value.Plan;
        Assert.Empty(PlanModel.Create(joined, Library).Problems);
        Assert.Equal(1, joined.Routes[0].SectionCount);
        Assert.Equal(1000 + (2 * PlanModel.AssumedSocketDepth), Assert.Single(PlanModel.Create(joined, Library).Pipes).Pipe.Length.Cut, 4);
    }

    [Fact]
    public void Free_space_turns_with_its_device()
    {
        Device device = new(0, "Lamp", DeviceShape.Box, new Vec3(800, 200, 200), new Vec3(3000, 2500, 1000), 0, [], Space: new ServiceSpace(Right: 500));
        RoomPlan plan = DeviceTurning.Turn(With(device), 1, 1, -90);
        Box3 space = Assert.Single(PlanCheck.Spaces(plan.Devices[0]));
        Assert.Equal(plan.Devices[0].Bounds.Max.Z, space.Min.Z, 6);
        Assert.Equal(500, space.Max.Z - space.Min.Z, 6);
    }

    [Fact]
    public void Bodies_that_share_a_point_reach_into_each_other()
    {
        var random = new Random(4);
        TurnedForm[] forms = Enum.GetValues<TurnedForm>();
        int apart = 0;
        for (int i = 0; i < 2000; i++)
        {
            TurnedBody a = Any();
            TurnedBody b = Any();
            double depth = a.Depth(b);
            Assert.Equal(depth, b.Depth(a), 6);
            bool shares = Enumerable.Range(0, 400).Any(_ => Inside(b, a.Centre + (a.X * Part(a.Half.X)) + (a.Y * Part(a.Half.Y)) + (a.Z * Part(a.Half.Z)) is var p && Inside(a, p) ? p : new Vec3(1e6, 0, 0)));
            Assert.False(shares && depth <= 0);
            apart += depth <= 0 ? 1 : 0;
        }

        Assert.InRange(apart, 200, 1800);

        double Part(double half) => ((random.NextDouble() * 2) - 1) * half;

        TurnedBody Any()
        {
            Vec3 direction = new Vec3(Part(1), Part(1), Part(1)).Normalized();
            Placement frame = Placement.Along(new Vec3(Part(200), Part(200), Part(200)), direction);
            double radius = 20 + (random.NextDouble() * 80);
            TurnedForm form = forms[random.Next(3)];
            Vec3 half = form switch { TurnedForm.Block => new Vec3(radius, 60, 90), TurnedForm.Cylinder => new Vec3(radius, radius, 100), _ => new Vec3(radius, radius, radius) };
            return new TurnedBody(frame.Origin, frame.XAxis, frame.YAxis, frame.ZAxis, half, form);
        }

        static bool Inside(TurnedBody body, Vec3 point)
        {
            Vec3 d = point - body.Centre;
            var local = new Vec3(d.Dot(body.X), d.Dot(body.Y), d.Dot(body.Z));
            return body.Form switch
            {
                TurnedForm.Ball => local.Length < body.Half.X,
                TurnedForm.Cylinder => Math.Abs(local.Z) < body.Half.Z && (local with { Z = 0 }).Length < body.Half.X,
                _ => Math.Abs(local.X) < body.Half.X && Math.Abs(local.Y) < body.Half.Y && Math.Abs(local.Z) < body.Half.Z
            };
        }
    }
}
