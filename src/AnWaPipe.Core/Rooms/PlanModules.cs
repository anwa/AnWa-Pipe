using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Rooms;

/// <summary>
/// Groups of parts that belong together and are put into a plan in one step. Every module looks for a place where all
/// of its parts fit; the result consists of ordinary pipe runs and parts that can be moved and removed one by one.
/// </summary>
public static class PlanModules
{
    /// <summary>Step in which places along a pipe run are tried.</summary>
    private const double Step = 25;

    /// <summary>The functions of devices that can be shut off and bypassed.</summary>
    private static readonly DeviceFunction[] s_treatments = [DeviceFunction.Filter, DeviceFunction.UvLamp, DeviceFunction.Cell, DeviceFunction.Heating];

    /// <summary>True when a bypass around the device is possible: water flows through it, both sides have a pipe and no other pipe joins them yet.</summary>
    public static bool CanBypass(RoomPlan plan, Device device)
    {
        return s_treatments.Contains(device.Function) && InRoom(plan, Side(plan, device, PortFlow.In)) is { } before && InRoom(plan, Side(plan, device, PortFlow.Out)) is { } after
            && !plan.Routes.Any(r => (Joins(r.Start, before.Route) && Joins(r.End, after.Route)) || (Joins(r.End, before.Route) && Joins(r.Start, after.Route)));

        static bool Joins(RouteEnd end, PipeRoute route) => end is BranchEnd branch && branch.Route == route.Id;
    }

    /// <summary>The connected ports of a device without a ball valve in their pipe run.</summary>
    public static IReadOnlyList<int> PortsWithoutValve(RoomPlan plan, PartLibrary library, Device device) =>
        device.Function != DeviceFunction.Pump && !s_treatments.Contains(device.Function) ? []
            : [.. Enumerable.Range(0, device.Ports.Count).Where(i => InRoom(plan, At(plan, device, i)) is { } side && !side.Route.Parts.Any(p => PlanCheck.IsValve(p, library)))];

    /// <summary>Puts a ball valve into every pipe run at the device that has none, as near to the device as possible.</summary>
    /// <exception cref="PlanException">There is no room for a valve.</exception>
    public static RoomPlan AddShutOffs(RoomPlan plan, PartLibrary library, int device)
    {
        foreach (int port in PortsWithoutValve(plan, library, plan.FindDevice(device)!))
        {
            Device current = plan.FindDevice(device)!;
            (PipeRoute route, bool atStart) = InRoom(plan, At(plan, current, port))!.Value;
            plan = PutFirst(plan, library, route.Id, library.Standard(PlanParts.BallValve).Id, Places(route, atStart))
                ?? throw new PlanException(L.F($"{route.Name}: no straight piece is long enough for a ball valve."));
        }

        return plan;
    }

    /// <summary>
    /// The pipe run at a device that takes its valves and its bypass. A hose of a device outside the room takes none, so it
    /// is the pipe run on the other side of the wall passage.
    /// </summary>
    private static (PipeRoute Route, bool AtStart)? InRoom(RoomPlan plan, (PipeRoute Route, bool AtStart)? atDevice)
    {
        if (atDevice is not { } side)
        {
            return null;
        }

        RouteEnd other = side.AtStart ? side.Route.End : side.Route.Start;
        return side.Route.Hose is not null && other is PortEnd end && plan.FindDevice(end.Device) is { Function: DeviceFunction.Passage, Ports.Count: 2 } passage
            && At(plan, passage, 1 - end.Port) is { } inside ? inside : side;
    }

    /// <summary>
    /// Leads a pipe around a device, with a valve on both of its sides and a closed one in the bypass. Existing valves
    /// between the device and the new tees are used.
    /// </summary>
    /// <exception cref="PlanException">There is no room for the bypass.</exception>
    public static RoomPlan AddBypass(RoomPlan plan, PartLibrary library, int device)
    {
        // A tee, a valve and short pipes between them.
        const double Nearest = 250;
        const double Coarse = 150;
        const int MostPlaces = 6;
        const int MostTries = 12;
        Device bypassed = plan.FindDevice(device)!;
        if (!CanBypass(plan, bypassed))
        {
            throw new PlanException(L.T("Connect the inlet and the outlet of the device first."));
        }

        (PipeRoute before, bool beforeStart) = InRoom(plan, Side(plan, bypassed, PortFlow.In))!.Value;
        (PipeRoute after, bool afterStart) = InRoom(plan, Side(plan, bypassed, PortFlow.Out))!.Value;
        if (before.Id == after.Id)
        {
            throw new PlanException(L.T("Connect the inlet and the outlet of the device first."));
        }

        var pairs =
            from a in Tees(before, beforeStart)
            from b in Tees(after, afterStart)
            orderby a.Distance + b.Distance
            select (a, b);
        int tries = 0;
        foreach (((int Section, double Coordinate, double Distance) a, (int Section, double Coordinate, double Distance) b) in pairs)
        {
            RoomPlan candidate;
            try
            {
                candidate = PlanEditor.Connect(plan, new PipeTarget(before.Id, a.Section, a.Coordinate), new PipeTarget(after.Id, b.Section, b.Coordinate));
            }
            catch (PlanException)
            {
                continue;
            }

            if (!IsBetter(plan, candidate, library))
            {
                continue;
            }

            if (++tries > MostTries)
            {
                break;
            }

            PipeRoute bypass = candidate.Routes[^1];
            candidate = PlanEditor.Rename(candidate, bypass.Id, L.F($"Bypass {bypassed.Name}"));
            RoomPlan? complete = Put(candidate, before.Id, beforeStart, a.Distance);
            complete = complete is null ? null : Put(complete, after.Id, afterStart, b.Distance);
            complete = complete is null ? null : PutFirst(complete, library, bypass.Id, library.Standard(PlanParts.BallValve).Id, FromMiddle(bypass), isClosed: true);
            if (complete is not null)
            {
                return complete;
            }
        }

        throw new PlanException(L.T("There is no room for the bypass. Longer straight pipes on both sides of the device help."));

        // The valve goes between the device and the tee, unless there is one already.
        RoomPlan? Put(RoomPlan current, int id, bool atStart, double distance)
        {
            PipeRoute route = current.FindRoute(id)!;
            var between = Places(route, atStart).Where(p => p.Distance < distance).ToList();
            bool exists = route.Parts.Any(p => PlanCheck.IsValve(p, library) && DistanceOf(route, atStart, p.Section, p.Coordinate) < distance);
            return exists ? current : PutFirst(current, library, id, library.Standard(PlanParts.BallValve).Id, between);
        }

        static List<(int Section, double Coordinate, double Distance)> Tees(PipeRoute route, bool atStart)
        {
            List<(int Section, double Coordinate, double Distance)> places = [];
            foreach ((int Section, double Coordinate, double Distance) place in Places(route, atStart).Where(p => p.Distance >= Nearest))
            {
                if (places.Count == 0 || place.Section != places[^1].Section || place.Distance - places[^1].Distance >= Coarse)
                {
                    places.Add(place);
                }
            }

            return [.. places.Take(MostPlaces)];
        }
    }

    /// <summary>Puts an electrode holder into a pipe run and a dosing point as far behind it as possible.</summary>
    /// <exception cref="PlanException">There is no room for the parts.</exception>
    public static RoomPlan AddMeasuring(RoomPlan plan, PartLibrary library, int route)
    {
        PipeRoute run = plan.FindRoute(route)!;
        PlanFlow flow = PlanFlow.Create(plan, PlanModel.Create(plan, library), library);
        bool forwards = flow.Runs.FirstOrDefault(r => r.Route == route && Math.Abs(r.Flow) > FlowLink.Standstill)?.Flow is not < 0;
        List<(int Section, double Coordinate, double Distance)> places = Places(run, forwards);
        RoomPlan? result = PutFirst(plan, library, route, library.Standard(PlanParts.ElectrodeHolder).Id, places);
        if (result is not null)
        {
            InlinePart holder = result.FindRoute(route)!.Parts[^1];
            double distance = DistanceOf(run, forwards, holder.Section, holder.Coordinate);
            result = PutFirst(result, library, route, library.Standard(PlanParts.DosingSaddle).Id, places.Where(p => p.Distance > distance).Reverse());
        }

        return result ?? throw new PlanException(L.F($"{run.Name}: no room for an electrode holder with a dosing point behind it."));
    }

    /// <summary>The devices of a function whose connections are all free, for example inlets that belong to one manifold.</summary>
    public static IReadOnlyList<Device> Unconnected(RoomPlan plan, DeviceFunction function) =>
        [.. plan.Devices.Where(d => d.Function == function && d.Ports.Count > 0 && !Enumerable.Range(0, d.Ports.Count).Any(i => PlanEditor.IsConnected(plan, d.Id, i)))];

    /// <summary>Connects all free devices of a function with branches to a pipe run, each at the nearest place that fits.</summary>
    /// <exception cref="PlanException">A device cannot be connected.</exception>
    public static RoomPlan ConnectAll(RoomPlan plan, PartLibrary library, int route, DeviceFunction function)
    {
        const int MostTries = 10;
        foreach (Device device in Unconnected(plan, function))
        {
            PipeRoute host = plan.FindRoute(route)!;
            Vec3 port = device.PortPoint(0);
            RoomPlan? found = null;
            foreach ((int section, double coordinate, _) in Spread(host).OrderBy(p => (host.PointAt(p.Section, p.Coordinate) - port).Length).Take(MostTries))
            {
                try
                {
                    RoomPlan candidate = PlanEditor.Connect(plan, new PortTarget(device.Id, 0), new PipeTarget(route, section, coordinate), host.Hose is null ? null : new HoseRun());
                    if (IsBetter(plan, candidate, library))
                    {
                        found = candidate;
                        break;
                    }
                }
                catch (PlanException)
                {
                    // Another place can still work.
                }
            }

            plan = found ?? throw new PlanException(L.F($"{device.Name} could not be connected to {host.Name}."));
        }

        return plan;

        static IEnumerable<(int Section, double Coordinate, double Distance)> Spread(PipeRoute host) => Places(host, true).Where((_, i) => i % 4 == 0);
    }

    /// <summary>The pipe run at the port for a direction of the water, and whether it starts there.</summary>
    private static (PipeRoute Route, bool AtStart)? Side(RoomPlan plan, Device device, PortFlow flow) =>
        Enumerable.Range(0, device.Ports.Count).Where(i => device.Ports[i].Flow == flow).Select(i => At(plan, device, i)).FirstOrDefault(s => s is not null);

    private static (PipeRoute Route, bool AtStart)? At(RoomPlan plan, Device device, int port)
    {
        foreach (PipeRoute route in plan.Routes)
        {
            foreach ((RouteEnd end, bool atStart) in new[] { (route.Start, true), (route.End, false) })
            {
                if (end is PortEnd p && p.Device == device.Id && p.Port == port)
                {
                    return (route, atStart);
                }
            }
        }

        return null;
    }

    /// <summary>Places in the sections of a pipe run with their distance along it, beginning at one of its ends.</summary>
    internal static List<(int Section, double Coordinate, double Distance)> Places(PipeRoute route, bool fromStart)
    {
        List<(int Section, double Coordinate, double Distance)> places = [];
        double before = 0;
        for (int i = 0; i < route.SectionCount; i++)
        {
            int section = fromStart ? i : route.SectionCount - 1 - i;
            Vec3 start = route.Points[fromStart ? section : section + 1];
            Vec3 direction = fromStart ? route.Direction(section) : -route.Direction(section);
            double length = route.Length(section);
            for (double along = Step; along < length; along += Step)
            {
                places.Add((section, (start + (direction * along))[route.Axis(section)], before + along));
            }

            before += length;
        }

        return places;
    }

    private static double DistanceOf(PipeRoute route, bool fromStart, int section, double coordinate)
    {
        IEnumerable<int> passed = fromStart ? Enumerable.Range(0, section) : Enumerable.Range(section + 1, route.SectionCount - section - 1);
        return passed.Sum(route.Length) + (route.PointAt(section, coordinate) - route.Points[fromStart ? section : section + 1]).Length;
    }

    private static IEnumerable<(int Section, double Coordinate, double Distance)> FromMiddle(PipeRoute route)
    {
        double middle = Enumerable.Range(0, route.SectionCount).Sum(route.Length) / 2;
        return Places(route, true).OrderBy(p => Math.Abs(p.Distance - middle));
    }

    /// <summary>The plan with a part at the first place where it fits, or null when there is none.</summary>
    private static RoomPlan? PutFirst(
        RoomPlan plan, PartLibrary library, int route, string part, IEnumerable<(int Section, double Coordinate, double Distance)> places, bool isClosed = false)
    {
        (int errors, HashSet<PlanProblem> hints) = Quality(plan, library);
        foreach ((int section, double coordinate, _) in places)
        {
            for (int turns = 0; turns < 4; turns++)
            {
                RoomPlan candidate = PlanEditor.AddPart(plan, route, new InlinePart(part, section, coordinate, turns, IsClosed: isClosed));
                PlanModel model = PlanModel.Create(candidate, library);
                if (model.Problems.Count(p => p.IsError) > errors || model.Problems.Any(p => p.Route == route && p.Section == section && !hints.Contains(p)))
                {
                    // Turning the part does not make it shorter.
                    break;
                }

                if (Collisions.Find(candidate, model).All(hints.Contains))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>True when a change causes no error, no collision and no pipe through a device.</summary>
    internal static bool IsBetter(RoomPlan old, RoomPlan changed, PartLibrary library) => IsBetter(Quality(old, library), changed, library);

    /// <param name="old">The quality of the plan before the change, for the comparison with many changes.</param>
    internal static bool IsBetter((int Errors, HashSet<PlanProblem> Hints) old, RoomPlan changed, PartLibrary library)
    {
        (int after, HashSet<PlanProblem> now) = Quality(changed, library);
        return after <= old.Errors && now.IsSubsetOf(old.Hints);
    }

    internal static (int Errors, HashSet<PlanProblem> Hints) Quality(RoomPlan plan, PartLibrary library)
    {
        PlanModel model = PlanModel.Create(plan, library);
        return (model.Problems.Count(p => p.IsError), [.. model.Problems.Where(p => !p.IsError), .. Collisions.Find(plan, model)]);
    }
}
