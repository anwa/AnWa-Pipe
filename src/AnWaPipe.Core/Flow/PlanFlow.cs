using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Flow;

/// <summary>The water in a pipe run, or in a part of it between two tees.</summary>
/// <param name="Flow">In m³/h, positive from the start to the end of the pipe run.</param>
/// <param name="Velocity">In m/s, without a direction.</param>
/// <param name="Loss">In metres of water.</param>
/// <param name="IsSuction">True between the pool and the suction side of a pump.</param>
public sealed record RunFlow(int Route, int FirstSection, int LastSection, double Flow, double Velocity, double Loss, bool IsSuction);

/// <param name="Flow">In m³/h, negative when the water runs backwards through the device.</param>
/// <param name="Loss">In metres of water, or null when it is not known.</param>
public sealed record DeviceFlow(int Device, double Flow, double? Loss);

/// <summary>The point of its curve at which a pump works.</summary>
/// <param name="Flow">In m³/h.</param>
/// <param name="Head">In metres of water.</param>
/// <param name="FlowBeforeBackwash">The flow through a soiled filter, or null without a filter.</param>
/// <param name="IsBeyondCurve">True when the flow is larger than the curve of the manufacturer shows.</param>
public sealed record PumpPoint(int Device, double Flow, double Head, double? FlowBeforeBackwash, bool IsBeyondCurve);

/// <summary>A way of the water between two nodes: through a device, or along a pipe run between two tees.</summary>
/// <param name="Start">Position along the course of the pipe run where the link begins.</param>
/// <param name="IsPump">True for the way through a pump.</param>
internal sealed record FlowLink(int From, int To, double Flow, Device? Device, PipeRoute? Route, double Start, double End, bool IsPump)
{
    /// <summary>A smaller flow counts as standing water.</summary>
    public const double Standstill = 0.05;

    /// <summary>The nodes in the direction of the water, or null while it stands.</summary>
    public (int From, int To)? Way => Math.Abs(Flow) < Standstill ? null : Flow > 0 ? (From, To) : (To, From);
}

/// <summary>
/// The flow of the water through a plan. The pool closes every circuit, so differences in height cancel out. Skimmers,
/// drains and inlets count with the usual coefficients for a pipe end; what they lose beyond that is not known.
/// </summary>
public sealed class PlanFlow
{
    /// <summary>A filter is washed after its pressure has risen by about 0.3 bar, says the manual of the Bali filter.</summary>
    private const double SoiledFilter = 0.3 * Losses.MetresPerBar;

    private readonly RoomPlan _plan;
    private readonly PlanModel _model;
    private readonly PartLibrary _library;
    private readonly FlowNetwork _network = new();
    private readonly Dictionary<(int Device, int Port), int> _ports = [];
    private readonly Dictionary<(int Route, bool AtStart), int> _tees = [];
    private readonly List<(FlowLink Link, double Coefficient)> _links = [];
    private readonly Dictionary<int, double> _soiling = [];

    private PlanFlow(RoomPlan plan, PlanModel model, PartLibrary library)
    {
        _plan = plan;
        _model = model;
        _library = library;
    }

    public IReadOnlyList<RunFlow> Runs { get; private set; } = [];

    public IReadOnlyList<DeviceFlow> Devices { get; private set; } = [];

    /// <summary>The pumps with a curve whose circuit is closed.</summary>
    public IReadOnlyList<PumpPoint> Pumps { get; private set; } = [];

    internal IReadOnlyList<FlowLink> Links { get; private set; } = [];

    public static PlanFlow Create(RoomPlan plan, PlanModel model, PartLibrary library)
    {
        var flow = new PlanFlow(plan, model, library);
        flow.Build();
        flow.Solve();
        return flow;
    }

    internal int? NodeOf(int device, int port) => _ports.TryGetValue((device, port), out int node) ? node : null;

    /// <summary>The position of a point along the course of a pipe run, and the length of the course.</summary>
    internal static (double Position, double Length) Along(PipeRoute route, Vec3 point)
    {
        double at = 0;
        double nearest = double.PositiveInfinity;
        double position = 0;
        foreach ((Vec3 from, Vec3 to, _) in route.Course())
        {
            Vec3 line = to - from;
            double length = line.Length;
            double along = length == 0 ? 0 : Math.Clamp((point - from).Dot(line) / length, 0, length);
            double distance = (from + (line * (length == 0 ? 0 : along / length)) - point).Length;
            if (distance < nearest - 1e-6)
            {
                (nearest, position) = (distance, at + along);
            }

            at += length;
        }

        return (position, at);
    }

    private void Build()
    {
        foreach (Device device in _plan.Devices)
        {
            AddDevice(device);
        }

        foreach (PipeRoute route in _plan.Routes)
        {
            foreach ((RouteEnd end, bool atStart) in new[] { (route.Start, true), (route.End, false) })
            {
                if (end is BranchEnd or OpenEnd)
                {
                    _tees[(route.Id, atStart)] = _network.AddNode();
                }
            }
        }

        foreach (PipeRoute route in _plan.Routes)
        {
            AddRoute(route);
        }
    }

    private void AddDevice(Device device)
    {
        for (int port = 0; port < device.Ports.Count; port++)
        {
            _ports[(device.Id, port)] = _network.AddNode();
        }

        DeviceHydraulics? known = device.Hydraulics;
        double bore = Bore(isHose: false);
        if (device.Function is DeviceFunction.Source or DeviceFunction.Return)
        {
            double end = device.Function == DeviceFunction.Source ? Losses.IntoPipe : Losses.IntoPool;
            for (int port = 0; port < device.Ports.Count; port++)
            {
                AddLink(new FlowLink(FlowNetwork.Pool, _ports[(device.Id, port)], 0, device, null, 0, 0, false), q => Sum(Losses.Pipe(q, 0, end, bore, false), Known(q)));
            }

            return;
        }

        int into = IndexOf(PortFlow.In);
        int outOf = IndexOf(PortFlow.Out);
        if (into < 0 || outOf < 0)
        {
            if (device.Ports.Count != 2)
            {
                return;
            }

            (into, outOf) = (0, 1);
        }

        bool isPump = device.Function == DeviceFunction.Pump;
        if (isPump && known!.Curve is null)
        {
            return;
        }

        var link = new FlowLink(_ports[(device.Id, into)], _ports[(device.Id, outOf)], 0, device, null, 0, 0, isPump);
        AddLink(link, isPump
            ? q => Losses.Pump(q, known!.Curve!)
            : q => Sum(Known(q), (_soiling.GetValueOrDefault(device.Id) * q * Math.Abs(q), 2 * _soiling.GetValueOrDefault(device.Id) * Math.Abs(q))));

        int IndexOf(PortFlow flow) => Enumerable.Range(0, device.Ports.Count).Where(i => device.Ports[i].Flow == flow).DefaultIfEmpty(-1).First();

        (double Loss, double Slope) Known(double q) => known?.Kv is double kv ? Losses.Valve(q, kv) : (0, 0);
    }

    private void AddRoute(PipeRoute route)
    {
        if (NodeAt(route.Start, route.Id, true) is not int first || NodeAt(route.End, route.Id, false) is not int last)
        {
            return;
        }

        (_, double total) = Along(route, route.Points[0]);
        List<(double Position, int Node)> tees =
        [
            .. _plan.Routes.SelectMany(r => new[] { (End: r.Start, Key: (r.Id, true)), (End: r.End, Key: (r.Id, false)) })
                .Where(e => e.End is BranchEnd branch && branch.Route == route.Id && _plan.Locate(branch) is not null)
                .Select(e => (Along(route, _plan.Locate(e.End)!.Value.Point).Position, _tees[e.Key]))
                .OrderBy(t => t.Position)
        ];

        // What costs head along the run, and where valves close it.
        List<(double Position, double Coefficient, bool IsClosed, int OneWay)> parts = [];
        foreach (PlannedFitting planned in _model.Fittings.Where(f => f.Route == route.Id && (f.Fitting.Fitting.Data.Kind != PartKind.Tee || f.InlinePart is not null)))
        {
            Part part = planned.Fitting.Fitting;
            InlinePart? inline = planned.InlinePart is int index ? route.Parts[index] : null;
            int oneWay = part.Data.Kind != PartKind.CheckValve ? 0 : inline?.Reversed == true ? -1 : 1;
            parts.Add((Along(route, planned.Fitting.Placement.Origin).Position, part.Data.Kind == PartKind.Tee ? Losses.TeeSide : Losses.Coefficient(part), inline?.IsClosed == true, oneWay));
        }

        if (route.Hose is not null)
        {
            parts.AddRange(route.Points.Skip(1).SkipLast(1).Select(p => (Along(route, p).Position, Losses.HoseBend, false, 0)));
        }

        // No water flows between an open end and the next tee.
        List<(double Position, int Node)> nodes = [.. route.Start is OpenEnd ? [] : new[] { (0.0, first) }, .. tees, .. route.End is OpenEnd ? [] : new[] { (total, last) }];
        for (int i = 0; i + 1 < nodes.Count; i++)
        {
            (double from, int a) = nodes[i];
            (double to, int b) = nodes[i + 1];
            var here = parts.Where(p => p.Position >= from && (p.Position < to || (i + 2 == nodes.Count && route.End is not OpenEnd))).ToList();
            double coefficient = here.Sum(p => p.Coefficient)
                + (i > 0 || route.Start is OpenEnd ? Losses.TeeSide : route.Start is BranchEnd ? Losses.TeeBranch : 0)
                + (i + 2 < nodes.Count || route.End is OpenEnd ? Losses.TeeSide : route.End is BranchEnd ? Losses.TeeBranch : 0);
            var link = new FlowLink(a, b, 0, null, route, from, to, false);
            if (here.Any(p => p.IsClosed))
            {
                _links.Add((link, coefficient));
                continue;
            }

            // A check valve is a very large loss against its direction.
            const double Shut = 1e8;
            int[] ways = [.. here.Select(p => p.OneWay).Where(w => w != 0)];
            bool isHose = route.Hose is not null;
            double bore = Bore(isHose);
            AddLink(link, q => Losses.Pipe(q, to - from, coefficient + (ways.Any(w => w * q < 0) ? Shut : 0), bore, isHose), coefficient);
        }
    }

    /// <summary>Adds a link that can carry water; the index in the network is its place among these links.</summary>
    private void AddLink(FlowLink link, Func<double, (double Loss, double Slope)> loss, double coefficient = 0)
    {
        _open.Add(_links.Count);
        _links.Add((link, coefficient));
        _network.AddLink(link.From, link.To, loss);
    }

    /// <summary>The links that are not closed by a valve, in the order of the network.</summary>
    private readonly List<int> _open = [];

    private void Solve()
    {
        if (_network.Solve() is not { } clean)
        {
            Links = [.. _links.Select(l => l.Link)];
            return;
        }

        FlowLink[] links = With(clean);
        Links = links;
        HashSet<int> suction = SuctionNodes(links);
        Runs =
        [
            .. links.Select((link, i) => (link, _links[i].Coefficient)).Where(l => l.link.Route is not null).Select(l =>
            {
                PipeRoute route = l.link.Route!;
                bool isHose = route.Hose is not null;
                double bore = Bore(isHose);
                double loss = Math.Abs(Losses.Pipe(l.link.Flow, l.link.End - l.link.Start, l.Coefficient, bore, isHose).Loss);
                return new RunFlow(
                    route.Id, SectionAt(route, l.link.Start, atEnd: false), SectionAt(route, l.link.End, atEnd: true), l.link.Flow,
                    Math.Abs(Losses.Velocity(l.link.Flow, bore)), loss, suction.Contains(l.link.From) && suction.Contains(l.link.To));
            })
        ];
        Devices =
        [
            .. links.Where(l => l.Device is { Function: not DeviceFunction.Pump }).Select(l =>
            {
                // The link of an inlet runs from the pool to its port, against the usual direction of the water.
                double flow = l.Device!.Function == DeviceFunction.Return ? -l.Flow : l.Flow;
                return new DeviceFlow(l.Device.Id, flow, l.Device.Hydraulics?.Kv is double kv ? Math.Abs(Losses.Valve(flow, kv).Loss) : null);
            })
        ];

        FlowLink[] filters = [.. links.Where(l => l.Device?.Function == DeviceFunction.Filter && l.Way is not null)];
        double[]? soiled = null;
        if (filters.Length > 0)
        {
            foreach (FlowLink filter in filters)
            {
                _soiling[filter.Device!.Id] = SoiledFilter / (filter.Flow * filter.Flow);
            }

            soiled = _network.Solve();
        }

        FlowLink[]? later = soiled is null ? null : With(soiled);
        Pumps =
        [
            .. Enumerable.Range(0, links.Length).Where(i => links[i].IsPump && links[i].Way is not null).Select(i =>
            {
                Device pump = links[i].Device!;
                double flow = links[i].Flow;
                IReadOnlyList<CurvePoint> curve = pump.Hydraulics!.Curve!;
                return new PumpPoint(pump.Id, flow, -Losses.Pump(flow, curve).Loss, later?[i].Flow, flow > curve[^1].Flow);
            })
        ];

        FlowLink[] With(double[] flows)
        {
            FlowLink[] result = [.. _links.Select(l => l.Link)];
            for (int i = 0; i < flows.Length; i++)
            {
                result[_open[i]] = result[_open[i]] with { Flow = flows[i] };
            }

            return result;
        }
    }

    /// <summary>The nodes between the pool and the suction sides of the pumps.</summary>
    private static HashSet<int> SuctionNodes(FlowLink[] links)
    {
        HashSet<int> found = [.. links.Where(l => l.IsPump).Select(l => l.From)];
        var open = new Queue<int>(found);
        while (open.TryDequeue(out int node))
        {
            foreach (FlowLink link in links.Where(l => !l.IsPump && (l.From == node || l.To == node)))
            {
                int other = link.From == node ? link.To : link.From;
                if (other != FlowNetwork.Pool && found.Add(other))
                {
                    open.Enqueue(other);
                }
            }
        }

        return found;
    }

    private static int SectionAt(PipeRoute route, double position, bool atEnd)
    {
        double at = 0;
        int section = 0;
        foreach ((Vec3 from, Vec3 to, int number) in route.Course())
        {
            section = number;
            at += (to - from).Length;
            if (atEnd ? at >= position - 0.01 : at > position + 0.01)
            {
                break;
            }
        }

        return section;
    }

    private int? NodeAt(RouteEnd end, int route, bool atStart) => _plan.Locate(end) is null ? null
        : end is PortEnd port ? _ports[(port.Device, port.Port)] : _tees[(route, atStart)];

    private double Bore(bool isHose)
    {
        Part pipe = _library.Standard(PlanParts.Pipe);
        return isHose ? _library.Standard(PlanParts.Hose)["bore"] : pipe["pipeDiameter"] - (2 * pipe["wallThickness"]);
    }

    private static (double Loss, double Slope) Sum((double Loss, double Slope) a, (double Loss, double Slope) b) => (a.Loss + b.Loss, a.Slope + b.Slope);
}
