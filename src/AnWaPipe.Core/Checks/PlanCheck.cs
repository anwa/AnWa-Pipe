using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Checks;

/// <summary>The flow of the water in a plan and everything that is worth a second look. All findings are hints.</summary>
public sealed class PlanCheck
{
    /// <summary>
    /// The usual order in the direction of the water. The manual of the Intex salt system states that a cell comes last,
    /// those of the UV lamps that they come directly after the filter, and that of a pH controller the order heating,
    /// electrodes, dosing, cell; the other rules are common practice.
    /// </summary>
    private static readonly (Stage First, Stage Second)[] s_order =
    [
        (Stage.Pump, Stage.Filter), (Stage.Filter, Stage.Uv), (Stage.Filter, Stage.Heating), (Stage.Filter, Stage.Cell),
        (Stage.Uv, Stage.Cell), (Stage.Heating, Stage.Cell), (Stage.Filter, Stage.Electrodes), (Stage.Filter, Stage.Dosing),
        (Stage.Electrodes, Stage.Cell), (Stage.Electrodes, Stage.Dosing), (Stage.Uv, Stage.Heating), (Stage.Uv, Stage.Electrodes),
        (Stage.Uv, Stage.Dosing), (Stage.Heating, Stage.Electrodes), (Stage.Heating, Stage.Dosing), (Stage.Dosing, Stage.Cell)
    ];

    /// <summary>The manuals want a UV lamp away from dosing and electrolysis without a number; this distance is assumed.</summary>
    private const double LeastUvDistance = 500;

    /// <summary>The manual of the OKU filter recommends to filter the water twice a day.</summary>
    private const double TurnsPerDay = 2;

    private readonly RoomPlan _plan;
    private readonly PlanModel _model;
    private readonly FlowSettings _settings;
    private readonly List<PlanProblem> _problems = [];
    private readonly List<string> _notes = [];

    private PlanCheck(RoomPlan plan, PlanModel model, PartLibrary library, FlowSettings settings)
    {
        _plan = plan;
        _model = model;
        _settings = settings;
        Flow = PlanFlow.Create(plan, model, library);
    }

    private enum Stage
    {
        Pump,
        Filter,
        Uv,
        Heating,
        Cell,
        Electrodes,
        Dosing
    }

    public PlanFlow Flow { get; }

    public IReadOnlyList<PlanProblem> Problems => _problems;

    /// <summary>What the results are based on, and what cannot be calculated.</summary>
    public IReadOnlyList<string> Notes => _notes;

    public static PlanCheck Create(RoomPlan plan, PlanModel model, PartLibrary library, FlowSettings settings)
    {
        var check = new PlanCheck(plan, model, library, settings);
        check._problems.AddRange(Collisions.Find(plan, model));
        check.CheckFunctions();
        check.CheckVelocities();
        check.CheckOrder(library);
        check.CheckUvLamps();
        check.CheckShutOffs(library);
        check.AddNotes();
        return check;
    }

    /// <summary>The spaces that have to stay free around a device.</summary>
    public static IReadOnlyList<Box3> Spaces(Device device) => [.. TurnedSpaces(device).Select(s => s.Bounds)];

    /// <summary>The same spaces in the direction of the device.</summary>
    public static IReadOnlyList<TurnedBody> TurnedSpaces(Device device) => [.. Collisions.Spaces(device).Select(s => s.Space)];

    private void CheckFunctions()
    {
        foreach (Device device in _plan.Devices)
        {
            bool connected = Enumerable.Range(0, device.Ports.Count).Any(i => PlanEditor.IsConnected(_plan, device.Id, i));
            if (!connected)
            {
                continue;
            }

            if (device.Function == DeviceFunction.None)
            {
                Add(device, L.F($"{device.Name} has no function yet. Choose it in the properties, so that the flow can be calculated."));
                continue;
            }

            if (device.Function == DeviceFunction.Pump)
            {
                if (device.Hydraulics!.Curve is null)
                {
                    Add(device, L.F($"{device.Name} has no curve, so its flow cannot be calculated."));
                }
                else if (Flow.Pumps.FirstOrDefault(p => p.Device == device.Id) is not { } point)
                {
                    Add(device, L.F($"{device.Name}: no water can flow. The circuit is open, or a valve closes it."));
                }
                else if (point.IsBeyondCurve)
                {
                    Add(device, L.F($"{device.Name}: the flow is larger than the curve of the pump shows."));
                }

                continue;
            }

            if (Flow.Devices.FirstOrDefault(d => d.Device == device.Id) is not { } flow || Math.Abs(flow.Flow) < FlowLink.Standstill)
            {
                continue;
            }

            if (flow.Flow < 0)
            {
                Add(device, device.Function switch
                {
                    DeviceFunction.Source => L.F($"{device.Name}: water flows into the pool here instead of out of it."),
                    DeviceFunction.Return => L.F($"{device.Name}: water is sucked out of the pool here."),
                    _ when device.Ports.Any(p => p.Flow != PortFlow.None) => L.F($"{device.Name}: the water flows backwards through it."),
                    _ => null
                });
            }

            double amount = Math.Abs(flow.Flow);
            if (device.Hydraulics!.LeastFlow is double least && amount < least)
            {
                Add(device, L.F($"{device.Name} needs at least {Number(least)} m³/h, but only {Number(amount)} m³/h flow."));
            }

            if (device.Hydraulics.MostFlow is double most && amount > most)
            {
                string bypass = device.Function == DeviceFunction.Heating ? " " + L.T("A bypass leads the rest past it.") : string.Empty;
                Add(device, L.F($"{device.Name} allows at most {Number(most)} m³/h, but {Number(amount)} m³/h flow.") + bypass);
            }
        }
    }

    private void CheckVelocities()
    {
        foreach (RunFlow run in Flow.Runs)
        {
            double most = run.IsSuction ? _settings.MostSuction : _settings.MostPressure;
            if (run.Velocity > most)
            {
                string speed = run.Velocity.ToString("0.0#", L.Culture);
                string limit = most.ToString("0.0#", L.Culture);
                string name = _plan.FindRoute(run.Route)!.Name;
                _problems.Add(new PlanProblem(
                    false,
                    run.IsSuction ? L.F($"{name}: {speed} m/s on the suction side is more than {limit} m/s.") : L.F($"{name}: {speed} m/s on the pressure side is more than {limit} m/s."),
                    Route: run.Route, Section: run.FirstSection));
            }
        }
    }

    /// <summary>A device or part that treats or measures the water.</summary>
    /// <param name="Position">Its place along the pipe run, or 0 for a device.</param>
    private sealed record Station(Stage Stage, string Name, FlowLink Link, double Position, PlanProblem Place);

    private void CheckOrder(PartLibrary library)
    {
        List<Station> stations = [];
        foreach (FlowLink link in Flow.Links.Where(l => l.Way is not null))
        {
            if (link.Device is { } device)
            {
                if (StageOf(device.Function) is { } stage)
                {
                    stations.Add(new Station(stage, device.Name, link, 0, new PlanProblem(false, string.Empty, Device: device.Id)));
                }

                continue;
            }

            PipeRoute route = link.Route!;
            foreach (InlinePart inline in route.Parts.Where(p => p.Section >= 0 && p.Section < route.SectionCount))
            {
                if (library.Parts.FirstOrDefault(p => p.Id == inline.PartId) is not { } part || StageOfPart(part) is not { } stage)
                {
                    continue;
                }

                double position = PlanFlow.Along(route, route.PointAt(inline.Section, inline.Coordinate)).Position;
                if (position >= link.Start && position < link.End)
                {
                    stations.Add(new Station(stage, L.F($"{part.Name} in {route.Name}"), link, position, new PlanProblem(false, string.Empty, Route: route.Id, Section: inline.Section)));
                }
            }
        }

        foreach ((Stage first, Stage second) in s_order)
        {
            foreach (Station early in stations.Where(s => s.Stage == second))
            {
                foreach (Station late in stations.Where(s => s.Stage == first && ComesAfter(s, early)))
                {
                    _problems.Add(early.Place with { Message = L.F($"{early.Name} comes before {late.Name} in the direction of the water. The other order is usual.") });
                }
            }
        }
    }

    /// <summary>
    /// Air stays in a UV lamp when the water does not flow upwards, and its quartz glass must not be exposed to
    /// concentrated chemicals.
    /// </summary>
    private void CheckUvLamps()
    {
        foreach (Device lamp in _plan.Devices.Where(d => d.Function == DeviceFunction.UvLamp))
        {
            int inlet = PortWith(lamp, PortFlow.In);
            int outlet = PortWith(lamp, PortFlow.Out);
            if (inlet >= 0 && outlet >= 0)
            {
                double rise = lamp.PortPoint(outlet).Z - lamp.PortPoint(inlet).Z;
                if (rise < -1)
                {
                    Add(lamp, L.F($"{lamp.Name}: the outlet is lower than the inlet. Water has to flow through a UV lamp from below, so that no air stays in it."));
                }
                else if (rise <= 1 && lamp.PortDirection(outlet).Z < 0.5)
                {
                    Add(lamp, L.F($"{lamp.Name}: the outlet of a lying UV lamp has to point upwards, so that no air stays in it."));
                }
            }

            foreach (Device cell in _plan.Devices.Where(d => d.Function == DeviceFunction.Cell && IsNear(lamp, d.Boxes)))
            {
                AddNear(cell.Name);
            }

            foreach (PlannedFitting part in _model.Fittings.Where(f => f.InlinePart is not null && StageOfPart(f.Fitting.Fitting) == Stage.Dosing
                && IsNear(lamp, [Box3.Around(f.Fitting.Placement.Origin, f.Fitting.Placement.Origin)])))
            {
                AddNear(part.Fitting.Fitting.Name);
            }

            void AddNear(string other) => Add(lamp, L.F($"{lamp.Name} is close to {other}. The manuals of UV lamps forbid a place near dosing or electrolysis; {LeastUvDistance} mm are assumed as the least distance."));
        }

        static int PortWith(Device device, PortFlow flow) => Enumerable.Range(0, device.Ports.Count).FirstOrDefault(i => device.Ports[i].Flow == flow, -1);

        static bool IsNear(Device lamp, IReadOnlyList<Box3> boxes) => lamp.Boxes.Any(a => boxes.Any(b => a.Distance(b) < LeastUvDistance));
    }

    private static Stage? StageOfPart(Part part) => part.Data.Kind == PartKind.ElectrodeHolder || part.IsLike(PlanParts.ElectrodeSaddle) ? Stage.Electrodes
        : part.IsLike(PlanParts.DosingSaddle) ? Stage.Dosing : null;

    private static Stage? StageOf(DeviceFunction function) => function switch
    {
        DeviceFunction.Pump => Stage.Pump,
        DeviceFunction.Filter => Stage.Filter,
        DeviceFunction.UvLamp => Stage.Uv,
        DeviceFunction.Heating => Stage.Heating,
        DeviceFunction.Cell => Stage.Cell,
        _ => null
    };

    /// <summary>True when water from the first station reaches the second one without passing the pool.</summary>
    private bool ComesAfter(Station later, Station earlier)
    {
        if (ReferenceEquals(later.Link, earlier.Link))
        {
            return later.Link.Flow > 0 ? later.Position > earlier.Position : later.Position < earlier.Position;
        }

        HashSet<int> reached = [earlier.Link.Way!.Value.To];
        var open = new Queue<int>(reached);
        while (open.TryDequeue(out int node))
        {
            if (node == FlowNetwork.Pool)
            {
                continue;
            }

            if (node == later.Link.Way!.Value.From)
            {
                return true;
            }

            foreach (FlowLink link in Flow.Links.Where(l => l.Way?.From == node))
            {
                if (reached.Add(link.Way!.Value.To))
                {
                    open.Enqueue(link.Way.Value.To);
                }
            }
        }

        return false;
    }

    /// <summary>
    /// A device that is removed or opened for maintenance needs a valve between each of its connections and the pool, and
    /// a union next to it. The ball valves of the library can be unscrewed on both sides, so they are unions as well.
    /// </summary>
    private void CheckShutOffs(PartLibrary library)
    {
        foreach (Device device in _plan.Devices.Where(d => StageOf(d.Function) is not null))
        {
            List<string> open = [];
            List<string> glued = [];
            for (int port = 0; port < device.Ports.Count; port++)
            {
                if (_plan.Routes.FirstOrDefault(r => IsAt(r.Start, port) || IsAt(r.End, port)) is not { } route)
                {
                    continue;
                }

                if (Flow.NodeOf(device.Id, port) is int node && ReachesPool(device, node, library))
                {
                    open.Add(device.Ports[port].Name);
                }

                RouteEnd other = IsAt(route.Start, port) ? route.End : route.Start;
                bool union = device.Ports[port].HasUnion || other is PortEnd end && _plan.FindDevice(end.Device)!.Ports[end.Port].HasUnion
                    || route.Hose is { ClampStart: true } or { ClampEnd: true } || route.Parts.Any(p => IsValve(p, library));
                if (!union)
                {
                    glued.Add(device.Ports[port].Name);
                }
            }

            if (open.Count > 0)
            {
                Add(device, L.F($"{device.Name} cannot be shut off from the pool: {string.Join(", ", open)}. Ball valves keep the water back during maintenance."));
            }

            if (glued.Count > 0)
            {
                Add(device, L.F($"{device.Name} cannot be removed without sawing: {string.Join(", ", glued)}. A ball valve can be unscrewed there."));
            }

            bool IsAt(RouteEnd end, int port) => end is PortEnd p && p.Device == device.Id && p.Port == port;
        }
    }

    private bool ReachesPool(Device device, int start, PartLibrary library)
    {
        HashSet<int> reached = [start];
        var open = new Queue<int>(reached);
        while (open.TryDequeue(out int node))
        {
            foreach (FlowLink link in Flow.Links.Where(l => (l.From == node || l.To == node) && l.Device?.Id != device.Id && !HasValve(l)))
            {
                int other = link.From == node ? link.To : link.From;
                if (other == FlowNetwork.Pool)
                {
                    return true;
                }

                if (reached.Add(other))
                {
                    open.Enqueue(other);
                }
            }
        }

        return false;

        bool HasValve(FlowLink link) => link.Route is { } route && route.Parts.Any(p => IsValve(p, library) && p.Section >= 0 && p.Section < route.SectionCount
            && PlanFlow.Along(route, route.PointAt(p.Section, p.Coordinate)).Position is double at && at >= link.Start && at <= link.End);
    }

    /// <summary>True for a part that can shut off a pipe run.</summary>
    public static bool IsValve(InlinePart inline, PartLibrary library) =>
        library.Parts.FirstOrDefault(p => p.Id == inline.PartId)?.Data.Kind == PartKind.BallValve;

    private void AddNotes()
    {
        foreach (PumpPoint pump in Flow.Pumps)
        {
            if (pump.FlowBeforeBackwash is double soiled)
            {
                _notes.Add(L.F($"Shortly before backwashing, with 0.3 bar more at the filter: {Number(soiled)} m³/h."));
            }
        }

        AddSupportNote();
        if (Flow.Pumps.Count == 0)
        {
            return;
        }

        double all = Flow.Pumps.Sum(p => p.Flow);
        if (_plan.Pool is { Volume: > 0 } pool && all >= FlowLink.Standstill)
        {
            _notes.Add(L.F($"The {Number(pool.Volume)} m³ of the pool pass the pump once in {Number(pool.Volume / all)} hours. Twice a day is recommended, that is {Number(TurnsPerDay * pool.Volume / all)} hours."));
        }

        string[] unknown = [.. _plan.Devices.Where(d => d.Hydraulics is { Kv: null, Function: not (DeviceFunction.Pump or DeviceFunction.Passage) }
            && Flow.Devices.Any(f => f.Device == d.Id && Math.Abs(f.Flow) >= FlowLink.Standstill)).Select(d => d.Name)];
        if (unknown.Length > 0)
        {
            _notes.Add(L.F($"The loss of these devices is not known and not counted, so the real flow is smaller: {string.Join(", ", unknown)}."));
        }

        _notes.Add(L.T("The losses are calculated with usual coefficients for pipes and fittings. Compare the result with the pressure gauge or a flow meter."));
        AddTurningPoints();
    }

    private void AddSupportNote()
    {
        if (_plan.Pool is not { HasSupports: true } pool)
        {
            return;
        }

        string[] names = [.. _model.Pipes.Where(p => p.Pipe.Line.Zip(p.Pipe.Line.Skip(1)).Any(l => Box3.Around(l.First, l.Second, p.Pipe.Diameter / 2).Intersects(pool.Footprint)))
            .Select(p => _plan.FindRoute(p.Route)!.Name).Distinct()];
        if (names.Length > 0)
        {
            _notes.Add(L.F($"These pipes run between the supports of the pool: {string.Join(", ", names)}. The places of the supports are not known, so check on site that there is a gap."));
        }
    }

    /// <summary>Points where a run changes from rising to falling collect air, the others keep water in winter.</summary>
    private void AddTurningPoints()
    {
        List<string> high = [];
        List<string> low = [];
        foreach (PipeRoute route in _plan.Routes)
        {
            double[] slopes = [.. Enumerable.Range(0, route.SectionCount).Select(s => (double)Math.Sign(route.Direction(s).Z)).Where(z => z != 0)];
            for (int i = 1; i < slopes.Length; i++)
            {
                if (slopes[i] != slopes[i - 1])
                {
                    List<string> names = slopes[i] < 0 ? high : low;
                    if (!names.Contains(route.Name))
                    {
                        names.Add(route.Name);
                    }
                }
            }
        }

        if (high.Count > 0)
        {
            _notes.Add(L.F($"Air can collect at the highest point of: {string.Join(", ", high)}."));
        }

        if (low.Count > 0)
        {
            _notes.Add(L.F($"Water stays at the lowest point when the system is drained: {string.Join(", ", low)}."));
        }
    }

    private void Add(Device device, string? message)
    {
        if (message is not null)
        {
            _problems.Add(new PlanProblem(false, message, Device: device.Id));
        }
    }

    private static string Number(double value) => value.ToString("0.0", L.Culture);
}
