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
        Pool = pool,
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

        int id = plan.Routes.Select(r => r.Id).DefaultIfEmpty().Max() + 1;
        (RouteEnd Start, RouteEnd End, IReadOnlyList<Vec3> Points, double Cost)? best = null;
        foreach (RouteEnd a in Ends(plan, start))
        {
            foreach (RouteEnd b in Ends(plan, end))
            {
                (Vec3 Point, Vec3 Direction) from = plan.Locate(a)!.Value;
                (Vec3 Point, Vec3 Direction) to = plan.Locate(b)!.Value;
                (IReadOnlyList<Vec3> points, double cost) = style is not null && hose is null
                    ? GridRouter.Find(plan, id, from.Point, from.Direction, to.Point, to.Direction, style)
                    : RouteFinder.Find(plan, id, from.Point, from.Direction, to.Point, to.Direction, hose);
                if (double.IsFinite(cost) && (best is null || cost < best.Value.Cost))
                {
                    best = (a, b, points, cost);
                }
            }
        }

        return best is { } found
            ? plan with { Routes = [.. plan.Routes, new PipeRoute(id, L.F($"Pipe run {id}"), found.Start, found.End, found.Points, [], Hose: hose)] }
            : throw new PlanException(L.T("No course was found between these connections."));
    }

    /// <summary>
    /// The plan with every useful course between two targets, the best one first. The new run is the last one of each plan.
    /// </summary>
    /// <exception cref="PlanException">The targets cannot be connected.</exception>
    public static IReadOnlyList<RoomPlan> Proposals(RoomPlan plan, PlanTarget start, PlanTarget end, HoseRun? hose = null)
    {
        const int Most = 6;
        RoomPlan simple = Connect(plan, start, end, hose);
        int id = simple.Routes[^1].Id;
        List<(PipeRoute Route, double Cost)> found = [];
        foreach (RouteEnd a in Ends(plan, start))
        {
            foreach (RouteEnd b in Ends(plan, end))
            {
                (Vec3 Point, Vec3 Direction) from = plan.Locate(a)!.Value;
                (Vec3 Point, Vec3 Direction) to = plan.Locate(b)!.Value;
                List<IReadOnlyList<Vec3>> searched = [];
                if (hose is null && GridRouter.Find(plan, id, from.Point, from.Direction, to.Point, to.Direction, new RouteStyle()) is var (points, cost) && double.IsFinite(cost))
                {
                    searched.Add(points);
                }

                found.AddRange(RouteFinder.FindAll(plan, id, from.Point, from.Direction, to.Point, to.Direction, hose, searched)
                    .Select(c => (simple.Routes[^1] with { Start = a, End = b, Points = c.Points }, c.Cost)));
            }
        }

        // Without a course that can be built, the user sees what is wrong with the simple one.
        return found.Count == 0 ? [simple] : [.. found.OrderBy(f => f.Cost).Take(Most).Select(f => plan with { Routes = [.. plan.Routes, f.Route] })];
    }

    public static RoomPlan Rename(RoomPlan plan, int route, string name) => Replace(plan, plan.FindRoute(route)! with { Name = name });

    /// <summary>Discards the course of a pipe run and proposes a new one.</summary>
    public static RoomPlan ProposeAgain(RoomPlan plan, int route)
    {
        PipeRoute old = plan.FindRoute(route)!;
        return plan.Locate(old.Start) is { } start && plan.Locate(old.End) is { } end
            ? Reshape(plan, old, RouteFinder.Find(plan, route, start.Point, start.Direction, end.Point, end.Direction, old.Hose).Points)
            : plan;
    }

    /// <summary>
    /// True when a section can be moved along an axis. A section keeps the position of the end of the pipe run until a
    /// section along that axis lies between them. The tee of a branch moves along its host.
    /// </summary>
    public static bool CanMove(RoomPlan plan, PipeRoute route, int section, int axis)
    {
        if (axis == route.Axis(section))
        {
            return false;
        }

        bool before = Has(route, 0, section, axis);
        bool after = Has(route, section + 1, route.SectionCount, axis);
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
        while (old.Axis(from - 1) != axis)
        {
            from--;
        }

        int to = section + 1;
        while (old.Axis(to) != axis)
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
            if (plan.Locate(old.Start) is { } start && plan.Locate(old.End) is { } end && RouteFinder.Leaves(course, start.Direction, end.Direction)
                && Reshape(plan, old, course) is var stopped && stopped.FindRoute(route) is { } possible && !IsCramped(stopped, possible))
            {
                return stopped;
            }
        }

        return moved;

        Vec3[] At(double place) => [.. points.Select((p, i) => i >= from && i <= to ? p.With(axis, place) : p)];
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
            bool socket = section == 0 && IsSocket(route.Start) || section == route.SectionCount - 1 && IsSocket(route.End);
            if (route.Setback(section) == 0 && route.Setback(section + 1) == 0 && route.Length(section) < (socket ? Elbow : 2 * Elbow) - 0.01)
            {
                return true;
            }
        }

        return false;

        bool IsSocket(RouteEnd end) => end is PortEnd port && plan.FindDevice(port.Device) is { } device && device.Ports[port.Port].Type == PortType.Socket;
    }

    /// <summary>Shortest section with room for the four elbows of a detour.</summary>
    public const double ShortestDetour = 360;

    /// <summary>Leads the middle of a section around something: aside, along and back.</summary>
    public static RoomPlan AddDetour(RoomPlan plan, int route, int section, int axis, double offset)
    {
        PipeRoute old = plan.FindRoute(route)!;
        if (axis == old.Axis(section))
        {
            throw new ArgumentException("A detour leaves the axis of the section.", nameof(axis));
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

    /// <summary>Sets the distance of the 45° elbows from a corner; 0 gives a 90° elbow.</summary>
    public static RoomPlan SetBevel(RoomPlan plan, int route, int corner, double setback)
    {
        PipeRoute old = plan.FindRoute(route)!;
        return Replace(plan, old with { Bevels = Others(old, [corner], setback > 0 ? [new Bevel(corner, setback)] : []) });
    }

    /// <summary>True for a section between two parallel ones that one diagonal can replace.</summary>
    public static bool IsOffset(PipeRoute route, int section) =>
        route.Hose is null && section > 0 && section < route.SectionCount - 1
        && route.Direction(section - 1) == route.Direction(section + 1);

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
            int axis = (points[i + 1] - points[i]).MainAxis();
            double coordinate = Math.Clamp(point[axis], Math.Min(points[i][axis], points[i + 1][axis]), Math.Max(points[i][axis], points[i + 1][axis]));
            double candidate = (points[i].With(axis, coordinate) - point).Length;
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
            double distance = (from.With(direction.MainAxis(), coordinate) - point).Length;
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

        var pipe = (PipeTarget)target;
        int along = plan.FindRoute(pipe.Route)!.Axis(pipe.Section);
        return Enumerable.Range(0, 3).Where(axis => axis != along)
            .SelectMany(axis => new[] { Vec3.Along(axis), Vec3.Along(axis, -1) })
            .Select(direction => new BranchEnd(pipe.Route, pipe.Section, pipe.Coordinate, direction));
    }

    private static RoomPlan Replace(RoomPlan plan, PipeRoute route) => plan with { Routes = [.. plan.Routes.Select(r => r.Id == route.Id ? route : r)] };

    /// <summary>Gives a pipe run a new course. Parts and branches keep their place as closely as possible.</summary>
    private static RoomPlan Reshape(RoomPlan plan, PipeRoute old, IReadOnlyList<Vec3> course) => Reattach(WithCourse(plan, old, course));

    private static RoomPlan WithCourse(RoomPlan plan, PipeRoute old, IReadOnlyList<Vec3> course)
    {
        IReadOnlyList<Vec3> points = RouteFinder.Simplify(course);
        bool sameSections = points.Count == old.Points.Count
            && Enumerable.Range(0, old.SectionCount).All(s => (points[s + 1] - points[s]).MainAxis() == old.Axis(s));
        (int Section, double Coordinate) Move(int section, double coordinate) =>
            sameSections ? (section, coordinate) : NearestStraight(points, old.Hose, old.PointAt(section, coordinate));

        InlinePart MovePart(InlinePart part)
        {
            (int section, double coordinate) = Move(part.Section, part.Coordinate);
            return part with { Section = section, Coordinate = coordinate };
        }

        RouteEnd MoveEnd(RouteEnd end)
        {
            if (end is not BranchEnd branch || branch.Route != old.Id)
            {
                return end;
            }

            (int section, double coordinate) = Move(branch.Section, branch.Coordinate);
            return branch with { Section = section, Coordinate = coordinate };
        }

        // 45° elbows stay at corners that still exist.
        Bevel[] bevels = sameSections ? [.. old.Bevels ?? []]
            : [.. (old.Bevels ?? []).Select(b => b with { Corner = points.ToList().FindIndex(p => (p - old.Points[b.Corner]).Length < 0.01) }).Where(b => b.Corner > 0 && b.Corner < points.Count - 1)];
        PipeRoute route = old with { Points = points, Parts = [.. old.Parts.Select(MovePart)], Bevels = bevels.Length == 0 ? null : bevels };
        return plan with
        {
            Routes = [.. plan.Routes.Select(r => r.Id == old.Id ? route : r with { Start = MoveEnd(r.Start), End = MoveEnd(r.End) })]
        };
    }

    /// <summary>
    /// Brings all pipe runs back to their ends. A run only branches off from an older one, so the order of the ids
    /// treats every host before its branches.
    /// </summary>
    private static RoomPlan Reattach(RoomPlan plan)
    {
        plan = plan with { Devices = [.. plan.Devices.Select(d => Mount.Apply(plan, d))] };
        foreach (int id in plan.Routes.Select(r => r.Id).Order().ToList())
        {
            PipeRoute route = plan.FindRoute(id)!;
            if (plan.Locate(route.Start) is not { } start || plan.Locate(route.End) is not { } end)
            {
                plan = plan with { Routes = [.. plan.Routes.Where(r => r.Id != id)] };
                continue;
            }

            Vec3[] points = Follow(route, start.Point, end.Point);
            bool valid = RouteFinder.Leaves(RouteFinder.Simplify(points), start.Direction, end.Direction)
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

    private static IEnumerable<RouteEnd> Alternatives(RoomPlan plan, RouteEnd end) =>
        end is BranchEnd branch ? Ends(plan, new PipeTarget(branch.Route, branch.Section, branch.Coordinate)) : [end];

    private static bool Has(PipeRoute route, int from, int to, int axis) => Enumerable.Range(from, to - from).Any(s => route.Axis(s) == axis);

    private static bool IsTeeOn(RoomPlan plan, RouteEnd end, int axis) =>
        end is BranchEnd branch && plan.FindRoute(branch.Route)!.Axis(branch.Section) == axis;

    private static bool IsAlong(RoomPlan plan, RouteEnd end) =>
        end is BranchEnd branch && IsTeeOn(plan, end, branch.Direction.MainAxis());

    /// <summary>
    /// The course with moved ends. For every axis, the points before the first section along it follow the start and
    /// the points after the last one follow the end; the points between keep their place.
    /// </summary>
    private static Vec3[] Follow(PipeRoute route, Vec3 start, Vec3 end)
    {
        Vec3[] points = [.. route.Points];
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
