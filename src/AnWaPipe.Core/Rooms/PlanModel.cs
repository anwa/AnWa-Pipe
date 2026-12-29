using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;

namespace AnWaPipe.Core.Rooms;

/// <summary>A fitting of the plan.</summary>
/// <param name="InlinePart">Index in the parts of the pipe run, or null for a fitting that follows from the course.</param>
public sealed record PlannedFitting(PlacedFitting Fitting, int Route, int Section, int? InlinePart);

/// <param name="StartIsConfirmed">False while the start depends on an unconfirmed dimension or a placeholder.</param>
/// <param name="EndIsConfirmed">The same for the end.</param>
/// <param name="IsDiagonal">True between the two 45° elbows that replace a corner; the pipe lies beside its section.</param>
public sealed record PlannedPipe(PlacedPipe Pipe, int Route, int Section, bool StartIsConfirmed, bool EndIsConfirmed, bool IsDiagonal = false)
{
    public bool IsConfirmed => StartIsConfirmed && EndIsConfirmed;
}

/// <param name="IsError">True when the plan cannot be built like this; false for a hint.</param>
public sealed record PlanProblem(bool IsError, string Message, int? Device = null, int? Route = null, int? Section = null);

/// <summary>The parts of a plan with their positions and cut lengths, and what is wrong with it.</summary>
public sealed class PlanModel
{
    /// <summary>Assumed depth of the socket of a device, like the elbow of the library.</summary>
    public const double AssumedSocketDepth = 31;

    /// <summary>Kept free in every stock pipe that a longer pipe is made of: the last piece is often cut to fit on site.</summary>
    private const double SpareLength = 50;

    /// <summary>A shorter piece next to a coupling cannot be handled well.</summary>
    private const double ShortestPiece = 200;

    /// <summary>A hose is cut longer by this length and shortened on site, because its course is never exact.</summary>
    public const double HoseReserve = 100;

    /// <summary>Visible pipe between a fitting and the socket of a hose clamp.</summary>
    private const double StubLength = 20;

    private readonly RoomPlan _plan;
    private readonly PartLibrary _library;
    private readonly Part _pipe;
    private readonly Part _hose;
    private readonly List<PlannedFitting> _fittings = [];
    private readonly List<PlannedPipe> _pipes = [];
    private readonly List<PlanProblem> _problems = [];
    private readonly Dictionary<(int Route, bool AtStart), int> _tees = [];

    private PlanModel(RoomPlan plan, PartLibrary library)
    {
        _plan = plan;
        _library = library;
        _pipe = library.Standard(PlanParts.Pipe);
        _hose = library.Standard(PlanParts.Hose);
    }

    public IReadOnlyList<PlannedFitting> Fittings => _fittings;

    public IReadOnlyList<PlannedPipe> Pipes => _pipes;

    public IReadOnlyList<PlanProblem> Problems => _problems;

    public static PlanModel Create(RoomPlan plan, PartLibrary library)
    {
        var model = new PlanModel(plan, library);
        Dictionary<int, List<Joint>[]> joints = [];
        foreach (PipeRoute route in plan.Routes)
        {
            joints[route.Id] = model.PlaceTeesAndParts(route);
        }

        foreach (PipeRoute route in plan.Routes)
        {
            model.PlacePipes(route, joints[route.Id]);
        }

        model.CheckRoom();
        return model;
    }

    /// <summary>One side of a fitting in a section: the pipe on that side ends in its connection.</summary>
    /// <param name="Fitting">Index of the fitting, or -1 for a device and the cut end of a pipe.</param>
    /// <param name="IsOpen">True where the run ends in the free socket of its last fitting, so that no pipe follows.</param>
    private sealed record Side(Vec3 Reference, Connection Connection, int Fitting, bool IsConfirmed, bool IsOpen = false);

    /// <summary>A fitting in a section with the sides towards the start and the end of the pipe run.</summary>
    private sealed record Joint(double Position, Side TowardsStart, Side TowardsEnd);

    private List<Joint>[] PlaceTeesAndParts(PipeRoute route)
    {
        List<Joint>[] joints = [.. Enumerable.Range(0, route.SectionCount).Select(_ => new List<Joint>())];
        for (int i = 0; i < route.Parts.Count; i++)
        {
            InlinePart inline = route.Parts[i];
            if (inline.Section < 0 || inline.Section >= route.SectionCount || !_library.Parts.Any(p => p.Id == inline.PartId))
            {
                _problems.Add(new PlanProblem(true, L.F($"{route.Name}: the part {inline.PartId} is unknown or has lost its place."), Route: route.Id));
                continue;
            }

            Part part = _library[inline.PartId];
            Vec3 direction = route.Direction(inline.Section);
            Vec3 x = inline.Reversed ? -direction : direction;
            int fitting = Add(part, new Placement(route.PointAt(inline.Section, inline.Coordinate), x, inline.UpIn(route)), route.Id, inline.Section, i);
            if (PlanParts.SplitsPipe(part))
            {
                joints[inline.Section].Add(Between(route, inline.Section, inline.Coordinate, fitting));
            }

            if (part.Data.Kind == PartKind.Tee)
            {
                _problems.Add(new PlanProblem(false, L.F($"{route.Name}, section {inline.Section + 1}: the branch of the tee is open."), Route: route.Id, Section: inline.Section));
            }
        }

        foreach (PipeRoute branch in _plan.Routes)
        {
            foreach ((RouteEnd end, bool atStart) in new[] { (branch.Start, true), (branch.End, false) })
            {
                if (end is not BranchEnd tee || tee.Route != route.Id || _plan.Locate(tee) is not { } place)
                {
                    continue;
                }

                Vec3 along = route.Direction(tee.Section);
                Vec3 across = tee.Direction.Across(along);
                if ((across - tee.Direction).Length > 1e-6)
                {
                    _problems.Add(new PlanProblem(true, L.F($"{route.Name}, section {tee.Section + 1}: the branch of a tee has to leave its pipe at 90°."), Route: route.Id, Section: tee.Section));
                    across = InlinePart.Up(along, 0);
                }

                int fitting = Add(_library.Standard(PlanParts.Tee), new Placement(place.Point, along, across), route.Id, tee.Section, null);
                _tees[(branch.Id, atStart)] = fitting;
                joints[tee.Section].Add(Between(route, tee.Section, tee.Coordinate, fitting));
            }
        }

        return joints;
    }

    private void PlacePipes(PipeRoute route, List<Joint>[] joints)
    {
        for (int section = 0; section + 1 < route.SectionCount; section++)
        {
            Vec3 before = route.Direction(section);
            Vec3 after = route.Direction(section + 1);
            if (!RouteFinder.IsCorner(before, after, route.Hose is not null))
            {
                double angle = double.RadiansToDegrees(Math.Acos(Math.Clamp(before.Dot(after), -1, 1)));
                _problems.Add(new PlanProblem(true, L.F($"{route.Name}, section {section + 1}: the pipe turns by {Math.Round(angle, 1)}°, but there are only elbows of 90° and 45°."), Route: route.Id, Section: section));
                return;
            }
        }

        if (_plan.Locate(route.Start) is not { } start || _plan.Locate(route.End) is not { } end
            || !RouteFinder.Leaves(route.Points, start.Direction, end.Direction, route.Hose is not null)
            || (route.Points[0] - start.Point).Length > 0.01 || (route.Points[^1] - end.Point).Length > 0.01)
        {
            _problems.Add(new PlanProblem(true, L.F($"{route.Name}: the course does not fit its ends. Propose a new course."), Route: route.Id));
            return;
        }

        foreach ((RouteEnd open, int section) in new[] { (route.Start, 0), (route.End, route.SectionCount - 1) })
        {
            if (open is OpenEnd { Kind: not OpenEndKind.Cap })
            {
                _problems.Add(new PlanProblem(false, L.F($"{route.Name}, section {section + 1}: the end is open. Connect it or close it with a cap."), Route: route.Id, Section: section));
            }
        }

        if (route.Hose is { } hose)
        {
            PlaceHoses(route, hose, joints, start, end);
            return;
        }

        if (PipeCourse.Legs(route) is not { } legs)
        {
            (int short45, double needed) = PipeCourse.Missing(route);
            _problems.Add(new PlanProblem(true, L.F($"{route.Name}, section {short45 + 1}: {Math.Max(1, Math.Ceiling(needed))} mm too short for the 45° elbows."), Route: route.Id, Section: short45));
            return;
        }

        Side from = AtEnd(route, atStart: true, start.Point, start.Direction);
        for (int i = 0; i < legs.Count; i++)
        {
            Leg leg = legs[i];
            Side? next = null;
            Side last;
            if (i == legs.Count - 1)
            {
                last = AtEnd(route, atStart: false, end.Point, end.Direction);
            }
            else
            {
                Vec3 onwards = legs[i + 1].Direction;
                double straight = leg.Direction.Dot(onwards);
                if (Math.Abs(straight) > 1e-6 && Math.Abs(straight - Math.Sqrt(0.5)) > 1e-6)
                {
                    _problems.Add(new PlanProblem(true, L.F($"{route.Name}, section {leg.Section + 1}: there is no elbow for this angle between two diagonals."), Route: route.Id, Section: leg.Section));
                    return;
                }

                Part part = _library.Standard(Math.Abs(straight) > 1e-6 ? PlanParts.Elbow45 : PlanParts.Elbow);
                int elbow = Add(part, new Placement(leg.End, -leg.Direction, onwards - (leg.Direction * straight)), route.Id, leg.Section, null);
                last = SideOf(elbow, -leg.Direction);
                next = SideOf(elbow, onwards);
            }

            foreach (Joint joint in joints[leg.Section].Where(_ => !leg.IsDiagonal).OrderBy(j => j.Position))
            {
                PlacePipe(route, leg.Section, leg.Direction, from, joint.TowardsStart);
                from = joint.TowardsEnd;
            }

            PlacePipe(route, leg.Section, leg.Direction, from, last, leg.IsDiagonal);
            from = next ?? last;
        }

        for (int section = 0; section < route.SectionCount; section++)
        {
            CheckClips(route, section);
            if (joints[section].Count > 0 && !legs.Any(l => l.Section == section && !l.IsDiagonal))
            {
                _problems.Add(new PlanProblem(true, L.F($"{route.Name}, section {section + 1}: the 45° elbows leave no room for the parts in it."), Route: route.Id, Section: section));
            }
        }
    }

    /// <summary>A hose runs from fitting to fitting without elbows; tees and parts are only possible where it is straight.</summary>
    private void PlaceHoses(PipeRoute route, HoseRun hose, List<Joint>[] joints, (Vec3 Point, Vec3 Direction) start, (Vec3 Point, Vec3 Direction) end)
    {
        if (hose.BendRadius < _hose["bendRadius"])
        {
            _problems.Add(new PlanProblem(true, L.F($"{route.Name}: the hose must not be bent tighter than a radius of {_hose["bendRadius"]} mm."), Route: route.Id));
            return;
        }

        int lastSection = route.SectionCount - 1;
        Side from = AtEnd(route, atStart: true, start.Point, start.Direction);
        int fromSection = 0;
        for (int section = 0; section <= lastSection; section++)
        {
            foreach (Joint joint in joints[section].OrderBy(j => j.Position))
            {
                PlaceHose(route, hose, fromSection, from, section, joint.TowardsStart);
                (from, fromSection) = (joint.TowardsEnd, section);
            }
        }

        PlaceHose(route, hose, fromSection, from, lastSection, AtEnd(route, atStart: false, end.Point, end.Direction));
        for (int section = 0; section < route.SectionCount; section++)
        {
            CheckClips(route, section);
        }
    }

    private void PlaceHose(PipeRoute route, HoseRun hose, int fromSection, Side from, int toSection, Side to)
    {
        if (from.IsOpen || to.IsOpen)
        {
            return;
        }

        Vec3 first = route.Direction(fromSection);
        Vec3 last = route.Direction(toSection);
        (IReadOnlyList<CurvePiece> pieces, double missing, int narrow) = PipeCourse.Curve(
            route, hose.BendRadius, fromSection, from.Reference + (first * from.Connection.RimDistance), toSection, to.Reference - (last * to.Connection.RimDistance));
        if (missing > 0)
        {
            _problems.Add(new PlanProblem(true, L.F($"{route.Name}, section {narrow + 1}: {Math.Ceiling(missing)} mm too short for the bends of the hose."), Route: route.Id, Section: narrow));
            return;
        }

        // The straight ends in the sockets belong to the hose.
        double before = from.Connection.Depth;
        double after = to.Connection.Depth;
        List<CurvePiece> course = [.. pieces];
        if (course.Count > 0 && course[0].Centre is null)
        {
            course[0] = new CurvePiece(course[0].Start - (first * before), first, course[0].Length + before);
        }
        else if (before > 0)
        {
            course.Insert(0, new CurvePiece(from.Reference + (first * from.Connection.StopDistance), first, before));
        }

        if (course[^1].Centre is null && (course[^1].Direction - last).Length < 1e-6)
        {
            course[^1] = course[^1] with { Length = course[^1].Length + after };
        }
        else if (after > 0)
        {
            course.Add(new CurvePiece(course[^1].End, last, after));
        }

        double cut = course.Sum(p => p.Length);
        double longest = _hose.Data.Articles.Max(a => a.LengthMm ?? 0) - HoseReserve;
        if (cut > longest)
        {
            _problems.Add(new PlanProblem(true, L.F($"{route.Name}: the hose is longer than the longest roll."), Route: route.Id));
            return;
        }

        var placement = Placement.Along(course[0].Start, first);
        CurvePiece[] local =
        [
            .. course.Select(p => p with { Start = placement.Local(p.Start), Direction = placement.LocalDirection(p.Direction), Centre = p.Centre is { } centre ? placement.Local(centre) : null })
        ];
        var placed = new PlacedPipe(_hose, new CutLength(cut, cut - before - after), placement, from.Fitting, to.Fitting, local);
        _pipes.Add(new PlannedPipe(placed, route.Id, fromSection, from.IsConfirmed, to.IsConfirmed));
    }

    private void PlacePipe(PipeRoute route, int section, Vec3 direction, Side from, Side to, bool isDiagonal = false)
    {
        if (from.IsOpen || to.IsOpen)
        {
            return;
        }

        double distance = (to.Reference - from.Reference).Dot(direction);
        double missing = from.Connection.RimDistance + to.Connection.RimDistance - distance;
        if (missing > 1e-6)
        {
            _problems.Add(new PlanProblem(true, L.F($"{route.Name}, section {section + 1}: {Math.Ceiling(missing)} mm too short for the fittings."), Route: route.Id, Section: section));
            return;
        }

        Part coupling = _library.Standard(PlanParts.Coupling);
        double longest = _pipe.Data.Articles.Max(a => a.UsableLengthMm ?? a.LengthMm ?? double.MaxValue) - SpareLength;
        double cut = distance - from.Connection.StopDistance - to.Connection.StopDistance;
        if (cut > longest)
        {
            // Full stock pipes from the start; the last two share the rest when it would become too short.
            Connection socket = coupling.Connections[0];
            double rest = cut - longest - (2 * socket.StopDistance);
            double piece = rest < ShortestPiece ? longest - ShortestPiece : longest;
            Vec3 centre = from.Reference + (direction * (from.Connection.StopDistance + piece + socket.StopDistance));
            int fitting = Add(coupling, Placement.Along(centre, direction), route.Id, section, null);
            PlacePipe(route, section, direction, from, SideOf(fitting, -direction), isDiagonal);
            PlacePipe(route, section, direction, SideOf(fitting, direction), to, isDiagonal);
            return;
        }

        CutLength length = CutLength.Between(Math.Max(distance, from.Connection.RimDistance + to.Connection.RimDistance), from.Connection, to.Connection);
        var placement = Placement.Along(from.Reference + (direction * from.Connection.StopDistance), direction);
        _pipes.Add(new PlannedPipe(new PlacedPipe(_pipe, length, placement, from.Fitting, to.Fitting), route.Id, section, from.IsConfirmed, to.IsConfirmed, isDiagonal));
    }

    /// <summary>Parts around the pipe need a visible piece of pipe of their width.</summary>
    private void CheckClips(PipeRoute route, int section)
    {
        for (int i = 0; i < route.Parts.Count; i++)
        {
            InlinePart inline = route.Parts[i];
            if (inline.Section != section || !_library.Parts.Any(p => p.Id == inline.PartId) || PlanParts.SplitsPipe(_library[inline.PartId]))
            {
                continue;
            }

            Part part = _library[inline.PartId];
            double half = part.Connections[0].Depth;
            Vec3 centre = route.PointAt(section, inline.Coordinate);
            double missing = _pipes.Where(p => p.Route == route.Id).Select(p =>
            {
                if (p.Pipe.IsHose)
                {
                    // On a straight piece; the ends in the sockets count as well, because their length is not much.
                    Vec3 local = p.Pipe.Placement.Local(centre);
                    return p.Pipe.Course.Where(c => c.Centre is null).Select(c => ((local - c.Start).Across(c.Direction).Length, Along: (local - c.Start).Dot(c.Direction), c))
                        .Where(c => c.Length < 1).Select(c => half - Math.Min(c.Along, c.c.Length - c.Along)).DefaultIfEmpty(double.PositiveInfinity).Min();
                }

                if (p.Section != section || p.IsDiagonal)
                {
                    return double.PositiveInfinity;
                }

                double hidden = (p.Pipe.Length.Cut - p.Pipe.Length.Visible) / 2;
                double position = (centre - p.Pipe.Placement.Origin).Dot(p.Pipe.Placement.XAxis);
                return hidden + half - Math.Min(position, p.Pipe.Length.Cut - position) - 1;
            }).DefaultIfEmpty(double.PositiveInfinity).Min();
            if (missing > 0)
            {
                _problems.Add(new PlanProblem(
                    true,
                    double.IsFinite(missing)
                        ? L.F($"{route.Name}, section {section + 1}: no room for {part.Name}, {Math.Ceiling(missing + 1)} mm of free pipe are missing.")
                        : L.F($"{route.Name}, section {section + 1}: no free pipe for {part.Name}."),
                    Route: route.Id, Section: section));
            }

            CheckSurface(route, inline, part);
        }
    }

    /// <summary>A clip that is screwed to a face of the room holds the pipe in the distance of its foot.</summary>
    private void CheckSurface(PipeRoute route, InlinePart inline, Part part)
    {
        if (inline.FixedTo is not { } surface || part.Data.Kind != PartKind.PipeClip)
        {
            return;
        }

        string name = L.F($"{part.Name} in {route.Name}, section {inline.Section + 1}");
        Vec3 centre = route.PointAt(inline.Section, inline.Coordinate);
        double gap = surface.Distance(_plan.Room, centre) - PlanParts.Foot(part);
        string? message = Math.Abs(route.Direction(inline.Section).Dot(surface.Normal())) > 1e-6
            ? L.F($"{name}: the pipe is not parallel to the face it is fixed to ({surface.Name()}).")
            : gap > PlanParts.ClipTolerance ? L.F($"{name}: the pipe is {Math.Ceiling(gap)} mm too far from the face it is fixed to ({surface.Name()}).")
            : gap < -PlanParts.ClipTolerance ? L.F($"{name}: the pipe is {Math.Ceiling(-gap)} mm too close to the face it is fixed to ({surface.Name()}).")
            : _plan.Room.Openings.Any(o => IsBehind(o, surface, centre)) ? L.F($"{name}: there is an opening behind it, so it has no hold.")
            : null;
        if (message is not null)
        {
            _problems.Add(new PlanProblem(false, message, Route: route.Id, Section: inline.Section));
        }

        bool IsBehind(Opening opening, Surface wall, Vec3 point)
        {
            (Vec3 low, Vec3 high) = opening.Corners(_plan.Room);
            int along = wall is Surface.Front or Surface.Back ? 0 : 1;
            return (int)opening.Wall == (int)wall && point[along] > low[along] && point[along] < high[along] && point.Z > low.Z && point.Z < high.Z;
        }
    }

    private Side AtEnd(PipeRoute route, bool atStart, Vec3 point, Vec3 direction)
    {
        if ((atStart ? route.Start : route.End) is OpenEnd open)
        {
            if (open.Kind == OpenEndKind.Cap)
            {
                return SideOf(Add(_library.Standard(PlanParts.Cap), Placement.Along(point, direction), route.Id, atStart ? 0 : route.SectionCount - 1, null), direction);
            }

            double diameter = _pipe["pipeDiameter"];
            return new Side(point, new Connection(0, ConnectionType.Socket, diameter, Vec3.Zero, direction, 0, 0, diameter), -1, true, open.Kind == OpenEndKind.Fitting);
        }

        if (route.Hose is not { } hose || !(atStart ? hose.ClampStart : hose.ClampEnd))
        {
            return AtSocket(route, atStart, point, direction);
        }

        int section = atStart ? 0 : route.SectionCount - 1;
        if ((atStart ? route.Start : route.End) is PortEnd port && _plan.FindDevice(port.Device)!.Ports[port.Port].Type == PortType.Thread112)
        {
            Part threaded = _library.Standard(PlanParts.ClampThread112);
            Connection thread = threaded.Connections.First(c => c.Type == ConnectionType.MaleThread);
            return SideOf(Add(threaded, Placement.Along(point + (direction * thread.StopDistance), direction), route.Id, section, null), direction, ConnectionType.Clamp);
        }

        // The spigot of the clamp is too large for a 50 mm socket, so a short pipe leads into the socket inside it.
        Side side = AtSocket(route, atStart, point, direction);
        Part clamp = _library.Standard(PlanParts.ClampSocket);
        Connection socket = clamp.Connections.First(c => c.Type == ConnectionType.Socket);
        Vec3 centre = side.Reference + (direction * (side.Connection.RimDistance + StubLength + socket.RimDistance));
        int fitting = Add(clamp, Placement.Along(centre, direction), route.Id, section, null);
        Side inner = SideOf(fitting, -direction);
        PlacePipe(route, section, atStart ? direction : -direction, atStart ? side : inner, atStart ? inner : side);
        return SideOf(fitting, direction, ConnectionType.Clamp);
    }

    /// <summary>The socket at an end of a pipe run: of a device, a tee or an adapter for a thread.</summary>
    private Side AtSocket(PipeRoute route, bool atStart, Vec3 point, Vec3 direction)
    {
        RouteEnd end = atStart ? route.Start : route.End;
        if (end is BranchEnd)
        {
            return SideOf(_tees[(route.Id, atStart)], direction);
        }

        var port = (PortEnd)end;
        Device device = _plan.FindDevice(port.Device)!;
        PortType type = device.Ports[port.Port].Type;
        Part? adapter = AdapterFor(type);
        if (adapter is null)
        {
            if (type != PortType.Socket)
            {
                _problems.Add(new PlanProblem(true, L.F($"{device.Name}, {device.Ports[port.Port].Name}: the library has no part that leads from \"{PortTexts.Type(type)}\" to the 50 mm pipe. Add one as an own part."), Route: route.Id));
            }

            double diameter = _pipe["pipeDiameter"];
            double? known = type == PortType.Socket ? device.Ports[port.Port].SocketDepth : null;
            double depth = known ?? AssumedSocketDepth;
            var socket = new Connection(0, ConnectionType.Socket, diameter, Vec3.Zero, direction, -depth, depth, diameter + 12);
            return new Side(point, socket, -1, known is not null && !device.IsPlaceholder);
        }

        // The threads are screwed together completely, and a spigot reaches the stop of the coupling.
        Connection joint = type == PortType.Spigot
            ? adapter.Connections.First(c => c.Type == ConnectionType.Socket)
            : adapter.Connections.First(c => c.Type is ConnectionType.MaleThread or ConnectionType.FemaleThread);
        Vec3 x = joint.Direction.X > 0 ? -direction : direction;
        int fitting = Add(adapter, Placement.Along(point + (direction * joint.StopDistance), x), route.Id, atStart ? 0 : route.SectionCount - 1, null);
        Side side = SideOf(fitting, direction);
        return side with { IsConfirmed = side.IsConfirmed && !device.IsPlaceholder };
    }

    /// <summary>The part between a connection of a device and the pipe, or null for a socket and when the library has none.</summary>
    private Part? AdapterFor(PortType type) => PlanParts.AdapterFor(_library, type);

    private Joint Between(PipeRoute route, int section, double coordinate, int fitting)
    {
        Vec3 direction = route.Direction(section);
        double position = (route.PointAt(section, coordinate) - route.Points[section]).Dot(direction);
        return new Joint(position, SideOf(fitting, -direction), SideOf(fitting, direction));
    }

    /// <summary>The socket or clamp of a fitting that opens in a direction.</summary>
    private Side SideOf(int fitting, Vec3 direction, ConnectionType type = ConnectionType.Socket)
    {
        PlacedFitting placed = _fittings[fitting].Fitting;
        int index = Enumerable.Range(0, placed.Fitting.Connections.Count)
            .First(i => placed.Fitting.Connections[i].Type == type && (placed.Direction(i) - direction).Length < 1e-6);
        return new Side(placed.Placement.Origin, placed.Fitting.Connections[index], fitting, !placed.Fitting.CutLengthIsUnconfirmed);
    }

    private int Add(Part part, Placement placement, int route, int section, int? inline)
    {
        _fittings.Add(new PlannedFitting(new PlacedFitting(part, placement), route, section, inline));
        return _fittings.Count - 1;
    }

    private void CheckRoom()
    {
        foreach (ExtraItem extra in PlanExtras.Of(_plan).Where(e => e.PartId is not null && !_library.Parts.Any(p => p.Id == e.PartId)))
        {
            _problems.Add(new PlanProblem(true, L.F($"The part {extra.PartId}, which is not installed yet, is unknown.")));
        }

        for (int i = 0; i < _plan.Devices.Count; i++)
        {
            Device device = _plan.Devices[i];
            if (device.Mount is null)
            {
                CheckPlace([device.Bounds], 0, new PlanProblem(false, device.Name, Device: device.Id));
            }

            foreach ((Device other, double overlap) in _plan.Devices.Skip(i + 1).Select(o => (o, device.Overlap(o))).Where(o => o.Item2 > 0.01))
            {
                _problems.Add(new PlanProblem(false, L.F($"{device.Name} and {other.Name} overlap by {Math.Ceiling(overlap)} mm."), Device: device.Id));
            }
        }

        double radius = _pipe["pipeDiameter"] / 2;
        foreach (PipeRoute route in _plan.Routes)
        {
            foreach (IGrouping<int, (Vec3 From, Vec3 To, int Section)> lines in PipeCourse.Lines(route).GroupBy(l => l.Section))
            {
                // The sections at the ends touch their own device, so only the axis counts there.
                int section = lines.Key;
                double margin = section > 0 && section < route.SectionCount - 1 ? radius : 0;
                var name = new PlanProblem(false, L.F($"{route.Name}, section {section + 1}"), Route: route.Id, Section: section);
                Box3[] axes = [.. lines.Select(l => Box3.Around(l.From, l.To))];
                CheckPlace(axes, margin, name);
                Box3[] pipes = [.. axes.Select(a => Box3.Around(a.Min, a.Max, margin > 0 ? margin : 1))];
                foreach (Device device in _plan.Devices.Where(d => d.Attitude is null
                    ? d.Boxes.Any(b => pipes.Any(p => b.Intersects(p, 1.5)))
                    : lines.Any(l => d.Overlap(TurnedBody.Along(l.From, l.To, margin > 0 ? margin : 1)) > 1.5)))
                {
                    double missing = device.Attitude is null
                        ? device.Boxes.Max(b => axes.Max(a => b.Overlap(Box3.Around(a.Min, a.Max, radius))))
                        : lines.Max(l => device.Overlap(TurnedBody.Along(l.From, l.To, radius)));
                    _problems.Add(name with { Message = L.F($"{name.Message} runs through {device.Name}: {Math.Ceiling(missing)} mm are missing.") });
                }
            }
        }

        if (_plan.Pool is { HasSupports: true } standing)
        {
            foreach (Device device in _plan.Devices.Where(d => d.Mount is null && d.Bounds.Intersects(standing.Footprint) && !d.Bounds.Intersects(standing.FreeSpace)))
            {
                _problems.Add(new PlanProblem(false, L.F($"{device.Name} stands where the supports of the pool are."), Device: device.Id));
            }

            if (_plan.Room.Outside.Intersects(standing.Footprint))
            {
                _problems.Add(new PlanProblem(false, L.T("The pool or its supports reach into the room. Move the pool away from it.")));
            }
        }

        // One covered drain can hold a swimmer fast; which protection is needed depends on the pump and the drain.
        int[] drains = [.. _plan.Devices.Where(d => d.Mount is { OnPool: true, Side: MountSide.Floor }).Select(d => d.Id)];
        int[] connected = [.. drains.Where(d => _plan.Routes.Any(r => r.Start is PortEnd a && a.Device == d || r.End is PortEnd b && b.Device == d))];
        if (connected.Length == 1)
        {
            _problems.Add(new PlanProblem(false, L.T("Only one floor drain is connected. A person can block a single drain and be held by the suction. Two drains far apart or a drain certified against it are usual; have it checked by a specialist."), Device: connected[0]));
        }
    }

    /// <summary>Reports the first reason why something cannot be where it is; the message of the problem is its name.</summary>
    /// <param name="boxes">The pieces of it, in a row.</param>
    private void CheckPlace(IReadOnlyList<Box3> boxes, double margin, PlanProblem named)
    {
        Box3[] wide = [.. boxes.Select(b => Box3.Around(b.Min, b.Max, margin))];
        string? message = null;
        if (_plan.Pool is not { } pool)
        {
            (Surface Surface, double Missing)? beyond = wide.Select(b => Surfaces.Beyond(_plan.Room, b, 0.01)).MaxBy(b => b?.Missing ?? 0);
            message = beyond is { } found ? L.F($"{named.Message} is outside the room ({found.Surface.Name()}): {Math.Ceiling(found.Missing)} mm are missing.") : null;
        }
        else if (wide.Any(b => !_plan.Room.Bounds.Contains(b) && _plan.Room.Outside.Intersects(b)))
        {
            message = L.F($"{named.Message} runs into a wall or the floor of the room. A wall passage leads a pipe outside.");
        }
        else if (wide.Any(b => pool.FreeSpace.Intersects(b)))
        {
            message = L.F($"{named.Message} is in the pool or above it.");
        }

        if (message is not null)
        {
            _problems.Add(named with { Message = message });
        }
    }
}
