using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

public sealed class ManualBuildTests
{
    private static PartLibrary Library => TestParts.Library;

    private static string[] Errors(RoomPlan plan) => [.. PlanModel.Create(plan, Library).Problems.Where(p => p.IsError).Select(p => p.Message)];

    private static PlanPiece[] Pieces(RoomPlan plan) => [.. PlanPieces.Create(PlanModel.Create(plan, Library)).SelectMany(g => g.Pieces)];

    private static Device Stub(string name, Vec3 port, Vec3 direction, PortType type = PortType.Socket) =>
        new(0, name, DeviceShape.Box, new Vec3(10, 10, 10), port - new Vec3(0, 0, 5) - (direction * 5), 0, [new Port("P", new Vec3(0, 0, 5) + (direction * 5), direction, type)]);

    /// <summary>A socket at the left and one opposite to it at the right, 1500 mm apart.</summary>
    private static RoomPlan Two(PortType type = PortType.Socket, double offset = 0)
    {
        RoomPlan plan = new("Test", new Room(4000, 3000, 2500, []), [], []);
        plan = PlanEditor.Add(plan, Stub("Left", new Vec3(1000, 1000, 1000), Vec3.UnitX, type));
        return PlanEditor.Add(plan, Stub("Right", new Vec3(2500, 1000 + offset, 1000), -Vec3.UnitX));
    }

    private static (RoomPlan Plan, PlanTarget Next) Put(RoomPlan plan, PlanTarget target, string part, Vec3? direction = null, bool atBranch = false)
    {
        PartOffer offer = Assert.Single(PlanBuilder.Offers(plan, Library, target), o => o.Part.Id == part && o.Direction == direction && o.AtBranch == atBranch);
        (RoomPlan result, _, PlanTarget? next) = PlanBuilder.Attach(plan, Library, target, offer);
        Check(result);
        return (result, next!);
    }

    /// <summary>What every plan has to keep: no error, a file that can be read again, and free connections at their parts.</summary>
    internal static void Check(RoomPlan plan)
    {
        Assert.Equal([], Errors(plan));
        Assert.Equal(PlanFile.Write(plan), PlanFile.Write(PlanFile.Read(PlanFile.Write(plan))));
        var model = PlanModel.Create(plan, Library);
        foreach (FreeConnection free in PlanBuilder.FreeConnections(plan, Library).Where(f => f.Target is not PortTarget))
        {
            int route = free.Target is OpenTarget open ? open.Route : ((TeeTarget)free.Target).Route;
            bool atPipe = model.Pipes.Where(p => p.Route == route).Any(p => (p.Pipe.Placement.Origin - free.Point).Length < 0.01 || (p.Pipe.End - free.Point).Length < 0.01);
            bool atFitting = model.Fittings.Where(f => f.Route == route).Any(f => Enumerable.Range(0, f.Fitting.Fitting.Connections.Count).Any(i => (f.Fitting.RimPoint(i) - free.Point).Length < 0.01));
            Assert.True(atPipe || atFitting, $"{free} is at no part.");
        }

        _ = PlanCheck.Create(plan, model, Library, new FlowSettings());
        _ = PurchasePlan.Create(plan, model, Library, new CuttingSettings(), new PurchaseOptions());
    }

    [Fact]
    public void A_new_pipe_is_50_cm_long_and_keeps_its_length_under_a_fitting()
    {
        (RoomPlan plan, PlanTarget next) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        Assert.Equal(500, Assert.Single(PlanModel.Create(plan, Library).Pipes).Pipe.Length.Cut, 6);
        Assert.Contains(PlanModel.Create(plan, Library).Problems, p => !p.IsError && p.Route == plan.Routes[0].Id);

        (plan, next) = Put(plan, next, PlanParts.Elbow, Vec3.UnitZ);
        Assert.Equal(500, Assert.Single(PlanModel.Create(plan, Library).Pipes).Pipe.Length.Cut, 6);

        (plan, next) = Put(plan, next, PlanParts.Pipe);
        (plan, _) = Put(plan, next, PlanParts.BallValve);
        Assert.Equal([500.0, 500.0], PlanModel.Create(plan, Library).Pipes.Select(p => Math.Round(p.Pipe.Length.Cut, 6)));
    }

    [Fact]
    public void Only_parts_that_fit_are_offered()
    {
        RoomPlan plan = Two(PortType.Thread112);
        Assert.Equal(PlanParts.Adapter112, Assert.Single(PlanBuilder.Offers(plan, Library, new PortTarget(1, 0))).Part.Id);
        Assert.Equal(PlanParts.Pipe, Assert.Single(PlanBuilder.Offers(plan, Library, new PortTarget(2, 0))).Part.Id);

        (plan, PlanTarget next) = Put(plan, new PortTarget(1, 0), PlanParts.Adapter112);
        Assert.Empty(PlanModel.Create(plan, Library).Pipes);
        Assert.Equal(PlanParts.Pipe, Assert.Single(PlanBuilder.Offers(plan, Library, next)).Part.Id);

        (plan, next) = Put(plan, next, PlanParts.Pipe);
        IReadOnlyList<PartOffer> offers = PlanBuilder.Offers(plan, Library, next);
        Assert.DoesNotContain(offers, o => o.Part.Data.Kind is PartKind.Pipe or PartKind.MaleAdapter or PartKind.Saddle);
        Assert.Equal((4, 4), (offers.Count(o => o.Part.Id == PlanParts.Elbow), offers.Count(o => o.Part.Id == PlanParts.Elbow45)));
        Assert.Throws<PlanException>(() => PlanBuilder.Attach(plan, Library, next, new PartOffer(Library[PlanParts.Pipe])));

        (plan, _) = Put(plan, next, PlanParts.Cap);
        Assert.Empty(PlanModel.Create(plan, Library).Problems);
        Assert.DoesNotContain(PlanBuilder.FreeConnections(plan, Library), f => f.Target is OpenTarget);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pipe_adapts_to_a_connection_in_its_line(bool backwards)
    {
        (RoomPlan plan, PlanTarget next) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        (plan, next) = Put(plan, next, PlanParts.BallValve);
        (plan, next) = Put(plan, next, PlanParts.Pipe);
        var target = new PortTarget(2, 0);

        (RoomPlan joined, int id) = PlanBuilder.Proposals(plan, Library, backwards ? target : next, backwards ? next : target)[0];

        Check(joined);
        PipeRoute route = joined.FindRoute(id)!;
        Assert.Equal(1, route.SectionCount);
        Assert.False(route.HasOpenEnd);
        PlannedPipe[] pipes = [.. PlanModel.Create(joined, Library).Pipes];
        Assert.Equal(2, pipes.Length);
        Assert.Equal(500, pipes[0].Pipe.Length.Cut, 6);
        Assert.Equal(2500 + PlanModel.AssumedSocketDepth, pipes[1].Pipe.End.X, 6);
    }

    [Fact]
    public void Two_open_runs_become_one()
    {
        (RoomPlan plan, PlanTarget a) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        (plan, PlanTarget b) = Put(plan, new PortTarget(2, 0), PlanParts.Pipe);
        (plan, b) = Put(plan, b, PlanParts.BallValve);

        (RoomPlan joined, _) = PlanBuilder.Proposals(plan, Library, a, b)[0];

        Check(joined);
        PipeRoute route = Assert.Single(joined.Routes);
        Assert.Equal((1, 1), (route.SectionCount, route.Parts.Count));
        Assert.False(route.HasOpenEnd);
        Assert.Equal(2, PlanModel.Create(joined, Library).Pipes.Count);
    }

    [Fact]
    public void A_connection_out_of_line_gets_elbows()
    {
        (RoomPlan plan, PlanTarget next) = Put(Two(offset: 700), new PortTarget(1, 0), PlanParts.Pipe);

        IReadOnlyList<(RoomPlan Plan, int Route)> proposals = PlanBuilder.Proposals(plan, Library, next, new PortTarget(2, 0));

        Assert.All(proposals, p => Check(p.Plan));
        Assert.Equal(3, proposals[0].Plan.FindRoute(proposals[0].Route)!.SectionCount);
    }

    [Fact]
    public void A_tee_can_take_the_pipe_in_its_run_or_in_its_branch()
    {
        (RoomPlan plan, PlanTarget next) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        (RoomPlan inRun, _) = Put(plan, next, PlanParts.Tee, Vec3.UnitZ);
        FreeConnection[] free = [.. PlanBuilder.FreeConnections(inRun, Library).Where(f => f.Target is not PortTarget)];
        Assert.Equal([Vec3.UnitX, Vec3.UnitZ], free.Select(f => f.Direction));
        (RoomPlan branched, _) = Put(inRun, free[1].Target, PlanParts.Pipe);
        Assert.IsType<BranchEnd>(branched.Routes[1].Start);
        Assert.Equal([500.0, 500.0], PlanModel.Create(branched, Library).Pipes.Select(p => Math.Round(p.Pipe.Length.Cut, 6)));

        (RoomPlan atBranch, _) = Put(plan, next, PlanParts.Tee, Vec3.UnitY, atBranch: true);
        Assert.Equal(500, Assert.Single(PlanModel.Create(atBranch, Library).Pipes).Pipe.Length.Cut, 6);
        Assert.Equal(2, PlanBuilder.FreeConnections(atBranch, Library).Count(f => f.Target is OpenTarget));

        // The host is newer than its branch; both ends can be continued.
        foreach (FreeConnection connection in PlanBuilder.FreeConnections(atBranch, Library).Where(f => f.Target is OpenTarget).ToList())
        {
            (atBranch, PlanTarget end) = Put(atBranch, connection.Target, PlanParts.Pipe);
            (atBranch, _) = Put(atBranch, end, PlanParts.Elbow, Vec3.UnitZ);
        }

        Assert.Equal(3, PlanModel.Create(atBranch, Library).Pipes.Count);
        Device left = atBranch.FindDevice(1)!;
        RoomPlan moved = PlanEditor.Update(atBranch, left with { Position = left.Position + new Vec3(50, 60, 70) });
        Check(moved);
        Assert.Equal(PlanModel.Create(atBranch, Library).Pipes.Select(p => Math.Round(p.Pipe.Length.Cut, 6)).Sum(), PlanModel.Create(moved, Library).Pipes.Select(p => Math.Round(p.Pipe.Length.Cut, 6)).Sum(), 3);
    }

    [Fact]
    public void Open_runs_follow_a_device_that_moves_or_turns()
    {
        (RoomPlan plan, PlanTarget next) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        (plan, next) = Put(plan, next, PlanParts.Elbow, Vec3.UnitY);
        (plan, next) = Put(plan, next, PlanParts.Pipe);
        (plan, next) = Put(plan, next, PlanParts.Tee, Vec3.UnitZ);
        (plan, _) = Put(plan, new TeeTarget(plan.Routes[0].Id, 0), PlanParts.Pipe);
        string[] parts = Descriptions(plan);
        Device left = plan.FindDevice(1)!;
        for (int turns = 0; turns < 4; turns++)
        {
            RoomPlan changed = PlanEditor.Update(plan, left with { Turns = turns, Position = left.Position + new Vec3(100, -30, 20) });
            Check(changed);
            Assert.Equal(parts, Descriptions(changed));
            Assert.Equal(changed.FindDevice(1)!.PortPoint(0), changed.Routes[0].Points[0]);
        }

        static string[] Descriptions(RoomPlan plan) => [.. Pieces(plan).Select(p => p.Description).Order()];
    }

    [Fact]
    public void A_part_moves_as_far_as_its_pipes_have_room()
    {
        (RoomPlan plan, PlanTarget next) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        (plan, next) = Put(plan, next, PlanParts.BallValve);
        int id = plan.Routes[0].Id;
        double centre = plan.Routes[0].Parts[0].Coordinate;

        RoomPlan open = PlanBuilder.MovePart(plan, Library, id, 0, centre + 200);
        Check(open);
        Assert.Equal(700, PlanModel.Create(open, Library).Pipes[0].Pipe.Length.Cut, 6);

        RoomPlan joined = PlanBuilder.Proposals(plan, Library, next, new PortTarget(2, 0))[0].Plan;
        foreach (double place in new[] { -9000.0, 9000 })
        {
            RoomPlan moved = PlanBuilder.MovePart(joined, Library, id, 0, place);
            Check(moved);
            Assert.Equal(0, PlanModel.Create(moved, Library).Pipes.Min(p => p.Pipe.Length.Visible), 6);
        }
    }

    [Fact]
    public void Parts_with_the_same_connections_can_be_exchanged()
    {
        (RoomPlan plan, PlanTarget next) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        (plan, next) = Put(plan, next, PlanParts.BallValve);
        int id = plan.Routes[0].Id;
        IReadOnlyList<Part> others = PlanBuilder.Alternatives(Library, plan.Routes[0].Parts[0]);
        Assert.Contains(others, p => p.Id == PlanParts.Coupling);
        Assert.DoesNotContain(others, p => p.Data.Kind is PartKind.Saddle or PartKind.PipeClip);
        RoomPlan joined = PlanBuilder.Proposals(plan, Library, next, new PortTarget(2, 0))[0].Plan;
        foreach (Part other in others)
        {
            Check(PlanBuilder.Swap(plan, Library, id, 0, other.Id));
            Check(PlanBuilder.Swap(joined, Library, id, 0, other.Id));
        }

        Assert.Throws<PlanException>(() => PlanBuilder.Swap(plan, Library, id, 0, PlanParts.DosingSaddle));
    }

    [Fact]
    public void The_length_of_a_pipe_moves_what_follows_to_the_open_end()
    {
        (RoomPlan plan, PlanTarget next) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        (plan, next) = Put(plan, next, PlanParts.Elbow, Vec3.UnitZ);
        (plan, _) = Put(plan, next, PlanParts.Pipe);
        RoomPlan reversed = RouteChain.Reverse(plan, plan.Routes[0].Id);
        foreach (RoomPlan start in new[] { plan, reversed })
        {
            Check(start);
            PlannedPipe pipe = PlanModel.Create(start, Library).Pipes.Single(p => p.Pipe.Placement.XAxis.MainAxis() == 0);
            RoomPlan longer = PlanBuilder.SetLength(start, pipe, 800);
            Check(longer);
            Assert.Equal([500.0, 800.0], PlanModel.Create(longer, Library).Pipes.Select(p => Math.Round(p.Pipe.Length.Cut, 6)).Order());
            Assert.Throws<PlanException>(() => PlanBuilder.SetLength(start, pipe, 20));
        }
    }

    [Fact]
    public void A_removed_elbow_leaves_two_open_pipes()
    {
        (RoomPlan plan, PlanTarget next) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        (plan, next) = Put(plan, next, PlanParts.Elbow, Vec3.UnitZ);
        (plan, _) = Put(plan, next, PlanParts.Pipe);
        PlanPiece[] pieces = Pieces(plan);

        RoomPlan rest = PlanBuilder.Remove(plan, Library, pieces.Where(p => p.Article == PlanParts.Elbow));

        Check(rest);
        Assert.Equal(2, rest.Routes.Count);
        Assert.Equal(3, PlanBuilder.FreeConnections(rest, Library).Count(f => f.Target is OpenTarget));
        Assert.Equal(pieces.Where(p => p.IsPipe).Select(p => (p.Place, p.Description)), Pieces(rest).Select(p => (p.Place, p.Description)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_single_piece_of_an_example_can_be_removed(bool withPool)
    {
        RoomPlan plan = withPool ? PlanTemplates.ExampleWithPool() : PlanTemplates.Example();
        foreach (PipeRoute route in plan.Routes.Where(r => r.Hose is null).ToList())
        {
            int longest = Enumerable.Range(0, route.SectionCount).MaxBy(route.Length);
            double middle = (route.Points[longest] + route.Points[longest + 1])[route.Axis(longest)] / 2;
            plan = PlanEditor.AddPart(plan, route.Id, new InlinePart(PlanParts.DosingSaddle, longest, middle - 100));
        }

        plan = plan with { Routes = [.. plan.Routes] };
        int before = Errors(plan).Length;
        PlanPiece[] pieces = Pieces(plan);
        foreach (PlanPiece piece in pieces)
        {
            RoomPlan rest = PlanBuilder.Remove(plan, Library, [piece]);

            Assert.True(Errors(rest).Length <= before, $"{piece}: {string.Join(" ", Errors(rest))}");
            PlanPiece[] left = Pieces(rest);
            Assert.DoesNotContain(left, p => p.Place == piece.Place && p.Article == piece.Article && p.Description == piece.Description);
            Assert.Equal(PlanFile.Write(rest), PlanFile.Write(PlanFile.Read(PlanFile.Write(rest))));
            if (piece.IsPipe && plan.FindRoute(piece.Route)!.Hose is null && PlanParts.Pipe == piece.Article)
            {
                // Only the pipe is gone, with what sat around it; a diagonal takes its elbows along.
                Assert.True(pieces.Length - left.Length is 1 or 2 or 3, $"{piece}: {pieces.Length} → {left.Length}");
            }
        }

        Assert.Empty(PlanBuilder.Remove(plan, Library, pieces).Routes);
    }

    [Fact]
    public void Connections_in_one_line_need_no_choice()
    {
        (RoomPlan plan, PlanTarget next) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        Assert.NotNull(PlanBuilder.Straight(plan, Library, next, new PortTarget(2, 0)));
        Assert.NotNull(PlanBuilder.Straight(plan, Library, new PortTarget(2, 0), next));

        (plan, next) = Put(Two(offset: 100), new PortTarget(1, 0), PlanParts.Pipe);
        Assert.Null(PlanBuilder.Straight(plan, Library, next, new PortTarget(2, 0)));
    }

    [Fact]
    public void A_tee_moves_as_far_as_its_pipes_have_room()
    {
        RoomPlan plan = PlanTemplates.Example();
        PlanPiece[] tees = [.. PlanModel.Create(plan, Library).Fittings.Select(PlanPieces.Of).Where(p => PlanBuilder.BranchAt(plan, p) is not null)];
        Assert.NotEmpty(tees);
        foreach (PlanPiece tee in tees)
        {
            (PipeRoute branch, bool atStart, BranchEnd end) = PlanBuilder.BranchAt(plan, tee)!.Value;
            foreach (double step in new[] { 5.0, -5, 5000, -5000 })
            {
                RoomPlan moved = PlanBuilder.MoveTee(plan, Library, tee, end.Coordinate + step);
                Assert.Equal(PlanFile.Write(moved), PlanFile.Write(PlanFile.Read(PlanFile.Write(moved))));
                PipeRoute after = moved.FindRoute(branch.Id)!;
                double distance = ((BranchEnd)(atStart ? after.Start : after.End)).Coordinate - end.Coordinate;
                Assert.InRange(distance * Math.Sign(step), 0, Math.Abs(step));
                Assert.DoesNotContain(PlanModel.Create(moved, Library).Problems, p => p.IsError && p.Route == tee.Route);
            }
        }
    }

    [Fact]
    public void Building_and_removing_at_random_never_breaks_the_plan()
    {
        const int Sequences = 60;
        Parallel.For(0, Sequences, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, seed =>
        {
            var random = new Random(seed);
            RoomPlan plan = Two(seed % 2 == 0 ? PortType.Socket : PortType.Thread112, 300) with { Room = new Room(100_000, 100_000, 100_000, []) };
            plan = PlanEditor.SetRoom(plan, plan.Room);
            for (int step = 0; step < 40; step++)
            {
                FreeConnection[] free = [.. PlanBuilder.FreeConnections(plan, Library)];
                PlanPiece[] pieces = Pieces(plan);
                string what;
                RoomPlan old = plan;
                if (free.Length == 0 || (pieces.Length > 0 && random.Next(4) == 0))
                {
                    PlanPiece piece = pieces[random.Next(pieces.Length)];
                    what = $"remove {piece}";
                    plan = PlanBuilder.Remove(plan, Library, [piece]);
                }
                else if (random.Next(4) == 0 && free.Length > 1)
                {
                    FreeConnection[] two = random.GetItems(free, 2);
                    what = $"connect {two[0]} and {two[1]}";
                    try
                    {
                        // A course that is too tight is shown to the user with its error; here only the others count.
                        plan = PlanBuilder.Proposals(plan, Library, two[0].Target, two[1].Target).Select(p => p.Plan).FirstOrDefault(p => Errors(p).Length == 0) ?? plan;
                    }
                    catch (PlanException)
                    {
                    }
                }
                else if (random.Next(6) == 0 && plan.Routes.FirstOrDefault(r => r.Parts.Count > 0) is { } run)
                {
                    what = $"move a part of {run.Id}";
                    plan = PlanBuilder.MovePart(plan, Library, run.Id, 0, run.Parts[0].Coordinate + random.Next(-300, 300));
                }
                else if (random.Next(3) == 0 && pieces.Where(p => PlanBuilder.CanTurn(plan, p)).ToArray() is { Length: > 0 } turnable)
                {
                    PlanPiece piece = turnable[random.Next(turnable.Length)];
                    double angle = random.Next(3) == 0 ? Math.Round(random.NextDouble() * 360, 1) : random.Next(24) * PlanBuilder.TurnStep;
                    what = $"turn {piece} to {angle}";
                    try
                    {
                        // A connected branch on the turned part can become too tight; the user sees it with its error.
                        RoomPlan turned = PlanBuilder.Turn(plan, piece, angle);
                        plan = Errors(turned).Length > 0 && plan.Routes.Any(r => !r.HasOpenEnd) ? plan : turned;
                    }
                    catch (PlanException)
                    {
                    }
                }
                else if (random.Next(8) == 0 && plan.Routes.All(r => r.HasOpenEnd))
                {
                    Device device = plan.Devices[random.Next(2)];
                    what = $"move {device.Name}";
                    plan = PlanEditor.Update(plan, device with { Turns = random.Next(4), Position = device.Position + new Vec3(random.Next(-90, 90), random.Next(-90, 90), random.Next(-90, 90)) });
                }
                else if (random.Next(8) == 0 && plan.Routes.All(r => r.HasOpenEnd))
                {
                    Device device = plan.Devices[random.Next(2)];
                    (int axis, int angle) = (random.Next(3), random.Next(-11, 12) * 15);
                    what = $"turn {device.Name} around {axis} by {angle}";
                    plan = DeviceTurning.Turn(plan, device.Id, axis, angle);
                }
                else
                {
                    FreeConnection connection = free[random.Next(free.Length)];
                    IReadOnlyList<PartOffer> offers = PlanBuilder.Offers(plan, Library, connection.Target);
                    PartOffer offer = offers[random.Next(offers.Count)];
                    what = $"attach {offer.Part.Id} {offer.Direction} {offer.AtBranch} at {connection}";
                    (plan, _, _) = PlanBuilder.Attach(plan, Library, connection.Target, offer);
                }

                try
                {
                    Check(plan);
                }
                catch (Exception exception)
                {
                    Assert.Fail($"seed {seed}, step {step}, {what}: {exception.Message}\n{PlanFile.Write(old)}");
                }
            }
        });
    }

    [Fact]
    public void A_run_cannot_lead_back_into_itself()
    {
        (RoomPlan plan, PlanTarget next) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        (plan, next) = Put(plan, next, PlanParts.Tee, Vec3.UnitZ);
        (plan, PlanTarget branch) = Put(plan, new TeeTarget(1, 0), PlanParts.Pipe);

        Assert.Throws<PlanException>(() => PlanBuilder.Proposals(plan, Library, branch, next));
    }

    [Fact]
    public void Plans_without_open_ends_keep_their_format()
    {
        Assert.DoesNotContain("\"version\": 6", PlanFile.Write(PlanTemplates.ExampleWithPool()), StringComparison.Ordinal);
        (RoomPlan plan, _) = Put(Two(), new PortTarget(1, 0), PlanParts.Pipe);
        Assert.Contains("\"version\": 6", PlanFile.Write(plan), StringComparison.Ordinal);
    }
}
