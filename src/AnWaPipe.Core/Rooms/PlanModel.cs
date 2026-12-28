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
public sealed record PlannedPipe(PlacedPipe Pipe, int Route, int Section, bool StartIsConfirmed, bool EndIsConfirmed)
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

    private readonly RoomPlan _plan;
    private readonly PartLibrary _library;
    private readonly Part _pipe;
    private readonly List<PlannedFitting> _fittings = [];
    private readonly List<PlannedPipe> _pipes = [];
    private readonly List<PlanProblem> _problems = [];
    private readonly Dictionary<(int Route, bool AtStart), int> _tees = [];

    private PlanModel(RoomPlan plan, PartLibrary library)
    {
        _plan = plan;
        _library = library;
        _pipe = library[PlanParts.Pipe];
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
    private sealed record Side(Vec3 Reference, Connection Connection, int Fitting, bool IsConfirmed);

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
            int fitting = Add(part, new Placement(route.PointAt(inline.Section, inline.Coordinate), x, Up(x, inline.Turns)), route.Id, inline.Section, i);
            if (PlanParts.SplitsPipe(part))
            {
                joints[inline.Section].Add(Between(route, inline.Section, inline.Coordinate, fitting));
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

                int fitting = Add(_library[PlanParts.Tee], new Placement(place.Point, route.Direction(tee.Section), tee.Direction), route.Id, tee.Section, null);
                _tees[(branch.Id, atStart)] = fitting;
                joints[tee.Section].Add(Between(route, tee.Section, tee.Coordinate, fitting));
            }
        }

        return joints;
    }

    private void PlacePipes(PipeRoute route, List<Joint>[] joints)
    {
        if (_plan.Locate(route.Start) is not { } start || _plan.Locate(route.End) is not { } end
            || !RouteFinder.Leaves(route.Points, start.Direction, end.Direction)
            || (route.Points[0] - start.Point).Length > 0.01 || (route.Points[^1] - end.Point).Length > 0.01)
        {
            _problems.Add(new PlanProblem(true, L.F($"{route.Name}: the course does not fit its ends. Propose a new course."), Route: route.Id));
            return;
        }

        Side from = AtEnd(route, atStart: true, start.Point, start.Direction);
        for (int section = 0; section < route.SectionCount; section++)
        {
            Vec3 direction = route.Direction(section);
            Side? next = null;
            Side last;
            if (section == route.SectionCount - 1)
            {
                last = AtEnd(route, atStart: false, end.Point, end.Direction);
            }
            else
            {
                Vec3 corner = route.Points[section + 1];
                Vec3 onwards = route.Direction(section + 1);
                int elbow = Add(_library[PlanParts.Elbow], new Placement(corner, -direction, onwards), route.Id, section, null);
                last = SideOf(elbow, -direction);
                next = SideOf(elbow, onwards);
            }

            foreach (Joint joint in joints[section].OrderBy(j => j.Position))
            {
                PlacePipe(route, section, direction, from, joint.TowardsStart);
                from = joint.TowardsEnd;
            }

            PlacePipe(route, section, direction, from, last);
            CheckClips(route, section);
            from = next ?? last;
        }
    }

    private void PlacePipe(PipeRoute route, int section, Vec3 direction, Side from, Side to)
    {
        double distance = (to.Reference - from.Reference).Dot(direction);
        double missing = from.Connection.RimDistance + to.Connection.RimDistance - distance;
        if (missing > 1e-6)
        {
            _problems.Add(new PlanProblem(true, L.F($"{route.Name}, section {section + 1}: {Math.Ceiling(missing)} mm too short for the fittings."), Route: route.Id, Section: section));
            return;
        }

        Part coupling = _library[PlanParts.Coupling];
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
            PlacePipe(route, section, direction, from, SideOf(fitting, -direction));
            PlacePipe(route, section, direction, SideOf(fitting, direction), to);
            return;
        }

        CutLength length = CutLength.Between(Math.Max(distance, from.Connection.RimDistance + to.Connection.RimDistance), from.Connection, to.Connection);
        var placement = Placement.Along(from.Reference + (direction * from.Connection.StopDistance), direction);
        _pipes.Add(new PlannedPipe(new PlacedPipe(_pipe, length, placement, from.Fitting, to.Fitting), route.Id, section, from.IsConfirmed, to.IsConfirmed));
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
            bool fits = _pipes.Any(p =>
            {
                if (p.Route != route.Id || p.Section != section)
                {
                    return false;
                }

                double hidden = (p.Pipe.Length.Cut - p.Pipe.Length.Visible) / 2;
                double position = (centre - p.Pipe.Placement.Origin).Dot(p.Pipe.Placement.XAxis);
                return position - half >= hidden - 1 && position + half <= p.Pipe.Length.Cut - hidden + 1;
            });
            if (!fits)
            {
                _problems.Add(new PlanProblem(true, L.F($"{route.Name}, section {section + 1}: no room for {part.Name}."), Route: route.Id, Section: section));
            }
        }
    }

    private Side AtEnd(PipeRoute route, bool atStart, Vec3 point, Vec3 direction)
    {
        RouteEnd end = atStart ? route.Start : route.End;
        if (end is BranchEnd)
        {
            return SideOf(_tees[(route.Id, atStart)], direction);
        }

        var port = (PortEnd)end;
        Device device = _plan.FindDevice(port.Device)!;
        PortType type = device.Ports[port.Port].Type;
        if (type == PortType.Socket)
        {
            double diameter = _pipe["pipeDiameter"];
            double? known = device.Ports[port.Port].SocketDepth;
            double depth = known ?? AssumedSocketDepth;
            var socket = new Connection(0, ConnectionType.Socket, diameter, Vec3.Zero, direction, -depth, depth, diameter + 12);
            return new Side(point, socket, -1, known is not null && !device.IsPlaceholder);
        }

        // The thread of the adapter is screwed in completely.
        Part adapter = _library[type == PortType.Thread112 ? PlanParts.Adapter112 : PlanParts.Adapter2];
        Connection thread = adapter.Connections.First(c => c.Type == ConnectionType.MaleThread);
        int fitting = Add(adapter, Placement.Along(point + (direction * thread.StopDistance), -direction), route.Id, atStart ? 0 : route.SectionCount - 1, null);
        Side side = SideOf(fitting, direction);
        return side with { IsConfirmed = side.IsConfirmed && !device.IsPlaceholder };
    }

    private Joint Between(PipeRoute route, int section, double coordinate, int fitting)
    {
        Vec3 direction = route.Direction(section);
        double position = (route.PointAt(section, coordinate) - route.Points[section]).Dot(direction);
        return new Joint(position, SideOf(fitting, -direction), SideOf(fitting, direction));
    }

    /// <summary>The socket of a fitting that opens in a direction.</summary>
    private Side SideOf(int fitting, Vec3 direction)
    {
        PlacedFitting placed = _fittings[fitting].Fitting;
        int index = Enumerable.Range(0, placed.Fitting.Connections.Count)
            .First(i => placed.Fitting.Connections[i].Type == ConnectionType.Socket && (placed.Direction(i) - direction).Length < 1e-6);
        return new Side(placed.Placement.Origin, placed.Fitting.Connections[index], fitting, !placed.Fitting.CutLengthIsUnconfirmed);
    }

    private int Add(Part part, Placement placement, int route, int section, int? inline)
    {
        _fittings.Add(new PlannedFitting(new PlacedFitting(part, placement), route, section, inline));
        return _fittings.Count - 1;
    }

    /// <summary>The Z axis of a part in a pipe: upwards for a horizontal pipe, to the front for a vertical one.</summary>
    private static Vec3 Up(Vec3 x, int turns)
    {
        Vec3 up = x.MainAxis() == 2 ? -Vec3.UnitY : Vec3.UnitZ;
        for (int i = 0; i < ((turns % 4) + 4) % 4; i++)
        {
            up = x.Cross(up);
        }

        return up;
    }

    private void CheckRoom()
    {
        Box3 room = _plan.Room.Bounds;
        for (int i = 0; i < _plan.Devices.Count; i++)
        {
            Device device = _plan.Devices[i];
            if (!room.Contains(device.Bounds))
            {
                _problems.Add(new PlanProblem(false, L.F($"{device.Name} is partly outside the room."), Device: device.Id));
            }

            foreach (Device other in _plan.Devices.Skip(i + 1).Where(o => o.Boxes.Any(a => device.Boxes.Any(b => a.Intersects(b)))))
            {
                _problems.Add(new PlanProblem(false, L.F($"{device.Name} and {other.Name} overlap."), Device: device.Id));
            }
        }

        double radius = _pipe["pipeDiameter"] / 2;
        foreach (PipeRoute route in _plan.Routes)
        {
            for (int section = 0; section < route.SectionCount; section++)
            {
                Vec3 a = route.Points[section];
                Vec3 b = route.Points[section + 1];
                Box3 axis = Box3.Around(a, b);
                double margin = section > 0 && section < route.SectionCount - 1 ? radius : 0;
                if (!room.Contains(Box3.Around(a, b, margin)))
                {
                    _problems.Add(new PlanProblem(false, L.F($"{route.Name}, section {section + 1} is outside the room."), Route: route.Id, Section: section));
                }

                // The sections at the ends touch their own device, so only the axis counts there.
                Box3 pipe = margin > 0 ? Box3.Around(a, b, margin) : Box3.Around(axis.Min, axis.Max, 1);
                foreach (Device device in _plan.Devices.Where(d => d.Boxes.Any(b => b.Intersects(pipe, 1.5))))
                {
                    _problems.Add(new PlanProblem(false, L.F($"{route.Name}, section {section + 1} runs through {device.Name}."), Route: route.Id, Section: section));
                }
            }
        }
    }
}
