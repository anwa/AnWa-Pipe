using AnWaPipe.Core.Drawings;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.SolidCraft;

namespace AnWaPipe.Core.Tests;

public sealed class DrawingTests
{
    private static readonly RoomPlan s_example = PlanTemplates.Example();

    private static PlanModel Model(RoomPlan plan) => PlanModel.Create(plan, TestParts.Library);

    internal static DrawingSet Drawings(RoomPlan plan)
    {
        PlanModel model = Model(plan);
        return DrawingSet.Create(plan, model, PurchasePlan.Create(plan, model, TestParts.Library, new CuttingSettings(), new PurchaseOptions()).Pieces);
    }

    /// <summary>A pipe run along the wall with many corners, longer than one sheet.</summary>
    internal static RoomPlan Stairs(int steps, double length)
    {
        List<Vec3> points = [new Vec3(5, 100, 105)];
        for (int i = 0; i < steps; i++)
        {
            points.Add(points[^1] + (Vec3.UnitX * length));
            points.Add(points[^1] + (Vec3.UnitZ * 200));
        }

        points.Add(points[^1] + (Vec3.UnitX * length));
        Vec3 end = points[^1];
        Device[] devices =
        [
            new(1, "A", DeviceShape.Box, new Vec3(10, 10, 10), new Vec3(0, 100, 100), 0, [new Port("P", new Vec3(5, 0, 5), Vec3.UnitX, PortType.Socket, 31)], false),
            new(2, "B", DeviceShape.Box, new Vec3(10, 10, 10), new Vec3(end.X + 5, 100, end.Z - 5), 0, [new Port("P", new Vec3(-5, 0, 5), -Vec3.UnitX, PortType.Socket, 31)], false)
        ];
        return new RoomPlan("Stairs", new Room(end.X + 10, 300, end.Z + 200, []), devices, [new PipeRoute(1, "Run", new PortEnd(1, 0), new PortEnd(2, 0), points, [])]);
    }

    [Fact]
    public void The_exploded_sheets_show_every_part_once()
    {
        PlanModel model = Model(s_example);
        ExplodedPart[] parts = [.. Drawings(s_example).Exploded.SelectMany(s => s.Parts)];

        Assert.Equal(model.Fittings.Select(f => f.Fitting).ToHashSet(), parts.Where(p => p.Fitting is not null).Select(p => p.Fitting!).ToHashSet());
        Assert.Equal(model.Fittings.Count + model.Pipes.Count, parts.Length);
        Assert.Equal(model.Pipes.Count, parts.Where(p => p.Pipe is not null).DistinctBy(p => p.Name).Count());
    }

    [Fact]
    public void Pipes_carry_the_numbers_of_the_cutting_list()
    {
        PlanModel model = Model(s_example);
        ExplodedPart part = Drawings(s_example).Exploded.SelectMany(s => s.Parts).Single(p => p.Pipe == model.Pipes[6].Pipe);

        Assert.StartsWith("Zuschnitt 7: ", part.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void Parts_move_out_of_the_sockets()
    {
        foreach (ExplodedSheet sheet in Drawings(s_example).Exploded)
        {
            // Neighbours in the list are neighbours in the pipe run.
            Assert.All(sheet.Parts.Zip(sheet.Parts.Skip(1)), pair => Assert.True((pair.Second.Shift - pair.First.Shift).Length > 31 + (4 * sheet.Scale)));
        }
    }

    [Theory]
    [InlineData(4, 300)]
    [InlineData(12, 200)]
    [InlineData(20, 400)]
    [InlineData(3, 2500)]
    public void Position_numbers_and_texts_never_overlap(int steps, double length)
    {
        DrawingSet set = Drawings(Stairs(steps, length));

        Assert.All(set.Exploded, AssertReadable);
        Assert.Equal((steps * 2) + 1, set.Exploded.Sum(s => s.Parts.Count(p => p.Pipe is not null)));
    }

    [Fact]
    public void The_example_is_readable() => Assert.All(Drawings(s_example).Exploded, AssertReadable);

    [Fact]
    public void A_long_pipe_run_is_spread_over_several_sheets()
    {
        IReadOnlyList<ExplodedSheet> sheets = Drawings(Stairs(20, 400)).Exploded;

        Assert.True(sheets.Count > 1);
        Assert.All(sheets, s => Assert.True(s.Scale <= 15));
        Assert.Equal($"Run, Teil 1 von {sheets.Count}", sheets[0].Title);
        Assert.Equal("Von: A, P", sheets[0].Notes[0].Text);
        Assert.Equal("Weiter auf dem nächsten Blatt", sheets[0].Notes[1].Text);
        Assert.Equal("Nach: B, P", sheets[^1].Notes[1].Text);
    }

    [Fact]
    public void Parts_around_a_pipe_appear_beside_it()
    {
        Part clip = TestParts.Library.Parts.First(p => p.Data.Kind == PartKind.PipeClip && p.Connections[0].Diameter == 50);
        RoomPlan plan = Stairs(1, 800);
        plan = plan with { Routes = [plan.Routes[0] with { Parts = [new InlinePart(clip.Id, 0, 400)] }] };

        ExplodedPart part = Assert.Single(Drawings(plan).Exploded).Parts.Single(p => p.Part == clip);

        Assert.True(part.Shift.Z < -50);
    }

    [Fact]
    public void Leaders_to_a_clip_end_at_the_bottom_of_its_foot()
    {
        Part clip = TestParts.Library.Parts.First(p => p.Data.Kind == PartKind.PipeClip && p.Connections[0].Diameter == 50);
        var part = new ExplodedPart(clip.Id, string.Empty, null, new PlacedFitting(clip, new Placement(Vec3.Zero, Vec3.UnitX, Vec3.UnitZ)), Vec3.Zero);

        Vec3[] rims = [.. part.Rims(ViewDirection.Isometric)];

        Assert.Equal(2, rims.Length);
        Assert.All(rims, r => Assert.Equal(-(clip["seatHeight"] + 25), r.Z, 9));
    }

    [Fact]
    public void A_pipe_that_is_alone_stays_in_its_place()
    {
        ExplodedPart part = Assert.Single(Assert.Single(Drawings(Stairs(0, 800)).Exploded).Parts);

        Assert.Equal(Vec3.Zero, part.Shift);
    }

    [Fact]
    public void Edges_of_long_pipes_are_picked_from_outside()
    {
        static PlacedPipe Pipe(double length) => Assert.Single(Model(Stairs(0, length)).Pipes).Pipe;
        PlacedPipe pipe = Pipe(4000);
        Vec3 edge = pipe.Placement.Origin + (Vec3.UnitZ * 25);

        Assert.Equal(edge, SolidCraftExporter.EdgePoint(Pipe(800), edge));
        Assert.Equal(edge, SolidCraftExporter.EdgePoint(null, edge));

        // Nearer than 0.1 % of the length to the outer edge, but farther from the inner one.
        Assert.InRange(SolidCraftExporter.EdgePoint(pipe, edge).Z - edge.Z, (pipe.Length.Cut * 0.001) - 2.4, pipe.Length.Cut * 0.001);
    }

    [Fact]
    public void The_floor_plan_measures_the_axes_of_the_pipes_from_the_walls()
    {
        RoomSheet sheet = Drawings(Stairs(1, 800)).Rooms.Single(s => s.View == ViewDirection.FromFront);

        Assert.Equal([805], sheet.Across.Select(p => p.Value));
        Assert.Equal([105, 305], sheet.Upwards.Select(p => p.Value));
    }

    [Fact]
    public void The_sheet_of_the_devices_measures_edges_centres_and_openings()
    {
        RoomSheet sheet = Drawings(s_example).Rooms[1];

        // Left end of the UV lamp and the cell, edge of the pump, centre of the filter, both sides of the door.
        Assert.Equal([350, 750, 763.5, 2000, 2800], sheet.Across.Select(p => p.Value));
        Assert.Contains(sheet.Upwards, p => p.Value == 1500 && p.IsCircle);
        Assert.Contains(sheet.Notes, n => n.Text.StartsWith("Bali-Filter 400", StringComparison.Ordinal) && n.Text.Contains("nicht bestätigt", StringComparison.Ordinal));
        Assert.DoesNotContain(sheet.Notes, n => n.Text.StartsWith("BADU", StringComparison.Ordinal) && n.Text.Contains("nicht bestätigt", StringComparison.Ordinal));
    }

    [Fact]
    public void The_lintel_of_an_opening_is_a_body_of_its_own()
    {
        IReadOnlyList<RoomBody> bodies = RoomSheet.Bodies(s_example, Model(s_example));

        Block lintel = Assert.IsType<Block>(Assert.Single(Assert.Single(bodies, b => b.IsLintel).Solids));
        Assert.Equal(new Vec3(800, RoomSheet.WallThickness, 200), lintel.Size);
        Assert.Equal(new Vec3(2400, -RoomSheet.WallThickness / 2, 2100), lintel.Centre);
    }

    [Fact]
    public void A_plan_with_errors_gets_no_drawings()
    {
        RoomPlan plan = Stairs(1, 50);

        Assert.Contains(Model(plan).Problems, p => p.IsError);
        Assert.Throws<InvalidOperationException>(() => DrawingSet.Create(plan, Model(plan), []));
    }

    [Fact]
    public void An_empty_plan_has_no_sheets_of_pipes()
    {
        DrawingSet set = Drawings(PlanTemplates.Empty());

        Assert.Equal((2, 0), (set.Rooms.Count, set.Exploded.Count));
    }

    [Theory]
    [InlineData(12000, 8000)]
    [InlineData(1000, 800)]
    public void Rooms_of_every_size_fit_the_sheet(double length, double width)
    {
        DrawingSet set = Drawings(PlanTemplates.Empty() with { Room = new Room(length, width, 2500, []) });

        Assert.All(set.Rooms, s => Assert.InRange((length + (2 * RoomSheet.WallThickness)) / s.Scale, 20, 400));
    }

    private static void AssertReadable(ExplodedSheet sheet)
    {
        Assert.Equal(sheet.PartsList.Count, sheet.Balloons.Count);
        PaperRect[] boxes =
        [
            .. sheet.Balloons.Select(b => PaperRect.Around(b.Centre, 10, 10)),
            .. sheet.Notes.Select(n => PaperRect.Around(n.Centre, n.Text.Length * 2.2, 3))
        ];
        for (int i = 0; i < boxes.Length; i++)
        {
            Assert.All(boxes.Take(i), other => Assert.False(boxes[i].Intersects(other), sheet.Title));
            Assert.True(Math.Abs(boxes[i].Centre.X) + (boxes[i].Width / 2) <= ExplodedSheet.Area.Width / 2, sheet.Title);
            Assert.True(Math.Abs(boxes[i].Centre.Y) + (boxes[i].Height / 2) <= ExplodedSheet.Area.Height / 2, sheet.Title);
        }
    }
}
