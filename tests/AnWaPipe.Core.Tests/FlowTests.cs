using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

public sealed class FlowTests
{
    private const double Bore = 45.2;

    private static readonly PartLibrary s_library = TestParts.Library;

    private static readonly CurvePoint[] s_curve = [new(0, 10), new(10, 5), new(15, 1)];

    private static PlanFlow Flow(RoomPlan plan) => PlanFlow.Create(plan, PlanModel.Create(plan, s_library), s_library);

    private static double Taken(PlanFlow flow, RoomPlan plan, DeviceFunction function) =>
        flow.Devices.Where(d => plan.FindDevice(d.Device)!.Function == function).Sum(d => d.Flow);

    /// <summary>A pump that sucks from one device and presses into another one through straight pipes of 1 m.</summary>
    private static RoomPlan Circuit(double? kv = null, params InlinePart[] parts)
    {
        Port[] ends = [new("In", new Vec3(-50, 0, 50), -Vec3.UnitX, PortType.Socket, Flow: PortFlow.In), new("Out", new Vec3(50, 0, 50), Vec3.UnitX, PortType.Socket, Flow: PortFlow.Out)];
        static Device Block(string name, double x, DeviceFunction function, params Port[] ports) =>
            new(0, name, DeviceShape.Box, new Vec3(100, 100, 100), new Vec3(x, 1000, 1000), 0, ports, Hydraulics: new DeviceHydraulics(function, function == DeviceFunction.Pump ? s_curve : null));
        RoomPlan plan = new("Test", new Room(4000, 2000, 2200, []), [], []);
        plan = PlanEditor.Add(plan, Block("Source", 100, DeviceFunction.Source, ends[1] with { Flow = PortFlow.None }));
        plan = PlanEditor.Add(plan, Block("Pump", 1200, DeviceFunction.Pump, ends));
        Device target = Block("Return", 2300, DeviceFunction.Return, ends[0] with { Flow = PortFlow.None });
        plan = PlanEditor.Add(plan, target with { Hydraulics = target.Hydraulics! with { Kv = kv } });
        plan = PlanEditor.Connect(plan, new PortTarget(1, 0), new PortTarget(2, 0));
        plan = PlanEditor.Connect(plan, new PortTarget(2, 1), new PortTarget(3, 0));
        return parts.Aggregate(plan, (p, part) => PlanEditor.AddPart(p, 2, part));
    }

    [Fact]
    public void Velocity_follows_from_flow_and_bore()
    {
        // The table of docs/CONCEPT.md: 1.5 m/s are 8.7 m³/h and 2.0 m/s are 11.6 m³/h.
        Assert.Equal(1.5, Losses.Velocity(8.7, Bore), 0.01);
        Assert.Equal(2.0, Losses.Velocity(11.6, Bore), 0.01);
    }

    [Fact]
    public void Pipe_friction_agrees_with_the_formula_of_Blasius_for_smooth_pipes()
    {
        const double Flow = 8;
        double velocity = Losses.Velocity(Flow, Bore);
        double friction = 0.3164 / Math.Pow(velocity * Bore / 1000 / 0.89e-6, 0.25);
        double expected = friction * 10_000 / Bore * velocity * velocity / (2 * 9.81);

        Assert.Equal(expected, Losses.Pipe(Flow, 10_000, 0, Bore, isHose: false).Loss, expected * 0.08);
        Assert.Equal(-Losses.Pipe(Flow, 10_000, 1, Bore, false).Loss, Losses.Pipe(-Flow, 10_000, 1, Bore, false).Loss);
    }

    [Fact]
    public void The_pump_works_where_its_curve_meets_the_losses()
    {
        RoomPlan plan = Circuit(kv: 10);
        PlanFlow flow = Flow(plan);
        PumpPoint point = Assert.Single(flow.Pumps);

        double losses = flow.Runs.Sum(r => r.Loss) + Losses.Valve(point.Flow, 10).Loss
            + Losses.Pipe(point.Flow, 0, Losses.IntoPipe + Losses.IntoPool, Bore, false).Loss;
        Assert.Equal(point.Head, losses, 4);
        Assert.Equal(point.Head, -Losses.Pump(point.Flow, s_curve).Loss, 6);
        Assert.InRange(point.Flow, 5, 10);
        Assert.Null(point.FlowBeforeBackwash);
        Assert.Equal([true, false], flow.Runs.Select(r => r.IsSuction));
    }

    [Fact]
    public void A_closed_valve_and_a_check_valve_against_the_water_stop_the_flow()
    {
        Assert.Empty(Flow(Circuit(null, new InlinePart(PlanParts.BallValve, 0, 1750, IsClosed: true))).Pumps);
        Assert.Empty(Flow(Circuit(null, new InlinePart("AK0810.000.050", 0, 1750, Reversed: true))).Pumps);
        Assert.Single(Flow(Circuit(null, new InlinePart(PlanParts.BallValve, 0, 1750))).Pumps);
        double open = Flow(Circuit()).Pumps[0].Flow;
        double checkedFlow = Flow(Circuit(null, new InlinePart("AK0810.000.050", 0, 1750))).Pumps[0].Flow;
        Assert.InRange(checkedFlow, 1, open - 0.01);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_water_is_lost_in_the_examples(bool withPool)
    {
        RoomPlan plan = withPool ? PlanTemplates.ExampleWithPool() : PlanTemplates.Example();
        PlanFlow flow = Flow(plan);
        PumpPoint point = Assert.Single(flow.Pumps);

        Assert.Equal(point.Flow, Taken(flow, plan, DeviceFunction.Source), 5);
        Assert.Equal(point.Flow, Taken(flow, plan, DeviceFunction.Return), 5);
        Assert.All(flow.Devices.Where(d => plan.FindDevice(d.Device)!.Function is DeviceFunction.Source or DeviceFunction.Return), d => Assert.True(d.Flow > 0.5));
        Assert.True(point.FlowBeforeBackwash < point.Flow);
        Assert.False(point.IsBeyondCurve);
        Assert.All(plan.Routes, r => Assert.Contains(flow.Runs, run => run.Route == r.Id));
    }

    [Fact]
    public void Two_equal_ways_share_the_water()
    {
        var network = new FlowNetwork();
        int middle = network.AddNode();
        network.AddLink(FlowNetwork.Pool, middle, q => Losses.Pump(q, s_curve));
        network.AddLink(middle, FlowNetwork.Pool, q => Losses.Valve(q, 5));
        network.AddLink(middle, FlowNetwork.Pool, q => Losses.Valve(q, 5));
        network.AddLink(middle, FlowNetwork.Pool, q => Losses.Valve(q, 10));

        double[] flows = network.Solve()!;

        Assert.Equal(flows[1], flows[2], 5);
        Assert.Equal(flows[1] * 2, flows[3], 5);
        Assert.Equal(flows[0], flows[1] + flows[2] + flows[3], 5);
    }

    [Fact]
    public void Hints_name_too_fast_water_and_the_limits_of_devices()
    {
        RoomPlan plan = Circuit();
        Assert.DoesNotContain(Check(plan, new FlowSettings(10, 10)).Problems, p => p.Route is not null);
        Assert.Equal([1, 2], Check(plan, new FlowSettings(0.5, 0.5)).Problems.Where(p => p.Route is not null).Select(p => p.Route!.Value));

        Device target = plan.FindDevice(3)!;
        RoomPlan limited = PlanEditor.Update(plan, target with { Hydraulics = target.Hydraulics! with { MostFlow = 1 } });
        Assert.Contains(Check(limited, new FlowSettings(10, 10)).Problems, p => p.Device == 3);
        limited = PlanEditor.Update(plan, target with { Hydraulics = target.Hydraulics! with { LeastFlow = 100 } });
        Assert.Contains(Check(limited, new FlowSettings(10, 10)).Problems, p => p.Device == 3);
    }

    [Fact]
    public void A_curve_has_rising_flow_and_falling_head()
    {
        Assert.True(PlanFile.IsCurve(s_curve));
        Assert.False(PlanFile.IsCurve([new(0, 10)]));
        Assert.False(PlanFile.IsCurve([new(1, 10), new(2, 5)]));
        Assert.False(PlanFile.IsCurve([new(0, 10), new(2, 11)]));
    }

    private static PlanCheck Check(RoomPlan plan, FlowSettings settings) => PlanCheck.Create(plan, PlanModel.Create(plan, s_library), s_library, settings);
}
