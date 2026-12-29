using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;

namespace AnWaPipe.Core.Rooms;

/// <summary>A connection of the plan that is still free.</summary>
/// <param name="Point">The rim or face of the connection, or the end of the pipe.</param>
/// <param name="Direction">Direction in which the next part follows.</param>
public sealed record FreeConnection(PlanTarget Target, Vec3 Point, Vec3 Direction);

/// <summary>A part that fits to a free connection.</summary>
/// <param name="Direction">
/// The direction across the pipe into which an elbow or the branch of a tee leads, or null for a part that has only one
/// way. An elbow of 45° leads forwards as well.
/// </param>
/// <param name="AtBranch">True when the pipe goes into the branch of a tee; the direction is then the one of its run.</param>
public sealed record PartOffer(Part Part, Vec3? Direction = null, bool AtBranch = false);

/// <summary>Builds pipe runs by hand, part by part. Every method returns a new plan.</summary>
public static partial class PlanBuilder
{
    /// <summary>Cut length of a new pipe.</summary>
    public const double UsualLength = 500;

    private const double Tolerance = 0.5;

    /// <summary>All free connections: of devices, at open ends and at tees.</summary>
    public static IEnumerable<FreeConnection> FreeConnections(RoomPlan plan, PartLibrary library)
    {
        foreach (Device device in plan.Devices)
        {
            for (int port = 0; port < device.Ports.Count; port++)
            {
                if (!PlanEditor.IsConnected(plan, device.Id, port))
                {
                    yield return new FreeConnection(new PortTarget(device.Id, port), device.PortPoint(port), device.PortDirection(port));
                }
            }
        }

        foreach (PipeRoute route in plan.Routes)
        {
            foreach ((RouteEnd end, bool atStart) in new[] { (route.Start, true), (route.End, false) })
            {
                if (end is OpenEnd { Kind: not OpenEndKind.Cap } open)
                {
                    yield return new FreeConnection(new OpenTarget(route.Id, atStart), open.Point, -open.Direction);
                }
            }

            for (int i = 0; i < route.Parts.Count; i++)
            {
                InlinePart inline = route.Parts[i];
                if (inline.Section < route.SectionCount && library.Parts.FirstOrDefault(p => p.Id == inline.PartId) is { Data.Kind: PartKind.Tee } tee)
                {
                    Vec3 branch = inline.UpIn(route);
                    yield return new FreeConnection(new TeeTarget(route.Id, i), route.PointAt(inline.Section, inline.Coordinate) + (branch * Branch(tee).RimDistance), branch);
                }
            }
        }
    }

    /// <summary>The parts that fit to a free connection. A target in the middle of a pipe has none.</summary>
    public static IReadOnlyList<PartOffer> Offers(RoomPlan plan, PartLibrary library, PlanTarget target)
    {
        Part pipe = library.Standard(PlanParts.Pipe);
        if (FreeConnections(plan, library).FirstOrDefault(o => o.Target == target) is not { } opening)
        {
            return [];
        }

        if (target is PortTarget port && plan.FindDevice(port.Device)!.Ports[port.Port].Type is var type && type != PortType.Socket)
        {
            return PlanParts.AdapterFor(library, type) is { } adapter ? [new PartOffer(adapter)] : [];
        }

        if (target is not OpenTarget { Route: int id, AtStart: bool atStart } || plan.FindRoute(id) is not { } route
            || (atStart ? route.Start : route.End) is not OpenEnd { Kind: OpenEndKind.Pipe })
        {
            return [new PartOffer(pipe)];
        }

        if (route.Hose is not null)
        {
            // A hose is continued with a coupling or valve; elbows belong to pipes.
            return [.. Straight()];
        }

        Vec3[] across = PipeRoute.IsSlanted(Vec3.Zero, opening.Direction)
            ? [.. Enumerable.Range(0, 4).Select(turns => InlinePart.Up(opening.Direction, turns))]
            : [.. Enumerable.Range(0, 3).Where(a => a != opening.Direction.MainAxis()).SelectMany(a => new[] { Vec3.Along(a), Vec3.Along(a, -1) })];
        Part elbow = library.Standard(PlanParts.Elbow);
        Part tee = library.Standard(PlanParts.Tee);
        return
        [
            .. across.Select(d => new PartOffer(elbow, d)),
            .. across.Select(d => new PartOffer(library.Standard(PlanParts.Elbow45), d)),
            .. across.Select(d => new PartOffer(tee, d)),
            .. across.Where(d => d[d.MainAxis()] > 0).Select(d => new PartOffer(tee, d, AtBranch: true)),
            .. Straight(),
            new PartOffer(library.Standard(PlanParts.Cap))
        ];

        IEnumerable<PartOffer> Straight() => PlanParts.Insertable(library).Where(p => PlanParts.SplitsPipe(p) && p.Data.Kind != PartKind.Tee).Select(p => new PartOffer(p));
    }

    /// <summary>
    /// Puts a part to a free connection. A pipe keeps its length when a fitting is put to its end, unless it is too short
    /// for the sockets on both sides.
    /// </summary>
    /// <param name="length">Cut length of a pipe.</param>
    /// <returns>The plan, the run with the new part, and the connection that follows, or null after a cap.</returns>
    /// <exception cref="PlanException">The part does not fit.</exception>
    public static (RoomPlan Plan, int Route, PlanTarget? Next) Attach(RoomPlan plan, PartLibrary library, PlanTarget target, PartOffer offer, double length = UsualLength)
    {
        // An elbow or tee can also lead into any other direction across its pipe.
        PartOffer[] offers = [.. Offers(plan, library, target).Where(o => o.Part.Id == offer.Part.Id && o.AtBranch == offer.AtBranch && o.Direction is null == offer.Direction is null)];
        if (offers.Length == 0 || (offer.Direction is { } wanted && !offers.Any(o => o.Direction == wanted)
            && (Math.Abs(wanted.Length - 1) > 1e-6 || Math.Abs(wanted.Dot(FreeConnections(plan, library).First(f => f.Target == target).Direction)) > 1e-6)))
        {
            throw new PlanException(L.T("This part does not fit to the connection."));
        }

        if (offer.Part.Data.Kind == PartKind.Pipe)
        {
            return AttachPipe(plan, library, target, length);
        }

        plan = PlanExtras.TakePart(plan, offer.Part.Id);
        if (target is PortTarget port)
        {
            return AttachAdapter(plan, library, port);
        }

        // From here on the part goes to the end of a pipe. A run that is open at its start is turned while it grows.
        var open = (OpenTarget)target;
        if (open.AtStart)
        {
            plan = RouteChain.Reverse(plan, open.Route);
            (plan, int id, PlanTarget? next) = AttachToEnd(plan, WithRoomFor(plan, library, open.Route, offer), offer);
            plan = RouteChain.Reverse(plan, open.Route);
            return (plan, id, next is OpenTarget o && o.Route == open.Route ? o with { AtStart = true } : next);
        }

        return AttachToEnd(plan, WithRoomFor(plan, library, open.Route, offer), offer);
    }

    /// <summary>The run with a pipe at its end that is long enough for the socket of the new part.</summary>
    private static PipeRoute WithRoomFor(RoomPlan plan, PartLibrary library, int id, PartOffer offer)
    {
        PipeRoute route = plan.FindRoute(id)!;
        double depth = offer.Part.Connections.First(c => c.Type == ConnectionType.Socket).Depth;
        if (PlanModel.Create(plan, library).Pipes.LastOrDefault(p => p.Route == id) is not { } pipe || pipe.Pipe.Length.Visible >= depth)
        {
            return route;
        }

        Vec3 end = route.Points[^1] + (route.Direction(route.SectionCount - 1) * (depth - pipe.Pipe.Length.Visible));
        return route with { End = ((OpenEnd)route.End) with { Point = end }, Points = [.. route.Points.SkipLast(1), end] };
    }

    private static (RoomPlan Plan, int Route, PlanTarget? Next) AttachPipe(RoomPlan plan, PartLibrary library, PlanTarget target, double length)
    {
        FreeConnection opening = FreeConnections(plan, library).First(o => o.Target == target);
        double depth = target switch
        {
            PortTarget port => plan.FindDevice(port.Device)!.Ports[port.Port].SocketDepth ?? PlanModel.AssumedSocketDepth,
            TeeTarget => Branch(library.Standard(PlanParts.Tee)).Depth,
            _ => FreeSocket(plan, library, opening)?.Depth ?? 0
        };
        if (!double.IsFinite(length) || length <= depth || length > 100_000)
        {
            throw new PlanException(L.F($"The pipe has to be longer than the socket, which is {depth} mm deep."));
        }

        Vec3 end = opening.Point + (opening.Direction * (length - depth));
        var open = new OpenEnd(end, -opening.Direction);
        if (target is OpenTarget free)
        {
            PipeRoute old = plan.FindRoute(free.Route)!;
            PipeRoute longer = free.AtStart
                ? old with { Start = open, Points = [end, .. old.Points.Skip(1)] }
                : old with { End = open, Points = [.. old.Points.SkipLast(1), end] };
            return (PlanEditor.Replace(plan, longer), old.Id, free);
        }

        int id = PlanEditor.NextId(plan);
        RouteEnd start;
        Vec3 from = opening.Point;
        if (target is TeeTarget tee)
        {
            PipeRoute host = plan.FindRoute(tee.Route)!;
            InlinePart part = host.Parts[tee.Part];
            start = new BranchEnd(host.Id, part.Section, part.Coordinate, opening.Direction);
            from = host.PointAt(part.Section, part.Coordinate);
            plan = PlanEditor.RemovePart(plan, tee.Route, tee.Part);
        }
        else
        {
            var port = (PortTarget)target;
            start = new PortEnd(port.Device, port.Port);
        }

        var route = new PipeRoute(id, L.F($"Pipe run {id}"), start, open, [from, end], []);
        return (plan with { Routes = [.. plan.Routes, route] }, id, new OpenTarget(id, false));
    }

    private static (RoomPlan Plan, int Route, PlanTarget? Next) AttachAdapter(RoomPlan plan, PartLibrary library, PortTarget port)
    {
        const double Provisional = 1000;
        Device device = plan.FindDevice(port.Device)!;
        int id = PlanEditor.NextId(plan);
        Vec3 point = device.PortPoint(port.Port);
        Vec3 direction = device.PortDirection(port.Port);
        Vec3 end = point + (direction * Provisional);
        var route = new PipeRoute(id, L.F($"Pipe run {id}"), new PortEnd(port.Device, port.Port), new OpenEnd(end, -direction, OpenEndKind.Fitting), [point, end], []);
        return (Settle(plan with { Routes = [.. plan.Routes, route] }, library, id), id, new OpenTarget(id, false));
    }

    private static (RoomPlan Plan, int Route, PlanTarget? Next) AttachToEnd(RoomPlan plan, PipeRoute route, PartOffer offer)
    {
        Part part = offer.Part;
        int id = route.Id;
        Vec3 pipeEnd = route.Points[^1];
        Vec3 onwards = route.Direction(route.SectionCount - 1);
        if (part.Data.Kind == PartKind.Cap)
        {
            return (PlanEditor.Replace(plan, route with { End = new OpenEnd(pipeEnd, -onwards, OpenEndKind.Cap) }), id, null);
        }

        if (part.Data.Kind == PartKind.Elbow)
        {
            Connection socket = part.Connections[0];
            Vec3 way = PlanParts.Way(part, onwards, offer.Direction!.Value);
            Vec3 corner = pipeEnd + (onwards * socket.StopDistance);
            Vec3 rim = corner + (way * socket.RimDistance);
            return (PlanEditor.Replace(plan, route with { End = new OpenEnd(rim, -way, OpenEndKind.Fitting), Points = [.. route.Points.SkipLast(1), corner, rim] }), id, new OpenTarget(id, false));
        }

        if (offer.AtBranch)
        {
            Connection branch = Branch(part);
            Vec3 way = offer.Direction!.Value;
            Vec3 middle = pipeEnd + (onwards * branch.StopDistance);
            Vec3 first = middle - (way * Toward(part, -Vec3.UnitX).RimDistance);
            Vec3 last = middle + (way * Toward(part, Vec3.UnitX).RimDistance);
            int hostId = PlanEditor.NextId(plan);
            var host = new PipeRoute(
                hostId, L.F($"Pipe run {hostId}"), new OpenEnd(first, way, OpenEndKind.Fitting), new OpenEnd(last, -way, OpenEndKind.Fitting), [first, last], []);
            plan = PlanEditor.Replace(plan, route with { End = new BranchEnd(hostId, 0, middle[way.MainAxis()], -onwards), Points = [.. route.Points.SkipLast(1), middle] });
            return (plan with { Routes = [.. plan.Routes, host] }, hostId, new OpenTarget(hostId, false));
        }

        Vec3 centre = pipeEnd + (onwards * Toward(part, -Vec3.UnitX).StopDistance);
        Vec3 free = centre + (onwards * Toward(part, Vec3.UnitX).RimDistance);
        int section = route.SectionCount - 1;
        var inline = new InlinePart(part.Id, section, centre[onwards.MainAxis()]);
        return (PlanEditor.Replace(plan, route with
        {
            End = new OpenEnd(free, -onwards, OpenEndKind.Fitting),
            Points = [.. route.Points.SkipLast(1), free],
            Parts = [.. route.Parts, offer.Direction is { } up ? inline.Towards(onwards, up) : inline]
        }), id, new OpenTarget(id, false));
    }

    /// <summary>
    /// The plan with every useful connection of two targets. A pipe with an open end takes the length that the
    /// connection needs, so the proposals begin at the fitting before it.
    /// </summary>
    /// <returns>The proposals, the best one first, and the id of the new or continued run in each of them.</returns>
    /// <exception cref="PlanException">The targets cannot be connected.</exception>
    public static IReadOnlyList<(RoomPlan Plan, int Route)> Proposals(RoomPlan plan, PartLibrary library, PlanTarget start, PlanTarget end, HoseRun? hose = null)
    {
        if (start == end)
        {
            throw new PlanException(L.T("Choose two different connections."));
        }

        if (start is OpenTarget && RouteOf(start) == RouteOf(end) || end is OpenTarget && RouteOf(start) == RouteOf(end))
        {
            throw new PlanException(L.T("A pipe run cannot lead back into itself."));
        }

        if (new[] { start, end }.OfType<OpenTarget>().Any(o => plan.FindRoute(o.Route)!.Hose is not null))
        {
            hose = new HoseRun();
        }

        List<(InlinePart Part, Vec3 Point)> around = [];
        string? name = null;
        (plan, start) = WithoutLastPipe(plan, library, start, around, ref name);
        (plan, end) = WithoutLastPipe(plan, library, end, around, ref name);
        return [.. PlanEditor.Proposals(plan, start, end, hose).Select(p =>
        {
            int id = PlanEditor.NewRoute(p, start, end);
            PipeRoute route = p.FindRoute(id)!;

            // Clips and saddles stay where the pipe still runs.
            List<InlinePart> kept = [];
            foreach ((InlinePart part, Vec3 point) in around)
            {
                (int section, double coordinate) = PlanEditor.Nearest(route.Points, point);
                if ((route.PointAt(section, coordinate) - point).Length < Tolerance)
                {
                    kept.Add(part with { Section = section, Coordinate = coordinate });
                }
            }

            string kind = start is OpenTarget || end is OpenTarget || name is null ? route.Name : name;
            return (PlanEditor.Replace(p, route with { Name = kind, Parts = [.. route.Parts, .. kept] }), id);
        })];

        static int? RouteOf(PlanTarget target) => target switch
        {
            OpenTarget open => open.Route,
            TeeTarget tee => tee.Route,
            PipeTarget pipe => pipe.Route,
            _ => null
        };
    }

    /// <summary>True when two free connections face each other in one line, so that one pipe joins them.</summary>
    public static bool AreInLine(RoomPlan plan, PartLibrary library, PlanTarget start, PlanTarget end)
    {
        List<(InlinePart, Vec3)> around = [];
        string? name = null;
        (plan, start) = WithoutLastPipe(plan, library, start, around, ref name);
        (plan, end) = WithoutLastPipe(plan, library, end, around, ref name);
        FreeConnection[] free = [.. FreeConnections(plan, library)];
        return free.FirstOrDefault(f => f.Target == start) is { } a && free.FirstOrDefault(f => f.Target == end) is { } b
            && (b.Point - a.Point) is var gap && (gap - (a.Direction * gap.Length)).Length < 0.01 && (a.Direction + b.Direction).Length < 1e-6;
    }

    /// <summary>Takes off a pipe with an open end. A pipe that hangs on nothing stays, and the connection continues it.</summary>
    private static (RoomPlan Plan, PlanTarget Target) WithoutLastPipe(RoomPlan plan, PartLibrary library, PlanTarget target, List<(InlinePart Part, Vec3 Point)> around, ref string? name)
    {
        if (target is not OpenTarget { Route: int id, AtStart: bool atStart } || plan.FindRoute(id) is not { } route
            || (atStart ? route.Start : route.End) is not OpenEnd { Kind: OpenEndKind.Pipe })
        {
            return (plan, target);
        }

        PlanModel model = PlanModel.Create(plan, library);
        PlannedPipe[] pipes = [.. model.Pipes.Where(p => p.Route == id)];
        if (pipes.Length == 0 || (pipes.Length == 1 && (atStart ? route.End : route.Start) is OpenEnd))
        {
            return (plan, target);
        }

        PlannedPipe pipe = atStart ? pipes[0] : pipes[^1];
        RouteEnd other = atStart ? route.End : route.Start;
        (RoomPlan rest, int? before, int? after) = RemoveRun(plan, library, model, pipe);
        PipeRoute[] left = [.. new[] { before, after }.OfType<int>().Select(i => rest.FindRoute(i)!)];
        around.AddRange(route.Parts.Where(p => !PlanParts.SplitsPipe(library[p.PartId]))
            .Where(p => (route.PointAt(p.Section, p.Coordinate) - pipe.Pipe.Placement.Origin).Dot(pipe.Pipe.Placement.XAxis) is var along && along > 0 && along < pipe.Pipe.Length.Cut
                && (pipe.Pipe.Placement.Point(new Vec3(along, 0, 0)) - route.PointAt(p.Section, p.Coordinate)).Length < 1)
            .Select(p => (p, route.PointAt(p.Section, p.Coordinate))));
        if (left.Length > 0)
        {
            return (rest, new OpenTarget(left[0].Id, atStart));
        }

        name = route.Name;
        return other switch
        {
            PortEnd port => (rest, new PortTarget(port.Device, port.Port)),
            BranchEnd branch => (rest, new TeeTarget(branch.Route, rest.FindRoute(branch.Route)!.Parts.Count - 1)),
            _ => (plan, target)
        };
    }

    /// <summary>True for a piece that can be taken out. A coupling between two stock pipes follows from their length.</summary>
    public static bool CanRemove(PlanModel model, PlanPiece piece) => !(Find(model, piece) is int fitting && !piece.IsPipe && IsAutomatic(model, fitting));

    /// <summary>
    /// Takes pieces out. Pipes in one line on both sides of a fitting become one pipe; what loses its connection gets an
    /// open end, and a run without any part disappears.
    /// </summary>
    public static RoomPlan Remove(RoomPlan plan, PartLibrary library, IEnumerable<PlanPiece> pieces)
    {
        // Pipes first: without them the other pieces still have their place.
        foreach (PlanPiece piece in pieces.OrderByDescending(p => p.IsPipe).ThenByDescending(p => p.InlinePart))
        {
            PlanModel model = PlanModel.Create(plan, library);
            if (Find(model, piece) is not int index)
            {
                continue;
            }

            if (piece.IsPipe)
            {
                plan = RemoveRun(plan, library, model, model.Pipes[index]).Plan;
            }
            else if (!IsAutomatic(model, index))
            {
                plan = RemoveFitting(plan, library, model, index);
            }
        }

        return plan;
    }

    private static int? Find(PlanModel model, PlanPiece piece)
    {
        int index = piece.IsPipe
            ? model.Pipes.ToList().FindIndex(p => IsHere(p.Pipe.Placement.Origin))
            : model.Fittings.ToList().FindIndex(f => IsHere(f.Fitting.Placement.Origin) && f.Fitting.Fitting.Id == piece.Article);
        return index < 0 ? null : index;

        bool IsHere(Vec3 origin) => (origin - piece.Place).Length < Tolerance;
    }

    /// <summary>Takes a pipe or a hose out of its run. The fittings beside it stay, except the clamps of a hose.</summary>
    private static (RoomPlan Plan, int? Before, int? After) RemoveRun(RoomPlan plan, PartLibrary library, PlanModel model, PlannedPipe pipe)
    {
        PipeRoute route = plan.FindRoute(pipe.Route)!;
        if (route.Hose is not null && !pipe.Pipe.IsHose)
        {
            // The short pipe in a clamp belongs to the clamp.
            return Unclamp(plan, library, model, route, pipe.Pipe.Placement.Origin);
        }

        if (pipe.IsDiagonal)
        {
            return RemoveDiagonal(plan, library, model, route, model.Fittings[pipe.Pipe.StartFitting]);
        }

        return RouteChain.Split(plan, route.Id, Beside(pipe.Pipe.StartFitting, true), Beside(pipe.Pipe.EndFitting, false), library.Standard(PlanParts.Tee).Id);

        // The cut at the fitting beside the pipe, or at the end of the pipe behind a coupling that follows from the length.
        RouteCut? Beside(int fitting, bool before)
        {
            if (fitting < 0 || model.Fittings[fitting].Route != route.Id || IsClamp(model, fitting) || IsEndOf(model, route, fitting, before))
            {
                return null;
            }

            if (IsAutomatic(model, fitting))
            {
                return Neighbour(model, route, fitting, before);
            }

            PlacedFitting placed = model.Fittings[fitting].Fitting;
            Vec3 direction = before ? pipe.Pipe.Placement.XAxis : -pipe.Pipe.EndDirection;
            int socket = SocketTowards(placed, direction);
            Vec3 rim = placed.RimPoint(socket);
            return new RouteCut(pipe.Pipe.IsHose ? PlanEditor.Nearest(route.Points, rim).Section : pipe.Section, rim, OpenEndKind.Fitting);
        }
    }

    /// <summary>True for the cap at the side; without its pipe it is not needed.</summary>
    private static bool IsEndOf(PlanModel model, PipeRoute route, int fitting, bool before) =>
        (before ? route.Start : route.End) is OpenEnd { Kind: OpenEndKind.Cap } && model.Fittings[fitting].Fitting.Fitting.Data.Kind == PartKind.Cap;

    private static RoomPlan RemoveFitting(RoomPlan plan, PartLibrary library, PlanModel model, int index)
    {
        PlannedFitting fitting = model.Fittings[index];
        PipeRoute route = plan.FindRoute(fitting.Route)!;
        Part part = fitting.Fitting.Fitting;
        Vec3 place = fitting.Fitting.Placement.Origin;
        if (part.Data.Kind == PartKind.Cap)
        {
            bool atStart = route.Start is OpenEnd { Kind: OpenEndKind.Cap } start && (start.Point - place).Length < Tolerance;
            return PlanEditor.Replace(plan, atStart
                ? route with { Start = ((OpenEnd)route.Start) with { Kind = OpenEndKind.Pipe } }
                : route with { End = ((OpenEnd)route.End) with { Kind = OpenEndKind.Pipe } });
        }

        if (!PlanParts.IsAtPipeEnd(part))
        {
            return PlanEditor.RemovePart(plan, route.Id, fitting.InlinePart!.Value);
        }

        if (IsClamp(model, index))
        {
            return Unclamp(plan, library, model, route, place).Plan;
        }

        if (model.Pipes.Any(p => p.IsDiagonal && (p.Pipe.StartFitting == index || p.Pipe.EndFitting == index)))
        {
            return RemoveDiagonal(plan, library, model, route, fitting).Plan;
        }

        // A tee with a pipe in its branch: this pipe gets an open end and keeps its length.
        if (part.Data.Kind == PartKind.Tee && fitting.InlinePart is null)
        {
            Vec3 branch = fitting.Fitting.Placement.ZAxis;
            foreach (PipeRoute other in plan.Routes)
            {
                foreach ((RouteEnd end, bool atStart) in new[] { (other.Start, true), (other.End, false) })
                {
                    if (end is BranchEnd b && b.Route == route.Id && (b.Direction - branch).Length < 1e-6 && (plan.Locate(b)!.Value.Point - place).Length < Tolerance)
                    {
                        return RemoveTee(Detach(plan, model, other, atStart), library, b);
                    }
                }
            }
        }

        bool straight = part.Data.Kind != PartKind.Elbow;
        RouteCut? before = Neighbour(model, route, index, true);
        RouteCut? after = Neighbour(model, route, index, false);
        if (straight && before is not null && after is not null)
        {
            return fitting.InlinePart is int inline ? PlanEditor.RemovePart(plan, route.Id, inline) : plan;
        }

        return RouteChain.Split(plan, route.Id, before, after, library.Standard(PlanParts.Tee).Id).Plan;
    }

    /// <summary>Removes the tee whose branch is gone: it joins its pipes or ends its run.</summary>
    private static RoomPlan RemoveTee(RoomPlan plan, PartLibrary library, BranchEnd tee)
    {
        PipeRoute route = plan.FindRoute(tee.Route)!;

        // As a part of its run the tee can be treated like every other fitting.
        plan = PlanEditor.Replace(plan, route with { Parts = [.. route.Parts, new InlinePart(library.Standard(PlanParts.Tee).Id, tee.Section, tee.Coordinate)] });
        PlanModel model = PlanModel.Create(plan, library);
        int index = model.Fittings.ToList().FindIndex(f => f.Route == route.Id && f.InlinePart == route.Parts.Count);
        return RemoveFitting(plan, library, model, index);
    }

    /// <summary>Gives the branch of a tee an open end in place of the tee. Without a pipe nothing is left of it.</summary>
    private static RoomPlan Detach(RoomPlan plan, PlanModel model, PipeRoute branch, bool atStart)
    {
        PlannedPipe[] pipes = [.. model.Pipes.Where(p => p.Route == branch.Id)];
        if (pipes.Length == 0)
        {
            return PlanEditor.RemoveRoute(plan, branch.Id);
        }

        PipeRoute changed;
        if (atStart)
        {
            Vec3 point = pipes[0].Pipe.Placement.Origin;
            changed = branch with
            {
                Start = new OpenEnd(point, branch.Direction(0)),
                Points = [point, .. branch.Points.Skip(1)],
                Hose = branch.Hose is { } hose ? hose with { ClampStart = false } : null
            };
        }
        else
        {
            Vec3 point = pipes[^1].Pipe.End;
            changed = branch with
            {
                End = new OpenEnd(point, -branch.Direction(branch.SectionCount - 1)),
                Points = [.. branch.Points.SkipLast(1), point],
                Hose = branch.Hose is { } hose ? hose with { ClampEnd = false } : null
            };
        }

        return PlanEditor.Replace(plan, changed);
    }

    /// <summary>Removes two 45° elbows with the diagonal pipe between them.</summary>
    private static (RoomPlan Plan, int? Before, int? After) RemoveDiagonal(RoomPlan plan, PartLibrary library, PlanModel model, PipeRoute route, PlannedFitting elbow)
    {
        int first = IndexOf(elbow.Fitting.Placement.Origin);
        int last = first;
        while (DiagonalAt(first, before: true) is { } pipe)
        {
            first = pipe.Pipe.StartFitting;
        }

        while (DiagonalAt(last, before: false) is { } pipe)
        {
            last = pipe.Pipe.EndFitting;
        }

        return RouteChain.Split(plan, route.Id, Neighbour(model, route, first, true), Neighbour(model, route, last, false), library.Standard(PlanParts.Tee).Id);

        int IndexOf(Vec3 place) => model.Fittings.ToList().FindIndex(f => f.Route == route.Id && (f.Fitting.Placement.Origin - place).Length < Tolerance);

        PlannedPipe? DiagonalAt(int fitting, bool before) => model.Pipes.FirstOrDefault(p => p.Route == route.Id
            && (before ? p.Pipe.EndFitting : p.Pipe.StartFitting) == fitting && p.IsDiagonal);
    }

    /// <summary>Removes a clamp with its short pipe and adapter; the hose gets an open end there.</summary>
    private static (RoomPlan Plan, int? Before, int? After) Unclamp(RoomPlan plan, PartLibrary library, PlanModel model, PipeRoute route, Vec3 place)
    {
        PlannedPipe[] hoses = [.. model.Pipes.Where(p => p.Route == route.Id && p.Pipe.IsHose)];
        if (hoses.Length == 0)
        {
            return (PlanEditor.RemoveRoute(plan, route.Id), null, null);
        }

        Vec3 start = hoses[0].Pipe.Placement.Origin;
        Vec3 end = hoses[^1].Pipe.End;
        bool atStart = (start - place).Length < (end - place).Length;
        string tee = library.Standard(PlanParts.Tee).Id;
        return atStart
            ? RouteChain.Split(plan, route.Id, null, new RouteCut(0, start, OpenEndKind.Pipe), tee)
            : RouteChain.Split(plan, route.Id, new RouteCut(route.SectionCount - 1, end, OpenEndKind.Pipe), null, tee);
    }

    /// <summary>The cut at the end of the pipe beside a fitting, or null without a pipe there.</summary>
    private static RouteCut? Neighbour(PlanModel model, PipeRoute route, int fitting, bool before)
    {
        PlannedPipe? pipe = model.Pipes.FirstOrDefault(p => p.Route == route.Id && (before ? p.Pipe.EndFitting : p.Pipe.StartFitting) == fitting);
        if (pipe is null)
        {
            return null;
        }

        Vec3 point = before ? pipe.Pipe.End : pipe.Pipe.Placement.Origin;
        return new RouteCut(pipe.Pipe.IsHose ? PlanEditor.Nearest(route.Points, point).Section : pipe.Section, point, OpenEndKind.Pipe);
    }

    private static bool IsClamp(PlanModel model, int fitting) =>
        model.Fittings[fitting].InlinePart is null && model.Fittings[fitting].Fitting.Fitting.Data.Kind is PartKind.ClampSpigot or PartKind.ClampThread;

    /// <summary>True for a coupling between two pipes that the plan has added because no stock pipe is long enough.</summary>
    private static bool IsAutomatic(PlanModel model, int fitting) =>
        model.Fittings[fitting] is { InlinePart: null, Fitting.Fitting.Data.Kind: PartKind.Coupling }
        && model.Pipes.Any(p => p.Pipe.EndFitting == fitting) && model.Pipes.Any(p => p.Pipe.StartFitting == fitting);

    /// <summary>The parts that can take the place of a part in a pipe: the ones that are connected in the same way.</summary>
    public static IReadOnlyList<Part> Alternatives(PartLibrary library, InlinePart part)
    {
        Part old = library[part.PartId];
        return [.. PlanParts.Insertable(library).Where(p => p.Id != old.Id && PlanParts.SplitsPipe(p) == PlanParts.SplitsPipe(old))];
    }

    /// <summary>Puts another part in the place of one. The pipes beside it get the length that the new part needs.</summary>
    /// <exception cref="PlanException">The parts are connected in different ways.</exception>
    public static RoomPlan Swap(RoomPlan plan, PartLibrary library, int route, int index, string partId)
    {
        InlinePart part = plan.FindRoute(route)!.Parts[index];
        if (!Alternatives(library, part).Any(p => p.Id == partId))
        {
            throw new PlanException(L.T("This part does not fit to the connection."));
        }

        // Only a valve can be closed.
        plan = PlanEditor.UpdatePart(PlanExtras.TakePart(plan, partId), route, index, part with { PartId = partId, IsClosed = part.IsClosed && library[partId].Data.Kind == PartKind.BallValve });
        return Settle(plan, library, route);
    }

    /// <summary>Moves a part along its pipe as far as the pipes beside it have room. With an open end behind it, the end moves along.</summary>
    public static RoomPlan MovePart(RoomPlan plan, PartLibrary library, int route, int index, double coordinate)
    {
        PipeRoute run = plan.FindRoute(route)!;
        InlinePart part = run.Parts[index];
        int axis = run.Axis(part.Section);
        double a = run.Points[part.Section][axis];
        double b = run.Points[part.Section + 1][axis];
        PlanModel model = PlanModel.Create(plan, library);
        int fitting = model.Fittings.ToList().FindIndex(f => f.Route == route && f.InlinePart == index);
        if (fitting < 0 || !PlanParts.SplitsPipe(library[part.PartId]))
        {
            return PlanEditor.UpdatePart(plan, route, index, part with { Coordinate = Math.Clamp(coordinate, Math.Min(a, b), Math.Max(a, b)) });
        }

        double? before = Room(model, fitting, true);
        double? after = Room(model, fitting, false);
        bool endsHere = part.Section == run.SectionCount - 1 && run.End is OpenEnd { Kind: OpenEndKind.Fitting } && after is null;
        bool startsHere = part.Section == 0 && run.Start is OpenEnd { Kind: OpenEndKind.Fitting } && before is null;
        if (endsHere && startsHere)
        {
            return PlanEditor.MoveSection(plan, route, part.Section, axis, a + coordinate - part.Coordinate);
        }

        if ((before is null && !startsHere) || (after is null && !endsHere))
        {
            // The part does not fit where it is; it can go anywhere in its section.
            return PlanEditor.UpdatePart(plan, route, index, part with { Coordinate = Math.Clamp(coordinate, Math.Min(a, b), Math.Max(a, b)) });
        }

        // In a slanted pipe the coordinate changes by less than the way along the pipe.
        double sign = run.Direction(part.Section)[axis];
        double along = Math.Clamp((coordinate - part.Coordinate) / sign, startsHere ? double.NegativeInfinity : -before!.Value, endsHere ? double.PositiveInfinity : after!.Value);
        plan = PlanEditor.UpdatePart(plan, route, index, part with { Coordinate = part.Coordinate + (along * sign) });
        return Settle(plan, library, route);
    }

    /// <summary>The visible length of pipe beside a fitting, up to the next one that has a fixed place; null without a pipe.</summary>
    private static double? Room(PlanModel model, int fitting, bool towardsStart)
    {
        double? room = null;
        int route = model.Fittings[fitting].Route;
        int from = fitting;
        while (model.Pipes.FirstOrDefault(p => p.Route == route && (towardsStart ? p.Pipe.EndFitting : p.Pipe.StartFitting) == from) is { } pipe)
        {
            room = (room ?? 0) + pipe.Pipe.Length.Visible;
            from = towardsStart ? pipe.Pipe.StartFitting : pipe.Pipe.EndFitting;
            if (from < 0 || !IsAutomatic(model, from))
            {
                break;
            }
        }

        return room;
    }

    /// <summary>The branch that is connected to a tee, or null when the piece is no tee with a branch.</summary>
    public static (PipeRoute Branch, bool AtStart, BranchEnd End)? BranchAt(RoomPlan plan, PlanPiece tee)
    {
        foreach (PipeRoute route in plan.Routes)
        {
            foreach ((RouteEnd end, bool atStart) in new[] { (route.Start, true), (route.End, false) })
            {
                if (end is BranchEnd branch && branch.Route == tee.Route && plan.Locate(branch) is { } place && (place.Point - tee.Place).Length < Tolerance)
                {
                    return (route, atStart, branch);
                }
            }
        }

        return null;
    }

    /// <summary>Moves a tee along its host as far as the pipes beside it have room. Its branch follows.</summary>
    public static RoomPlan MoveTee(RoomPlan plan, PartLibrary library, PlanPiece tee, double coordinate)
    {
        PlanModel model = PlanModel.Create(plan, library);
        if (BranchAt(plan, tee) is not { } branch || Find(model, tee) is not int fitting || tee.IsPipe
            || Room(model, fitting, true) is not double before || Room(model, fitting, false) is not double after)
        {
            return plan;
        }

        double sign = plan.FindRoute(tee.Route)!.Direction(branch.End.Section) is var d ? d[d.MainAxis()] : 1;
        BranchEnd moved = branch.End with { Coordinate = branch.End.Coordinate + (Math.Clamp((coordinate - branch.End.Coordinate) / sign, -before, after) * sign) };
        return PlanEditor.Reattach(PlanEditor.Replace(plan, branch.AtStart ? branch.Branch with { Start = moved } : branch.Branch with { End = moved }));
    }

    /// <summary>True for a pipe whose length the user can choose, because its run has an open end.</summary>
    public static bool CanSetLength(RoomPlan plan, PlannedPipe pipe) =>
        !pipe.Pipe.IsHose && plan.FindRoute(pipe.Route) is { HasOpenEnd: true, Hose: null }
        && !pipe.IsDiagonal;

    /// <summary>Changes the cut length of a pipe. Everything between it and the open end moves along.</summary>
    /// <exception cref="PlanException">The length is not possible.</exception>
    public static RoomPlan SetLength(RoomPlan plan, PlannedPipe pipe, double length)
    {
        PipeRoute route = plan.FindRoute(pipe.Route)!;
        double hidden = pipe.Pipe.Length.Cut - pipe.Pipe.Length.Visible;
        if (!CanSetLength(plan, pipe))
        {
            throw new PlanException(L.T("The length of this pipe follows from its connections."));
        }

        if (!double.IsFinite(length) || length <= hidden || length > 100_000)
        {
            throw new PlanException(L.F($"The pipe has to be longer than its sockets, which take {hidden} mm of it."));
        }

        Vec3 middle = pipe.Pipe.Placement.Point(new Vec3(pipe.Pipe.Length.Cut / 2, 0, 0));
        Vec3 by = pipe.Pipe.Placement.XAxis * (length - pipe.Pipe.Length.Cut);
        if (route.End is OpenEnd)
        {
            return PlanEditor.Reattach(RouteChain.Shift(plan, route, pipe.Section, (middle - route.Points[pipe.Section]).Length, by));
        }

        plan = RouteChain.Reverse(plan, route.Id);
        route = plan.FindRoute(route.Id)!;
        int section = route.SectionCount - 1 - pipe.Section;
        plan = RouteChain.Shift(plan, route, section, (middle - route.Points[section]).Length, -by);
        return PlanEditor.Reattach(RouteChain.Reverse(plan, route.Id));
    }

    /// <summary>Brings the open ends of a run to the rims of their fittings.</summary>
    private static RoomPlan Settle(RoomPlan plan, PartLibrary library, int id)
    {
        PlanModel model = PlanModel.Create(plan, library);
        PipeRoute route = plan.FindRoute(id)!;
        foreach (bool atStart in new[] { true, false })
        {
            if ((atStart ? route.Start : route.End) is not OpenEnd { Kind: OpenEndKind.Fitting } open)
            {
                continue;
            }

            // The outermost socket in the last section that opens towards the end; the elbow before it counts as well.
            Vec3 outside = -open.Direction;
            int section = atStart ? 0 : route.SectionCount - 1;
            Vec3 corner = route.Points[atStart ? 1 : section];
            Vec3? rim = model.Fittings.Where(f => f.Route == id && (f.Section == section || (f.Fitting.Placement.Origin - corner).Length < Tolerance))
                .SelectMany(f => Enumerable.Range(0, f.Fitting.Fitting.Connections.Count)
                    .Where(i => f.Fitting.Fitting.Connections[i].Type == ConnectionType.Socket && (f.Fitting.Direction(i) - outside).Length < 1e-6)
                    .Select(f.Fitting.RimPoint))
                .Where(p => (p - open.Point) is var gap && (gap - (outside * gap.Dot(outside))).Length < Tolerance)
                .OrderByDescending(p => p.Dot(outside)).Select(p => (Vec3?)p).FirstOrDefault();
            if (rim is not { } point)
            {
                continue;
            }

            route = atStart
                ? route with { Start = open with { Point = point }, Points = [point, .. route.Points.Skip(1)] }
                : route with { End = open with { Point = point }, Points = [.. route.Points.SkipLast(1), point] };
        }

        return PlanEditor.Replace(plan, route);
    }

    /// <summary>The free socket at an open end.</summary>
    private static Connection? FreeSocket(RoomPlan plan, PartLibrary library, FreeConnection opening)
    {
        foreach (PlannedFitting fitting in PlanModel.Create(plan, library).Fittings)
        {
            for (int i = 0; i < fitting.Fitting.Fitting.Connections.Count; i++)
            {
                if ((fitting.Fitting.RimPoint(i) - opening.Point).Length < Tolerance && (fitting.Fitting.Direction(i) - opening.Direction).Length < 1e-6)
                {
                    return fitting.Fitting.Fitting.Connections[i];
                }
            }
        }

        return null;
    }

    private static int SocketTowards(PlacedFitting fitting, Vec3 direction) =>
        Enumerable.Range(0, fitting.Fitting.Connections.Count).First(i => fitting.Fitting.Connections[i].Type is ConnectionType.Socket or ConnectionType.Clamp && (fitting.Direction(i) - direction).Length < 1e-6);

    private static Connection Branch(Part tee) => Toward(tee, Vec3.UnitZ);

    private static Connection Toward(Part part, Vec3 direction) => part.Connections.First(c => c.Type == ConnectionType.Socket && (c.Direction - direction).Length < 1e-6);
}
