using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Rooms;

/// <summary>
/// Something that a new pipe run can start or end at: a free port, or a point of an existing pipe run where a tee is
/// inserted.
/// </summary>
public abstract record PlanTarget;

public sealed record PortTarget(int Device, int Port) : PlanTarget;

public sealed record PipeTarget(int Route, int Section, double Coordinate) : PlanTarget;

/// <summary>The open end of a pipe run.</summary>
public sealed record OpenTarget(int Route, bool AtStart) : PlanTarget;

/// <summary>The open branch of a tee.</summary>
/// <param name="Part">Index in the parts of the pipe run.</param>
public sealed record TeeTarget(int Route, int Part) : PlanTarget;

/// <summary>Changes of a plan. Every method returns a new plan in which all pipe runs reach their ends again.</summary>
public static class PlanEditor
{
    public static RoomPlan Add(RoomPlan plan, Device device)
    {
        int id = plan.Devices.Select(d => d.Id).DefaultIfEmpty().Max() + 1;
        return plan with { Devices = [.. plan.Devices, Mount.Apply(plan, device with { Id = id })] };
    }

    /// <summary>Changes the room; devices in its walls and their pipe runs follow.</summary>
    public static RoomPlan SetRoom(RoomPlan plan, Room room) => Reattach(plan with { Room = room });

    /// <summary>Changes the pool with its built-in parts and their pipe runs. Without a pool they are removed.</summary>
    public static RoomPlan SetPool(RoomPlan plan, Pool? pool) => Reattach(plan with
    {
        Pool = pool is null ? null : pool with { WaterBelowRim = Math.Clamp(pool.WaterBelowRim, 0, pool.Depth) },
        Devices = pool is null ? [.. plan.Devices.Where(d => d.Mount is not { OnPool: true })] : plan.Devices
    });

    /// <summary>Moves a device; one that is built into a wall stays in this wall.</summary>
    public static RoomPlan MoveDevice(RoomPlan plan, int id, Vec3 position)
    {
        Device device = plan.FindDevice(id)!;
        return Update(plan, device with { Position = position, Mount = device.Mount?.At(plan, device, position) });
    }

    /// <summary>Replaces a device. Pipe runs follow its ports; runs on removed ports are removed.</summary>
    public static RoomPlan Update(RoomPlan plan, Device device) =>
        Reattach(plan with { Devices = [.. plan.Devices.Select(d => d.Id == device.Id ? device : d)] });

    public static RoomPlan RemoveDevice(RoomPlan plan, int id) =>
        Reattach(plan with { Devices = [.. plan.Devices.Where(d => d.Id != id)] });

    /// <summary>Puts a new device on the first free place along the front wall, at the height of its template.</summary>
    public static RoomPlan Place(RoomPlan plan, Device device)
    {
        const double Step = 50;
        const double Gap = 100;
        Vec3 half = device.Size * 0.5;
        string name = device.Name;
        for (int number = 2; plan.Devices.Any(d => d.Name == device.Name); number++)
        {
            device = device with { Name = $"{name} {number}" };
        }

        if (device.Mount is { } mount)
        {
            // Beside the devices that are already in this wall.
            bool floor = mount.Side == MountSide.Floor;
            Box3 wall = mount.OnPool && plan.Pool is { } pool ? pool.Bounds : plan.Room.Bounds;
            int axis = floor || mount.Side is MountSide.Front or MountSide.Back ? 0 : 1;
            for (double along = mount.Along; along <= wall.Max[axis] - wall.Min[axis]; along += Step)
            {
                Device placed = Mount.Apply(plan, device with { Mount = mount with { Along = along } });
                if (!plan.Devices.Any(d => d.Bounds.Intersects(Box3.Around(placed.Bounds.Min, placed.Bounds.Max, Gap / 2))))
                {
                    return Add(plan, placed);
                }
            }

            return Add(plan, device);
        }

        var gap = new Vec3(Gap, Gap, 0);
        for (double y = half.Y; y + half.Y <= plan.Room.Width; y += Step)
        {
            for (double x = half.X; x + half.X <= plan.Room.Length; x += Step)
            {
                Device placed = device with { Position = new Vec3(x, y, device.Position.Z) };
                var space = new Box3(placed.Bounds.Min - gap, placed.Bounds.Max + gap);
                if (!plan.Devices.Any(d => d.Bounds.Intersects(space)))
                {
                    return Add(plan, placed);
                }
            }
        }

        return Add(plan, device with { Position = new Vec3(plan.Room.Length / 2, plan.Room.Width / 2, device.Position.Z) });
    }

    /// <summary>Changes the size of a device; its ports keep their place in proportion, and on a head their height in it.</summary>
    public static RoomPlan Resize(RoomPlan plan, int id, Vec3 size)
    {
        Device device = plan.FindDevice(id)!;
        double height = size.Z - device.Size.Z;
        if (device.Head is { } head && size.Z <= head.Height)
        {
            return plan;
        }

        double Lift(double position) => device.Head is not null && position > device.BodyHeight ? position + height : Scale(position, 2);
        double Scale(double position, int axis) => Math.Round(position * size[axis] / device.Size[axis], 1);

        Vec3 Scaled(Vec3 value) => new(Scale(value.X, 0), Scale(value.Y, 1), Scale(value.Z, 2));

        // The head keeps its diameter.
        double Side(Vec3 position, int axis) => device.Head is not null && position.Z > device.BodyHeight ? position[axis] : Scale(position[axis], axis);
        return Update(plan, device with
        {
            Size = size,
            Bodies = device.Bodies is null ? null : [.. device.Bodies.Select(b => b with { Centre = Scaled(b.Centre), Size = Scaled(b.Size) })],
            Ports = [.. device.Ports.Select(p => p with { Position = new Vec3(Side(p.Position, 0), Side(p.Position, 1), Lift(p.Position.Z)) })]
        });
    }

    /// <summary>Removes a port with its pipe run; the runs on the other ports stay.</summary>
    public static RoomPlan RemovePort(RoomPlan plan, int id, int port)
    {
        RouteEnd Renumber(RouteEnd end) => end is PortEnd p && p.Device == id && p.Port > port ? p with { Port = p.Port - 1 } : end;
        bool IsHere(RouteEnd end) => end is PortEnd p && p.Device == id && p.Port == port;
        Device device = plan.FindDevice(id)!;
        return Reattach(plan with
        {
            Devices = [.. plan.Devices.Select(d => d.Id == id ? device with { Ports = [.. device.Ports.Where((_, i) => i != port)] } : d)],
            Routes = [.. plan.Routes.Where(r => !IsHere(r.Start) && !IsHere(r.End)).Select(r => r with { Start = Renumber(r.Start), End = Renumber(r.End) })]
        });
    }

    public static RoomPlan RemoveRoute(RoomPlan plan, int id) =>
        Reattach(plan with { Routes = [.. plan.Routes.Where(r => r.Id != id)] });

    public static bool IsConnected(RoomPlan plan, int device, int port) =>
        plan.Routes.Any(r => r.Start is PortEnd a && a.Device == device && a.Port == port || r.End is PortEnd b && b.Device == device && b.Port == port);

    /// <summary>Connects two targets with a new run of pipe, or of hose, along a proposed course.</summary>
    /// <param name="style">Not null for a full search inside the room instead of the simple courses.</param>
    /// <exception cref="PlanException">The targets cannot be connected.</exception>
    public static RoomPlan Connect(RoomPlan plan, PlanTarget start, PlanTarget end, HoseRun? hose = null, RouteStyle? style = null)
    {
        if (start == end)
        {
            throw new PlanException(L.T("Choose two different connections."));
        }

        foreach (PortTarget port in new[] { start, end }.OfType<PortTarget>())
        {
            if (IsConnected(plan, port.Device, port.Port))
            {
                throw new PlanException(L.T("This connection already has a pipe."));
            }
        }

        hose = MaterialOf(plan, start, end, hose);
        int id = NextId(plan);
        RouteEnd[] starts = [.. Ends(plan, start)];
        RouteEnd[] ends = [.. Ends(plan, end)];
        plan = WithoutTees(plan, start, end);
        (RouteEnd Start, RouteEnd End, IReadOnlyList<Vec3> Points, double Cost)? best = null;
        foreach (RouteEnd a in starts)
        {
            foreach (RouteEnd b in ends)
            {
                (Vec3 Point, Vec3 Direction) from = plan.Locate(a)!.Value;
                (Vec3 Point, Vec3 Direction) to = plan.Locate(b)!.Value;
                (IReadOnlyList<Vec3> points, double cost) = style is not null && hose is null && PipeRoute.IsAlongAxis(from.Direction) && PipeRoute.IsAlongAxis(to.Direction)
                    ? GridRouter.Find(plan, id, from.Point, from.Direction, to.Point, to.Direction, style)
                    : RouteFinder.Find(plan, id, from.Point, from.Direction, to.Point, to.Direction, hose);
                if (double.IsFinite(cost) && (best is null || cost < best.Value.Cost))
                {
                    best = (a, b, points, cost);
                }
            }
        }

        return best is { } found
            ? Finish(plan, new PipeRoute(id, L.F($"Pipe run {id}"), found.Start, found.End, found.Points, [], Hose: hose), start, end)
            : throw new PlanException(L.T("No course was found between these connections."));
    }

    /// <summary>
    /// The plan with every useful course between two targets, the best one first. <see cref="NewRoute"/> finds the new run in it.
    /// </summary>
    /// <exception cref="PlanException">The targets cannot be connected.</exception>
    public static IReadOnlyList<RoomPlan> Proposals(RoomPlan plan, PlanTarget start, PlanTarget end, HoseRun? hose = null)
    {
        const int Most = 6;
        const int MostSlanted = 2;
        RoomPlan simple = Connect(plan, start, end, hose);
        hose = MaterialOf(plan, start, end, hose);
        int id = NextId(plan);
        RouteEnd[] starts = [.. Ends(plan, start)];
        RouteEnd[] ends = [.. Ends(plan, end)];
        plan = WithoutTees(plan, start, end);
        List<(PipeRoute Route, double Cost)> found = [];
        List<(PipeRoute Route, double Cost)> slanted = [];
        foreach (RouteEnd a in starts)
        {
            foreach (RouteEnd b in ends)
            {
                (Vec3 Point, Vec3 Direction) from = plan.Locate(a)!.Value;
                (Vec3 Point, Vec3 Direction) to = plan.Locate(b)!.Value;
                var route = new PipeRoute(id, L.F($"Pipe run {id}"), a, b, [from.Point, to.Point], [], Hose: hose);
                if ((start is OpenTarget or TeeTarget || end is OpenTarget or TeeTarget) && RouteFinder.Leaves(route.Points, from.Direction, to.Direction, hose is not null))
                {
                    // Two connections in one line are joined by one pipe, however short it is.
                    found.Add((route, 0));
                }

                List<IReadOnlyList<Vec3>> searched = [];
                if (hose is null && GridRouter.Find(plan, id, from.Point, from.Direction, to.Point, to.Direction, new RouteStyle()) is var (points, cost) && double.IsFinite(cost))
                {
                    searched.Add(points);
                }

                found.AddRange(RouteFinder.FindAll(plan, id, from.Point, from.Direction, to.Point, to.Direction, hose, searched)
                    .Where(c => c.Points.Count > 2 || !found.Any(f => f.Route.SectionCount == 1))
                    .Select(c => (route with { Points = c.Points }, c.Cost)));
                slanted.AddRange(RouteFinder.Slanted(plan, id, from.Point, from.Direction, to.Point, to.Direction, hose).Select(c => (route with { Points = c.Points }, c.Cost)));
            }
        }

        // Without a course that can be built, the user sees what is wrong with the simple one.
        // The usual courses come first, because clips hold them on the walls.
        List<PipeRoute> straight = [.. slanted.OrderBy(f => f.Cost).Take(MostSlanted).Select(f => f.Route)];
        return found.Count + straight.Count == 0 ? [simple]
            : [.. found.OrderBy(f => f.Cost).Take(Most - straight.Count).Select(f => f.Route).Concat(straight).Select(r => Finish(plan, r, start, end))];
    }

    /// <summary>Joins two targets that face each other in one line with one straight run, or returns null for any others.</summary>
    /// <exception cref="PlanException">The targets cannot be connected.</exception>
    internal static RoomPlan? JoinStraight(RoomPlan plan, PlanTarget start, PlanTarget end, HoseRun? hose)
    {
        foreach (PortTarget port in new[] { start, end }.OfType<PortTarget>())
        {
            if (IsConnected(plan, port.Device, port.Port))
            {
                throw new PlanException(L.T("This connection already has a pipe."));
            }
        }

        hose = MaterialOf(plan, start, end, hose);
        int id = NextId(plan);
        RouteEnd[] starts = [.. Ends(plan, start)];
        RouteEnd[] ends = [.. Ends(plan, end)];
        plan = WithoutTees(plan, start, end);
        foreach (RouteEnd a in starts)
        {
            foreach (RouteEnd b in ends)
            {
                (Vec3 Point, Vec3 Direction) from = plan.Locate(a)!.Value;
                (Vec3 Point, Vec3 Direction) to = plan.Locate(b)!.Value;
                if (RouteFinder.Leaves([from.Point, to.Point], from.Direction, to.Direction, hose is not null))
                {
                    return Finish(plan, new PipeRoute(id, L.F($"Pipe run {id}"), a, b, [from.Point, to.Point], [], Hose: hose), start, end);
                }
            }
        }

        return null;
    }

    /// <summary>The id of the pipe run that <see cref="Connect"/> or <see cref="Proposals"/> has made. An open run is continued and keeps its id.</summary>
    public static int NewRoute(RoomPlan connected, PlanTarget start, PlanTarget end) =>
        start is OpenTarget a ? a.Route : end is OpenTarget b ? b.Route : connected.Routes[^1].Id;

    internal static int NextId(RoomPlan plan) => plan.Routes.Select(r => r.Id).DefaultIfEmpty().Max() + 1;

    /// <summary>An open run is continued with its own material.</summary>
    private static HoseRun? MaterialOf(RoomPlan plan, PlanTarget start, PlanTarget end, HoseRun? hose)
    {
        PipeRoute[] open = [.. new[] { start, end }.OfType<OpenTarget>().Select(o => plan.FindRoute(o.Route)!)];
        return open.Length switch
        {
            0 => hose,
            2 when open[0].Id == open[1].Id => throw new PlanException(L.T("A pipe run cannot lead back into itself.")),
            2 when open[0].Hose is null != open[1].Hose is null => throw new PlanException(L.T("A pipe and a hose cannot be joined directly.")),
            _ => open[0].Hose is { } own ? own with { ClampStart = false, ClampEnd = false } : null
        };
    }

    /// <summary>The tees that a new run is connected to follow from its ends from now on.</summary>
    private static RoomPlan WithoutTees(RoomPlan plan, PlanTarget start, PlanTarget end) =>
        new[] { start, end }.OfType<TeeTarget>().OrderByDescending(t => t.Part).Aggregate(plan, (p, tee) => RemovePart(p, tee.Route, tee.Part));

    /// <summary>Adds a new run, which continues the open runs at its ends.</summary>
    private static RoomPlan Finish(RoomPlan plan, PipeRoute route, PlanTarget start, PlanTarget end)
    {
        plan = plan with { Routes = [.. plan.Routes, route] };
        OpenTarget first = new(route.Id, true);
        if (end is OpenTarget last)
        {
            plan = RouteChain.Join(plan, last, new OpenTarget(route.Id, false));
            first = last;
        }

        return start is OpenTarget before ? RouteChain.Join(plan, before, first) : plan;
    }

    /// <summary>The ids of the runs, every host before its branches, or null when runs branch off from each other in a circle.</summary>
    internal static IReadOnlyList<int>? HostsFirst(RoomPlan plan)
    {
        List<PipeRoute> waiting = [.. plan.Routes.OrderBy(r => r.Id)];
        List<int> order = [];
        while (waiting.Count > 0)
        {
            int next = waiting.FindIndex(r => !new[] { r.Start, r.End }.OfType<BranchEnd>().Any(b => waiting.Any(w => w.Id == b.Route)));
            if (next < 0)
            {
                return null;
            }

            order.Add(waiting[next].Id);
            waiting.RemoveAt(next);
        }

        return order;
    }

    public static RoomPlan Rename(RoomPlan plan, int route, string name) => Replace(plan, plan.FindRoute(route)! with { Name = name });

    /// <summary>Discards the course of a pipe run and proposes a new one.</summary>
    public static RoomPlan ProposeAgain(RoomPlan plan, int route)
    {
        PipeRoute old = plan.FindRoute(route)!;
        return !old.HasOpenEnd && plan.Locate(old.Start) is { } start && plan.Locate(old.End) is { } end
            ? Reshape(plan, old, RouteFinder.Find(plan, route, start.Point, start.Direction, end.Point, end.Direction, old.Hose).Points)
            : plan;
    }

    /// <summary>
    /// True when a section can be moved along an axis. A section keeps the position of the end of the pipe run until a
    /// section along that axis lies between them. The tee of a branch moves along its host. What follows up to an open
    /// end moves with the section, and a run without any connection moves as a whole.
    /// </summary>
    public static bool CanMove(RoomPlan plan, PipeRoute route, int section, int axis)
    {
        if (route is { Start: OpenEnd, End: OpenEnd })
        {
            return true;
        }

        if (route.IsOn(section, axis))
        {
            return false;
        }

        bool before = route.Start is OpenEnd || Has(route, 0, section, axis);
        bool after = route.End is OpenEnd || Has(route, section + 1, route.SectionCount, axis);
        return (before && after) || (after && IsTeeOn(plan, route.Start, axis)) || (before && IsTeeOn(plan, route.End, axis));
    }

    /// <summary>Moves a section to a coordinate; the neighbouring sections become longer or shorter.</summary>
    public static RoomPlan MoveSection(RoomPlan plan, int route, int section, int axis, double coordinate)
    {
        PipeRoute old = plan.FindRoute(route)!;
        if (!CanMove(plan, old, section, axis))
        {
            return plan;
        }

        if (old.HasOpenEnd)
        {
            return MoveOpen(plan, old, section, axis, coordinate);
        }

        if (!Has(old, 0, section, axis))
        {
            return Reattach(Replace(plan, old with { Start = ((BranchEnd)old.Start) with { Coordinate = coordinate } }));
        }

        if (!Has(old, section + 1, old.SectionCount, axis))
        {
            return Reattach(Replace(plan, old with { End = ((BranchEnd)old.End) with { Coordinate = coordinate } }));
        }

        Vec3[] points = [.. old.Points];
        int from = section;
        while (!old.IsOn(from - 1, axis))
        {
            from--;
        }

        int to = section + 1;
        while (!old.IsOn(to, axis))
        {
            to++;
        }

        RoomPlan moved = Reshape(plan, old, At(coordinate));
        if (IsCramped(plan, old) || moved.FindRoute(route) is not { } result || !IsCramped(moved, result))
        {
            return moved;
        }

        // Between two elbows there is room for both or for none: the section stops at the nearest place that can be built.
        double[] neighbours = [points[from - 1][axis], points[to + 1][axis]];
        foreach (double place in neighbours.SelectMany(n => new[] { 0, 0.5, 1 }.SelectMany(f => new[] { n - (f * RouteFinder.ShortestSection), n + (f * RouteFinder.ShortestSection) })).OrderBy(p => Math.Abs(p - coordinate)))
        {
            IReadOnlyList<Vec3> course = RouteFinder.Simplify(At(place));
            if (plan.Locate(old.Start) is { } start && plan.Locate(old.End) is { } end && RouteFinder.Leaves(course, start.Direction, end.Direction, old.Hose is not null)
                && Reshape(plan, old, course) is var stopped && stopped.FindRoute(route) is { } possible && !IsCramped(stopped, possible))
            {
                return stopped;
            }
        }

        return moved;

        // The points of a slanted section keep their distance from each other.
        Vec3[] At(double place) => [.. points.Select((p, i) => i >= from && i <= to ? p.With(axis, place + (p[axis] - points[section][axis])) : p)];
    }

    /// <summary>Moves a section and everything between it and the open end.</summary>
    private static RoomPlan MoveOpen(RoomPlan plan, PipeRoute route, int section, int axis, double coordinate)
    {
        if (route is { Start: OpenEnd, End: OpenEnd })
        {
            return Reattach(RouteChain.Shift(plan, route, 0, double.NegativeInfinity, Vec3.Zero.With(axis, coordinate - route.Points[section][axis])));
        }

        if (route.Start is OpenEnd)
        {
            RoomPlan turned = RouteChain.Reverse(plan, route.Id);
            RoomPlan moved = MoveOpen(turned, turned.FindRoute(route.Id)!, route.SectionCount - 1 - section, axis, coordinate);
            return RouteChain.Reverse(moved, route.Id);
        }

        int before = section - 1;
        while (before >= 0 && !route.IsOn(before, axis))
        {
            before--;
        }

        if (before < 0)
        {
            // Only the tee of the branch can move; the run follows it.
            return Reattach(Replace(plan, route with { Start = ((BranchEnd)route.Start) with { Coordinate = coordinate } }));
        }

        // The section before keeps its direction and enough length for its fittings.
        double sign = route.Direction(before)[axis];
        double from = route.Points[before][axis];
        double shortest = Math.Min(RouteFinder.ShortestSection, route.Length(before));
        double place = from + (sign * Math.Max((coordinate - from) * sign, shortest));
        return Reattach(RouteChain.Shift(plan, route, before, double.PositiveInfinity, Vec3.Zero.With(axis, place - route.Points[section][axis])));
    }

    /// <summary>True for a pipe with a section that is too short for the elbows at its ends.</summary>
    internal static bool IsCramped(RoomPlan plan, PipeRoute route)
    {
        const double Elbow = RouteFinder.ShortestSection / 2;
        if (route.Hose is not null || route.SectionCount == 1)
        {
            return false;
        }

        if (PipeCourse.Legs(route) is null)
        {
            return true;
        }

        for (int section = 0; section < route.SectionCount; section++)
        {
            // The pipe goes into the socket of a device, so only the elbow needs room there.
            if ((section == 0 && route.Start is OpenEnd { Kind: OpenEndKind.Fitting }) || (section == route.SectionCount - 1 && route.End is OpenEnd { Kind: OpenEndKind.Fitting }))
            {
                continue;
            }

            bool socket = section == 0 && IsSocket(route.Start) || section == route.SectionCount - 1 && IsSocket(route.End);
            double needed = socket ? Math.Max(Room(section), Room(section + 1)) : Math.Max(Room(section), Elbow * (section == 0 ? 1 : 0)) + Math.Max(Room(section + 1), Elbow * (section == route.SectionCount - 1 ? 1 : 0));
            if (route.Setback(section) == 0 && route.Setback(section + 1) == 0 && route.Length(section) < needed - 0.01)
            {
                return true;
            }
        }

        return false;

        // What the elbow at a corner needs of the sections beside it; nothing at the ends of the run.
        double Room(int corner) => corner == 0 || corner == route.SectionCount ? 0
            : route.Direction(corner - 1).Dot(route.Direction(corner)) > 0.1 ? RouteFinder.HalfElbow45 : Elbow;

        bool IsSocket(RouteEnd end) => end is OpenEnd || end is PortEnd port && plan.FindDevice(port.Device) is { } device && device.Ports[port.Port].Type == PortType.Socket;
    }

    /// <summary>Shortest section with room for the four elbows of a detour.</summary>
    public const double ShortestDetour = 360;

    /// <summary>Leads the middle of a section around something: aside, along and back.</summary>
    public static RoomPlan AddDetour(RoomPlan plan, int route, int section, int axis, double offset)
    {
        PipeRoute old = plan.FindRoute(route)!;
        if (axis == old.Axis(section) || old.IsSlanted(section))
        {
            throw new PlanException(L.T("A detour is only possible across a section that is parallel to a wall."));
        }

        Vec3 a = old.Points[section];
        Vec3 b = old.Points[section + 1];
        int along = old.Axis(section);
        double sign = old.Direction(section)[along];
        double third = Math.Round(old.Length(section) / 30) * 10;
        Vec3 first = a.With(along, a[along] + (sign * third));
        Vec3 second = b.With(along, b[along] - (sign * third));
        Vec3 aside = Vec3.Along(axis) * offset;
        return Reshape(plan, old, [.. old.Points.Take(section + 1), first, first + aside, second + aside, second, .. old.Points.Skip(section + 1)]);
    }

    /// <summary>
    /// True for a corner of 90° where two elbows of 45° can stand. Beside the free socket of a fitting they have no place yet.
    /// </summary>
    public static bool CanBevel(PipeRoute route, int corner) =>
        Math.Abs(route.Direction(corner - 1).Dot(route.Direction(corner))) < 1e-6
        && !(corner == 1 && route.Start is OpenEnd { Kind: OpenEndKind.Fitting }) && !(corner == route.SectionCount - 1 && route.End is OpenEnd { Kind: OpenEndKind.Fitting });

    /// <summary>Sets the distance of the 45° elbows from a corner; 0 gives a 90° elbow.</summary>
    public static RoomPlan SetBevel(RoomPlan plan, int route, int corner, double setback)
    {
        PipeRoute old = plan.FindRoute(route)!;
        if (setback > 0 && !CanBevel(old, corner))
        {
            return plan;
        }

        return Replace(plan, old with { Bevels = Others(old, [corner], setback > 0 ? [new Bevel(corner, setback)] : []) });
    }

    /// <summary>True for a section between two parallel ones that one diagonal can replace.</summary>
    public static bool IsOffset(PipeRoute route, int section) =>
        route.Hose is null && section > 0 && section < route.SectionCount - 1
        && (route.Direction(section - 1) - route.Direction(section + 1)).Length < 1e-6 && CanBevel(route, section) && CanBevel(route, section + 1);

    /// <summary>Replaces a section between two parallel ones by a diagonal with two 45° elbows.</summary>
    public static RoomPlan OffsetDiagonally(RoomPlan plan, int route, int section)
    {
        PipeRoute old = plan.FindRoute(route)!;
        double half = old.Length(section) / 2;
        return Replace(plan, old with { Bevels = Others(old, [section, section + 1], [new Bevel(section, half), new Bevel(section + 1, half)]) });
    }

    /// <summary>Makes a pipe run of hose, or of pipe again. A hose gets a new course when it cannot bend around the old one.</summary>
    public static RoomPlan SetHose(RoomPlan plan, int route, HoseRun? hose)
    {
        PipeRoute old = plan.FindRoute(route)!;
        if (old.HasOpenEnd && old.Hose is null != hose is null)
        {
            throw new PlanException(L.T("Connect the open end of the pipe run before you change its material."));
        }

        plan = Replace(plan, old with { Hose = hose });
        return IsTight(plan.FindRoute(route)!) ? ProposeAgain(plan, route) : plan;
    }

    /// <summary>True for a hose that has corners and too little room for its bends.</summary>
    private static bool IsTight(PipeRoute route)
    {
        if (route.Hose is not { } hose || route.SectionCount == 1)
        {
            return false;
        }

        int last = route.SectionCount - 1;
        return PipeCourse.Curve(
            route, hose.BendRadius,
            0, route.Points[0] + (route.Direction(0) * RouteFinder.HoseEnd(hose.ClampStart)),
            last, route.Points[^1] - (route.Direction(last) * RouteFinder.HoseEnd(hose.ClampEnd))).Missing > 0;
    }

    private static Bevel[]? Others(PipeRoute route, int[] without, Bevel[] added)
    {
        Bevel[] bevels = [.. (route.Bevels ?? []).Where(b => !without.Contains(b.Corner)), .. added];
        return bevels.Length == 0 ? null : bevels;
    }

    /// <summary>Puts a part into a pipe run. A piece that waits in the project is used first.</summary>
    public static RoomPlan AddPart(RoomPlan plan, int route, InlinePart part)
    {
        PipeRoute old = plan.FindRoute(route)!;
        return Replace(PlanExtras.TakePart(plan, part.PartId), old with { Parts = [.. old.Parts, part] });
    }

    public static RoomPlan UpdatePart(RoomPlan plan, int route, int index, InlinePart part)
    {
        PipeRoute old = plan.FindRoute(route)!;
        return Replace(plan, old with { Parts = [.. old.Parts.Select((p, i) => i == index ? part : p)] });
    }

    public static RoomPlan RemovePart(RoomPlan plan, int route, int index)
    {
        PipeRoute old = plan.FindRoute(route)!;
        return Replace(plan, old with { Parts = [.. old.Parts.Where((_, i) => i != index)] });
    }

    /// <summary>The section of a pipe run that is nearest to a point, and the coordinate of the point in it.</summary>
    public static (int Section, double Coordinate) Nearest(IReadOnlyList<Vec3> points, Vec3 point)
    {
        (int Section, double Coordinate) best = (0, 0);
        double distance = double.PositiveInfinity;
        for (int i = 0; i + 1 < points.Count; i++)
        {
            Vec3 line = points[i + 1] - points[i];
            int axis = line.MainAxis();
            double wanted = PipeRoute.IsSlanted(points[i], points[i + 1]) ? points[i][axis] + (line[axis] * (point - points[i]).Dot(line) / line.Dot(line)) : point[axis];
            double coordinate = Math.Clamp(wanted, Math.Min(points[i][axis], points[i + 1][axis]), Math.Max(points[i][axis], points[i + 1][axis]));
            double candidate = (PipeRoute.PointAt(points[i], points[i + 1], coordinate) - point).Length;
            if (candidate < distance - 1e-6)
            {
                (best, distance) = ((i, coordinate), candidate);
            }
        }

        return best;
    }

    /// <summary>The nearest place for a tee or a part; in a hose one where it is straight, if there is any.</summary>
    private static (int Section, double Coordinate) NearestStraight(IReadOnlyList<Vec3> points, HoseRun? hose, Vec3 point)
    {
        if (hose is null)
        {
            return Nearest(points, point);
        }

        // Half the length of a tee or valve on both sides of its centre.
        const double Half = 80;
        (int Section, double Coordinate, double Distance)? best = null;
        for (int i = 0; i + 1 < points.Count; i++)
        {
            Vec3 direction = (points[i + 1] - points[i]).Normalized();
            Vec3 from = points[i] + (direction * (Half + (i == 0 ? RouteFinder.HoseEnd(hose.ClampStart) : hose.BendRadius)));
            Vec3 to = points[i + 1] - (direction * (Half + (i + 2 == points.Count ? RouteFinder.HoseEnd(hose.ClampEnd) : hose.BendRadius)));
            if ((to - from).Dot(direction) < 0)
            {
                continue;
            }

            (_, double coordinate) = Nearest([from, to], point);
            double distance = (PipeRoute.PointAt(points[i], points[i + 1], coordinate) - point).Length;
            if (best is null || distance < best.Value.Distance)
            {
                best = (i, coordinate, distance);
            }
        }

        return best is { } found ? (found.Section, found.Coordinate) : Nearest(points, point);
    }

    private static IEnumerable<RouteEnd> Ends(RoomPlan plan, PlanTarget target)
    {
        if (target is PortTarget port)
        {
            return [new PortEnd(port.Device, port.Port)];
        }

        if (target is OpenTarget open)
        {
            PipeRoute route = plan.FindRoute(open.Route)!;
            var end = (OpenEnd)(open.AtStart ? route.Start : route.End);
            return [new OpenEnd(end.Point, -end.Direction)];
        }

        if (target is TeeTarget tee)
        {
            PipeRoute host = plan.FindRoute(tee.Route)!;
            InlinePart part = host.Parts[tee.Part];
            return [new BranchEnd(host.Id, part.Section, part.Coordinate, part.UpIn(host))];
        }

        var pipe = (PipeTarget)target;
        PipeRoute run = plan.FindRoute(pipe.Route)!;
        if (run.IsSlanted(pipe.Section))
        {
            return Enumerable.Range(0, 4).Select(turns => new BranchEnd(pipe.Route, pipe.Section, pipe.Coordinate, InlinePart.Up(run.Direction(pipe.Section), turns)));
        }

        int along = run.Axis(pipe.Section);
        return Enumerable.Range(0, 3).Where(axis => axis != along)
            .SelectMany(axis => new[] { Vec3.Along(axis), Vec3.Along(axis, -1) })
            .Select(direction => new BranchEnd(pipe.Route, pipe.Section, pipe.Coordinate, direction));
    }

    /// <summary>The best course between the ends that a run has now, without changing their directions.</summary>
    internal static (IReadOnlyList<Vec3> Points, double Cost) CourseOf(RoomPlan plan, PipeRoute route)
    {
        (Vec3 Point, Vec3 Direction) start = plan.Locate(route.Start)!.Value;
        (Vec3 Point, Vec3 Direction) end = plan.Locate(route.End)!.Value;
        (IReadOnlyList<Vec3> Points, double Cost) best = RouteFinder.Find(plan, route.Id, start.Point, start.Direction, end.Point, end.Direction, route.Hose);
        return RouteFinder.Slanted(plan, route.Id, start.Point, start.Direction, end.Point, end.Direction, route.Hose).Append(best).MinBy(c => c.Cost);
    }

    /// <summary>Replaces a run, whose ends can be other ones, and gives it a course between them.</summary>
    internal static RoomPlan WithNewCourse(RoomPlan plan, PipeRoute route, IReadOnlyList<Vec3> course) =>
        Reattach(WithCourse(Replace(plan, route), route, course));

    internal static RoomPlan Replace(RoomPlan plan, PipeRoute route) => plan with { Routes = [.. plan.Routes.Select(r => r.Id == route.Id ? route : r)] };

    /// <summary>Gives a pipe run a new course. Parts and branches keep their place as closely as possible.</summary>
    private static RoomPlan Reshape(RoomPlan plan, PipeRoute old, IReadOnlyList<Vec3> course) => Reattach(WithCourse(plan, old, course));

    private static RoomPlan WithCourse(RoomPlan plan, PipeRoute old, IReadOnlyList<Vec3> course)
    {
        IReadOnlyList<Vec3> points = RouteFinder.Simplify(course);
        bool sameSections = points.Count == old.Points.Count
            && Enumerable.Range(0, old.SectionCount).All(s => IsSlanted(s) ? old.IsSlanted(s) : old.IsOn(s, (points[s + 1] - points[s]).MainAxis()));
        (int Section, double Coordinate) Move(int section, double coordinate) =>
            !sameSections ? NearestStraight(points, old.Hose, old.PointAt(section, coordinate))
            : IsSlanted(section) ? (section, Nearest([points[section], points[section + 1]], old.PointAt(section, coordinate)).Coordinate)
            : (section, coordinate);

        InlinePart MovePart(InlinePart part)
        {
            (int section, double coordinate) = Move(part.Section, part.Coordinate);
            InlinePart moved = part with { Section = section, Coordinate = coordinate };
            if (!old.IsSlanted(part.Section) && !IsSlanted(section))
            {
                return moved;
            }

            // Beside a slanted section the turns are counted from another direction; the part itself keeps its own as far as possible.
            Vec3 direction = PipeRoute.Direction(points[section], points[section + 1]);
            Vec3 up = part.UpIn(old).Across(direction);
            return up.Length < 0.1 ? moved with { Turns = 0, Angle = 0 } : moved.Towards(direction, up.Normalized());
        }

        RouteEnd MoveEnd(RouteEnd end)
        {
            if (end is not BranchEnd branch || branch.Route != old.Id)
            {
                return end;
            }

            (int section, double coordinate) = Move(branch.Section, branch.Coordinate);
            Vec3 direction = PipeRoute.Direction(points[section], points[section + 1]);
            Vec3 across = branch.Direction.Across(direction);
            bool isTurned = old.IsSlanted(branch.Section) && IsSlanted(section) && across.Length is > 0.1 and < 1 - 1e-9;
            return branch with { Section = section, Coordinate = coordinate, Direction = isTurned ? across.Normalized().Snapped() : branch.Direction };
        }

        // 45° elbows stay at corners that still exist.
        Bevel[] bevels = sameSections ? [.. old.Bevels ?? []]
            : [.. (old.Bevels ?? []).Select(b => b with { Corner = points.ToList().FindIndex(p => (p - old.Points[b.Corner]).Length < 0.01) }).Where(b => b.Corner > 0 && b.Corner < points.Count - 1)];
        int last = points.Count - 1;
        PipeRoute route = old with
        {
            Start = old.Start is OpenEnd a ? a with { Point = points[0], Direction = Toward(0, 1) } : old.Start,
            End = old.End is OpenEnd b ? b with { Point = points[last], Direction = Toward(last, last - 1) } : old.End,
            Points = points,
            Parts = [.. old.Parts.Select(MovePart)],
            Bevels = bevels.Length == 0 ? null : bevels
        };
        return plan with
        {
            Routes = [.. plan.Routes.Select(r => r.Id == old.Id ? route : r with { Start = MoveEnd(r.Start), End = MoveEnd(r.End) })]
        };

        Vec3 Toward(int from, int to) => PipeRoute.Direction(points[from], points[to]);

        bool IsSlanted(int section) => PipeRoute.IsSlanted(points[section], points[section + 1]);
    }

    /// <summary>
    /// Brings all pipe runs back to their ends, every host before its branches. A run with an open end moves as a whole.
    /// </summary>
    internal static RoomPlan Reattach(RoomPlan plan)
    {
        plan = plan with { Devices = [.. plan.Devices.Select(d => Mount.Apply(plan, d))] };
        plan = PullLoose(plan);
        foreach (int id in HostsFirst(plan) ?? throw new PlanException(L.T("A pipe run cannot lead back into itself.")))
        {
            PipeRoute route = plan.FindRoute(id)!;
            if (plan.Locate(route.Start) is not { } start || plan.Locate(route.End) is not { } end)
            {
                plan = plan with { Routes = [.. plan.Routes.Where(r => r.Id != id)] };
                continue;
            }

            if (route.HasOpenEnd)
            {
                plan = Carry(plan, route);
                continue;
            }

            Vec3[] points = Follow(route, start.Point, end.Point);
            bool valid = RouteFinder.Leaves(RouteFinder.Simplify(points), start.Direction, end.Direction, route.Hose is not null)
                && !IsAlong(plan, route.Start) && !IsAlong(plan, route.End);

            // A hose whose end was moved gets a new course when it can no longer bend; a section that the user moved stays.
            valid = valid && (IsTight(route) || !IsTight(route with { Points = points }));

            // The same for a pipe whose elbows would no longer fit between its moved ends.
            bool cramped = valid && !points.SequenceEqual(route.Points) && WithCourse(plan, route, points) is var follows && IsCramped(follows, follows.FindRoute(id)!);
            valid = valid && !cramped;
            if (valid)
            {
                plan = WithCourse(plan, route, points);
                continue;
            }

            // The old course no longer fits: other directions of the branches are allowed for the new one.
            (RouteEnd Start, RouteEnd End, IReadOnlyList<Vec3> Points, double Cost) best = (route.Start, route.End, points, double.PositiveInfinity);
            foreach (RouteEnd a in Alternatives(plan, route.Start))
            {
                foreach (RouteEnd b in Alternatives(plan, route.End))
                {
                    (Vec3 Point, Vec3 Direction) from = plan.Locate(a)!.Value;
                    (Vec3 Point, Vec3 Direction) to = plan.Locate(b)!.Value;
                    (IReadOnlyList<Vec3> found, double cost) = RouteFinder.Find(plan, id, from.Point, from.Direction, to.Point, to.Direction, route.Hose);
                    if (cost < best.Cost)
                    {
                        best = (a, b, found, cost);
                    }
                }
            }

            if (cramped && best.Cost >= RouteFinder.ShortCost)
            {
                // No better course: the user's own one stays, and the plan reports the section.
                plan = WithCourse(plan, route, points);
            }
            else if (double.IsFinite(best.Cost))
            {
                plan = WithCourse(plan, route, best.Points);
                plan = Replace(plan, plan.FindRoute(id)! with { Start = best.Start, End = best.End });
            }
        }

        return plan;
    }

    /// <summary>
    /// A run whose ends are both open can hang with a tee on a pipe that comes from a device. When the device moves, the
    /// pipe keeps its shape and takes this run along, as long as nothing else holds it.
    /// </summary>
    private static RoomPlan PullLoose(RoomPlan plan)
    {
        foreach (int id in plan.Routes.Select(r => r.Id).ToList())
        {
            PipeRoute route = plan.FindRoute(id)!;
            foreach (bool atStart in new[] { true, false })
            {
                RouteEnd held = atStart ? route.Start : route.End;
                if (held is not PortEnd || (atStart ? route.End : route.Start) is not BranchEnd branch || plan.Locate(held) is not { } port || !IsLoose(branch.Route, [id]))
                {
                    continue;
                }

                Vec3 before = atStart ? route.Direction(0) : -route.Direction(route.SectionCount - 1);
                Vec3 point = atStart ? route.Points[0] : route.Points[^1];
                HashSet<int> pulled = [];
                plan = Pull(plan, id);

                RoomPlan Pull(RoomPlan p, int run)
                {
                    if (!pulled.Add(run))
                    {
                        return p;
                    }

                    p = RouteChain.Turn(p, p.FindRoute(run)!, before, port.Direction, point, port.Point);
                    PipeRoute turned = p.FindRoute(run)!;
                    IEnumerable<int> next = new[] { turned.Start, turned.End }.OfType<BranchEnd>().Select(b => b.Route)
                        .Concat(p.Routes.Where(r => Hosts(r).Contains(run) && Hosts(r).Any(h => h != run)).Select(r => r.Id));
                    return next.ToList().Aggregate(p, Pull);
                }
            }
        }

        return plan;

        static IEnumerable<int> Hosts(PipeRoute route) => new[] { route.Start, route.End }.OfType<BranchEnd>().Select(b => b.Route);

        // Held by no other run, also not by way of further ones.
        bool IsLoose(int host, HashSet<int> seen) => !seen.Add(host) || (plan.FindRoute(host) is { Start: OpenEnd, End: OpenEnd }
            && plan.Routes.Where(r => Hosts(r).Contains(host) && seen.Add(r.Id)).ToList()
                .All(r => (r.HasOpenEnd || (r.Start is BranchEnd && r.End is BranchEnd)) && Hosts(r).All(h => IsLoose(h, seen))));
    }

    /// <summary>Moves and turns a run with one connected end to the place of this end.</summary>
    private static RoomPlan Carry(RoomPlan plan, PipeRoute route)
    {
        if (route is { Start: OpenEnd, End: OpenEnd })
        {
            return WithCourse(plan, route, route.Points);
        }

        bool atStart = route.End is OpenEnd;
        RouteEnd held = atStart ? route.Start : route.End;
        if (IsAlong(plan, held))
        {
            // The host has got another direction here.
            held = Alternatives(plan, held).OrderByDescending(e => ((BranchEnd)e).Direction.Z).First();
            route = atStart ? route with { Start = held } : route with { End = held };
            plan = Replace(plan, route);
        }

        (Vec3 point, Vec3 direction) = plan.Locate(held)!.Value;
        Vec3 before = atStart ? route.Direction(0) : -route.Direction(route.SectionCount - 1);
        return RouteChain.Turn(plan, route, before, direction, atStart ? route.Points[0] : route.Points[^1], point);
    }

    private static IEnumerable<RouteEnd> Alternatives(RoomPlan plan, RouteEnd end) =>
        end is not BranchEnd branch ? [end]
        : PipeRoute.IsSlanted(Vec3.Zero, branch.Direction) && !IsAlong(plan, end) ? [end, .. Ends(plan, new PipeTarget(branch.Route, branch.Section, branch.Coordinate))]
        : Ends(plan, new PipeTarget(branch.Route, branch.Section, branch.Coordinate));

    private static bool Has(PipeRoute route, int from, int to, int axis) => Enumerable.Range(from, to - from).Any(s => route.IsOn(s, axis));

    private static bool IsTeeOn(RoomPlan plan, RouteEnd end, int axis) =>
        end is BranchEnd branch && plan.FindRoute(branch.Route)!.IsOn(branch.Section, axis);

    /// <summary>True for a branch that no longer leaves its host at a right angle.</summary>
    private static bool IsAlong(RoomPlan plan, RouteEnd end) =>
        end is BranchEnd branch && Math.Abs(plan.FindRoute(branch.Route)!.Direction(branch.Section).Dot(branch.Direction)) > 1e-6;

    /// <summary>
    /// The course with moved ends. For every axis, the points before the first section along it follow the start and
    /// the points after the last one follow the end; the points between keep their place.
    /// </summary>
    private static Vec3[] Follow(PipeRoute route, Vec3 start, Vec3 end)
    {
        Vec3[] points = [.. route.Points];
        if (Enumerable.Range(0, route.SectionCount).Any(route.IsSlanted))
        {
            return (start - points[0]).Length < 1e-6 && (end - points[^1]).Length < 1e-6 ? points : SlantedCourse.Follow(route, start, end) ?? [start, end];
        }

        for (int axis = 0; axis < 3; axis++)
        {
            int[] sections = [.. Enumerable.Range(0, route.SectionCount).Where(s => route.Axis(s) == axis)];
            int first = sections.Length > 0 ? sections[0] : points.Length - 2;
            int last = sections.Length > 0 ? sections[^1] : points.Length - 2;
            for (int i = 0; i <= first; i++)
            {
                points[i] = points[i].With(axis, start[axis]);
            }

            for (int i = last + 1; i < points.Length; i++)
            {
                points[i] = points[i].With(axis, end[axis]);
            }
        }

        return points;
    }
}

/// <summary>A change of the plan is not possible; the message is written for the user.</summary>
public sealed class PlanException(string message) : Exception(message);
