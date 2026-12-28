using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Automation;

/// <param name="KeepRoutes">True to keep the existing pipe runs and only add what is missing.</param>
/// <param name="ShutOffs">Ball valves at the pump and the treatment devices.</param>
/// <param name="Bypass">A bypass around UV lamp, heating and electrolysis cell.</param>
public sealed record AutoOptions(bool KeepRoutes = false, bool ShutOffs = true, bool Bypass = false);

/// <param name="Style">What the courses prefer.</param>
/// <param name="ReturnsFirst">True to lay the pipes behind the filter before those of the suction side.</param>
public sealed record AutoStrategy(RouteStyle Style, bool ReturnsFirst = false);

/// <param name="Missing">What could not be done, in the language of the user; empty for a complete circuit.</param>
public sealed record AutoResult(RoomPlan Plan, IReadOnlyList<string> Missing);

/// <summary>
/// Lays the pipes of the whole circuit: skimmers and floor drains, pump, filter, treatment devices in their usual
/// order, inlets. The devices stay where the user has put them; wall passages are used as they are needed.
/// </summary>
public sealed class AutoPlanner
{
    /// <summary>Places that are tried for a branch, beginning with the nearest one.</summary>
    private const int MostPlaces = 12;

    private static readonly DeviceFunction[] s_order = [DeviceFunction.Pump, DeviceFunction.Filter, DeviceFunction.UvLamp, DeviceFunction.Heating, DeviceFunction.Cell];

    private static readonly double[] s_leads = [130, 200, 300];

    private readonly PartLibrary _library;
    private readonly AutoStrategy _strategy;
    private readonly List<string> _missing = [];
    private readonly List<(PortTarget From, PortTarget To)> _failed = [];
    private RoomPlan _plan;

    private AutoPlanner(RoomPlan plan, PartLibrary library, AutoStrategy strategy)
    {
        _plan = plan;
        _library = library;
        _strategy = strategy;
    }

    /// <exception cref="PlanException">The devices do not form a circuit.</exception>
    public static AutoResult Create(RoomPlan plan, PartLibrary library, AutoOptions options, AutoStrategy strategy, bool bevels = false) =>
        Create(plan, library, options, strategy, [bevels])[0];

    /// <summary>The same courses with 90° elbows and with 45° elbows, for each value of <paramref name="bevels"/>.</summary>
    /// <param name="bevels">True for 45° elbows at every corner with enough room.</param>
    /// <exception cref="PlanException">The devices do not form a circuit.</exception>
    internal static IReadOnlyList<AutoResult> Create(RoomPlan plan, PartLibrary library, AutoOptions options, AutoStrategy strategy, IReadOnlyList<bool> bevels)
    {
        const int MostAttempts = 5;
        RoomPlan start = options.KeepRoutes ? plan : plan with { Routes = [] };
        Circuit circuit = Circuit.Of(start);
        AutoPlanner? best = null;
        List<(PortTarget From, PortTarget To)> first = [];
        for (int attempt = 0; attempt < MostAttempts && best is not { _failed.Count: 0 }; attempt++)
        {
            var next = new AutoPlanner(start, library, strategy);
            next.Lay(circuit, first);
            if (best is null || next._failed.Count < best._failed.Count)
            {
                best = next;
            }

            // A pipe that found no way is laid first the next time, before others can block it.
            (PortTarget From, PortTarget To)[] blocked = [.. next._failed.Except(first)];
            if (blocked.Length == 0)
            {
                break;
            }

            first = [.. blocked, .. first];
        }

        return [.. bevels.Select(diagonal => best!.Finish(options, circuit, diagonal ? [.. options.KeepRoutes ? plan.Routes.Select(r => r.Id) : []] : null))];
    }

    /// <param name="kept">Pipe runs that keep their elbows, or null to leave all as they are.</param>
    private AutoResult Finish(AutoOptions options, Circuit circuit, HashSet<int>? kept)
    {
        var planner = new AutoPlanner(_plan, _library, _strategy);
        planner._missing.AddRange(_missing);
        if (kept is not null)
        {
            planner.AddBevels(kept);
        }

        foreach (Device device in circuit.Chain)
        {
            if (options.Bypass && device.Function is DeviceFunction.UvLamp or DeviceFunction.Heating or DeviceFunction.Cell && PlanModules.CanBypass(planner._plan, device))
            {
                planner.Try(p => PlanModules.AddBypass(p, _library, device.Id), device);
            }
        }

        foreach (Device device in options.ShutOffs ? circuit.Chain : [])
        {
            planner.Try(p => PlanModules.AddShutOffs(p, _library, device.Id), device);
        }

        return new AutoResult(planner._plan, planner._missing);
    }

    /// <summary>The devices of the circuit in the direction of the water.</summary>
    private sealed record Circuit(IReadOnlyList<Device> Chain, IReadOnlyList<Device> Sources, IReadOnlyList<Device> Returns)
    {
        public static Circuit Of(RoomPlan plan)
        {
            if (plan.Devices.Count(d => d.Function == DeviceFunction.Pump) != 1)
            {
                throw new PlanException(L.T("The automatic routing needs exactly one pump."));
            }

            Device[] chain = [.. s_order.SelectMany(function => plan.Devices.Where(d => d.Function == function))];
            foreach (Device device in chain)
            {
                if (PortOf(device, PortFlow.In) is null || PortOf(device, PortFlow.Out) is null)
                {
                    throw new PlanException(L.F($"{device.Name} needs a connection where the water flows in and one where it flows out. Choose them in the properties."));
                }
            }

            Device[] Of(DeviceFunction function) => [.. plan.Devices.Where(d => d.Function == function && d.Ports.Count > 0)];
            var circuit = new Circuit(chain, Of(DeviceFunction.Source), Of(DeviceFunction.Return));
            return circuit.Sources.Count > 0 && circuit.Returns.Count > 0
                ? circuit
                : throw new PlanException(L.T("The automatic routing needs a skimmer or floor drain and an inlet. Add them, or choose the function of the wall passages in the properties."));
        }
    }

    private static PortTarget? PortOf(Device device, PortFlow flow)
    {
        int index = Enumerable.Range(0, device.Ports.Count).FirstOrDefault(i => device.Ports[i].Flow == flow, -1);
        return index < 0 ? null : new PortTarget(device.Id, index);
    }

    private void Lay(Circuit circuit, IReadOnlyList<(PortTarget From, PortTarget To)> first)
    {
        PortTarget suction = PortOf(circuit.Chain[0], PortFlow.In)!;
        PortTarget last = PortOf(circuit.Chain[^1], PortFlow.Out)!;
        PortTarget[] sources = [.. circuit.Sources.Select(d => new PortTarget(d.Id, 0))];
        PortTarget[] returns = [.. circuit.Returns.Select(d => new PortTarget(d.Id, 0))];

        // The pool side first: it decides which passages lead to the pump and which to the inlets.
        sources = AssignPassages(sources, returns, suction, last, out returns);
        foreach ((PortTarget from, PortTarget to) in first)
        {
            Join(from, to);
        }

        Action[] steps =
        [
            () => JoinAll(sources, suction),
            () =>
            {
                for (int i = 0; i + 1 < circuit.Chain.Count; i++)
                {
                    JoinThroughWall(PortOf(circuit.Chain[i], PortFlow.Out)!, PortOf(circuit.Chain[i + 1], PortFlow.In)!);
                }
            },
            () => JoinAll(returns, last)
        ];
        foreach (Action step in _strategy.ReturnsFirst ? steps.Reverse() : steps)
        {
            step();
        }
    }

    /// <summary>
    /// Leads everything outside the room to wall passages and returns the ends inside the room that belong to the
    /// suction side; <paramref name="inlets"/> gets those of the inlets.
    /// </summary>
    private PortTarget[] AssignPassages(PortTarget[] sources, PortTarget[] returns, PortTarget suction, PortTarget last, out PortTarget[] inlets)
    {
        List<(PortTarget Inside, PortTarget Outside)> passages =
        [
            .. _plan.Devices.Where(d => d.Function == DeviceFunction.Passage && d.Ports.Count == 2)
                .Select(d => IsOutside(new PortTarget(d.Id, 0)) ? (new PortTarget(d.Id, 1), new PortTarget(d.Id, 0)) : (new PortTarget(d.Id, 0), new PortTarget(d.Id, 1)))
                .Where(p => !IsOutside(p.Item1) && IsOutside(p.Item2))
        ];
        inlets = [.. returns.Where(p => !IsOutside(p))];
        List<PortTarget> suctions = [.. sources.Where(p => !IsOutside(p))];

        // Skimmers and floor drains get a passage each when there are enough, so that they can be shut off separately.
        List<(PortTarget[] Ports, bool IsReturn)> groups =
        [
            ([.. returns.Where(IsOutside)], true),
            .. sources.Where(IsOutside).GroupBy(p => _plan.FindDevice(p.Device)!.Mount is { Side: MountSide.Floor }).Select(g => (g.ToArray(), false))
        ];
        groups.RemoveAll(g => g.Ports.Length == 0);
        if (groups.Count == 0)
        {
            return [.. suctions];
        }

        var used = new Dictionary<int, (PortTarget Inside, PortTarget Outside)>();
        for (int i = 0; i < groups.Count; i++)
        {
            Nets nets = new(_plan);
            foreach ((PortTarget Inside, PortTarget Outside) passage in passages.Where(p => groups[i].Ports.Any(port => nets.Same(port, p.Outside))))
            {
                used[i] = passage;
            }
        }

        List<(PortTarget Inside, PortTarget Outside)> free = [.. passages.Where(p => IsFree(p.Inside) && IsFree(p.Outside))];
        int needed = groups.Count - used.Count;
        int separate = groups.FindLastIndex(g => !g.IsReturn);
        if (needed > free.Count && groups.Count(g => !g.IsReturn) > 1 && !used.ContainsKey(separate))
        {
            // Skimmers and floor drains share a passage.
            groups[separate - 1] = ([.. groups[separate - 1].Ports, .. groups[separate].Ports], false);
            groups.RemoveAt(separate);
            needed--;
        }

        if (needed > free.Count)
        {
            throw new PlanException(L.T("There are too few free wall passages. The pipes from skimmers and floor drains and the pipe to the inlets need one each."));
        }

        Assign([.. Enumerable.Range(0, groups.Count).Where(i => !used.ContainsKey(i))]);
        for (int i = 0; i < groups.Count; i++)
        {
            JoinAll(groups[i].Ports, used[i].Outside);
        }

        inlets = [.. inlets, .. used.Where(u => groups[u.Key].IsReturn).Select(u => u.Value.Inside)];
        return [.. suctions, .. used.Where(u => !groups[u.Key].IsReturn).OrderBy(u => u.Key).Select(u => u.Value.Inside)];

        // Tries all ways to give the groups a passage and takes the one with the shortest distances.
        void Assign(int[] open)
        {
            const int MostPassages = 8;
            (PortTarget Inside, PortTarget Outside)[] candidates = [.. free.Take(MostPassages)];
            int[] chosen = new int[open.Length];
            int[]? best = null;
            double shortest = double.PositiveInfinity;
            Choose(0, 0);
            for (int i = 0; i < open.Length; i++)
            {
                used[open[i]] = candidates[best![i]];
            }

            void Choose(int position, double distance)
            {
                if (distance >= shortest)
                {
                    return;
                }

                if (position == open.Length)
                {
                    (shortest, best) = (distance, [.. chosen]);
                    return;
                }

                (PortTarget[] ports, bool isReturn) = groups[open[position]];
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (!chosen.Take(position).Contains(i))
                    {
                        chosen[position] = i;
                        Choose(position + 1, distance + ports.Sum(p => Distance(p, candidates[i].Outside)) + Distance(candidates[i].Inside, isReturn ? last : suction));
                    }
                }
            }
        }
    }

    /// <summary>Connects several ends with one: the farthest one directly, so that the others are near its pipe.</summary>
    private void JoinAll(IEnumerable<PortTarget> ends, PortTarget target)
    {
        foreach (PortTarget end in ends.OrderByDescending(e => Distance(e, target)).ToList())
        {
            JoinThroughWall(end, target);
        }
    }

    /// <summary>
    /// Connects two ports; when one of them is outside the room, for example at a heat pump, through the free wall
    /// passage with the shortest way.
    /// </summary>
    private void JoinThroughWall(PortTarget from, PortTarget to)
    {
        if (IsOutside(from) == IsOutside(to) || new Nets(_plan).Same(from, to))
        {
            Join(from, to);
            return;
        }

        (PortTarget Near, PortTarget Far)[] passages =
        [
            .. _plan.Devices.Where(d => d.Function == DeviceFunction.Passage && d.Ports.Count == 2)
                .Select(d => (new PortTarget(d.Id, 0), new PortTarget(d.Id, 1)))
                .Select(p => IsOutside(p.Item1) == IsOutside(from) ? p : (p.Item2, p.Item1))
                .Where(p => IsFree(p.Item1) && IsFree(p.Item2) && IsOutside(p.Item1) == IsOutside(from) && IsOutside(p.Item2) == IsOutside(to))
                .OrderBy(p => Distance(from, p.Item1) + Distance(p.Item2, to))
        ];
        if (passages.Length == 0)
        {
            _missing.Add(L.F($"{Name(from)} could not be connected to {Name(to)}: there is no free wall passage between them."));
            return;
        }

        Join(from, passages[0].Near);
        Join(passages[0].Far, to);
    }

    /// <summary>Connects two ports or the pipes that already lead to them.</summary>
    private void Join(PortTarget from, PortTarget to)
    {
        var nets = new Nets(_plan);
        if (nets.Same(from, to))
        {
            return;
        }

        bool outside = IsOutside(from);
        PortTarget? start = OpenEnd(from);
        PortTarget? end = OpenEnd(to);
        RoomPlan? found = start is not null && end is not null ? Direct(start, end)
            : start is not null ? Branch(start, to)
            : end is not null ? Branch(end, from)
            : null;
        if (found is null)
        {
            _failed.Add((from, to));
            _missing.Add(L.F($"{Name(from)} could not be connected to {Name(to)}."));
        }
        else
        {
            _plan = found;
        }

        // The port itself, or the other side of a passage that its pipes lead to.
        PortTarget? OpenEnd(PortTarget port) => IsFree(port) ? port
            : _plan.Devices.SelectMany(d => Enumerable.Range(0, d.Ports.Count).Select(i => new PortTarget(d.Id, i)))
                .FirstOrDefault(p => _plan.FindDevice(p.Device)!.Function == DeviceFunction.Passage && IsFree(p) && IsOutside(p) == outside && nets.Same(p, port));

        RoomPlan? Direct(PortTarget a, PortTarget b) => Best([b]);

        RoomPlan? Branch(PortTarget end, PortTarget net)
        {
            Vec3 point = Point(end);
            return Best([
                .. _plan.Routes.Where(r => nets.Same(r.Id, net) && r.Points.All(p => IsOutside(p) == outside))
                    .SelectMany(r => PlanModules.Places(r, true).Where((_, i) => i % 4 == 0).Select(p => (Target: new PipeTarget(r.Id, p.Section, p.Coordinate), Distance: (r.PointAt(p.Section, p.Coordinate) - point).Length)))
                    .OrderBy(p => p.Distance).Take(MostPlaces).Select(p => p.Target)
            ], end);
        }

        // The shortest connection without a problem, or else the first one at all; its problems are shown to the user.
        RoomPlan? Best(IReadOnlyList<PlanTarget> targets, PortTarget? port = null)
        {
            RoomPlan? fallback = null;
            (int Errors, HashSet<PlanProblem> Hints) old = PlanModules.Quality(_plan, _library);
            RoomPlan? good = null;
            double shortest = double.PositiveInfinity;
            foreach (double lead in outside ? [130] : s_leads.Where(l => l >= _strategy.Style.Lead))
            {
                foreach (PlanTarget target in targets)
                {
                    try
                    {
                        RoomPlan candidate = PlanEditor.Connect(_plan, port ?? start!, target, outside ? new HoseRun() : null, _strategy.Style with { Lead = lead });
                        PipeRoute route = candidate.Routes[^1];
                        double cost = Enumerable.Range(0, route.SectionCount).Sum(s => route.Length(s) + _strategy.Style.CornerCost);
                        if (cost < shortest && PlanModules.IsBetter(old, candidate, _library))
                        {
                            (good, shortest) = (candidate, cost);
                        }

                        fallback ??= candidate;
                    }
                    catch (PlanException)
                    {
                        // Another place can still work.
                    }
                }

                if (good is not null)
                {
                    return good;
                }
            }

            return fallback;
        }
    }

    private void AddBevels(HashSet<int> kept)
    {
        const double Setback = 100;
        foreach (PipeRoute route in _plan.Routes.Where(r => r.Hose is null && !kept.Contains(r.Id)).ToList())
        {
            for (int corner = 1; corner < route.SectionCount; corner++)
            {
                RoomPlan candidate = PlanEditor.SetBevel(_plan, route.Id, corner, Setback);
                if (PlanModules.IsBetter(_plan, candidate, _library))
                {
                    _plan = candidate;
                }
            }
        }
    }

    private void Try(Func<RoomPlan, RoomPlan> change, Device device)
    {
        try
        {
            _plan = change(_plan);
        }
        catch (PlanException exception)
        {
            _missing.Add($"{device.Name}: {exception.Message}");
        }
    }

    private Vec3 Point(PortTarget port) => _plan.FindDevice(port.Device)!.PortPoint(port.Port);

    private double Distance(PortTarget a, PortTarget b)
    {
        Vec3 between = Point(a) - Point(b);
        return Math.Abs(between.X) + Math.Abs(between.Y) + Math.Abs(between.Z);
    }

    private bool IsOutside(PortTarget port) => IsOutside(Point(port));

    private bool IsOutside(Vec3 point) => _plan.IsOutside(Box3.Around(point, point));

    private bool IsFree(PortTarget port) => !PlanEditor.IsConnected(_plan, port.Device, port.Port);

    private string Name(PortTarget port)
    {
        Device device = _plan.FindDevice(port.Device)!;
        return $"{device.Name}, {device.Ports[port.Port].Name}";
    }

    /// <summary>Which ports and pipe runs belong together because pipes or a wall passage join them.</summary>
    private sealed class Nets
    {
        private readonly Dictionary<object, object> _parents = [];

        public Nets(RoomPlan plan)
        {
            foreach (PipeRoute route in plan.Routes)
            {
                foreach (RouteEnd end in new[] { route.Start, route.End })
                {
                    if (end is PortEnd port)
                    {
                        Unite(route.Id, new PortTarget(port.Device, port.Port));
                    }
                    else if (end is BranchEnd branch)
                    {
                        Unite(route.Id, branch.Route);
                    }
                }
            }

            foreach (Device passage in plan.Devices.Where(d => d.Function == DeviceFunction.Passage && d.Ports.Count == 2))
            {
                Unite(new PortTarget(passage.Id, 0), new PortTarget(passage.Id, 1));
            }
        }

        /// <param name="a">A <see cref="PortTarget"/> or the id of a pipe run.</param>
        public bool Same(object a, object b) => Root(a).Equals(Root(b));

        private void Unite(object a, object b) => _parents[Root(a)] = Root(b);

        private object Root(object key)
        {
            while (_parents.TryGetValue(key, out object? parent) && !parent.Equals(key))
            {
                key = parent;
            }

            return key;
        }
    }
}
