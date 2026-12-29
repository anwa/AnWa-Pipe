using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;

namespace AnWaPipe.Core.Rooms;

/// <summary>A movement that brings two connections or two parts to the same coordinate.</summary>
/// <param name="Name">The device or pipe run that moves.</param>
/// <param name="Distance">Movement along the axis in millimetres, with its sign.</param>
/// <param name="Plan">The plan after the movement.</param>
public sealed record AlignmentMove(string Name, double Distance, RoomPlan Plan);

/// <summary>How far two connections or two parts are apart on one axis, and what could move.</summary>
/// <param name="Distance">From the first to the second one in millimetres, with its sign.</param>
public sealed record AxisOffset(int Axis, double Distance, IReadOnlyList<AlignmentMove> Moves)
{
    public bool IsAligned => Math.Abs(Distance) < PlanBuilder.Aligned;
}

/// <summary>How two connections lie to each other.</summary>
public enum LinkPosition
{
    /// <summary>They face each other; without an offset one straight pipe joins them.</summary>
    Facing,

    /// <summary>They point towards each other, but the first one already lies behind the second one.</summary>
    Past,

    /// <summary>They point into directions that no straight pipe can join.</summary>
    Turned
}

/// <summary>Two connections that the user has chosen. Nothing is laid between them before the user decides it.</summary>
/// <param name="Straight">The plan with one straight pipe between them, or null when they are not in one line.</param>
/// <param name="Obstacle">Why the straight pipe cannot be built, for example because it would be too short.</param>
/// <param name="Offsets">The offsets that a straight pipe, or a run with one elbow, must not have.</param>
public sealed record ConnectionLink(
    PlanTarget From, PlanTarget To, LinkPosition Position, (RoomPlan Plan, int Route)? Straight, string? Obstacle, IReadOnlyList<AxisOffset> Offsets);

/// <summary>Joins and aligns two connections or parts that the user has chosen.</summary>
public static partial class PlanBuilder
{
    /// <summary>Two coordinates that differ by less are the same.</summary>
    public const double Aligned = 0.01;

    /// <summary>Compares two connections; the second one can also be a place on a pipe.</summary>
    /// <exception cref="PlanException">The two can never be connected.</exception>
    public static ConnectionLink Link(RoomPlan plan, PartLibrary library, PlanTarget from, PlanTarget to, HoseRun? hose = null)
    {
        CheckPair(from, to);
        if (Where(plan, library, from) is not { } a || Where(plan, library, to) is not { } b)
        {
            throw new PlanException(L.T("Choose two different connections."));
        }

        (RoomPlan Plan, int Route)? straight = Straight(plan, library, from, to, hose);
        string? obstacle = null;
        if (straight is { } joined)
        {
            HashSet<string> known = [.. Errors(plan)];
            obstacle = Errors(joined.Plan).FirstOrDefault(e => !known.Contains(e));
        }

        // The pipe of a branch leaves its host at a right angle.
        bool facing = to is PipeTarget || from is PipeTarget ? Math.Abs(a.Direction.Dot(b.Direction)) < 1e-6 : (a.Direction + b.Direction).Length < 1e-6;
        Vec3 way = from is PipeTarget ? -b.Direction : a.Direction;
        LinkPosition position = !facing ? LinkPosition.Turned : (b.Point - a.Point).Dot(way) > Aligned ? LinkPosition.Facing : LinkPosition.Past;
        int[] axes = PipeRoute.IsAlongAxis(a.Direction) && PipeRoute.IsAlongAxis(b.Direction)
            ? [.. Enumerable.Range(0, 3).Where(axis => axis != a.Direction.MainAxis() && axis != b.Direction.MainAxis())]
            : [];
        return new ConnectionLink(from, to, position, straight, obstacle,
        [
            .. axes.Select(axis => Offset(
                plan, axis, a.Point, b.Point, p => Where(p, library, from)?.Point, p => Where(p, library, to)?.Point,
                d => Ways(plan, library, from, axis, d), d => Ways(plan, library, to, axis, d)))
        ]);

        IEnumerable<string> Errors(RoomPlan p) => PlanModel.Create(p, library).Problems.Where(x => x.IsError).Select(x => x.Message);
    }

    /// <summary>Joins two connections in one line with one pipe, or returns null when they are not in one line.</summary>
    /// <exception cref="PlanException">The targets cannot be connected.</exception>
    public static (RoomPlan Plan, int Route)? Straight(RoomPlan plan, PartLibrary library, PlanTarget start, PlanTarget end, HoseRun? hose = null)
    {
        CheckPair(start, end);
        if (new[] { start, end }.OfType<OpenTarget>().Any(o => plan.FindRoute(o.Route)!.Hose is not null))
        {
            hose = new HoseRun();
        }

        List<(InlinePart Part, Vec3 Point)> around = [];
        string? name = null;
        (plan, start) = WithoutLastPipe(plan, library, start, around, ref name);
        (plan, end) = WithoutLastPipe(plan, library, end, around, ref name);
        end = Opposite(plan, library, start, end);
        start = Opposite(plan, library, end, start);
        return PlanEditor.JoinStraight(plan, start, end, hose) is { } joined ? Complete(joined, start, end, around, name) : null;
    }

    /// <summary>The place on a pipe that lies opposite to a connection; any other target stays.</summary>
    private static PlanTarget Opposite(RoomPlan plan, PartLibrary library, PlanTarget connection, PlanTarget target)
    {
        if (target is not PipeTarget pipe || connection is PipeTarget || Where(plan, library, connection) is not { } from)
        {
            return target;
        }

        PipeRoute host = plan.FindRoute(pipe.Route)!;
        int axis = host.Axis(pipe.Section);
        double a = host.Points[pipe.Section][axis];
        double b = host.Points[pipe.Section + 1][axis];
        double place = from.Point[axis];
        return host.IsSlanted(pipe.Section) || place < Math.Min(a, b) || place > Math.Max(a, b) ? target : pipe with { Coordinate = place };
    }

    /// <summary>How far two chosen parts are apart on every axis, and what could move to align them.</summary>
    public static IReadOnlyList<AxisOffset> Offsets(RoomPlan plan, PartLibrary library, PlanPiece first, PlanPiece second) =>
    [
        .. Enumerable.Range(0, 3).Select(axis => Offset(
            plan, axis, first.Place, second.Place,
            p => Follow(p, library, first, first.Place.With(axis, second.Place[axis])), p => Follow(p, library, second, second.Place.With(axis, first.Place[axis])),
            d => Ways(plan, library, first, axis, d), d => Ways(plan, library, second, axis, d)))
    ];

    private static AxisOffset Offset(
        RoomPlan plan, int axis, Vec3 a, Vec3 b, Func<RoomPlan, Vec3?> first, Func<RoomPlan, Vec3?> second,
        Func<double, IEnumerable<(string Name, Func<RoomPlan> Move)>> moveFirst, Func<double, IEnumerable<(string Name, Func<RoomPlan> Move)>> moveSecond)
    {
        double distance = b[axis] - a[axis];
        if (Math.Abs(distance) < Aligned)
        {
            return new AxisOffset(axis, distance, []);
        }

        List<AlignmentMove> moves = [];
        foreach ((string name, Func<RoomPlan> move, double by) in moveFirst(distance).Select(m => (m.Name, m.Move, distance)).Concat(moveSecond(-distance).Select(m => (m.Name, m.Move, -distance))))
        {
            RoomPlan moved;
            try
            {
                moved = move();
            }
            catch (PlanException)
            {
                continue;
            }

            // A device in a wall or a section between two elbows may not reach the place; then nothing is offered.
            if (moved != plan && !moves.Any(m => m.Name == name) && first(moved) is { } p && second(moved) is { } q && Math.Abs(p[axis] - q[axis]) < Aligned)
            {
                moves.Add(new AlignmentMove(name, by, moved));
            }
        }

        return new AxisOffset(axis, distance, moves);
    }

    /// <summary>The place and direction of a target; for a place on a pipe the direction of this pipe.</summary>
    private static (Vec3 Point, Vec3 Direction)? Where(RoomPlan plan, PartLibrary library, PlanTarget target)
    {
        if (target is PipeTarget pipe)
        {
            return plan.FindRoute(pipe.Route) is { } host && pipe.Section < host.SectionCount ? (host.PointAt(pipe.Section, pipe.Coordinate), host.Direction(pipe.Section)) : null;
        }

        return FreeConnections(plan, library).FirstOrDefault(f => f.Target == target) is { } free ? (free.Point, free.Direction) : null;
    }

    private static IEnumerable<(string Name, Func<RoomPlan> Move)> Ways(RoomPlan plan, PartLibrary library, PlanTarget target, int axis, double by) => target switch
    {
        PortTarget port => [Device(plan, port.Device, axis, by)],
        OpenTarget open when plan.FindRoute(open.Route) is { } route => Ways(plan, library, route, [open.AtStart ? 0 : route.SectionCount - 1], null, axis, by),
        TeeTarget tee when plan.FindRoute(tee.Route) is { } route => Ways(plan, library, route, [route.Parts[tee.Part].Section], tee.Part, axis, by),
        PipeTarget pipe when plan.FindRoute(pipe.Route) is { } route => Ways(plan, library, route, [pipe.Section], null, axis, by),
        _ => []
    };

    private static IEnumerable<(string Name, Func<RoomPlan> Move)> Ways(RoomPlan plan, PartLibrary library, PlanPiece piece, int axis, double by)
    {
        if (plan.FindRoute(piece.Route) is not { } route || piece.Section >= route.SectionCount)
        {
            return [];
        }

        if (BranchAt(plan, piece) is { } branch && route.IsOn(branch.End.Section, axis))
        {
            return [(route.Name, () => MoveTee(plan, library, piece, branch.End.Coordinate + by))];
        }

        return Ways(plan, library, route, SectionsOf(route, piece), piece.InlinePart, axis, by);
    }

    /// <summary>The sections that hold a piece: an elbow belongs to both sections beside it.</summary>
    internal static IReadOnlyList<int> SectionsOf(PipeRoute route, PlanPiece piece) =>
        !piece.IsPipe && piece.InlinePart is null && piece.Section + 1 < route.SectionCount && (route.Points[piece.Section + 1] - piece.Place).Length < 1
            ? [piece.Section, piece.Section + 1]
            : [piece.Section];

    private static IEnumerable<(string Name, Func<RoomPlan> Move)> Ways(RoomPlan plan, PartLibrary library, PipeRoute route, IReadOnlyList<int> sections, int? part, int axis, double by)
    {
        if (part is int index && route.IsOn(sections[0], axis))
        {
            yield return (route.Name, () => MovePart(plan, library, route.Id, index, route.Parts[index].Coordinate + by));
        }

        foreach (int section in sections)
        {
            if (PlanEditor.CanMove(plan, route, section, axis))
            {
                yield return (route.Name, () => PlanEditor.MoveSection(plan, route.Id, section, axis, route.Points[section][axis] + by));
            }
        }

        foreach (PortEnd port in new[] { route.Start, route.End }.OfType<PortEnd>())
        {
            yield return Device(plan, port.Device, axis, by);
        }
    }

    private static (string Name, Func<RoomPlan> Move) Device(RoomPlan plan, int id, int axis, double by)
    {
        Device device = plan.FindDevice(id)!;
        return (device.Name, () => PlanEditor.MoveDevice(plan, id, device.Position + (Vec3.Along(axis) * by)));
    }

    /// <summary>The place of a piece after a movement: the same part of its run that is nearest to the expected place.</summary>
    private static Vec3? Follow(RoomPlan plan, PartLibrary library, PlanPiece piece, Vec3 expected)
    {
        var model = PlanModel.Create(plan, library);
        Vec3[] places =
        [
            .. piece.IsPipe
                ? model.Pipes.Where(p => p.Route == piece.Route && p.Pipe.Pipe.Id == piece.Article).Select(p => p.Pipe.Placement.Origin)
                : model.Fittings.Where(f => f.Route == piece.Route && f.Fitting.Fitting.Id == piece.Article && f.InlinePart == piece.InlinePart).Select(f => f.Fitting.Placement.Origin)
        ];

        // A piece that did not move is still at its old place.
        return places.Length == 0 ? null : places.Any(p => (p - piece.Place).Length < 0.02) ? piece.Place : places.MinBy(p => (p - expected).Length);
    }
}
