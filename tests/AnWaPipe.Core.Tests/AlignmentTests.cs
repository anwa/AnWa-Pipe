using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

public sealed class AlignmentTests
{
    private const int Pump = 3;
    private const int Filter = 4;

    /// <summary>The example room with only the pipe run from the pump to the filter, which has an offset of 118 mm in Y.</summary>
    private static RoomPlan PumpToFilter()
    {
        RoomPlan plan = PlanTemplates.Example();
        return plan with { Routes = [plan.Routes.Single(r => r.Id == 3) with { Parts = [] }] };
    }

    private static string[] Errors(RoomPlan plan) => [.. PlanModel.Create(plan, TestParts.Library).Problems.Where(p => p.IsError).Select(p => p.Message)];

    [Fact]
    public void Moving_a_device_never_pushes_elbows_into_each_other()
    {
        RoomPlan plan = PumpToFilter();
        foreach (int id in new[] { Pump, Filter })
        {
            Device device = plan.FindDevice(id)!;
            foreach (int axis in new[] { 0, 1 })
            {
                for (int distance = -400; distance <= 400; distance += 10)
                {
                    RoomPlan moved = PlanEditor.Update(plan, device with { Position = device.Position + (Vec3.Along(axis) * distance) });
                    Assert.True(Errors(moved).Length == 0, $"device {id}, axis {axis}, {distance} mm: {string.Join(" ", Errors(moved))}");
                }
            }
        }
    }

    [Fact]
    public void A_dragged_section_stops_where_its_elbows_fit()
    {
        RoomPlan plan = PumpToFilter();
        PipeRoute route = plan.Routes[0];
        for (int section = 0; section < route.SectionCount; section++)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                for (int distance = -300; PlanEditor.CanMove(plan, route, section, axis) && distance <= 300; distance += 10)
                {
                    RoomPlan moved = PlanEditor.MoveSection(plan, route.Id, section, axis, route.Points[section][axis] + distance);
                    Assert.True(Errors(moved).Length == 0, $"section {section}, axis {axis}, {distance} mm: {string.Join(" ", Errors(moved))}");
                }
            }
        }
    }

    [Fact]
    public void A_diagonal_offset_stays_when_a_device_moves()
    {
        RoomPlan plan = PlanEditor.OffsetDiagonally(Offset(200), 1, 1);
        Device device = plan.FindDevice(1)!;

        RoomPlan moved = PlanEditor.Update(plan, device with { Position = device.Position + new Vec3(0, 60, 0) });

        Assert.Equal(2, moved.Routes[0].Bevels!.Count);
        Assert.Equal(4, moved.Routes[0].Points.Count);
    }

    [Fact]
    public void An_offset_is_offered_for_both_devices_and_moves_nothing_itself()
    {
        RoomPlan plan = PumpToFilter();

        IReadOnlyList<AlignmentOffer> offers = Alignment.Offers(plan, TestParts.Library, 3);

        Assert.Equal([(Pump, 1, -118.0), (Filter, 1, 118.0)], offers.OrderBy(o => o.Device).Select(o => (o.Device, o.Axis, Math.Round(o.Distance, 3))));
        Assert.All(offers, offer =>
        {
            Assert.Equal(1, offer.Saved);
            Assert.Empty(offer.Others);
            Assert.Equal(2, offer.Plan.Routes[0].Points.Count - 2);
            Assert.Empty(Errors(offer.Plan));
        });
        Assert.Equal(1400, plan.FindDevice(Pump)!.Position.Y);
    }

    [Fact]
    public void An_offer_names_the_other_pipe_runs_that_change()
    {
        RoomPlan plan = PlanTemplates.Example();

        AlignmentOffer offer = Alignment.Offers(plan, TestParts.Library, 3).First(o => o.Device == Pump);

        Assert.Contains(plan.FindRoute(1)!.Name, offer.Others);
    }

    [Fact]
    public void A_device_snaps_to_the_line_of_its_pipe_between_the_grid()
    {
        RoomPlan plan = PumpToFilter();
        Vec3 position = plan.FindDevice(Pump)!.Position;

        (RoomPlan moved, IReadOnlyList<Guide> guides) = Alignment.Move(plan, Pump, position + new Vec3(0, -112, 0), [0, 1], reach: 20, grid: 10);

        Assert.Equal(new Vec3(position.X, 1282, 0), moved.FindDevice(Pump)!.Position);
        Assert.Equal(4, moved.Routes[0].Points.Count);
        Guide guide = Assert.Single(guides, g => g.Axis == 1);
        Assert.Equal(guide.From.Y, guide.To.Y, 6);

        // Outside the reach the grid applies, and the other axis keeps its place.
        Assert.Equal(new Vec3(position.X, 1350, 0), Alignment.Move(plan, Pump, position + new Vec3(1, -52, 0), [0, 1], 20, 10).Plan.FindDevice(Pump)!.Position);
    }

    [Fact]
    public void Two_connections_are_aligned_by_moving_the_chosen_device()
    {
        RoomPlan plan = PumpToFilter() with { Routes = [] };
        var pressure = new PortTarget(Pump, 1);
        var inlet = new PortTarget(Filter, 0);

        AxisOffset offset = Assert.Single(PlanBuilder.Link(plan, TestParts.Library, pressure, inlet).Offsets, o => o.Axis == 0);
        RoomPlan byPump = offset.Moves.Single(m => m.Name == plan.FindDevice(Pump)!.Name).Plan;
        RoomPlan byFilter = offset.Moves.Single(m => m.Name == plan.FindDevice(Filter)!.Name).Plan;

        Assert.Equal(plan.FindDevice(Filter), byPump.FindDevice(Filter));
        Assert.Equal(plan.FindDevice(Pump), byFilter.FindDevice(Pump));
        Assert.All([byPump, byFilter], p => Assert.Equal(p.FindDevice(Pump)!.PortPoint(1).X, p.FindDevice(Filter)!.PortPoint(0).X, 6));

        // Two connections of one device always keep their distance.
        Assert.All(PlanBuilder.Link(plan, TestParts.Library, pressure, new PortTarget(Pump, 0)).Offsets, o => Assert.Empty(o.Moves));
    }

    [Fact]
    public void Proposals_differ_and_can_be_built()
    {
        RoomPlan plan = PumpToFilter() with { Routes = [] };

        IReadOnlyList<RoomPlan> proposals = PlanEditor.Proposals(plan, new PortTarget(Pump, 1), new PortTarget(Filter, 0));

        Assert.InRange(proposals.Count, 2, 6);
        Assert.Equal(proposals.Count, proposals.Select(p => string.Join(";", p.Routes[0].Points)).Distinct().Count());
        Assert.All(proposals, p => Assert.Empty(Errors(p)));
        Assert.Empty(plan.Routes);
    }

    [Fact]
    public void Pieces_match_the_parts_list_and_a_removed_valve_joins_the_pipe()
    {
        RoomPlan plan = PlanTemplates.Example();
        var model = PlanModel.Create(plan, TestParts.Library);
        IReadOnlyList<PieceGroup> groups = PlanPieces.Create(model);

        Assert.Equal(
            PartsList.Create(model.Pipes.Select(p => p.Pipe), model.Fittings.Select(f => f.Fitting)).Select(r => (r.ArticleNumber, r.Description, r.Quantity)),
            groups.Select(g => (g.Article, g.Description, g.Pieces.Count)));
        PlanPiece[] all = [.. groups.SelectMany(g => g.Pieces)];
        Assert.Equal(all.Length, all.Distinct().Count());

        PlanPiece valve = Assert.Single(all, p => p.InlinePart is not null);
        var joined = PlanModel.Create(PlanBuilder.Remove(plan, TestParts.Library, [valve]), TestParts.Library);
        Assert.Equal(model.Pipes.Count - 1, joined.Pipes.Count);
        Assert.DoesNotContain(joined.Fittings, f => f.Fitting.Fitting.Id == valve.Article);
    }

    [Fact]
    public void Several_parts_of_one_pipe_run_are_removed_together()
    {
        RoomPlan plan = PumpToFilter();
        foreach (double x in new[] { 1300.0, 1500, 1700 })
        {
            plan = PlanEditor.AddPart(plan, 3, new InlinePart(PlanParts.BallValve, 2, x));
        }

        PlanPiece[] valves = [.. PlanPieces.Create(PlanModel.Create(plan, TestParts.Library)).SelectMany(g => g.Pieces).Where(p => p.InlinePart is not null)];
        RoomPlan rest = PlanBuilder.Remove(plan, TestParts.Library, valves.Where(v => v.InlinePart != 1));

        Assert.Equal([1500.0], rest.Routes[0].Parts.Select(p => p.Coordinate));
    }

    private static RoomPlan Offset(double offset)
    {
        Vec3[] points = [new(1000, 1000, 1000), new(1600, 1000, 1000), new(1600, 1000 + offset, 1000), new(2400, 1000 + offset, 1000)];
        static Device Stub(Vec3 port, Vec3 direction) =>
            new(0, "Stub", DeviceShape.Box, new Vec3(10, 10, 10), port - new Vec3(0, 0, 5) - (direction * 5), 0, [new Port("P", new Vec3(0, 0, 5) + (direction * 5), direction, PortType.Socket)]);
        RoomPlan plan = new("Test", new Room(4000, 3000, 2500, []), [], []);
        plan = PlanEditor.Add(PlanEditor.Add(plan, Stub(points[0], Vec3.UnitX)), Stub(points[^1], -Vec3.UnitX));
        return plan with { Routes = [new PipeRoute(1, "Run", new PortEnd(1, 0), new PortEnd(2, 0), points, [])] };
    }
}
