using AnWaPipe.Core.Drawings;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.SolidCraft;

namespace AnWaPipe.Core.Tests;

public sealed class PoolSideTests
{
    private const double Radius = HoseRun.UsualRadius;

    private static readonly PartLibrary s_library = TestParts.Library;

    /// <summary>A run with a fixed course between the ports of two small devices.</summary>
    private static RoomPlan Run(HoseRun? hose, PortType start, params Vec3[] points)
    {
        RoomPlan plan = new("Test", new Room(9000, 9000, 5000, []), [], []);
        plan = PlanEditor.Add(PlanEditor.Add(plan, Stub(points[0], points[1], start)), Stub(points[^1], points[^2], PortType.Socket));
        return plan with { Routes = [new PipeRoute(1, "Run", new PortEnd(1, 0), new PortEnd(2, 0), points, [], Hose: hose)] };

        static Device Stub(Vec3 port, Vec3 towards, PortType type)
        {
            Vec3 direction = (towards - port).Normalized();
            return new Device(
                0, "Stub", DeviceShape.Box, new Vec3(10, 10, 10), port - new Vec3(0, 0, 5) - (direction * 5), 0,
                [new Port("P", new Vec3(0, 0, 5) + (direction * 5), direction, type)]);
        }
    }

    private static RoomPlan Offset(double height) =>
        Run(null, PortType.Socket, new(1000, 1000, 1000), new(2000, 1000, 1000), new(2000, 1000, 1000 + height), new(3000, 1000, 1000 + height));

    private static PlanModel Model(RoomPlan plan) => PlanModel.Create(plan, s_library);

    private static string[] Errors(RoomPlan plan) => [.. Model(plan).Problems.Where(p => p.IsError).Select(p => p.Message)];

    /// <summary>Every pipe and hose begins and ends at a stop of its fittings, in the direction of the socket or clamp.</summary>
    private static void AssertJoined(PlanModel model)
    {
        foreach (PlacedPipe pipe in model.Pipes.Select(p => p.Pipe))
        {
            AssertAtStop(pipe.StartFitting, pipe.Placement.Origin, pipe.Placement.XAxis);
            AssertAtStop(pipe.EndFitting, pipe.End, -pipe.EndDirection);
            Assert.Equal(pipe.Length.Cut, pipe.Course.Sum(c => c.Length), 6);
        }

        void AssertAtStop(int fitting, Vec3 point, Vec3 outwards)
        {
            if (fitting >= 0)
            {
                PlacedFitting placed = model.Fittings[fitting].Fitting;
                Assert.Contains(
                    Enumerable.Range(0, placed.Fitting.Connections.Count),
                    i => placed.Fitting.Connections[i].Type is ConnectionType.Socket or ConnectionType.Clamp
                        && (placed.StopPoint(i) - point).Length < 1e-6 && (placed.Direction(i) - outwards).Length < 1e-6);
            }
        }
    }

    [Fact]
    public void Two_45_degree_elbows_replace_a_corner()
    {
        RoomPlan plan = PlanEditor.SetBevel(Offset(1000), 1, 1, 200);

        PlanModel model = Model(plan);

        Assert.DoesNotContain(model.Problems, p => p.IsError);
        Assert.Equal(2, model.Fittings.Count(f => f.Fitting.Fitting.Id == PlanParts.Elbow45));
        Assert.Single(model.Fittings, f => f.Fitting.Fitting.Id == PlanParts.Elbow);
        AssertJoined(model);

        // The diagonal is as long as the square of 200 mm, less the stops of 11.5 mm in both elbows.
        double[] cuts = [.. model.Pipes.Select(p => Math.Round(p.Pipe.Length.Cut, 3))];
        Assert.Equal([1000 + 31 - 200 - 11.5, Math.Round((200 * Math.Sqrt(2)) - 23, 3), 1000 - 200 - 11.5 - 27, 1000 + 31 - 27], cuts);
    }

    [Fact]
    public void A_small_offset_needs_one_diagonal_only()
    {
        // 90° elbows need 116 mm between their axes.
        RoomPlan plan = Offset(80);
        Assert.NotEmpty(Errors(plan));
        Assert.True(PlanEditor.IsOffset(plan.Routes[0], 1));

        plan = PlanEditor.OffsetDiagonally(plan, 1, 1);

        PlanModel model = Model(plan);
        Assert.Empty(Errors(plan));
        Assert.Equal(3, model.Pipes.Count);
        Assert.All(model.Fittings, f => Assert.Equal(PlanParts.Elbow45, f.Fitting.Fitting.Id));
        Assert.Equal((80 * Math.Sqrt(2)) - 23, model.Pipes[1].Pipe.Length.Cut, 6);
        AssertJoined(model);
    }

    [Fact]
    public void Elbows_that_do_not_fit_are_reported()
    {
        Assert.NotEmpty(Errors(PlanEditor.SetBevel(Offset(1000), 1, 1, 1200)));

        // The diagonal is too short for two elbows.
        Assert.NotEmpty(Errors(PlanEditor.SetBevel(Offset(1000), 1, 1, 50)));
        Assert.Empty(Errors(PlanEditor.SetBevel(Offset(1000), 1, 1, 61)));

        // Two diagonals in different planes would need an elbow of 60°.
        RoomPlan corner = Run(null, PortType.Socket, new(1000, 1000, 1000), new(2000, 1000, 1000), new(2000, 1000, 1400), new(2000, 2000, 1400));
        corner = PlanEditor.SetBevel(PlanEditor.SetBevel(corner, 1, 1, 200), 1, 2, 200);
        Assert.NotEmpty(Errors(corner));
    }

    [Fact]
    public void Elbows_stay_at_their_corner_when_a_detour_is_added()
    {
        RoomPlan plan = PlanEditor.SetBevel(Offset(1000), 1, 2, 150);

        plan = PlanEditor.AddDetour(plan, 1, 0, 1, 200);

        Bevel bevel = Assert.Single(plan.Routes[0].Bevels!);
        Assert.Equal(new Vec3(2000, 1000, 2000), plan.Routes[0].Points[bevel.Corner]);
    }

    [Fact]
    public void A_diagonal_counts_in_both_directions_of_the_deviations()
    {
        RoomPlan plan = PlanEditor.SetBevel(Offset(1000), 1, 1, 200);
        PlanModel model = Model(plan);

        ToleranceChain[] chains = [.. ToleranceChain.Create(model, plan, new CuttingSettings())];

        Assert.Equal([0, 2], chains.Select(c => c.Axis));
        Assert.All(chains, c => Assert.Contains(1, c.Pipes));
        Assert.DoesNotContain(chains, c => c.FitPipe == 1);
    }

    [Fact]
    public void A_hose_bends_around_the_corner()
    {
        PlanModel model = Model(Run(new HoseRun(), PortType.Socket, new(1000, 1000, 1000), new(2000, 1000, 1000), new(2000, 2000, 1000)));

        Assert.DoesNotContain(model.Problems, p => p.IsError);
        Assert.Empty(model.Fittings);
        PlacedPipe hose = Assert.Single(model.Pipes).Pipe;
        Assert.Equal(PlanParts.Hose, hose.Pipe.Id);
        Assert.Equal((2 * (1000 - Radius + 31)) + (Radius * Math.PI / 2), hose.Length.Cut, 6);
        Assert.Equal(0, (hose.End - new Vec3(2000, 2031, 1000)).Length, 6);
        AssertJoined(model);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(300)]
    [InlineData(499)]
    [InlineData(500)]
    [InlineData(800)]
    public void A_hose_follows_an_offset_of_any_size(double offset)
    {
        PlanModel model = Model(Run(new HoseRun(), PortType.Socket, new(1000, 1000, 1000), new(2000, 1000, 1000), new(2000, 1000, 1000 + offset), new(3000, 1000, 1000 + offset)));

        Assert.DoesNotContain(model.Problems, p => p.IsError);
        PlacedPipe hose = Assert.Single(model.Pipes).Pipe;
        Assert.Equal(0, (hose.End - new Vec3(3031, 1000, 1000 + offset)).Length, 6);
        Assert.Equal(0, (hose.EndDirection - Vec3.UnitX).Length, 6);

        // The pieces follow each other without a gap or a kink, and no bend is tighter than allowed.
        foreach ((CurvePiece piece, CurvePiece next) in hose.Course.Zip(hose.Course.Skip(1)))
        {
            Assert.Equal(0, (piece.End - next.Start).Length, 6);
            Assert.Equal(0, (piece.At(piece.Length).Direction - next.Direction).Length, 6);
        }

        Assert.All(hose.Course, c => Assert.True(c.Radius >= Radius - 1e-6));
    }

    [Fact]
    public void A_hose_that_would_kink_is_reported()
    {
        Vec3[] short_ = [new(1000, 1000, 1000), new(1200, 1000, 1000), new(1200, 2000, 1000)];
        Assert.Contains("50 mm", Assert.Single(Errors(Run(new HoseRun(), PortType.Socket, short_))));

        Vec3[] wide = [new(1000, 1000, 1000), new(2000, 1000, 1000), new(2000, 2000, 1000)];
        Assert.Contains("215 mm", Assert.Single(Errors(Run(new HoseRun(200), PortType.Socket, wide))));
        Assert.Empty(Errors(Run(new HoseRun(215), PortType.Socket, wide)));
    }

    [Fact]
    public void Clamps_hold_the_hose_at_threads_and_sockets()
    {
        Vec3[] points = [new(1000, 1000, 1000), new(3000, 1000, 1000)];
        RoomPlan plan = Run(new HoseRun(ClampStart: true, ClampEnd: true), PortType.Thread112, points);

        PlanModel model = Model(plan);

        Assert.Empty(Errors(plan));
        AssertJoined(model);
        Assert.Equal([PlanParts.ClampThread112, PlanParts.ClampSocket], model.Fittings.Select(f => f.Fitting.Fitting.Id));

        // Only the socket needs a short pipe: 31 mm in the device, 20 mm free, 30 mm in the clamp.
        Assert.Equal([31 + 20 + 30.0], model.Pipes.Where(p => !p.Pipe.IsHose).Select(p => p.Pipe.Length.Cut));
        PurchasePlan purchase = PurchasePlan.Create(plan, model, s_library, new CuttingSettings(), new PurchaseOptions());
        Assert.DoesNotContain(purchase.Rows, r => r.Part?.Id == "AZ0HTC.GEL");
    }

    [Fact]
    public void A_glued_hose_needs_its_own_cement_and_a_roll()
    {
        RoomPlan plan = Run(new HoseRun(), PortType.Socket, new(1000, 1000, 1000), new(5000, 1000, 1000));

        PurchasePlan purchase = PurchasePlan.Create(plan, Model(plan), s_library, new CuttingSettings(), new PurchaseOptions());

        Assert.Equal(["SC0301.050.005", "AZ0HTC.GEL.025", "AZ0HTC.REI.025"], purchase.Rows.Select(r => r.Article.Number));
        CutPiece piece = Assert.Single(purchase.Pieces);
        Assert.Equal(piece.Length + PlanModel.HoseReserve, piece.StockLength);
        Assert.Empty(purchase.Chains);
    }

    [Fact]
    public void Built_in_parts_follow_the_pool()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();
        int skimmer = plan.Devices[0].Id;
        Vec3 before = plan.FindDevice(skimmer)!.Position;

        plan = PlanEditor.SetPool(plan, plan.Pool! with { Position = plan.Pool.Position - new Vec3(500, 0, 100) });

        Assert.Equal(before - new Vec3(500, 0, 100), plan.FindDevice(skimmer)!.Position);
        Assert.Empty(Errors(plan));
        PipeRoute route = plan.Routes.First(r => r.Start is PortEnd p && p.Device == skimmer);
        Assert.Equal(plan.FindDevice(skimmer)!.PortPoint(0), route.Points[0]);

        // A wider pool takes the parts of its right wall along.
        plan = PlanEditor.SetPool(plan, plan.Pool! with { Length = plan.Pool.Length + 200 });
        Assert.Equal(before - new Vec3(300, 0, 100), plan.FindDevice(skimmer)!.Position);

        plan = PlanEditor.SetPool(plan, null);
        Assert.DoesNotContain(plan.Devices, d => d.Mount is { OnPool: true });

        // The passages stay in their wall, which is no problem.
        Assert.Empty(Model(plan).Problems);
    }

    [Fact]
    public void Passages_are_as_long_as_the_wall_is_thick()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();

        plan = PlanEditor.SetRoom(plan, plan.Room with { WallThickness = 115 });

        Device passage = plan.Devices.First(d => d.Mount is { OnPool: false });
        Assert.Equal([0, -115], passage.Ports.Select((_, i) => passage.PortPoint(i).X));
        Assert.Empty(Errors(plan));
    }

    [Fact]
    public void Devices_in_a_wall_only_move_along_it()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();
        Device skimmer = plan.Devices[0];

        plan = PlanEditor.MoveDevice(plan, skimmer.Id, skimmer.Position + new Vec3(900, -200, 0));

        Assert.Equal(skimmer.Position - new Vec3(0, 200, 0), plan.FindDevice(skimmer.Id)!.Position);
    }

    [Fact]
    public void Every_device_for_the_pool_can_be_placed_twice()
    {
        RoomPlan plan = PlanTemplates.Empty();
        plan = PlanEditor.SetPool(plan, PlanTemplates.PoolBeside(plan.Room));
        foreach (Device device in PlanTemplates.PoolDevices().Concat(PlanTemplates.PoolDevices()))
        {
            plan = PlanEditor.Place(plan, device);
        }

        Assert.Empty(Model(plan).Problems);
        Assert.Equal(10, plan.Devices.Select(d => d.Name).Distinct().Count());
    }

    [Fact]
    public void The_example_with_pool_has_no_problems()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();
        PlanModel model = Model(plan);

        Assert.Empty(model.Problems);
        AssertJoined(model);
        Assert.Equal(4, model.Fittings.Count(f => f.Fitting.Fitting.Id == PlanParts.Elbow45));
        Assert.Equal(5, plan.Routes.Count(r => r.Hose is not null));
    }

    [Fact]
    public void A_single_floor_drain_is_pointed_out()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();
        Device second = plan.Devices.Last(d => d.Mount is { Side: MountSide.Floor });

        PlanProblem problem = Assert.Single(Model(PlanEditor.RemoveDevice(plan, second.Id)).Problems);

        Assert.False(problem.IsError);
    }

    [Fact]
    public void A_pipe_through_a_wall_or_the_pool_is_pointed_out()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();
        PipeRoute route = plan.Routes[0];
        RoomPlan through = plan with { Routes = [route with { Points = [new(-3000, 1000, 100), new(500, 1000, 100)] }] };

        Assert.Equal(1, Model(through).Problems.Count(p => p.Route == route.Id && !p.IsError));
        Assert.Contains(plan.Routes[0].Course(), l => l.Section == 1);
    }

    [Fact]
    public void Plans_with_a_pool_survive_saving_and_loading()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();

        string json = PlanFile.Write(plan);

        Assert.Equal(json, PlanFile.Write(PlanFile.Read(json)));
        Assert.Equal(Model(plan).Pipes.Sum(p => p.Pipe.Length.Cut), Model(PlanFile.Read(json)).Pipes.Sum(p => p.Pipe.Length.Cut), 6);

        // Older versions can still read a plan without the new parts, but must not lose them silently.
        Assert.Contains("\"version\": 3", json);
        Assert.Contains("\"version\": 2", PlanFile.Write(WithoutFunctions(plan)));
        Assert.Contains("\"version\": 1", PlanFile.Write(WithoutFunctions(PlanTemplates.Example())));
        Assert.Throws<PlanException>(() => PlanFile.Read(json.Replace("\"bendRadius\": 250", "\"bendRadius\": -1")));
        Assert.Throws<PlanException>(() => PlanFile.Read(json.Replace("\"setback\": 100", "\"setback\": 0")));

        static RoomPlan WithoutFunctions(RoomPlan plan) => plan with
        {
            Devices = [.. plan.Devices.Select(d => d with
            {
                Hydraulics = null, Space = null, Ports = [.. d.Ports.Select(p => p with { Flow = PortFlow.None, HasUnion = false })]
            })]
        };
    }

    [Fact]
    public void The_pool_gets_its_own_sheets()
    {
        DrawingSet set = DrawingTests.Drawings(PlanTemplates.ExampleWithPool());

        Assert.Equal(9, set.Rooms.Count);
        int pool = set.Bodies.ToList().FindIndex(b => b.Kind == BodyKind.Pool);
        Assert.All(set.Rooms.Take(5), s => Assert.Contains(pool, s.Hidden));
        Assert.All(set.Rooms.Skip(5), s => Assert.DoesNotContain(pool, s.Hidden));
        Assert.Contains(set.Rooms[6].Across, p => p.Value == -9000);
        Assert.All(PlanTemplates.ExampleWithPool().Routes, r => Assert.Contains(set.Exploded, s => s.Title.StartsWith(r.Name, StringComparison.Ordinal)));
    }

    /// <summary>A round pool, a hose with an S-bend, a valve and clamps, and a diagonal pipe that is not horizontal.</summary>
    internal static RoomPlan Unusual()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();
        plan = PlanEditor.SetPool(plan, plan.Pool! with { Shape = PoolShape.Round, Length = 5000, Width = 5000, Depth = 1200, Position = new Vec3(-7000, -1500, 1200) });
        Device inlet = plan.Devices.Last(d => d.Mount is { Side: MountSide.Front });
        plan = PlanEditor.Update(plan, inlet with { Mount = inlet.Mount! with { Side = MountSide.Left } });
        foreach (PipeRoute route in plan.Routes.Where(r => r.Hose is not null && r.End is PortEnd).ToList())
        {
            plan = PlanEditor.SetHose(plan, route.Id, route.Hose! with { ClampStart = true, ClampEnd = true });
        }

        PipeRoute longest = plan.Routes.Where(r => r.Hose is not null).MaxBy(r => Enumerable.Range(0, r.SectionCount).Max(r.Length))!;
        int section = Enumerable.Range(0, longest.SectionCount).MaxBy(longest.Length);
        int axis = longest.Axis(section);
        double place = (longest.Points[section][axis] * 0.35) + (longest.Points[section + 1][axis] * 0.65);
        return PlanEditor.AddPart(plan, longest.Id, new InlinePart("AK0950.000.050", section, place));
    }

    [Fact]
    public void An_unusual_pool_can_be_planned_and_drawn()
    {
        RoomPlan plan = Unusual();

        PlanModel model = Model(plan);

        Assert.Empty(Errors(plan));
        AssertJoined(model);
        Assert.NotEmpty(DrawingTests.Drawings(plan).Exploded);
    }

    [Fact]
    public Task ExportWritesThePool() => Export(PlanTemplates.ExampleWithPool(), "pool");

    [Fact]
    public Task ExportWritesAnUnusualPool() => Export(Unusual(), "unusual-pool");

    [Fact]
    public Task ExportWritesModules()
    {
        RoomPlan plan = PlanTemplates.Example();
        foreach (DeviceFunction function in new[] { DeviceFunction.Cell, DeviceFunction.UvLamp })
        {
            plan = PlanModules.AddBypass(plan, TestParts.Library, plan.Devices.First(d => d.Function == function).Id);
        }

        return Export(PlanModules.AddMeasuring(plan, TestParts.Library, 4), "modules");
    }

    internal static async Task Export(RoomPlan plan, string name)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ANWAPIPE_INTEGRATION") == "1", "ANWAPIPE_INTEGRATION is not set.");
        string? keep = Environment.GetEnvironmentVariable("ANWAPIPE_DRAWINGS");
        string folder = keep is { Length: > 0 } ? keep : Directory.CreateTempSubdirectory("AnWa-Pipe-Test-").FullName;
        try
        {
            ExportResult result = await new SolidCraftExporter(new SolidCraftCli(SolidCraftCli.DefaultExecutable)).ExportAsync(
                DrawingTests.Drawings(plan), Path.Combine(folder, name + ".pdf"), withModels: true, null, TestContext.Current.CancellationToken);

            Assert.True(new FileInfo(result.Drawing).Length > 10_000);
        }
        finally
        {
            if (folder != keep)
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
