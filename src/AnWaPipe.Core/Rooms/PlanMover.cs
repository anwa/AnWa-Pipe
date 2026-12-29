using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;

namespace AnWaPipe.Core.Rooms;

/// <summary>What the mouse holds: a device, or a pipe, a fitting or a part of a pipe run.</summary>
/// <param name="Part">Index in the parts of the pipe run.</param>
/// <param name="Piece">The single piece, when it is known; an elbow moves both of its pipes.</param>
public sealed record DragGrip(int? Device = null, int? Route = null, int Section = 0, int? Part = null, PlanPiece? Piece = null);

/// <summary>Moves something with the mouse, in the same way in every view. Everything snaps to the lines of the other connections and fittings.</summary>
public static class PlanMover
{
    private const double Tolerance = 0.01;

    /// <summary>The axes along which the mouse can move something.</summary>
    public static IReadOnlyList<int> Axes(RoomPlan plan, DragGrip grip)
    {
        if (grip.Device is int id && plan.FindDevice(id) is { } device)
        {
            return device.Mount is null ? [0, 1, 2]
                : [.. Enumerable.Range(0, 3).Where(a => PlanEditor.MoveDevice(plan, id, device.Position + (Vec3.Along(a) * 10)).FindDevice(id)!.Position != device.Position
                    || PlanEditor.MoveDevice(plan, id, device.Position - (Vec3.Along(a) * 10)).FindDevice(id)!.Position != device.Position)];
        }

        if (grip.Route is not int run || plan.FindRoute(run) is not { } route || grip.Section >= route.SectionCount)
        {
            return [];
        }

        if (grip.Part is not null)
        {
            return [route.Axis(grip.Section)];
        }

        return [.. Enumerable.Range(0, 3).Where(a => (IsTee(plan, grip) && route.IsOn(grip.Section, a)) || Sections(route, grip).Any(s => PlanEditor.CanMove(plan, route, s, a)))];
    }

    /// <summary>Moves what the mouse holds. When its connections do not allow the whole way, it goes about as far as they do.</summary>
    /// <param name="by">Movement of the mouse; only the given axes count.</param>
    /// <param name="reach">Distance in which something snaps to a line.</param>
    public static (RoomPlan Plan, IReadOnlyList<Guide> Guides) Move(RoomPlan plan, PartLibrary library, DragGrip grip, Vec3 by, IReadOnlyList<int> axes, double reach, double grid)
    {
        const int Attempts = 6;
        (RoomPlan Plan, IReadOnlyList<Guide> Guides) result = Try(plan, library, grip, by, axes, reach, grid);
        if (grip.Device is not null || !IsSame(plan, result.Plan) || !axes.Any(a => Math.Abs(by[a]) > grid))
        {
            return result;
        }

        double possible = 0;
        double refused = 1;
        for (int i = 0; i < Attempts; i++)
        {
            double part = (possible + refused) / 2;
            (RoomPlan Plan, IReadOnlyList<Guide> Guides) shorter = Try(plan, library, grip, by * part, axes, reach, grid);
            if (IsSame(plan, shorter.Plan))
            {
                refused = part;
            }
            else
            {
                possible = part;
                result = shorter;
            }
        }

        return result;
    }

    /// <summary>True when both plans have the same content.</summary>
    public static bool IsSame(RoomPlan first, RoomPlan second) => ReferenceEquals(first, second) || PlanFile.Write(first) == PlanFile.Write(second);

    private static (RoomPlan Plan, IReadOnlyList<Guide> Guides) Try(RoomPlan plan, PartLibrary library, DragGrip grip, Vec3 by, IReadOnlyList<int> axes, double reach, double grid)
    {
        if (grip.Device is int id)
        {
            Vec3 position = plan.FindDevice(id)!.Position;
            return Alignment.Move(plan, id, axes.Aggregate(position, (p, a) => p.With(a, p[a] + by[a])), axes, reach, grid);
        }

        if (grip.Route is not int run || plan.FindRoute(run) is not { } route)
        {
            return (plan, []);
        }

        List<Guide> guides = [];
        if (grip.Part is int index)
        {
            // The movement of the mouse along the pipe as the view shows it.
            InlinePart part = route.Parts[index];
            Vec3 direction = route.Direction(part.Section);
            int axis = route.Axis(part.Section);
            double seen = axes.Sum(a => direction[a] * direction[a]);
            double delta = seen < 0.01 ? 0 : axes.Sum(a => by[a] * direction[a]) / seen * direction[axis];
            (double place, Vec3? target) = Snap(plan, route, part.Section, axis, part.Coordinate, part.Coordinate + delta, reach, grid);
            RoomPlan moved = delta == 0 ? plan : PlanBuilder.MovePart(plan, library, run, index, place);
            InlinePart now = moved.FindRoute(run)!.Parts[index];
            AddGuide(guides, axis, moved.FindRoute(run)!.PointAt(now.Section, now.Coordinate), target);
            return (moved, guides);
        }

        PlanPiece? piece = grip.Piece;
        if (IsTee(plan, grip) && PlanBuilder.BranchAt(plan, piece!) is { } branch)
        {
            int along = route.Axis(branch.End.Section);
            if (axes.Contains(along) && Math.Abs(by[along]) >= grid / 2)
            {
                (double place, Vec3? target) = Snap(plan, route, branch.End.Section, along, branch.End.Coordinate, branch.End.Coordinate + by[along], reach, grid);
                plan = PlanBuilder.MoveTee(plan, library, piece!, place);
                PipeRoute after = plan.FindRoute(branch.Branch.Id)!;
                AddGuide(guides, along, plan.Locate(branch.AtStart ? after.Start : after.End)?.Point ?? piece!.Place, target);
            }
        }

        foreach (int axis in axes.Where(a => Math.Abs(by[a]) >= grid / 2))
        {
            // A movement can merge sections; the rest of it then belongs to another section.
            foreach (int section in Sections(route, grip))
            {
                if (plan.FindRoute(run) is { } current && section < current.SectionCount && PlanEditor.CanMove(plan, current, section, axis))
                {
                    double here = route.Points[section][axis];
                    (double place, Vec3? target) = Snap(plan, route, section, axis, here, here + by[axis], reach, grid);
                    RoomPlan moved = PlanEditor.MoveSection(plan, run, section, axis, place);

                    // A place that is too far away can lead to a new course, which then is the old one.
                    if (moved.FindRoute(run) is not { } after || (after.Points.Count == current.Points.Count && after.Points.Zip(current.Points).All(p => (p.First - p.Second).Length < Tolerance)))
                    {
                        break;
                    }

                    plan = moved;
                    if (target is { } to && plan.FindRoute(run)!.Points.Where(p => Math.Abs(p[axis] - to[axis]) < Tolerance).Select(p => (Vec3?)p).MinBy(p => (p!.Value - to).Length) is { } from)
                    {
                        AddGuide(guides, axis, from, to);
                    }

                    break;
                }
            }
        }

        return (plan, guides);
    }

    /// <summary>What the movement of a piece holds; the sections of an elbow are tried one after the other.</summary>
    private static IReadOnlyList<int> Sections(PipeRoute route, DragGrip grip) =>
        grip.Piece is { } piece && piece.Section < route.SectionCount ? PlanBuilder.SectionsOf(route, piece) : [grip.Section];

    private static bool IsTee(RoomPlan plan, DragGrip grip) => grip is { Part: null, Piece: { IsPipe: false } piece } && PlanBuilder.BranchAt(plan, piece) is not null;

    private static void AddGuide(List<Guide> guides, int axis, Vec3 from, Vec3? to)
    {
        if (to is { } target && Math.Abs(from[axis] - target[axis]) < Tolerance)
        {
            guides.Add(new Guide(axis, from, target));
        }
    }

    /// <summary>The coordinate of the nearest line in reach, or the one of the grid.</summary>
    private static (double Place, Vec3? Target) Snap(RoomPlan plan, PipeRoute route, int section, int axis, double old, double wanted, double reach, double grid)
    {
        Vec3 middle = (route.Points[section] + route.Points[section + 1]) * 0.5;
        Vec3? target = Lines(plan, route, section, axis, old)
            .Where(p => Math.Abs(p[axis] - wanted) <= reach)
            .OrderBy(p => Math.Round(Math.Abs(p[axis] - wanted), 2)).ThenBy(p => (p - middle).Length)
            .Select(p => (Vec3?)p).FirstOrDefault();
        return target is { } found ? (found[axis], found) : (Math.Round(wanted / grid) * grid, null);
    }

    /// <summary>The connections, corners and ends that do not move along.</summary>
    private static IEnumerable<Vec3> Lines(RoomPlan plan, PipeRoute route, int section, int axis, double old)
    {
        foreach (Device device in plan.Devices)
        {
            for (int port = 0; port < device.Ports.Count; port++)
            {
                yield return device.PortPoint(port);
            }
        }

        // What hangs on this run moves with it.
        foreach (Vec3 point in plan.Routes.Where(r => r.Id != route.Id && !new[] { r.Start, r.End }.OfType<BranchEnd>().Any(b => b.Route == route.Id)).SelectMany(r => r.Points))
        {
            yield return point;
        }

        for (int i = 0; i < route.Points.Count; i++)
        {
            bool carried = (route.End is OpenEnd && i > section) || (route.Start is OpenEnd && i <= section);
            if (!carried && Math.Abs(route.Points[i][axis] - old) > Tolerance)
            {
                yield return route.Points[i];
            }
        }
    }
}
