using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Rooms;

/// <summary>A line that shows with what a connection is aligned.</summary>
/// <param name="Axis">The axis on which both points have the same coordinate.</param>
public sealed record Guide(int Axis, Vec3 From, Vec3 To);

/// <summary>A movement of a device that makes a pipe run simpler. Nothing is moved before the user has chosen it.</summary>
/// <param name="Distance">Movement along the axis in millimetres, with its sign.</param>
/// <param name="Plan">The plan after the movement.</param>
/// <param name="Saved">Elbows that the whole plan needs less, or a negative number for more.</param>
/// <param name="Others">Names of the other pipe runs that change.</param>
public sealed record AlignmentOffer(int Device, int Axis, double Distance, RoomPlan Plan, int Saved, IReadOnlyList<string> Others);

/// <summary>Aligns the connections of devices with each other and with the pipes that lead to them.</summary>
public static class Alignment
{
    /// <summary>A longer offset is no accident, and the user would not expect a device to move that far.</summary>
    private const double LongestOffset = 250;

    private const double Tolerance = 0.01;

    /// <summary>
    /// Moves a device with the mouse. A connection that comes close to another one or to the line of a pipe takes its
    /// exact coordinate; everywhere else the grid applies.
    /// </summary>
    /// <param name="wanted">Where the mouse has moved the device.</param>
    /// <param name="axes">The axes that the movement can change.</param>
    /// <param name="reach">Distance in which a connection snaps in.</param>
    public static (RoomPlan Plan, IReadOnlyList<Guide> Guides) Move(RoomPlan plan, int id, Vec3 wanted, IReadOnlyList<int> axes, double reach, double grid)
    {
        Device device = plan.FindDevice(id)!;
        Vec3 position = device.Position;
        List<(int Port, int Axis, Vec3 Target)> snapped = [];
        foreach (int axis in axes)
        {
            double delta = wanted[axis] - device.Position[axis];
            if (Math.Abs(delta) < grid / 2)
            {
                // Without a movement along this axis the device keeps its coordinate, also beside the grid.
                continue;
            }

            (int Port, Vec3 Target, double Delta)? nearest = null;
            foreach ((int port, Vec3 target) in Targets(plan, device, axis))
            {
                double needed = target[axis] - device.PortPoint(port)[axis];
                if (Math.Abs(needed - delta) <= reach && (nearest is null || Math.Abs(needed - delta) < Math.Abs(nearest.Value.Delta - delta) - Tolerance))
                {
                    nearest = (port, target, needed);
                }
            }

            if (nearest is { } found)
            {
                position = position.With(axis, device.Position[axis] + found.Delta);
                snapped.Add((found.Port, axis, found.Target));
            }
            else
            {
                position = position.With(axis, Math.Round(wanted[axis] / grid) * grid);
            }
        }

        if (device.Mount is null && plan.Pool is null)
        {
            // Without a pool, devices stay in the room and stop at its walls.
            foreach (int axis in axes)
            {
                double least = device.Position[axis] - device.Bounds.Min[axis];
                double most = plan.Room.Bounds.Max[axis] - (device.Bounds.Max[axis] - device.Position[axis]);
                position = position.With(axis, Math.Max(least, Math.Min(most, position[axis])));
            }
        }

        if (position == device.Position)
        {
            return (plan, []);
        }

        RoomPlan moved = PlanEditor.MoveDevice(plan, id, position);
        Device placed = moved.FindDevice(id)!;
        return (moved, [.. snapped.Select(s => new Guide(s.Axis, placed.PortPoint(s.Port), s.Target)).Where(g => Math.Abs(g.From[g.Axis] - g.To[g.Axis]) < Tolerance)]);
    }

    /// <summary>
    /// The movements of a device at one of the ends of a pipe run that remove a short offset, the best one first. Only
    /// movements that cause no new problem are offered.
    /// </summary>
    public static IReadOnlyList<AlignmentOffer> Offers(RoomPlan plan, PartLibrary library, int routeId)
    {
        if (plan.FindRoute(routeId) is not { Hose: null, HasOpenEnd: false } route)
        {
            return [];
        }

        int? start = (route.Start as PortEnd)?.Device;
        int? end = (route.End as PortEnd)?.Device;
        if (start == end)
        {
            return [];
        }

        int problems = PlanModel.Create(plan, library).Problems.Count;
        List<AlignmentOffer> offers = [];
        for (int section = 1; section < route.SectionCount - 1; section++)
        {
            int axis = route.Axis(section);
            if (route.IsSlanted(section))
            {
                continue;
            }

            double offset = route.Points[section + 1][axis] - route.Points[section][axis];
            if (Math.Abs(offset) > LongestOffset)
            {
                continue;
            }

            foreach ((int? id, double distance) in new[] { (start, offset), (end, -offset) })
            {
                if (id is not int device || offers.Any(o => o.Device == device && o.Axis == axis && Math.Abs(o.Distance - distance) < Tolerance)
                    || Shift(plan, plan.FindDevice(device)!, axis, distance) is not { } moved)
                {
                    continue;
                }

                if (Corners(moved.FindRoute(routeId)!) >= Corners(route))
                {
                    moved = PlanEditor.ProposeAgain(moved, routeId);
                }

                PipeRoute result = moved.FindRoute(routeId)!;
                if (Corners(result) < Corners(route) && !PlanEditor.IsCramped(moved, result) && PlanModel.Create(moved, library).Problems.Count <= problems)
                {
                    offers.Add(new AlignmentOffer(
                        device, axis, distance, moved, plan.Routes.Sum(Corners) - moved.Routes.Sum(Corners),
                        [.. plan.Routes.Where(r => r.Id != routeId && moved.FindRoute(r.Id) is { } other && !other.Points.SequenceEqual(r.Points)).Select(r => r.Name)]));
                }
            }
        }

        return [.. offers.OrderByDescending(o => o.Saved).ThenBy(o => Math.Abs(o.Distance)).ThenBy(o => o.Others.Count)];
    }

    /// <summary>The movements that save elbows in a whole plan, the best ones first; for a plan that was laid automatically.</summary>
    public static IReadOnlyList<AlignmentOffer> BestOffers(RoomPlan plan, PartLibrary library, int most) =>
    [
        .. plan.Routes.SelectMany(r => Offers(plan, library, r.Id)).Where(o => o.Saved > 0)
            .OrderByDescending(o => o.Saved).ThenBy(o => Math.Abs(o.Distance))
            .DistinctBy(o => (o.Device, o.Axis)).Take(most)
    ];

    private static int Corners(PipeRoute route) => route.Points.Count - 2;

    private static RoomPlan? Shift(RoomPlan plan, Device device, int axis, double distance)
    {
        RoomPlan moved = PlanEditor.MoveDevice(plan, device.Id, device.Position + (Vec3.Along(axis) * distance));
        Vec3 way = moved.FindDevice(device.Id)!.Position - device.Position;
        return (way - (Vec3.Along(axis) * distance)).Length < Tolerance ? moved : null;
    }

    /// <summary>True for a run that is connected to the device, also by way of other runs.</summary>
    private static bool Follows(RoomPlan plan, PipeRoute route, int device, HashSet<int> seen) =>
        seen.Add(route.Id) && new[] { route.Start, route.End }.Any(e => e is PortEnd port && port.Device == device
            || e is BranchEnd branch && plan.FindRoute(branch.Route) is { } host && Follows(plan, host, device, seen));

    /// <summary>The points that a connection of the device can be aligned with.</summary>
    private static IEnumerable<(int Port, Vec3 Target)> Targets(RoomPlan plan, Device device, int axis)
    {
        for (int port = 0; port < device.Ports.Count; port++)
        {
            foreach (Device other in plan.Devices.Where(d => d.Id != device.Id))
            {
                for (int i = 0; i < other.Ports.Count; i++)
                {
                    yield return (port, other.PortPoint(i));
                }
            }

            // Corners and open ends of the runs that do not follow this device.
            foreach (Vec3 point in plan.Routes.Where(r => !Follows(plan, r, device.Id, [])).SelectMany(r => r.Points))
            {
                yield return (port, point);
            }

            // Where an offset of the own pipe run disappears.
            var here = new PortEnd(device.Id, port);
            foreach (PipeRoute route in plan.Routes.Where(r => r.Hose is null && !r.HasOpenEnd && (r.Start == here || r.End == here)))
            {
                for (int section = 1; section < route.SectionCount - 1; section++)
                {
                    if (route.IsOn(section, axis))
                    {
                        Vec3 from = route.Points[section];
                        Vec3 to = route.Points[section + 1];
                        bool atStart = route.Start == here;
                        Vec3 way = atStart ? to - from : from - to;
                        Vec3 far = atStart ? to : from;
                        yield return (port, far.With(axis, device.PortPoint(port)[axis] + way[axis]));
                    }
                }
            }
        }
    }
}
