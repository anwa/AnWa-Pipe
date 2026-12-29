using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

/// <summary>Two connections or parts that the user has chosen, and movements with the mouse.</summary>
public sealed class LinkTests
{
    private static PartLibrary Library => TestParts.Library;

    private static readonly PortTarget s_left = new(1, 0);
    private static readonly PortTarget s_right = new(2, 0);

    private static Device Stub(string name, Vec3 port, Vec3 direction) =>
        new(0, name, DeviceShape.Box, new Vec3(10, 10, 10), port - new Vec3(0, 0, 5) - (direction * 5), 0, [new Port("P", new Vec3(0, 0, 5) + (direction * 5), direction, PortType.Socket)]);

    private static RoomPlan Two(Vec3 left, Vec3 leftDirection, Vec3 right, Vec3 rightDirection)
    {
        RoomPlan plan = new("Test", new Room(4000, 3000, 2500, []), [], []);
        return PlanEditor.Add(PlanEditor.Add(plan, Stub("Left", left, leftDirection)), Stub("Right", right, rightDirection));
    }

    private static RoomPlan Facing(double y = 0, double z = 0, double gap = 1500) =>
        Two(new Vec3(1000, 1000, 1000), Vec3.UnitX, new Vec3(1000 + gap, 1000 + y, 1000 + z), -Vec3.UnitX);

    private static (RoomPlan Plan, PlanTarget Next) Put(RoomPlan plan, PlanTarget target, string part, Vec3? direction = null)
    {
        (RoomPlan result, _, PlanTarget? next) = PlanBuilder.Attach(plan, Library, target, PlanBuilder.Offers(plan, Library, target).Single(o => o.Part.Id == part && o.Direction == direction && !o.AtBranch));
        return (result, next!);
    }

    private static PlanPiece[] Fittings(RoomPlan plan) => [.. PlanModel.Create(plan, Library).Fittings.Select(PlanPieces.Of)];

    [Fact]
    public void Two_connections_in_one_line_are_joined_by_one_pipe()
    {
        ConnectionLink link = PlanBuilder.Link(Facing(), Library, s_left, s_right);

        Assert.Equal(LinkPosition.Facing, link.Position);
        Assert.Null(link.Obstacle);
        Assert.All(link.Offsets, o => Assert.True(o.IsAligned));
        RoomPlan joined = link.Straight!.Value.Plan;
        Assert.Equal(2, Assert.Single(joined.Routes).Points.Count);
        Assert.Empty(PlanModel.Create(joined, Library).Fittings);
        ManualBuildTests.Check(joined);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(3)]
    [InlineData(118)]
    public void An_offset_lays_nothing_and_offers_both_devices(double offset)
    {
        RoomPlan plan = Facing(y: offset);

        ConnectionLink link = PlanBuilder.Link(plan, Library, s_left, s_right);

        Assert.Null(link.Straight);
        AxisOffset aside = link.Offsets.Single(o => o.Axis == 1);
        Assert.Equal(offset, aside.Distance, 6);
        Assert.True(link.Offsets.Single(o => o.Axis == 2).IsAligned);
        Assert.Equal(["Left", "Right"], aside.Moves.Select(m => m.Name));
        Assert.All(aside.Moves, move => Assert.NotNull(PlanBuilder.Link(move.Plan, Library, s_left, s_right).Straight));
    }

    [Fact]
    public void Two_open_fittings_are_aligned_by_the_run_or_its_device()
    {
        // From the left upwards and on to the right; from the right a socket that lies 40 mm higher.
        (RoomPlan plan, PlanTarget next) = Put(Facing(z: 700), s_left, PlanParts.Pipe);
        (plan, next) = Put(plan, next, PlanParts.Elbow, Vec3.UnitZ);
        (plan, next) = Put(plan, next, PlanParts.Pipe);
        (plan, next) = Put(plan, next, PlanParts.Elbow, Vec3.UnitX);

        AxisOffset offset = PlanBuilder.Link(plan, Library, next, s_right).Offsets.Single(o => !o.IsAligned);

        Assert.Equal(2, offset.Axis);
        Assert.Equal([plan.Routes[0].Name, "Left", "Right"], offset.Moves.Select(m => m.Name));
        foreach (AlignmentMove move in offset.Moves)
        {
            RoomPlan joined = PlanBuilder.Link(move.Plan, Library, next, s_right).Straight!.Value.Plan;
            Assert.Equal(2, Fittings(joined).Count(f => f.Article == PlanParts.Elbow));
            ManualBuildTests.Check(joined);
        }
    }

    [Fact]
    public void Connections_that_do_not_face_each_other_have_no_straight_pipe()
    {
        ConnectionLink turned = PlanBuilder.Link(Two(new Vec3(1000, 1000, 1000), Vec3.UnitX, new Vec3(2000, 1200, 500), Vec3.UnitZ), Library, s_left, s_right);
        Assert.Equal(LinkPosition.Turned, turned.Position);
        Assert.Equal(1, Assert.Single(turned.Offsets).Axis);
        Assert.Null(turned.Straight);

        ConnectionLink past = PlanBuilder.Link(Facing(gap: -300), Library, s_left, s_right);
        Assert.Equal(LinkPosition.Past, past.Position);
        Assert.Null(past.Straight);
    }

    [Fact]
    public void A_click_on_a_pipe_puts_the_tee_opposite_to_the_connection()
    {
        RoomPlan plan = PlanBuilder.Link(Facing(), Library, s_left, s_right).Straight!.Value.Plan;
        plan = PlanEditor.Add(plan, Stub("Above", new Vec3(1700, 1000, 1800), -Vec3.UnitZ));

        ConnectionLink link = PlanBuilder.Link(plan, Library, new PortTarget(3, 0), new PipeTarget(1, 0, 1900));

        Assert.Equal(LinkPosition.Facing, link.Position);
        RoomPlan joined = link.Straight!.Value.Plan;
        Assert.Equal(1700, Assert.IsType<BranchEnd>(joined.Routes[^1].End).Coordinate, 6);
        ManualBuildTests.Check(joined);

        plan = PlanEditor.MoveDevice(plan, 3, plan.FindDevice(3)!.Position + new Vec3(0, 25, 0));
        link = PlanBuilder.Link(plan, Library, new PortTarget(3, 0), new PipeTarget(1, 0, 1900));
        Assert.Null(link.Straight);
        Assert.Equal((1, -25.0), Assert.Single(link.Offsets.Select(o => (o.Axis, Math.Round(o.Distance, 6)))));
        Assert.Contains(link.Offsets[0].Moves, m => m.Name == "Above");
    }

    [Fact]
    public void Two_chosen_fittings_can_be_aligned()
    {
        RoomPlan plan = PlanTemplates.Example();
        PlanPiece[] pieces = Fittings(plan);
        int moves = 0;
        for (int i = 0; i < pieces.Length; i += 2)
        {
            for (int j = i + 1; j < pieces.Length; j += 3)
            {
                foreach (AxisOffset offset in PlanBuilder.Offsets(plan, Library, pieces[i], pieces[j]))
                {
                    foreach (AlignmentMove move in offset.Moves)
                    {
                        moves++;
                        PlanPiece[] now = Fittings(move.Plan);
                        Assert.Contains(now.Where(p => p.Article == pieces[i].Article && p.Route == pieces[i].Route), a =>
                            now.Any(b => b.Article == pieces[j].Article && b.Route == pieces[j].Route && Math.Abs(a.Place[offset.Axis] - b.Place[offset.Axis]) < 0.03));
                        Assert.Equal(PlanFile.Write(move.Plan), PlanFile.Write(PlanFile.Read(PlanFile.Write(move.Plan))));
                    }
                }
            }
        }

        Assert.True(moves > 50, $"{moves} movements");
    }

    [Fact]
    public void Pipes_snap_to_the_lines_of_other_connections_on_every_axis()
    {
        RoomPlan plan = PlanTemplates.Example();
        HashSet<int> snapped = [];
        foreach (PipeRoute route in plan.Routes)
        {
            for (int section = 0; section < route.SectionCount; section++)
            {
                var grip = new DragGrip(Route: route.Id, Section: section);
                foreach (int axis in PlanMover.Axes(plan, grip))
                {
                    double here = route.Points[section][axis];
                    foreach (Device device in plan.Devices)
                    {
                        double wanted = device.PortPoint(0)[axis] - here;
                        if (Math.Abs(wanted) is < 20 or > 600)
                        {
                            continue;
                        }

                        // The mouse stops 6 mm beside the line.
                        (RoomPlan moved, IReadOnlyList<Guide> guides) = PlanMover.Move(plan, Library, grip, Vec3.Along(axis) * (wanted + 6), [axis], 10, 10);
                        foreach (Guide guide in guides)
                        {
                            snapped.Add(guide.Axis);
                            Assert.Equal(guide.From[guide.Axis], guide.To[guide.Axis], 3);
                            Assert.Contains(moved.FindRoute(route.Id)!.Points, p => Math.Abs(p[axis] - guide.To[axis]) < 0.01);
                        }
                    }
                }
            }
        }

        Assert.Equal([0, 1, 2], snapped.Order());
    }

    [Fact]
    public void A_way_that_is_too_long_goes_as_far_as_possible()
    {
        RoomPlan plan = PlanTemplates.Example();
        PipeRoute route = plan.Routes[0];
        PlanPiece elbow = Fittings(plan).First(p => p.Route == route.Id && p.Section == 0 && p.InlinePart is null && (p.Place - route.Points[1]).Length < 1);
        var grip = new DragGrip(Route: route.Id, Section: 0, Piece: elbow);

        RoomPlan moved = PlanMover.Move(plan, Library, grip, new Vec3(-3000, 0, 0), [0], 0, 10).Plan;

        Assert.True(moved.FindRoute(route.Id)!.Points[1].X < route.Points[1].X - 100);
        Assert.True(PlanMover.IsSame(plan, PlanMover.Move(plan, Library, grip, new Vec3(0, 0, 500), [2], 0, 10).Plan));
    }

    [Fact]
    public void Every_piece_moves_only_along_its_axes()
    {
        RoomPlan plan = PlanTemplates.ExampleWithPool();
        foreach (PlanPiece piece in Fittings(plan))
        {
            var grip = new DragGrip(Route: piece.Route, Section: piece.Section, Part: piece.InlinePart, Piece: piece);
            IReadOnlyList<int> axes = PlanMover.Axes(plan, grip);
            for (int axis = 0; axis < 3; axis++)
            {
                RoomPlan moved = PlanMover.Move(plan, Library, grip, Vec3.Along(axis) * 40, [axis], 0, 10).Plan;
                Assert.True(axes.Contains(axis) || PlanFile.Write(moved) == PlanFile.Write(plan), $"{piece} moved along {axis}");
            }
        }

        Assert.All(plan.Devices, d => Assert.Equal(d.Mount is null ? 3 : 2, PlanMover.Axes(plan, new DragGrip(d.Id)).Count));
    }
}
