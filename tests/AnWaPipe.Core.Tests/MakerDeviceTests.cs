using AnWaPipe.Core.Automation;
using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

/// <summary>Frame pools, devices of certain makers and the checks that come from their manuals.</summary>
public class MakerDeviceTests
{
    private static readonly PartLibrary s_library = TestParts.Library;

    private static RoomPlan WithFramePool()
    {
        RoomPlan plan = PlanTemplates.Empty();
        return PlanEditor.SetPool(plan, FramePool.All.Single(p => p.Length == 5490).Beside(plan.Room));
    }

    private static PlanCheck Check(RoomPlan plan) => PlanCheck.Create(plan, PlanModel.Create(plan, s_library), s_library, new FlowSettings());

    private static Device Find(string part) => DeviceLibrary.OfMakers().First(d => d.Name.Contains(part, StringComparison.Ordinal));

    [Fact]
    public void A_frame_pool_has_the_sizes_of_the_table()
    {
        Pool pool = WithFramePool().Pool!;

        Assert.Equal(17.15, pool.Volume, 2);
        Assert.Equal(new Vec3(6050, 3300, 1320), pool.Footprint.Max - pool.Footprint.Min);
        Assert.Equal(0, pool.Bounds.Min.Z);
        Assert.Equal(180, pool.WaterBelowRim);
        Assert.Equal("549 x 274 x 132", FramePool.Of(pool)!.Name);
        Assert.Null(FramePool.Of(pool with { Length = 5000 }));
        Assert.Equal(7, FramePool.All.Select(p => p.Name).Distinct().Count());
        Assert.All(FramePool.All, p => Assert.True(p.FootLength > p.Length && p.FootWidth > p.Width && p.WaterDepth < p.Height));
        Assert.All(FramePool.All, p => Assert.Empty(PlanModel.Create(PlanEditor.SetPool(PlanTemplates.Empty(), p.Beside(PlanTemplates.Empty().Room)), s_library).Problems));
    }

    [Fact]
    public void A_frame_pool_survives_saving_and_older_versions_refuse_it()
    {
        RoomPlan plan = WithFramePool();
        string json = PlanFile.Write(plan);

        Assert.Equal(plan.Pool, PlanFile.Read(json).Pool);
        Assert.Contains("\"version\": 8", json, StringComparison.Ordinal);
        Assert.Contains("\"version\": 2", PlanFile.Write(PlanEditor.SetPool(plan, PlanTemplates.PoolBeside(plan.Room))), StringComparison.Ordinal);
        Assert.Throws<PlanException>(() => PlanFile.Read(json.Replace("\"supportX\": 280", "\"supportX\": -280", StringComparison.Ordinal)));
        Assert.Equal(100, PlanEditor.SetPool(plan, plan.Pool! with { Depth = 100 }).Pool!.WaterBelowRim);
    }

    [Fact]
    public void The_supports_need_their_place()
    {
        RoomPlan plan = WithFramePool();
        Box3 foot = plan.Pool!.Footprint;
        Device pump = PlanTemplates.Devices()[0];
        RoomPlan beside = PlanEditor.Add(plan, pump with { Position = new Vec3(foot.Max.X + 100, 1000, 0) });
        RoomPlan free = PlanEditor.Add(plan, pump with { Position = new Vec3(foot.Max.X + 400, 1000, 0) });
        Pool near = plan.Pool with { Position = plan.Pool.Position + new Vec3(1100, 0, 0) };

        Assert.Contains(PlanModel.Create(beside, s_library).Problems, p => p.Device == 1 && p.Message.Contains(L.F($"{pump.Name} stands where the supports of the pool are."), StringComparison.Ordinal));
        Assert.Empty(PlanModel.Create(free, s_library).Problems);
        Assert.Single(PlanModel.Create(PlanEditor.SetPool(plan, near), s_library).Problems);
    }

    [Fact]
    public void The_skimmer_meets_the_water_of_a_frame_pool()
    {
        RoomPlan plan = PlanEditor.Add(WithFramePool(), PlanTemplates.PoolDevices().First(d => d.Name.Contains("11311", StringComparison.Ordinal)));
        Device skimmer = plan.Devices[0];
        double opening = skimmer.Position.Z + 345.5;
        double water = plan.Pool!.Position.Z - plan.Pool.WaterBelowRim;

        Assert.InRange(water, opening - 77, opening + 77);
        Assert.Equal(plan.Pool.Bounds.Max.X, skimmer.Bounds.Min.X, 6);
        Assert.Empty(PlanModel.Create(plan, s_library).Problems);
    }

    [Fact]
    public void Heat_pumps_keep_the_dimensions_of_the_drawing()
    {
        Device[] pumps = [.. DeviceLibrary.OfMakers().Where(d => d.Function == DeviceFunction.Heating)];

        Assert.Equal(5, pumps.Length);
        Assert.Equal([260, 260, 260, 330, 350], pumps.Select(p => p.Ports[1].Position.Z - p.Ports[0].Position.Z));
        Assert.All(pumps, p => Assert.Equal(1.1, Math.Pow((p.Hydraulics!.LeastFlow!.Value + p.Hydraulics.MostFlow!.Value) / 2 / p.Hydraulics.Kv!.Value, 2) / 0.0981, 1));
        Assert.All(DeviceLibrary.OfMakers(), d => Assert.True(d.IsPlaceholder));
    }

    [Fact]
    public void A_heat_pump_outside_needs_space_to_the_wall_only()
    {
        RoomPlan plan = WithFramePool();
        Device pump = Find("FI 70");
        double y = -plan.Room.WallThickness - (pump.Size.Y / 2);
        PlanProblem[] Near(double gap) => [.. Check(PlanEditor.Add(plan, pump with { Position = new Vec3(1500, y - gap, 0) })).Problems];

        Assert.Empty(Near(510));
        Assert.Contains(L.T("the wall of the room"), Assert.Single(Near(300)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Too_much_water_for_a_heat_pump_asks_for_a_bypass()
    {
        RoomPlan plan = PlanTemplates.Example();
        Device lamp = plan.Devices.Single(d => d.Function == DeviceFunction.UvLamp);
        RoomPlan heated = PlanEditor.Update(plan, lamp with { Hydraulics = Find("FI 70").Hydraulics });

        Assert.Contains(Check(heated).Problems, p => p.Device == lamp.Id && p.Message.Contains(L.T("A bypass leads the rest past it."), StringComparison.Ordinal));
    }

    [Fact]
    public void Air_must_not_stay_in_a_uv_lamp()
    {
        Device lying = PlanTemplates.Devices().Single(d => d.Function == DeviceFunction.UvLamp);
        Device upright = Find("Duplex 40 W");
        int Hints(Device device) => Check(PlanEditor.Add(PlanTemplates.Empty(), device with { Position = new Vec3(1500, 1000, 300) })).Problems
            .Count(p => p.Message.Contains(device.Name + ":", StringComparison.Ordinal));

        Assert.Equal(0, Hints(lying));
        Assert.Equal(0, Hints(upright));
        Assert.Equal(1, Hints(lying with { Ports = [lying.Ports[0], lying.Ports[1] with { Position = new Vec3(350, 0, 0), Direction = -Vec3.UnitZ }] }));
        Assert.Equal(1, Hints(upright with { Ports = [upright.Ports[0] with { Flow = PortFlow.Out }, upright.Ports[1] with { Flow = PortFlow.In }] }));
    }

    [Fact]
    public void A_uv_lamp_stays_away_from_electrolysis()
    {
        Device lamp = Find("Duplex 40 W") with { Position = new Vec3(1000, 1000, 300) };
        Device cell = Find("QS1200");
        int Hints(double x) => Check(PlanEditor.Add(PlanEditor.Add(PlanTemplates.Empty(), lamp), cell with { Position = new Vec3(x, 1000, 0) })).Problems
            .Count(p => p.Device == 1 && p.Message.Contains(cell.Name, StringComparison.Ordinal));

        Assert.Equal(1, Hints(1500));
        Assert.Equal(0, Hints(2500));
    }

    [Fact]
    public void The_turnover_uses_the_water_of_the_pool()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();
        PlanCheck check = Check(plan);

        string hours = (plan.Pool!.Volume / check.Flow.Pumps[0].Flow).ToString("0.0", L.Culture);
        Assert.Contains(check.Notes, n => n.Contains(hours, StringComparison.Ordinal) && n.Contains("39", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    public void A_heat_pump_outside_is_connected_through_the_wall(int passages)
    {
        RoomPlan plan = WithFramePool() with { Room = new Room(3600, 2800, 2500, []) };
        plan = PlanEditor.SetPool(plan, FramePool.All.Single(p => p.Length == 5490).Beside(plan.Room));
        Device[] pool = [.. PlanTemplates.PoolDevices()];
        Device passage = pool[^1];
        List<Device> devices =
        [
            pool[1] with { Mount = new Mount(true, MountSide.Front, 4000, 290) },
            pool[2] with { Mount = new Mount(true, MountSide.Right, 600, 500) },
            passage with { Name = "A", Mount = new Mount(false, MountSide.Left, 2000, 300) },
            passage with { Name = "B", Mount = new Mount(false, MountSide.Left, 630, 820) },
            PlanTemplates.Devices()[0] with { Position = new Vec3(900, 2300, 0) },
            PlanTemplates.Devices()[1] with { Position = new Vec3(1900, 2400, 0) },
            Find("FI 70") with { Position = new Vec3(1500, -1200, 0), Turns = 2 },
            passage with { Name = "C", Mount = new Mount(false, MountSide.Front, 2800, 300) }
        ];
        if (passages == 2)
        {
            devices.Add(passage with { Name = "D", Mount = new Mount(false, MountSide.Front, 2000, 300) });
        }

        plan = devices.Aggregate(plan, PlanEditor.Add);
        AutoResult result = AutoPlanner.Create(plan, s_library, new AutoOptions(), new AutoStrategy(new RouteStyle()));

        if (passages == 1)
        {
            Assert.NotEmpty(result.Missing);
            return;
        }

        Assert.Empty(result.Missing);
        PlanCheck check = Check(result.Plan);
        Assert.True(check.Flow.Pumps[0].Flow > 3);
        Assert.True(PlanModules.CanBypass(result.Plan, result.Plan.Devices[6]));
        Assert.Empty(PlanModules.PortsWithoutValve(result.Plan, s_library, result.Plan.Devices[6]));
        Assert.DoesNotContain(PlanModel.Create(result.Plan, s_library).Problems, p => p.IsError);
    }

    [Fact]
    public void Makers_can_be_connected()
    {
        foreach (Device device in DeviceLibrary.OfMakers())
        {
            RoomPlan plan = PlanTemplates.Empty() with { Room = new Room(6000, 5000, 4500, []) };
            plan = PlanEditor.Add(plan, PlanTemplates.Devices()[0] with { Position = new Vec3(1000, 1000, 0) });
            plan = PlanEditor.Add(plan, device with { Position = new Vec3(3500, 2500, 400) });
            plan = PlanEditor.Connect(plan, new PortTarget(1, 1), new PortTarget(2, 0));

            Assert.DoesNotContain(PlanModel.Create(plan, s_library).Problems, p => p.IsError);
        }
    }
}
