using AnWaPipe.Core.Automation;
using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

public sealed class AutomationTests
{
    private static readonly PartLibrary s_library = TestParts.Library;
    private static readonly AutoStrategy s_strategy = new(new RouteStyle());

    public static TheoryData<bool, bool> Options => new() { { false, false }, { false, true }, { true, false }, { true, true } };

    [Theory]
    [MemberData(nameof(Options))]
    public void LaysTheWholeCircuitWithoutProblems(bool pool, bool bypass)
    {
        RoomPlan plan = pool ? PlanTemplates.ExampleWithPool() : PlanTemplates.Example();
        AutoResult result = AutoPlanner.Create(plan, s_library, new AutoOptions(Bypass: bypass), s_strategy);

        Assert.Empty(result.Missing);
        AssertClean(result.Plan);
        Assert.Equal(plan.Devices, result.Plan.Devices);
        Assert.All(result.Plan.Devices.SelectMany(d => Enumerable.Range(0, d.Ports.Count).Select(p => (d, p))).Where(x => x.d.Function is not (DeviceFunction.None or DeviceFunction.Passage) && x.d.Ports[x.p].Flow is not PortFlow.None), x => Assert.True(PlanEditor.IsConnected(result.Plan, x.d.Id, x.p)));
    }

    /// <summary>With the devices at random places every pipe finds its way.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(6)]
    [InlineData(17)]
    [InlineData(105)]
    [InlineData(118)]
    [InlineData(142)]
    public void FindsAWayBetweenDevicesAtRandomPlaces(int seed)
    {
        AutoResult result = AutoPlanner.Create(Shuffled(seed), s_library, new AutoOptions(), s_strategy);

        Assert.Empty(result.Missing);
        var model = PlanModel.Create(result.Plan, s_library);
        Assert.DoesNotContain(model.Problems, p => p.IsError);
        Assert.Single(PlanCheck.Create(result.Plan, model, s_library, new()).Flow.Pumps, p => p.Flow > 3);
    }

    [Fact]
    public void LeavesTheWayThroughTheDoorFree()
    {
        RoomPlan plan = AutoPlanner.Create(PlanTemplates.ExampleWithPool(), s_library, new AutoOptions(), s_strategy).Plan;
        (Vec3 low, Vec3 high) = plan.Room.Openings.Single().Corners(plan.Room);
        var way = new Box3(low, high + new Vec3(0, 700, 0));

        Assert.All(plan.Routes, r => Assert.All(Enumerable.Range(0, r.SectionCount), s => Assert.False(Box3.Around(r.Points[s], r.Points[s + 1], 25).Intersects(way))));
    }

    [Fact]
    public void KeepsExistingPipesOnRequest()
    {
        RoomPlan plan = AutoPlanner.Create(PlanTemplates.Example(), s_library, new AutoOptions(ShutOffs: false), s_strategy).Plan;
        PipeRoute removed = plan.Routes.Last(r => !plan.Routes.Any(o => o.Start is BranchEnd s && s.Route == r.Id || o.End is BranchEnd e && e.Route == r.Id));
        RoomPlan open = PlanEditor.RemoveRoute(plan, removed.Id);

        AutoResult result = AutoPlanner.Create(open, s_library, new AutoOptions(KeepRoutes: true, ShutOffs: false), s_strategy);

        Assert.Empty(result.Missing);
        Assert.Equal(plan.Routes.Count, result.Plan.Routes.Count);
        Assert.All(open.Routes, r => Assert.Equal(r.Points, result.Plan.FindRoute(r.Id)!.Points));

        // A complete plan stays as it is.
        Assert.Equal(result.Plan.Routes, AutoPlanner.Create(result.Plan, s_library, new AutoOptions(KeepRoutes: true, ShutOffs: false), s_strategy).Plan.Routes);
    }

    [Fact]
    public void ExplainsWhatACircuitNeeds()
    {
        Assert.Throws<PlanException>(() => AutoPlanner.Create(PlanTemplates.Empty(), s_library, new(), s_strategy));

        RoomPlan pool = PlanTemplates.ExampleWithPool() with { Routes = [] };
        pool = pool.Devices.Where(d => d.Function == DeviceFunction.Passage).Skip(1).Aggregate(pool, (p, d) => PlanEditor.RemoveDevice(p, d.Id));
        Assert.Throws<PlanException>(() => AutoPlanner.Create(pool, s_library, new(), s_strategy));
    }

    [Fact]
    public void PicksTheBestVariants()
    {
        static PlanVariant Variant(decimal price, int joints, double flow, int errors = 0) =>
            new(PlanTemplates.Empty(), new PlanFigures(price, joints, 10, flow, 7, errors, 0), [], []);

        PlanVariant cheap = Variant(100, 60, 7);
        PlanVariant few = Variant(105, 40, 7.1);
        PlanVariant fast = Variant(150, 70, 8);
        PlanVariant wrong = Variant(50, 10, 9, errors: 1);
        IReadOnlyList<PlanVariant> chosen = PlanVariants.Choose([cheap, few, fast, wrong]);

        Assert.Equal([[VariantMerit.Balanced, VariantMerit.FewestJoints], [VariantMerit.Cheapest], [VariantMerit.MostFlow]], chosen.Select(v => v.Merits));
        Assert.Equal([105, 100, 150], chosen.Select(v => v.Figures.Price));
        Assert.Contains("Klebestellen", chosen[0].Figures.ToText(), StringComparison.Ordinal);
        Assert.Contains("-5", PlanVariants.Reason(chosen[1], chosen[0]), StringComparison.Ordinal);
    }

    [Fact]
    public void CreatesTheSameVariantsEveryTime()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();
        PlanFigures[] Run() => [.. PlanVariants.Create(plan, s_library, new(), new(), new(), new(), cancellation: TestContext.Current.CancellationToken).Select(v => v.Figures)];

        PlanFigures[] first = Run();
        Assert.All(first, f => Assert.Equal(0, f.Errors + f.Hints));
        Assert.Equal(first, Run());
    }

    private static void AssertClean(RoomPlan plan)
    {
        var model = PlanModel.Create(plan, s_library);
        Assert.Empty(model.Problems.Concat(PlanCheck.Create(plan, model, s_library, new()).Problems).Select(p => p.Message));
        Assert.Equal(PlanFile.Write(plan), PlanFile.Write(PlanFile.Read(PlanFile.Write(plan))));
    }

    /// <summary>The devices of the example room at random places that do not touch each other.</summary>
    private static RoomPlan Shuffled(int seed)
    {
        var random = new Random(seed);
        RoomPlan plan = PlanTemplates.Example() with { Routes = [], Room = new Room(3500, 2500, 2200, [new Opening(Wall.Front, 2500, 800, 0, 2000)]) };
        foreach (Device device in plan.Devices.Where(d => d.Function is not (DeviceFunction.Source or DeviceFunction.Return)).ToList())
        {
            for (int i = 0; i < 1000; i++)
            {
                Device moved = device with { Turns = random.Next(4), Position = new(random.Next(3500), random.Next(2500), device.Position.Z) };
                Box3 space = Box3.Around(moved.Bounds.Min, moved.Bounds.Max, 150);
                (Vec3 doorLow, Vec3 doorHigh) = plan.Room.Openings[0].Corners(plan.Room);
                bool inside = !space.Intersects(new Box3(doorLow, doorHigh + new Vec3(0, 700, 0))) && moved.Bounds.Min.X > 50 && moved.Bounds.Min.Y > 50 && moved.Bounds.Max.X < 3450 && moved.Bounds.Max.Y < 2450 && Enumerable.Range(0, 2).Select(p => moved.PortPoint(p) + (moved.PortDirection(p) * 200)).All(p => plan.Room.Bounds.Contains(Box3.Around(p, p)));
                IEnumerable<Box3> spaces = PlanCheck.Spaces(moved);
                if (inside && !plan.Devices.Any(d => d.Id != device.Id && (d.Bounds.Intersects(space) || spaces.Any(s => s.Intersects(d.Bounds)) || PlanCheck.Spaces(d).Any(s => s.Intersects(moved.Bounds))))
                    && spaces.All(s => plan.Room.Bounds.Contains(s)))
                {
                    plan = PlanEditor.Update(plan, moved);
                    break;
                }
            }
        }

        return plan;
    }
}
