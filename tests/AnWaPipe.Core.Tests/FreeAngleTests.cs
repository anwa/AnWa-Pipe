using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Drawings;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Reports;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

/// <summary>Slanted pipes, turned fittings and clips at the walls.</summary>
public sealed class FreeAngleTests
{
    private const string Clip = "AF0812.000.050";

    private static PartLibrary Library => TestParts.Library;

    private static PlanModel Model(RoomPlan plan) => PlanModel.Create(plan, Library);

    private static PlanPiece Piece(RoomPlan plan, string article) => Model(plan).Fittings.Select(PlanPieces.Of).First(p => p.Article == article);

    private static Device Stub(string name, Vec3 port, Vec3 direction) =>
        new(0, name, DeviceShape.Box, new Vec3(10, 10, 10), port - new Vec3(0, 0, 5) - (direction * 5), 0, [new Port("P", new Vec3(0, 0, 5) + (direction * 5), direction, PortType.Socket, 31)]);

    /// <summary>Two sockets that face each other, 1500 mm apart and beside each other.</summary>
    private static RoomPlan Two(double y, double z)
    {
        RoomPlan plan = new("Test", new Room(4000, 3000, 2500, []), [], []);
        plan = PlanEditor.Add(plan, Stub("Left", new Vec3(1000, 1000, 1000), Vec3.UnitX));
        return PlanEditor.Add(plan, Stub("Right", new Vec3(2500, 1000 + y, 1000 + z), -Vec3.UnitX));
    }

    private static RoomPlan Put(RoomPlan plan, ref PlanTarget target, string part, Vec3? direction = null)
    {
        (plan, _, PlanTarget? next) = PlanBuilder.Attach(plan, Library, target, new PartOffer(Library[part], direction));
        ManualBuildTests.Check(plan);
        target = next!;
        return plan;
    }

    /// <summary>A pipe to the right, an elbow upwards and a pipe behind it.</summary>
    private static RoomPlan Bent(string elbow = PlanParts.Elbow)
    {
        PlanTarget target = new PortTarget(1, 0);
        RoomPlan plan = Put(Two(500, 500), ref target, PlanParts.Pipe);
        plan = Put(plan, ref target, elbow, Vec3.UnitZ);
        return Put(plan, ref target, PlanParts.Pipe);
    }

    [Theory]
    [InlineData(PlanParts.Elbow)]
    [InlineData(PlanParts.Elbow45)]
    public void An_elbow_turns_with_everything_behind_it(string elbow)
    {
        RoomPlan start = Bent(elbow);
        foreach (RoomPlan built in new[] { start, RouteChain.Reverse(start, 1) })
        {
            double[] cuts = [.. Model(built).Pipes.Select(p => Math.Round(p.Pipe.Length.Cut, 6))];
            Assert.Equal(0, PlanBuilder.AngleOf(built, Piece(built, elbow)));
            RoomPlan plan = built;
            for (double angle = 15; angle <= 360; angle += 15)
            {
                plan = PlanBuilder.Turn(plan, Piece(plan, elbow), angle);

                ManualBuildTests.Check(plan);
                Assert.Equal(angle % 360, PlanBuilder.AngleOf(plan, Piece(plan, elbow))!.Value, 6);
                Assert.Equal(cuts, Model(plan).Pipes.Select(p => Math.Round(p.Pipe.Length.Cut, 6)));

                // Clockwise seen along the pipe to the right: from above towards the front wall.
                PlannedPipe behind = Model(plan).Pipes.Single(p => Math.Abs(p.Pipe.Placement.XAxis.X) < 0.99);
                Vec3 way = built == start ? behind.Pipe.Placement.XAxis : -behind.Pipe.Placement.XAxis;
                double across = elbow == PlanParts.Elbow ? 1 : Math.Sqrt(0.5);
                Assert.Equal(-Math.Sin(angle * Math.PI / 180) * across, way.Y, 6);
                Assert.Equal(Math.Cos(angle * Math.PI / 180) * across, way.Z, 6);
            }

            foreach ((Vec3 before, Vec3 after) in built.Routes[0].Points.Zip(plan.Routes[0].Points))
            {
                Assert.True((before - after).Length < 1e-6);
            }
        }
    }

    [Fact]
    public void A_connected_elbow_is_held_by_both_ends()
    {
        RoomPlan plan = PlanEditor.Connect(Two(500, 0), new PortTarget(1, 0), new PortTarget(2, 0));
        PlanPiece elbow = Piece(plan, PlanParts.Elbow);

        Assert.False(PlanBuilder.CanTurn(plan, elbow));
        Assert.Contains(plan.Routes[0].Name, Assert.Throws<PlanException>(() => PlanBuilder.Turn(plan, elbow, 45)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_part_in_a_pipe_and_an_open_tee_turn_without_moving_the_pipe()
    {
        PlanTarget target = new PortTarget(1, 0);
        RoomPlan plan = Put(Two(500, 500), ref target, PlanParts.Pipe);
        plan = Put(plan, ref target, PlanParts.Tee, Vec3.UnitZ);
        IReadOnlyList<Vec3> points = plan.Routes[0].Points;

        plan = PlanBuilder.Turn(plan, Piece(plan, PlanParts.Tee), 30);

        ManualBuildTests.Check(plan);
        Assert.Equal(points, plan.Routes[0].Points);
        PlanTarget branch = new TeeTarget(1, 0);
        plan = Put(plan, ref branch, PlanParts.Pipe);
        Assert.Equal(30, PlanBuilder.AngleOf(plan, Piece(plan, PlanParts.Tee))!.Value, 6);
        Assert.True(plan.Routes[1].IsSlanted(0));

        // With its branch the tee turns as well, and the branch follows.
        plan = PlanBuilder.Turn(plan, Piece(plan, PlanParts.Tee), 77.5);
        ManualBuildTests.Check(plan);
        Assert.Equal(77.5, InlinePart.AngleOf(Vec3.UnitX, plan.Routes[1].Direction(0)), 6);
    }

    [Fact]
    public void A_connected_branch_gets_a_new_course_when_its_tee_turns()
    {
        RoomPlan plan = PlanEditor.Connect(Two(0, 0), new PortTarget(1, 0), new PortTarget(2, 0));
        plan = PlanEditor.Add(plan, Stub("Above", new Vec3(2200, 2000, 2200), -Vec3.UnitZ));
        plan = PlanEditor.Connect(plan, new PipeTarget(1, 0, 1700), new PortTarget(3, 0));

        RoomPlan turned = PlanBuilder.Turn(plan, Piece(plan, PlanParts.Tee), 315);

        ManualBuildTests.Check(turned);
        Assert.True(turned.Routes[1].IsSlanted(0));
        Assert.False(turned.Routes[1].HasOpenEnd);
        Assert.Equal(new Vec3(2200, 2000, 2200), turned.Routes[1].Points[^1]);

        // The angle stays when the device at the other end moves.
        turned = PlanEditor.MoveDevice(turned, 3, turned.FindDevice(3)!.Position + new Vec3(0, 50, 30));
        ManualBuildTests.Check(turned);
        Assert.Equal(315, PlanBuilder.AngleOf(turned, Piece(turned, PlanParts.Tee))!.Value, 6);
    }

    [Fact]
    public void One_slanted_pipe_bridges_an_offset_in_two_directions()
    {
        RoomPlan plan = Two(300, 400);
        IReadOnlyList<(RoomPlan Plan, int Route)> offers = PlanBuilder.Proposals(plan, Library, new PortTarget(1, 0), new PortTarget(2, 0));
        RoomPlan[] slanted = [.. offers.Select(o => o.Plan).Where(p => p.Routes[0].SectionCount == 3)];

        Assert.All(offers, o => ManualBuildTests.Check(o.Plan));
        Assert.Equal(2, slanted.Length);
        Assert.DoesNotContain(offers[0].Plan, slanted);

        // Between two 90° elbows lie 500 mm, of which each elbow takes 27 mm up to its stop.
        RoomPlan straight = slanted.Single(p => Model(p).Fittings[0].Fitting.Fitting.Id == PlanParts.Elbow);
        Assert.Equal(500 - (2 * 27), Model(straight).Pipes[1].Pipe.Length.Cut, 6);
        RoomPlan diagonal = slanted.Single(p => p != straight);
        Assert.Equal((500 * Math.Sqrt(2)) - (2 * 11.5), Model(diagonal).Pipes[1].Pipe.Length.Cut, 6);
    }

    [Theory]
    [InlineData(PlanParts.Elbow)]
    [InlineData(PlanParts.Elbow45)]
    public void A_slanted_pipe_follows_its_devices(string elbow)
    {
        RoomPlan plan = PlanBuilder.Proposals(Two(300, 400), Library, new PortTarget(1, 0), new PortTarget(2, 0)).Select(o => o.Plan)
            .Single(p => p.Routes[0].SectionCount == 3 && Model(p).Fittings[0].Fitting.Fitting.Id == elbow);
        foreach (int device in new[] { 1, 2 })
        {
            foreach (Vec3 by in new[] { new Vec3(40, 0, 0), new Vec3(0, 60, 0), new Vec3(-20, 30, -50), new Vec3(0, 0, 90) })
            {
                RoomPlan moved = PlanEditor.MoveDevice(plan, device, plan.FindDevice(device)!.Position + by);

                ManualBuildTests.Check(moved);
                Assert.Equal(3, moved.Routes[0].SectionCount);
                Assert.Equal(moved.FindDevice(device)!.PortPoint(0), device == 1 ? moved.Routes[0].Points[0] : moved.Routes[0].Points[^1]);
            }
        }

        // The slanted section slides between its two neighbours.
        RoomPlan slid = PlanEditor.MoveSection(plan, 1, 1, 0, plan.Routes[0].Points[1].X + 50);
        ManualBuildTests.Check(slid);
        Assert.Equal(plan.Routes[0].Points[2] + new Vec3(50, 0, 0), slid.Routes[0].Points[2]);
    }

    [Fact]
    public void Parts_stay_in_a_slanted_pipe()
    {
        RoomPlan plan = PlanBuilder.Proposals(Two(500, 500), Library, new PortTarget(1, 0), new PortTarget(2, 0)).Select(o => o.Plan).First(p => p.Routes[0].SectionCount == 3);
        PipeRoute route = plan.Routes[0];
        Vec3 middle = (route.Points[1] + route.Points[2]) * 0.5;
        plan = PlanEditor.AddPart(plan, 1, new InlinePart(PlanParts.BallValve, 1, middle[route.Axis(1)]));
        ManualBuildTests.Check(plan);
        Assert.True((Model(plan).Fittings.Single(f => f.InlinePart == 0).Fitting.Placement.Origin - middle).Length < 1e-6);

        plan = PlanBuilder.MovePart(plan, Library, 1, 0, route.PointAt(1, middle[route.Axis(1)])[route.Axis(1)] + 5000);
        ManualBuildTests.Check(plan);
        Assert.Equal(0, Model(plan).Pipes.Min(p => p.Pipe.Length.Visible), 6);

        plan = PlanEditor.MoveDevice(plan, 2, plan.FindDevice(2)!.Position + new Vec3(0, 100, 80));
        ManualBuildTests.Check(plan with { Routes = [plan.Routes[0] with { Parts = [] }] });
        Vec3 valve = plan.Routes[0].PointAt(1, plan.Routes[0].Parts[0].Coordinate);
        Assert.True((valve - plan.Routes[0].Points[1]).Cross(plan.Routes[0].Direction(1)).Length < 1e-6);
    }

    [Fact]
    public void A_slanted_pipe_only_collides_where_it_is()
    {
        RoomPlan plan = PlanBuilder.Proposals(Two(500, 500), Library, new PortTarget(1, 0), new PortTarget(2, 0)).Select(o => o.Plan).First(p => p.Routes[0].SectionCount == 3);
        Vec3 middle = (plan.Routes[0].Points[1] + plan.Routes[0].Points[2]) * 0.5;
        Assert.Empty(Problems(Beside(new Vec3(0, 150, -150))));

        // The nearest edge of the box is 40 mm behind the axis of the pipe.
        PlanProblem hit = Assert.Single(Problems(Beside(new Vec3(0, 0, 0))), p => p.Section == 1 && p.Message.Contains("Box", StringComparison.Ordinal));
        Assert.Contains("mm", hit.Message, StringComparison.Ordinal);

        RoomPlan Beside(Vec3 by) => PlanEditor.Add(plan, new Device(0, "Box", DeviceShape.Box, new Vec3(100, 100, 100), middle + by - new Vec3(0, 0, 50), 0, []));

        static PlanProblem[] Problems(RoomPlan plan) => [.. Model(plan).Problems, .. PlanCheck.Create(plan, Model(plan), Library, new FlowSettings()).Problems.Where(p => p.Message.Contains("Box", StringComparison.Ordinal))];
    }

    [Fact]
    public void A_clip_pulls_its_pipe_to_the_wall()
    {
        // A pipe between two elbows can move to the back wall.
        RoomPlan plan = PlanEditor.Connect(Two(0, 0), new PortTarget(1, 0), new PortTarget(2, 0));
        plan = PlanEditor.AddDetour(plan, 1, 0, 1, 1500);
        plan = PlanEditor.AddPart(plan, 1, new InlinePart(Clip, 2, 1750));
        (Surface nearest, double distance) = PlanBuilder.SurfacesFor(plan, Library, 1, 0)[0];
        Assert.Equal((Surface.Back, 500 - 44.5), (nearest, distance));

        ClipOffer offer = Assert.Single(PlanBuilder.ClipOffers(plan, Library, 1, 0, Surface.Back));

        Assert.Empty(offer.Devices);
        ManualBuildTests.Check(offer.Plan);
        Assert.Equal(3000 - 44.5, offer.Plan.Routes[0].Points[2].Y, 6);
        PlacedFitting clip = Model(offer.Plan).Fittings.Single(f => f.InlinePart == 0).Fitting;
        Assert.Equal(3000, clip.Placement.Point(new Vec3(0, 0, -44.5)).Y, 6);
        Assert.DoesNotContain(Model(offer.Plan).Problems, p => p.Section == 2);

        // The plan says how far the pipe is away after it was moved.
        RoomPlan moved = PlanEditor.MoveSection(offer.Plan, 1, 2, 1, 2900);
        Assert.Contains("56 mm", Assert.Single(Model(moved).Problems, p => p.Section == 2).Message, StringComparison.Ordinal);
        Assert.Contains(PlanBuilder.ClipOffers(moved, Library, 1, 0, Surface.Back), o => Math.Abs(o.Plan.Routes[0].Points[2].Y - 2955.5) < 1e-6);
        Assert.Null(PlanBuilder.Loosen(offer.Plan, 1, 0).Routes[0].Parts[0].FixedTo);
    }

    [Fact]
    public void The_user_chooses_the_device_that_moves_for_a_clip()
    {
        // The first section is held by the left device, the last one by the right device.
        RoomPlan plan = PlanEditor.Connect(Two(500, 0), new PortTarget(1, 0), new PortTarget(2, 0));
        plan = PlanEditor.AddPart(plan, 1, new InlinePart(Clip, 0, 1300));
        ClipOffer offer = Assert.Single(PlanBuilder.ClipOffers(plan, Library, 1, 0, Surface.Front));
        Assert.Equal([1], offer.Devices);
        Assert.Equal(-955.5, offer.Movement.Y, 6);
        Assert.Equal(44.5, offer.Plan.FindDevice(1)!.PortPoint(0).Y, 6);
        ManualBuildTests.Check(offer.Plan);

        // A straight pipe needs both devices, or an offset; the plan itself never changes.
        plan = PlanEditor.Connect(Two(0, 0), new PortTarget(1, 0), new PortTarget(2, 0));
        plan = PlanEditor.AddPart(plan, 1, new InlinePart(Clip, 0, 1750));
        IReadOnlyList<ClipOffer> both = PlanBuilder.ClipOffers(plan, Library, 1, 0, Surface.Floor);
        Assert.All(both, o => Assert.NotEmpty(o.Devices));
        Assert.All(both, o => ManualBuildTests.Check(o.Plan));
        Assert.Contains(both, o => o.Plan.Routes[0].Points[0].Z == 44.5);
        Assert.Throws<PlanException>(() => PlanBuilder.ClipOffers(plan, Library, 1, 0, Surface.Left));
    }

    [Fact]
    public void A_clip_can_hold_a_slanted_pipe()
    {
        // The pipe rises along the back wall.
        RoomPlan plan = Bent(PlanParts.Elbow45);
        plan = PlanEditor.AddPart(plan, 1, new InlinePart(Clip, 1, plan.Routes[0].Points[1].X + 200));
        Assert.Equal([Surface.Front, Surface.Back], PlanBuilder.SurfacesFor(plan, Library, 1, 0).Select(s => s.Surface));
        ClipOffer offer = PlanBuilder.ClipOffers(plan, Library, 1, 0, Surface.Front)[0];
        ManualBuildTests.Check(offer.Plan);
        Assert.True(Model(offer.Plan).Fittings.Single(f => f.InlinePart == 0).Fitting.Placement.ZAxis == Vec3.UnitY);
    }

    /// <summary>A pump and a filter whose pressure pipe leads aslant, with a valve in it and clips at the wall.</summary>
    private static RoomPlan Slanted()
    {
        RoomPlan plan = PlanBuilder.Proposals(Two(500, 700), Library, new PortTarget(1, 0), new PortTarget(2, 0)).Select(o => o.Plan)
            .Single(p => p.Routes[0].SectionCount == 3 && Model(p).Fittings[0].Fitting.Fitting.Id == PlanParts.Elbow);
        PipeRoute route = plan.Routes[0];
        plan = PlanEditor.AddPart(plan, 1, new InlinePart(PlanParts.BallValve, 1, ((route.Points[1] + route.Points[2]) * 0.5)[route.Axis(1)]));

        plan = PlanEditor.Add(plan, Stub("Riser", new Vec3(3000, 500, 200), Vec3.UnitZ));
        PlanTarget target = new PortTarget(3, 0);
        plan = Put(plan, ref target, PlanParts.Pipe);
        plan = Put(plan, ref target, PlanParts.Elbow45, Vec3.UnitX);
        plan = Put(plan, ref target, PlanParts.Pipe);
        PipeRoute riser = plan.Routes[1];
        plan = PlanEditor.AddPart(plan, riser.Id, new InlinePart(Clip, 1, ((riser.Points[1] + riser.Points[2]) * 0.5)[riser.Axis(1)]));
        ClipOffer offer = PlanBuilder.ClipOffers(plan, Library, riser.Id, 0, Surface.Front)[0];
        Assert.Equal([3], offer.Devices);
        return offer.Plan;
    }

    [Fact]
    public void Lists_and_drawings_name_what_a_slanted_pipe_needs()
    {
        RoomPlan plan = Slanted();
        var model = Model(plan);
        Assert.DoesNotContain(model.Problems, p => p.IsError);
        var purchase = PurchasePlan.Create(plan, model, Library, new CuttingSettings(), new PurchaseOptions());
        Report report = PlanReport.Create(plan, model, purchase, PlanCheck.Create(plan, model, Library, new FlowSettings()));

        ReportTable table = report.Tables.Single(t => t.Title == L.T("Slanted pipes"));
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal([2, 0.0, 500.0, 700.0, Math.Round(Math.Sqrt(740000), 1), 54.5, Math.Round(360 - (Math.Atan2(500, 700) * 180 / Math.PI), 1)], table.Rows[0].Cells.Skip(1));

        // A plan without slanted pipes has no such list.
        plan = PlanTemplates.Example();
        model = Model(plan);
        purchase = PurchasePlan.Create(plan, model, Library, new CuttingSettings(), new PurchaseOptions());
        report = PlanReport.Create(plan, model, purchase, PlanCheck.Create(plan, model, Library, new FlowSettings()));
        Assert.DoesNotContain(report.Tables, t => t.Title == L.T("Slanted pipes"));

        DrawingSet drawings = DrawingTests.Drawings(Slanted());
        Assert.NotEmpty(drawings.Exploded);
    }

    [Fact]
    public Task ExportWritesSlantedPipes() => PoolSideTests.Export(Slanted(), "slanted");

    [Fact]
    public void Only_new_functions_need_the_new_format()
    {
        Assert.Contains("\"version\": 6", PlanFile.Write(Bent()), StringComparison.Ordinal);
        Assert.Contains("\"version\": 7", PlanFile.Write(Bent(PlanParts.Elbow45)), StringComparison.Ordinal);
        RoomPlan turned = PlanBuilder.Turn(Bent(), Piece(Bent(), PlanParts.Elbow), 15);
        Assert.Contains("\"version\": 7", PlanFile.Write(turned), StringComparison.Ordinal);
        turned = PlanBuilder.Turn(Bent(), Piece(Bent(), PlanParts.Elbow), 90);
        Assert.Contains("\"version\": 6", PlanFile.Write(turned), StringComparison.Ordinal);
    }

    [Fact]
    public void A_wrong_angle_is_named()
    {
        RoomPlan plan = Bent();
        PipeRoute route = plan.Routes[0];
        Vec3 end = route.Points[1] + (new Vec3(Math.Sin(0.5), 0, Math.Cos(0.5)) * 400);
        plan = plan with { Routes = [route with { Points = [route.Points[0], route.Points[1], end], End = new OpenEnd(end, (route.Points[1] - end).Normalized()) }] };
        Assert.Contains("61", Assert.Single(Model(plan).Problems, p => p.IsError).Message, StringComparison.Ordinal);
    }
}
