using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Rooms;

using MaterialDesignThemes.Wpf;

namespace AnWaPipe.Windows;

/// <summary>
/// The properties of the selected room, device or pipe run. The fields are created from the plan again after every
/// change; a field takes effect with Enter or when it loses the focus.
/// </summary>
public sealed class PlanProperties : StackPanel
{
    private const double DetourOffset = 200;

    private PlanSession? _session;
    private PlanSelection? _shown;
    private int? _openPort;
    private (int? Device, int? Route, bool IsNew, bool IsSeveral, PlanTarget? From, PlanTarget? To, (int, bool, int?)? Piece) _page;
    private bool _refreshing;

    private RoomPlan Plan => _session!.Plan;

    /// <summary>Removes the pieces that are chosen in the parts list.</summary>
    public Action? DeletePieces { get; set; }

    public void Start(PlanSession session)
    {
        _session = session;
        session.Changed += RequestRefresh;
        Rebuild();
    }

    public void Stop() => _session!.Changed -= RequestRefresh;

    /// <summary>Takes over a field that is being edited.</summary>
    public void Commit()
    {
        if (Keyboard.FocusedElement is TextBox { Tag: Action commit })
        {
            commit();
        }
    }

    public void DeleteSelected()
    {
        PlanSelection selection = _session!.Selection;
        if (selection is { Route: int route, Part: int part })
        {
            RemovePart(route, part);
        }
        else if (selection.Route is int run)
        {
            _session.Change(PlanEditor.RemoveRoute(Plan, run), new PlanSelection());
        }
        else if (selection.Device is int device)
        {
            _session.Change(PlanEditor.RemoveDevice(Plan, device), new PlanSelection());
        }
    }

    /// <summary>
    /// A field that loses the focus because a button is pressed must not replace this button before its click.
    /// </summary>
    private async void RequestRefresh()
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;
        do
        {
            await Dispatcher.Yield(DispatcherPriority.Background);
            if (Mouse.LeftButton == MouseButtonState.Pressed)
            {
                await Task.Delay(20);
            }
        }
        while (Mouse.LeftButton == MouseButtonState.Pressed);
        _refreshing = false;
        Rebuild();
    }

    private void Rebuild()
    {
        string? focused = IsKeyboardFocusWithin && Keyboard.FocusedElement is FrameworkElement element ? AutomationProperties.GetAutomationId(element) : null;
        PlanSelection selection = _session!.Selection;
        if (_shown?.Device != selection.Device)
        {
            _openPort = null;
        }

        _shown = selection;
        Children.Clear();
        if (_session.Proposal is { } proposal)
        {
            ShowProposal(proposal);
        }
        else if (_session.Link is { } link)
        {
            ShowLink(link);
        }
        else if (_session.ConnectFrom is { } from)
        {
            ShowParts(from);
        }
        else if (_session.Pieces.Count > 1)
        {
            Title(L.F($"{_session.Pieces.Count} parts chosen"));
            Note(L.T("They are highlighted in the 3D view and in the drawing."));
            if (_session.Pieces.Any(p => PlanBuilder.CanRemove(_session.Model, p)))
            {
                Children.Add(Action(L.T("Remove the chosen parts"), () => DeletePieces?.Invoke()));
            }

            if (_session.Pieces is [var one, var two])
            {
                ShowTwoPieces(one, two);
            }
        }
        else if (selection.Device is int device && Plan.FindDevice(device) is { } found)
        {
            ShowDevice(found);
        }
        else if (selection.Route is int route && Plan.FindRoute(route) is { } run)
        {
            ShowRoute(run, selection);
        }
        else
        {
            ShowRoom();
        }

        // Another subject begins at the top; the same one keeps its place.
        (int?, int?, bool, bool, PlanTarget?, PlanTarget?, (int, bool, int?)?) page = (
            selection.Device, selection.Route, _session.Proposal is not null, _session.Pieces.Count > 1, _session.ConnectFrom, _session.Link?.To,
            _session.Pieces is [var piece] ? (piece.Section, piece.IsPipe, piece.InlinePart) : null);
        if (page != _page)
        {
            _page = page;
            (Parent as ScrollViewer)?.ScrollToTop();
        }

        if (!string.IsNullOrEmpty(focused))
        {
            UpdateLayout();
            FrameworkElement? next = Descendants(this).FirstOrDefault(e => AutomationProperties.GetAutomationId(e) == focused);
            next?.Focus();
            (next as TextBox)?.SelectAll();
        }
    }

    private static IEnumerable<FrameworkElement> Descendants(DependencyObject parent) =>
        LogicalTreeHelper.GetChildren(parent).OfType<FrameworkElement>().SelectMany(c => Descendants(c).Prepend(c));

    /// <summary>The courses of a new pipe run, and what a movement of its devices would change.</summary>
    private void ShowProposal(ConnectionProposal proposal)
    {
        PipeRoute route = proposal.Route;
        Title(L.T("New pipe run"));
        Note($"{EndName(route.Start)} → {EndName(route.End)}");
        Section(L.T("Courses"));
        var list = new ListBox { Margin = new Thickness(0, 0, 0, 4) };
        AutomationProperties.SetAutomationId(list, "courses");
        AutomationProperties.SetName(list, L.T("Courses"));
        for (int index = 0; index < proposal.Plans.Count; index++)
        {
            PipeRoute course = proposal.Course(index);
            list.Items.Add(new ListBoxItem { Content = L.F($"{index + 1}: {course.Points.Count - 2} corners, {Number(Math.Round(Enumerable.Range(0, course.SectionCount).Sum(course.Length)))} mm") + (Enumerable.Range(0, course.SectionCount).Any(course.IsSlanted) ? ", " + L.T("slanted") : string.Empty), Padding = new Thickness(8, 4, 8, 4) });
        }

        list.SelectedIndex = proposal.Index;
        list.SelectionChanged += (_, _) => _session!.ShowProposal(list.SelectedIndex);
        Children.Add(list);
        Children.Add(Action(L.T("Accept"), () => _session!.AcceptProposal()));
        Children.Add(Action(L.T("Cancel"), () => _session!.CancelProposal()));

        ShowOffers([route], null);
    }

    /// <summary>Two chosen connections: whether they are aligned, what can move, and the ways to join them.</summary>
    private void ShowLink(ConnectionLink link)
    {
        PlanSession session = _session!;
        Title(L.T("Two connections"));
        Note($"1: {TargetName(link.From)}{Environment.NewLine}2: {TargetName(link.To)}");
        if (link.Straight is not null)
        {
            Note(link.Obstacle is { } obstacle ? L.F($"They are aligned, but the straight pipe does not fit: {obstacle}") : L.T("They are aligned."));
            Children.Add(Action(L.T("Join with a straight pipe"), session.JoinStraight));
        }
        else
        {
            Note(link.Position switch
            {
                LinkPosition.Facing => L.T("They face each other, but they are not aligned. Nothing was laid."),
                LinkPosition.Past => L.T("The connections have already passed each other, so no straight pipe fits between them. Nothing was laid."),
                _ => L.T("They do not face each other, so a straight pipe cannot join them. Nothing was laid.")
            });
        }

        if (link.Offsets.Count > 0)
        {
            Section(L.T("Align the two connections"));
            ShowOffsets(link.Offsets, session.Align);
        }

        Section(L.T("Join with elbows"));
        Note(L.T("The program shows courses with elbows. You choose one, or none."));
        Children.Add(Action(L.T("Propose courses"), session.ProposeCourses));
        Children.Add(Action(L.T("Cancel"), session.CancelConnection));
    }

    /// <summary>Two chosen parts can be brought to the same place on every axis.</summary>
    private void ShowTwoPieces(PlanPiece first, PlanPiece second)
    {
        Section(L.T("Align the two parts"));
        Note($"1: {first.Description}{Environment.NewLine}2: {second.Description}");
        ShowOffsets(PlanBuilder.Offsets(Plan, _session!.Library, first, second), move => Change(move.Plan));
    }

    private void ShowOffsets(IReadOnlyList<AxisOffset> offsets, Action<AlignmentMove> choose)
    {
        foreach (AxisOffset offset in offsets)
        {
            string axis = AxisName(offset.Axis);
            string distance = Math.Abs(offset.Distance).ToString("0.##", L.Culture);
            Note(offset.IsAligned ? L.F($"{axis}: aligned")
                : offset.Moves.Count == 0 ? L.F($"{axis}: {distance} mm apart. Both are held by their connections.")
                : L.F($"{axis}: {distance} mm apart. What should move?"));
            foreach (AlignmentMove move in offset.Moves)
            {
                Children.Add(Action(L.F($"{move.Name}: {distance} mm {WayName(Vec3.Along(offset.Axis, move.Distance))}"), () => choose(move)));
            }
        }
    }

    private string TargetName(PlanTarget target) => target switch
    {
        PortTarget port when Plan.FindDevice(port.Device) is { } device => $"{device.Name}: {device.Ports[port.Port].Name}",
        OpenTarget open when Plan.FindRoute(open.Route) is { } route => $"{route.Name}: {L.T("open end")}",
        TeeTarget tee when Plan.FindRoute(tee.Route) is { } host => L.F($"Tee in {host.Name}"),
        PipeTarget pipe when Plan.FindRoute(pipe.Route) is { } run => L.F($"{run.Name}, section {pipe.Section + 1}"),
        _ => string.Empty
    };

    /// <summary>Movements of a device that remove a short offset. The user decides which device moves, or that none does.</summary>
    /// <param name="device">The only device that may move, or null for both ends.</param>
    private void ShowOffers(IReadOnlyList<PipeRoute> routes, int? device)
    {
        AlignmentOffer[] offers = [.. routes.SelectMany(r => Alignment.Offers(Plan, _session!.Library, r.Id)).Where(o => device is null || o.Device == device).DistinctBy(o => (o.Device, o.Axis, Math.Round(o.Distance, 2)))];
        if (offers.Length == 0)
        {
            return;
        }

        Section(L.T("Remove a small offset"));
        Note(L.T("The connections are nearly aligned. If a device moves, elbows are no longer needed. Nothing moves without your choice."));
        foreach (AlignmentOffer offer in offers)
        {
            Children.Add(Action(Describe(offer, Plan), () =>
            {
                if (_session!.Proposal is not null)
                {
                    _session.Adjust(offer.Plan.FindDevice(offer.Device)!);
                }
                else
                {
                    Change(offer.Plan);
                }
            }));
            string saved = offer.Saved > 0 ? L.F($"Elbows saved in the whole plan: {offer.Saved}") : L.T("Another pipe run then needs more elbows, so the plan saves none.");
            Note(offer.Others.Count == 0 ? saved : $"{saved}{Environment.NewLine}{L.F($"Also changes: {string.Join(", ", offer.Others)}")}");
        }
    }

    internal static string Describe(AlignmentOffer offer, RoomPlan plan) =>
        L.F($"{plan.FindDevice(offer.Device)!.Name}: {Number(Math.Abs(offer.Distance))} mm {WayName(Vec3.Along(offer.Axis, offer.Distance))}");

    private void ShowRoom()
    {
        Room room = Plan.Room;
        Title(L.T("Room"));
        Children.Add(TextField("name", L.T("Name of the plan"), Plan.Name, v => Change(Plan with { Name = v })));
        Children.Add(Columns(
            SizeField("length", L.T("Length X"), room.Length, v => ChangeRoom(r => r with { Length = v })),
            SizeField("width", L.T("Width Y"), room.Width, v => ChangeRoom(r => r with { Width = v })),
            SizeField("height", L.T("Height Z"), room.Height, v => ChangeRoom(r => r with { Height = v }))));
        Children.Add(SizeField("wallThickness", L.T("Thickness of the walls"), room.WallThickness, v => ChangeRoom(r => r with { WallThickness = v })));
        Section(L.T("Doors and openings"));
        for (int i = 0; i < room.Openings.Count; i++)
        {
            int index = i;
            Opening opening = room.Openings[i];
            Children.Add(WithDelete(
                Choice($"wall{i}", L.T("Wall"), Enum.GetValues<Wall>(), WallName, opening.Wall, v => ChangeOpening(index, o => o with { Wall = v })),
                L.T("Remove the opening"),
                () => ChangeRoom(r => r with { Openings = [.. r.Openings.Where((_, n) => n != index)] })));
            Children.Add(Columns(
                NumberField($"offset{i}", L.T("Distance"), opening.Offset, v => ChangeOpening(index, o => o with { Offset = v })),
                SizeField($"openingWidth{i}", L.T("Width"), opening.Width, v => ChangeOpening(index, o => o with { Width = v })),
                NumberField($"sill{i}", L.T("Sill"), opening.Sill, v => ChangeOpening(index, o => o with { Sill = v })),
                SizeField($"openingHeight{i}", L.T("Height"), opening.Height, v => ChangeOpening(index, o => o with { Height = v }))));
        }

        Children.Add(Action(L.T("Add a door"), () => ChangeRoom(r => r with { Openings = [.. r.Openings, new Opening(Wall.Front, 100, 800, 0, 2000)] })));
        Children.Add(Action(L.T("Add a wall opening"), () => ChangeRoom(r => r with { Openings = [.. r.Openings, new Opening(Wall.Back, 100, 300, 1000, 300)] })));
        ShowPool();
    }

    private void ShowPool()
    {
        Section(L.T("Pool"));
        if (Plan.Pool is not { } pool)
        {
            Children.Add(Action(L.T("Add a pool"), () => Change(PlanEditor.SetPool(Plan, PlanTemplates.PoolBeside(Plan.Room)))));
            Children.Add(FrameSize(null));
            return;
        }

        Children.Add(FrameSize(FramePool.Of(pool)));
        Children.Add(Choice("poolShape", L.T("Shape"), Enum.GetValues<PoolShape>(), shape => shape == PoolShape.Round ? L.T("Round") : L.T("Rectangular"), pool.Shape,
            v => ChangePool(p => v == PoolShape.Round ? p with { Shape = v, Width = p.Length } : p with { Shape = v })));
        if (pool.Shape == PoolShape.Round)
        {
            Children.Add(Columns(
                SizeField("poolLength", L.T("Diameter"), pool.Length, v => ChangePool(p => p with { Length = v, Width = v })),
                SizeField("poolDepth", L.T("Depth"), pool.Depth, v => ChangePool(p => p with { Depth = v }))));
        }
        else
        {
            Children.Add(Columns(
                SizeField("poolLength", L.T("Length X"), pool.Length, v => ChangePool(p => p with { Length = v })),
                SizeField("poolWidth", L.T("Width Y"), pool.Width, v => ChangePool(p => p with { Width = v })),
                SizeField("poolDepth", L.T("Depth"), pool.Depth, v => ChangePool(p => p with { Depth = v }))));
        }

        Children.Add(Columns(
            NumberField("poolSupportX", L.T("Supports left, right"), pool.SupportX, v => ChangePool(p => p with { SupportX = v }), 0, 10_000),
            NumberField("poolSupportY", L.T("Supports front, back"), pool.SupportY, v => ChangePool(p => p with { SupportY = v }), 0, 10_000),
            NumberField("poolWater", L.T("Water below the rim"), pool.WaterBelowRim, v => ChangePool(p => p with { WaterBelowRim = v }), 0, pool.Depth)));
        Note(L.F($"Water in the pool: {pool.Volume.ToString("0.0", L.Culture)} m³. The supports of a frame pool stand out by the given width; 0 for a pool without supports."));
        Note(L.T("Front left corner of the pool, measured from the front left corner of the room, and height of the rim above the floor of the room. Negative values are left of, in front of or below the room."));
        Children.Add(Columns([.. Axes().Select(axis => NumberField(
            $"poolPosition{axis}", axis == 2 ? L.T("Rim Z") : AxisName(axis), pool.Position[axis], v => ChangePool(p => p with { Position = p.Position.With(axis, v) })))]));
        Children.Add(Action(L.T("Remove the pool with its built-in parts"), () => Change(PlanEditor.SetPool(Plan, null))));
    }

    /// <summary>The place in a wall of the room or the pool.</summary>
    private void ShowMount(Device device, Mount mount)
    {
        int id = device.Id;
        bool floor = mount.Side == MountSide.Floor;
        IEnumerable<MountSide> sides = Enum.GetValues<MountSide>().Where(s => mount.OnPool || s != MountSide.Floor);
        Children.Add(Choice("side", mount.OnPool ? L.T("Side of the pool") : L.T("Wall"), sides, side => SideName(mount.OnPool, side), mount.Side, v => ChangeMount(id, m => m with { Side = v })));
        Children.Add(Columns(
            NumberField("along", floor ? L.T("From the left side") : L.T("From the left or front end"), mount.Along, v => ChangeMount(id, m => m with { Along = v })),
            NumberField("offset", floor ? L.T("From the front side") : mount.OnPool ? L.T("Centre below the rim") : L.T("Centre above the floor"), mount.Offset, v => ChangeMount(id, m => m with { Offset = v }))));
    }

    private void ChangeMount(int id, Func<Mount, Mount> change) => ChangeDevice(id, d => d with { Mount = change(d.Mount!) });

    private static string SideName(bool pool, MountSide side) => side switch
    {
        MountSide.Front => pool ? L.T("Front side") : L.T("Front wall"),
        MountSide.Back => pool ? L.T("Back side") : L.T("Back wall"),
        MountSide.Left => pool ? L.T("Left side") : L.T("Left wall"),
        MountSide.Right => pool ? L.T("Right side") : L.T("Right wall"),
        _ => L.T("Floor of the pool")
    };

    private void ShowDevice(Device device)
    {
        int id = device.Id;
        Title(device.Name);
        Children.Add(TextField("name", L.T("Name"), device.Name, v => ChangeDevice(id, d => d with { Name = v })));
        if (device.Bodies is null)
        {
            Children.Add(Choice("shape", L.T("Shape"), Enum.GetValues<DeviceShape>(), ShapeName, device.Shape, v => ChangeDevice(id, d => d with { Shape = v })));
        }

        Children.Add(Columns(Axes().Select(axis => SizeField($"size{axis}", SizeName(axis), device.Size[axis], v => Change(PlanEditor.Resize(Plan, id, Plan.FindDevice(id)!.Size.With(axis, v))))).ToArray()));
        if (device.Mount is { } mount)
        {
            ShowMount(device, mount);
        }
        else
        {
            Note(L.T("Position of the centre, height of the underside"));
            Children.Add(Columns(Axes().Select(axis => NumberField($"position{axis}", AxisName(axis), Place(device)[axis], v => ChangeDevice(id, d => d with { Position = d.Position.With(axis, v + d.Position[axis] - Place(d)[axis]) }))).ToArray()));
        }

        ShowDeviceTurn(device);
        var confirmed = new CheckBox { Content = new TextBlock { Text = L.T("Dimensions are from a data sheet or measured"), TextWrapping = TextWrapping.Wrap }, IsChecked = !device.IsPlaceholder, Margin = new Thickness(0, 12, 0, 0) };
        AutomationProperties.SetAutomationId(confirmed, "confirmed");
        AutomationProperties.SetName(confirmed, L.T("Dimensions are from a data sheet or measured"));
        confirmed.Click += (_, _) => ChangeDevice(id, d => d with { IsPlaceholder = confirmed.IsChecked != true });
        Children.Add(confirmed);

        ShowOffers([.. Plan.Routes.Where(r => r.Start is PortEnd a && a.Device == id || r.End is PortEnd b && b.Device == id)], id);
        ShowModules(device);
        ShowHydraulics(device);
        ShowSpace(device);
        Section(L.T("Connections"));
        for (int i = 0; i < device.Ports.Count; i++)
        {
            ShowPort(device, i);
        }

        Children.Add(Action(L.T("Add a connection"), () =>
        {
            _openPort = Plan.FindDevice(id)!.Ports.Count;
            ChangeDevice(id, d => d with { Ports = [.. d.Ports, new Port(L.F($"Connection {d.Ports.Count + 1}"), new Vec3(d.Size.X / 2, 0, d.Size.Z / 2), Vec3.UnitX, PortType.Socket)] });
        }));
        if (device.Article?.Price is decimal price)
        {
            Note(L.F($"{device.Article.Supplier}, {device.Article.Number}: counts with {PartDetails.Price(price)} in the shopping list."));
        }

        if (device.Shape != DeviceShape.FreeSpace)
        {
            Children.Add(Action(L.T("Save to the library"), () => SaveToLibrary(id)));
        }

        Children.Add(Action(L.T("Delete the device"), DeleteSelected));
    }

    /// <summary>The centre of a device and the height of its lowest point.</summary>
    private static Vec3 Place(Device device) => device.Attitude is null ? device.Position : device.Position with { Z = Math.Round(device.Bounds.Min.Z, 3) + 0.0 };

    /// <summary>Turns a device around the axes that are free, in steps or by any angle.</summary>
    private void ShowDeviceTurn(Device device)
    {
        PlanSession session = _session!;
        int id = device.Id;
        Section(L.T("Turn"));
        if (device.Mount is { } mount)
        {
            bool floor = mount.Side == MountSide.Floor;
            double angle = DeviceTurning.AngleOf(device);
            void Set(double degrees) => session.Try(() => DeviceTurning.SetAngle(Plan, id, degrees));
            Children.Add(Columns(
                Small("−15°", L.T("Turn by −15°"), () => Set(angle - PlanBuilder.TurnStep)),
                NumberField("deviceAngle", L.T("Angle in °"), angle, Set, -360, 360),
                Small("+15°", L.T("Turn by +15°"), () => Set(angle + PlanBuilder.TurnStep))));
            Note(floor
                ? L.T("The device turns around the vertical axis, counter-clockwise seen from above. The floor holds the other axes.")
                : L.T("The device turns around the axis across its wall, clockwise seen from inside. The wall holds the other axes."));
        }
        else
        {
            foreach (int axis in DeviceTurning.Axes(device))
            {
                string name = "XYZ"[axis..(axis + 1)];
                void Turn(double degrees) => session.Try(() => DeviceTurning.Turn(Plan, id, axis, degrees));
                Children.Add(Columns(
                    Small("−15°", L.F($"Turn by −15° around {name}"), () => Turn(-PlanBuilder.TurnStep)),
                    NumberField($"turn{name}", L.F($"Around {name} in °"), 0, Turn, -360, 360),
                    Small("+15°", L.F($"Turn by +15° around {name}"), () => Turn(PlanBuilder.TurnStep))));
            }

            Note(L.T("Plus turns clockwise, seen from the left around X and from the front around Y, and counter-clockwise, seen from above, around Z. The lowest point keeps its height."));
        }

        if (DeviceTurning.IsTurned(device))
        {
            if (DeviceTurning.Inclination(device) is > 0 and var inclination)
            {
                Note(L.F($"The device is inclined by {Number(Math.Round(inclination, 1))}°."));
            }

            Children.Add(Action(L.T("Straighten"), () => session.Try(() => DeviceTurning.Straighten(Plan, id))));
        }
    }

    private void SaveToLibrary(int id)
    {
        Commit();
        if (Plan.FindDevice(id) is not { } device)
        {
            return;
        }

        DeviceEntry? known = ((App)Application.Current).Catalog.Devices.FirstOrDefault(d => d.Name.De == device.Name || d.Name.En == device.Name);
        bool isSame = known is not null && known.Size == device.Size && known.Ports.SequenceEqual(device.Ports);
        new DeviceWindow(DeviceEntry.From(device, known?.Id ?? string.Empty, known?.Name ?? new LocalText(device.Name, device.Name), isSame ? known!.Sources : null)) { Owner = Window.GetWindow(this) }.ShowDialog();
    }

    /// <summary>What can be added to the device in one step.</summary>
    private void ShowModules(Device device)
    {
        bool valves = PlanModules.PortsWithoutValve(Plan, _session!.Library, device).Count > 0;
        bool bypass = PlanModules.CanBypass(Plan, device);
        if (!valves && !bypass)
        {
            return;
        }

        Section(L.T("Ready-made modules"));
        if (valves)
        {
            Children.Add(Action(L.T("Add ball valves at the connections"), () => _session!.Try(() => PlanModules.AddShutOffs(Plan, _session.Library, device.Id))));
        }

        if (bypass)
        {
            Children.Add(Action(L.T("Add a bypass with three ball valves"), () => _session!.Try(() => PlanModules.AddBypass(Plan, _session.Library, device.Id))));
        }
    }

    private void ShowHydraulics(Device device)
    {
        int id = device.Id;
        DeviceHydraulics known = device.Hydraulics ?? new DeviceHydraulics(DeviceFunction.None);
        Section(L.T("Water"));
        if (_session!.Check.Flow.Pumps.FirstOrDefault(p => p.Device == id) is { } point)
        {
            Note(L.F($"Flow {Decimals(point.Flow)} m³/h at a head of {Decimals(point.Head)} m"));
        }
        else if (_session.Check.Flow.Pumps.Count > 0 && _session.Check.Flow.Devices.FirstOrDefault(d => d.Device == id) is { } flow)
        {
            Note(flow.Loss is double loss ? L.F($"Flow {Decimals(Math.Abs(flow.Flow))} m³/h, loss {Decimals(loss)} m") : L.F($"Flow {Decimals(Math.Abs(flow.Flow))} m³/h"));
        }

        Children.Add(Choice("function", L.T("Function"), Enum.GetValues<DeviceFunction>(), FunctionName, known.Function, v => ChangeHydraulics(id, h => h with { Function = v })));
        if (known.Function == DeviceFunction.Pump)
        {
            Children.Add(Field("curve", L.T("Curve: flow in m³/h / head in m, separated by ;"), CurveText(known.Curve), text =>
            {
                if (text.Trim().Length > 0 && ParseCurve(text) is null)
                {
                    return false;
                }

                ChangeHydraulics(id, h => h with { Curve = ParseCurve(text) });
                return true;
            }));
        }
        else if (known.Function is not (DeviceFunction.None or DeviceFunction.Passage))
        {
            Children.Add(OptionalField("kv", L.T("Kv: flow in m³/h at a loss of 1 bar (not counted while empty)"), known.Kv, v => ChangeHydraulics(id, h => h with { Kv = v })));
            if (known.Function is not (DeviceFunction.Source or DeviceFunction.Return))
            {
                Children.Add(Columns(
                    OptionalField("leastFlow", L.T("Smallest flow m³/h"), known.LeastFlow, v => ChangeHydraulics(id, h => h with { LeastFlow = v })),
                    OptionalField("mostFlow", L.T("Largest flow m³/h"), known.MostFlow, v => ChangeHydraulics(id, h => h with { MostFlow = v }))));
            }
        }
    }

    private void ShowSpace(Device device)
    {
        int id = device.Id;
        if (device.Shape == DeviceShape.FreeSpace || device.Mount is not null)
        {
            return;
        }

        ServiceSpace space = device.Space ?? new ServiceSpace();
        Section(L.T("Free space for maintenance"));
        Note(L.T("Distances in mm before turning the device"));
        Children.Add(Columns(
            Side("spaceLeft", L.T("Left"), space.Left, (s, v) => s with { Left = v }),
            Side("spaceRight", L.T("Right"), space.Right, (s, v) => s with { Right = v }),
            Side("spaceAbove", L.T("Above"), space.Above, (s, v) => s with { Above = v })));
        Children.Add(Columns(
            Side("spaceFront", L.T("Front"), space.Front, (s, v) => s with { Front = v }),
            Side("spaceBack", L.T("Back"), space.Back, (s, v) => s with { Back = v }),
            Side("spaceBelow", L.T("Below"), space.Below, (s, v) => s with { Below = v })));

        TextBox Side(string name, string label, double value, Func<ServiceSpace, double, ServiceSpace> change) => NumberField(name, label, value, v => ChangeDevice(id, d =>
        {
            ServiceSpace changed = change(d.Space ?? new ServiceSpace(), v);
            return d with { Space = changed == new ServiceSpace() ? null : changed };
        }), 0);
    }

    private void ChangeHydraulics(int id, Func<DeviceHydraulics, DeviceHydraulics> change) => ChangeDevice(id, d =>
    {
        DeviceHydraulics changed = change(d.Hydraulics ?? new DeviceHydraulics(DeviceFunction.None));
        return d with { Hydraulics = changed == new DeviceHydraulics(DeviceFunction.None) ? null : changed };
    });

    private static string CurveText(IReadOnlyList<CurvePoint>? curve) =>
        curve is null ? string.Empty : string.Join("; ", curve.Select(p => $"{Number(p.Flow)}/{Number(p.Head)}"));

    /// <summary>The points of a curve, or null when the text is no curve.</summary>
    private static CurvePoint[]? ParseCurve(string text)
    {
        List<CurvePoint> points = [];
        foreach (string pair in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] values = pair.Split('/');
            if (values.Length != 2 || Parse(values[0]) is not double flow || Parse(values[1]) is not double head)
            {
                return null;
            }

            points.Add(new CurvePoint(flow, head));
        }

        return PlanFile.IsCurve(points) ? [.. points] : null;
    }

    private static string FunctionName(DeviceFunction function) => function switch
    {
        DeviceFunction.None => L.T("Not chosen"),
        DeviceFunction.Pump => L.T("Pump"),
        DeviceFunction.Filter => L.T("Filter"),
        DeviceFunction.UvLamp => L.T("UV lamp"),
        DeviceFunction.Cell => L.T("Electrolysis cell"),
        DeviceFunction.Heating => L.T("Heating"),
        DeviceFunction.Source => L.T("Takes water from the pool"),
        DeviceFunction.Return => L.T("Leads water into the pool"),
        _ => L.T("Passage")
    };

    private void ShowPort(Device device, int index)
    {
        int id = device.Id;
        Port port = device.Ports[index];
        bool connected = PlanEditor.IsConnected(Plan, id, index);
        var target = new PortTarget(id, index);
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var connect = new Button
        {
            Content = connected ? L.T("Show pipe") : L.T("Connect"),
            Style = (Style)FindResource(connected ? "MaterialDesignFlatButton" : "MaterialDesignOutlinedButton"),
            Height = 30,
            Padding = new Thickness(10, 0, 10, 0)
        };
        AutomationProperties.SetAutomationId(connect, $"connect{index}");
        AutomationProperties.SetName(connect, $"{connect.Content}: {port.Name}");
        connect.Click += (_, _) => _session!.Pick(target, device.PortPoint(index));
        Button edit = Icon(PackIconKind.PencilOutline, L.T("Edit the connection"), () =>
        {
            _openPort = _openPort == index ? null : index;
            Rebuild();
        });
        DockPanel.SetDock(edit, Dock.Right);
        DockPanel.SetDock(connect, Dock.Right);
        row.Children.Add(edit);
        row.Children.Add(connect);
        row.Children.Add(new TextBlock { Text = $"{port.Name} · {PortTexts.Type(port.Type)}", TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        Children.Add(row);
        if (_openPort != index)
        {
            return;
        }

        Children.Add(WithDelete(
            TextField($"port{index}", L.T("Name"), port.Name, v => ChangePort(id, index, p => p with { Name = v })),
            L.T("Remove the connection"),
            () =>
            {
                _openPort = null;
                Change(PlanEditor.RemovePort(Plan, id, index));
            }));
        Children.Add(Columns(
            Choice($"type{index}", L.T("Type"), Enum.GetValues<PortType>(), PortTexts.Type, port.Type, v => ChangePort(id, index, p => p with { Type = v })),
            Choice($"direction{index}", L.T("Direction"), Directions(), DirectionName, port.Direction, v => ChangePort(id, index, p => p with { Direction = v }))));
        Children.Add(Columns(
            Choice($"flow{index}", L.T("Water"), Enum.GetValues<PortFlow>(), FlowName, port.Flow, v => ChangePort(id, index, p => p with { Flow = v })),
            Choice($"union{index}", L.T("Union included"), [false, true], has => has ? L.T("Yes") : L.T("No"), port.HasUnion, v => ChangePort(id, index, p => p with { HasUnion = v }))));
        if (port.Type == PortType.Socket)
        {
            Children.Add(NumberField($"depth{index}", L.F($"Socket depth ({Number(PlanModel.AssumedSocketDepth)} mm assumed while empty)"), port.SocketDepth, v => ChangePort(id, index, p => p with { SocketDepth = v }), 0));
        }

        Note(L.T("Centre of the connection, measured from the centre of the underside before turning"));
        Children.Add(Columns(Axes().Select(axis => NumberField($"port{index}position{axis}", AxisName(axis), port.Position[axis], v => ChangePort(id, index, p => p with { Position = p.Position.With(axis, v) }))).ToArray()));
    }

    private void ShowRoute(PipeRoute route, PlanSelection selection)
    {
        int id = route.Id;
        if (_session!.Pieces is [var chosen] && chosen.Route == id)
        {
            ShowPiece(route, chosen);
        }

        Title(route.Name);
        Children.Add(TextField("name", L.T("Name"), route.Name, v => Change(PlanEditor.Rename(Plan, id, v))));
        Note($"{EndName(route.Start)} → {EndName(route.End)}");

        foreach (OpenTarget open in PlanBuilder.FreeConnections(Plan, _session!.Library).Select(f => f.Target).OfType<OpenTarget>().Where(t => t.Route == id))
        {
            Children.Add(Action(open.AtStart ? L.T("Continue at the open start") : L.T("Continue at the open end"), () => _session.StartConnection(open)));
        }

        if (_session.Check.Flow.Pumps.Count > 0)
        {
            foreach (RunFlow run in _session.Check.Flow.Runs.Where(r => r.Route == id))
            {
                Note(FlowPanel.Describe(run));
            }
        }

        ShowOffers([route], null);
        ShowHose(route);
        Section(L.T("Sections"));
        var list = new ListBox { Margin = new Thickness(0, 0, 0, 4) };
        AutomationProperties.SetAutomationId(list, "sections");
        AutomationProperties.SetName(list, L.T("Sections"));
        for (int i = 0; i < route.SectionCount; i++)
        {
            list.Items.Add(new ListBoxItem { Content = L.F($"{i + 1}: {Heading(route.Direction(i))}, {Number(route.Length(i))} mm"), Padding = new Thickness(8, 4, 8, 4) });
        }

        int section = selection.Section ?? 0;
        list.SelectedIndex = section;
        list.SelectionChanged += (_, _) => _session!.Select(new PlanSelection(Route: id, Section: list.SelectedIndex));
        Children.Add(list);

        double[] cuts = [.. _session!.Model.Pipes.Where(p => p.Route == id && (p.Pipe.IsHose || p.Section == section)).Select(p => p.Pipe.Length.Cut)];
        Section(L.F($"Section {section + 1}"));
        Note(route.Hose is not null && cuts.Length > 0 ? L.F($"Hose pieces of the whole pipe run: {string.Join(" + ", cuts.Select(Number))} mm") : cuts.Length == 0 ? L.T("No pipe fits into this section.") : L.F($"Cut lengths: {string.Join(" + ", cuts.Select(Number))} mm"));
        UIElement[] positions = [.. Axes().Where(axis => PlanEditor.CanMove(Plan, route, section, axis))
            .Select(axis => NumberField($"section{axis}", L.F($"Position {AxisName(axis)}"), route.Points[section][axis], v => Change(PlanEditor.MoveSection(Plan, id, section, axis, v))))];
        if (positions.Length > 0)
        {
            Children.Add(Columns(positions));
        }

        ShowCorner(route, section);
        if (route.Length(section) >= PlanEditor.ShortestDetour && !route.IsSlanted(section))
        {
            Note(L.T("Lead the pipe around something"));
            Children.Add(Columns([.. Axes().Where(axis => axis != route.Axis(section)).SelectMany(axis => new[] { 1, -1 }.Select(sign => (UIElement)Small(
            DirectionName(Vec3.Along(axis, sign)),
            L.F($"Detour: {DirectionName(Vec3.Along(axis, sign))}"),
            () => Change(PlanEditor.AddDetour(Plan, id, section, axis, sign * DetourOffset), new PlanSelection(Route: id, Section: section + 2)))))]));
        }

        Children.Add(Action(L.T("Start a branch here"), () => _session!.StartConnection(new PipeTarget(id, section, Middle(route, section)))));
        ShowParts(route, section);

        ShowModules(route);
        Section(L.T("Whole pipe run"));
        if (!route.HasOpenEnd)
        {
            Children.Add(Action(L.T("Propose a new course"), () => Change(PlanEditor.ProposeAgain(Plan, id), new PlanSelection(Route: id, Section: 0))));
        }

        Children.Add(Action(L.T("Delete the pipe run"), () => _session!.Change(PlanEditor.RemoveRoute(Plan, id), new PlanSelection())));
    }

    private void ShowModules(PipeRoute route)
    {
        int id = route.Id;
        Section(L.T("Ready-made modules"));
        Children.Add(Action(L.T("Add an electrode holder and a dosing point"), () => _session!.Try(() => PlanModules.AddMeasuring(Plan, _session.Library, id))));
        foreach ((DeviceFunction function, string text) in new[]
        {
            (DeviceFunction.Return, L.T("Connect all free inlets to this pipe run")),
            (DeviceFunction.Source, L.T("Connect all free skimmers and drains to this pipe run"))
        })
        {
            if (PlanModules.Unconnected(Plan, function).Count > 0)
            {
                Children.Add(Action(text, () => _session!.Try(() => PlanModules.ConnectAll(Plan, _session.Library, id, function))));
            }
        }
    }

    private void ShowHose(PipeRoute route)
    {
        int id = route.Id;
        if (route.HasOpenEnd)
        {
            return;
        }

        Children.Add(Choice("material", L.T("Material"), [false, true], hose => hose ? L.T("Flexible hose 50 mm") : L.T("Pipe 50 mm"), route.Hose is not null,
            v => Change(PlanEditor.SetHose(Plan, id, v ? new HoseRun() : null), new PlanSelection(Route: id, Section: 0))));
        if (route.Hose is not { } hose)
        {
            return;
        }

        Children.Add(NumberField("bendRadius", L.F($"Bend radius (at least {Number(_session!.Library.Standard(PlanParts.Hose)["bendRadius"])} mm)"), hose.BendRadius, v => ChangeHose(h => h with { BendRadius = v }), 1));
        Children.Add(Columns(
            Choice("startJoint", L.T("Start"), [false, true], Joint, hose.ClampStart, v => ChangeHose(h => h with { ClampStart = v })),
            Choice("endJoint", L.T("End"), [false, true], Joint, hose.ClampEnd, v => ChangeHose(h => h with { ClampEnd = v }))));

        static string Joint(bool clamped) => clamped ? L.T("Clamped") : L.T("Glued");

        void ChangeHose(Func<HoseRun, HoseRun> change)
        {
            if (Plan.FindRoute(id)?.Hose is { } current)
            {
                Change(PlanEditor.SetHose(Plan, id, change(current)));
            }
        }
    }

    /// <summary>The elbows at the end of a section, and a diagonal in place of the section.</summary>
    private void ShowCorner(PipeRoute route, int section)
    {
        const double UsualSetback = 100;
        int id = route.Id;
        if (route.Hose is not null || section == route.SectionCount - 1 || !PlanEditor.CanBevel(route, section + 1))
        {
            return;
        }

        int corner = section + 1;
        double setback = route.Setback(corner);
        FrameworkElement elbows = Choice("corner", L.T("Corner after this section"), [false, true], two => two ? L.T("Two 45° elbows") : L.T("90° elbow"), setback > 0,
            v => Change(PlanEditor.SetBevel(Plan, id, corner, v ? UsualSetback : 0)));
        Children.Add(setback > 0
            ? Columns(elbows, NumberField("setback", L.T("Distance from the corner"), setback, v => Change(PlanEditor.SetBevel(Plan, id, corner, v)), 0))
            : elbows);
        if (PlanEditor.IsOffset(route, section))
        {
            Children.Add(Action(L.T("Make this section diagonal"), () => Change(PlanEditor.OffsetDiagonally(Plan, id, section))));
        }
    }

    private void ShowParts(PipeRoute route, int section)
    {
        int id = route.Id;
        Section(L.T("Parts in this section"));
        for (int i = 0; i < route.Parts.Count; i++)
        {
            // The chosen part is shown above.
            if (route.Parts[i].Section == section && !(_session!.Pieces is [{ InlinePart: int above }] && above == i))
            {
                ShowPart(route, i);
            }
        }

        var choice = new ComboBox { ItemsSource = PlanParts.Insertable(_session!.Library), DisplayMemberPath = "Name", ItemContainerStyle = (Style)FindResource("ComboBoxRow.Name"), Margin = new Thickness(0, 12, 0, 0) };
        HintAssist.SetHint(choice, L.T("Insert a part"));
        AutomationProperties.SetName(choice, L.T("Insert a part"));
        AutomationProperties.SetAutomationId(choice, "insert");
        choice.SelectionChanged += (_, _) =>
        {
            if (choice.SelectedItem is Part part)
            {
                RoomPlan plan = PlanEditor.AddPart(Plan, id, new InlinePart(part.Id, section, Middle(route, section)));
                Change(plan, new PlanSelection(Route: id, Section: section, Part: plan.FindRoute(id)!.Parts.Count - 1));
            }
        };
        Children.Add(choice);
    }

    /// <summary>A part in a pipe with its place and direction.</summary>
    private void ShowPart(PipeRoute route, int index)
    {
        int id = route.Id;
        InlinePart part = route.Parts[index];
        int section = part.Section;
        double start = route.Points[section][route.Axis(section)];
        double sign = route.Direction(section)[route.Axis(section)];
        string name = _session!.Library.Parts.FirstOrDefault(p => p.Id == part.PartId)?.Name ?? part.PartId;
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };

        // The wall decides how a clip that is screwed to it is turned.
        foreach (Button button in new[]
        {
            Icon(PackIconKind.DeleteOutline, L.T("Remove the part"), () => RemovePart(id, index)),
            Icon(PackIconKind.SwapHorizontal, L.T("Reverse the direction"), () => ChangePart(id, index, p => p with { Reversed = !p.Reversed })),
            Icon(PackIconKind.RotateRight, L.T("Turn around the pipe"), () => ChangePart(id, index, p => p with { Turns = (p.Turns + 1) % 4 }))
        }.Take(part.FixedTo is null ? 3 : 2))
        {
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
        }

        row.Children.Add(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        Children.Add(row);
        Children.Add(NumberField($"part{index}", L.T("Distance from the start of the section to the centre"), (part.Coordinate - start) * sign, v => Change(PlanBuilder.MovePart(Plan, _session!.Library, id, index, start + (v * sign)))));
        if (PlanCheck.IsValve(part, _session.Library))
        {
            Children.Add(Choice($"closed{index}", L.T("In normal operation"), [false, true], closed => closed ? L.T("Closed") : L.T("Open"), part.IsClosed, v => ChangePart(id, index, p => p with { IsClosed = v })));
        }

        if (_session.Library.Parts.Any(p => p.Id == part.PartId && p.Data.Kind == PartKind.PipeClip))
        {
            ShowClip(route, index);
        }

        if (_session.Library.Parts.Any(p => p.Id == part.PartId && p.Data.Kind == PartKind.Tee))
        {
            Children.Add(Action(L.T("Continue at the open branch"), () => _session.StartConnection(new TeeTarget(id, index))));
        }
    }

    /// <summary>The faces of the room to which a clip can be screwed, and the choice of what moves when the pipe is held.</summary>
    private void ShowClip(PipeRoute route, int index)
    {
        InlinePart clip = route.Parts[index];
        int id = route.Id;
        IReadOnlyList<(Surface Surface, double Distance)> faces = PlanBuilder.SurfacesFor(Plan, _session!.Library, id, index);
        int current = clip.FixedTo is { } own ? faces.ToList().FindIndex(f => f.Surface == own) : -1;
        if (faces.Count == 0)
        {
            return;
        }

        Children.Add(Choice(
            $"face{index}", L.T("Screwed to"), Enumerable.Range(-1, faces.Count + 1),
            i => i < 0 ? L.T("Nothing") : Math.Abs(faces[i].Distance) <= PlanParts.ClipTolerance ? L.F($"{faces[i].Surface.Name()}, the pipe is in place") : L.F($"{faces[i].Surface.Name()}, move the pipe by {Number(Math.Abs(faces[i].Distance))} mm"),
            current, i => Fix(i < 0 ? null : faces[i].Surface)));
        if (current >= 0 && Math.Abs(faces[current].Distance) > PlanParts.ClipTolerance)
        {
            Children.Add(Action(L.T("Bring the pipe back to the clip"), () => Fix(faces[current].Surface)));
        }

        if (_clip is not { } waiting || waiting.Route != id || waiting.Part != index || !ReferenceEquals(waiting.Plan, Plan))
        {
            return;
        }

        Note(L.F($"The connections hold the pipe {Number(waiting.Offers[0].Movement.Length)} mm away from this face ({waiting.Surface.Name()}). Nothing moves without your choice. What should move?"));
        foreach (ClipOffer offer in waiting.Offers)
        {
            string names = string.Join(" + ", offer.Devices.Select(d => Plan.FindDevice(d)!.Name));
            Children.Add(Action(L.F($"{names}: {Number(offer.Movement.Length)} mm {WayName(offer.Movement)}"), () => Take(offer.Plan)));
        }

        void Fix(Surface? surface)
        {
            if (surface is not { } face)
            {
                Take(PlanBuilder.Loosen(Plan, id, index));
                return;
            }

            try
            {
                IReadOnlyList<ClipOffer> offers = PlanBuilder.ClipOffers(Plan, _session.Library, id, index, face);
                if (offers[0].Devices.Count == 0)
                {
                    Take(offers[0].Plan);
                    return;
                }

                _clip = new WaitingClip(Plan, id, index, face, offers);
            }
            catch (PlanException exception)
            {
                _session.Refuse(exception.Message);
            }

            RequestRefresh();
        }

        void Take(RoomPlan plan)
        {
            _clip = null;
            Change(plan);
            if (_session.Model.Fittings.FirstOrDefault(f => f.Route == id && f.InlinePart == index) is { } moved)
            {
                _session.SelectPieces([PlanPieces.Of(moved)]);
            }
        }
    }

    /// <summary>A clip whose pipe is held by devices, until the user has chosen what moves.</summary>
    private sealed record WaitingClip(RoomPlan Plan, int Route, int Part, Surface Surface, IReadOnlyList<ClipOffer> Offers);

    private WaitingClip? _clip;

    /// <summary>Turns a fitting in steps or to any angle.</summary>
    private void ShowTurn(double angle, Action<double> turn)
    {
        Children.Add(Columns(
            Small("−15°", L.T("Turn by 15° counter-clockwise"), () => turn(angle - PlanBuilder.TurnStep)),
            NumberField("angle", L.T("Angle around the pipe in °"), angle, turn, -360, 360),
            Small("+15°", L.T("Turn by 15° clockwise"), () => turn(angle + PlanBuilder.TurnStep))));
        Note(L.T("0° is upwards, or to the front at a vertical pipe. Clockwise, seen along the pipe towards the part."));
    }

    /// <summary>The single pipe or fitting that is chosen, with everything that can be changed about it.</summary>
    private void ShowPiece(PipeRoute route, PlanPiece piece)
    {
        PlanSession session = _session!;
        int id = route.Id;
        Title(piece.Description);
        if (piece.IsPipe && session.Model.Pipes.FirstOrDefault(p => PlanPieces.Of(p) == piece) is { } pipe)
        {
            if (PlanBuilder.CanSetLength(Plan, pipe))
            {
                Children.Add(NumberField("cut", L.T("Cut length in mm"), pipe.Pipe.Length.Cut, v => session.Try(() => PlanBuilder.SetLength(Plan, pipe, v)), 1));
            }
            else
            {
                Note(L.T("The length follows from the connections at both ends."));
            }
        }
        else if (piece.InlinePart is int index && index < route.Parts.Count)
        {
            ShowPart(route, index);
            IReadOnlyList<Part> others = PlanBuilder.Alternatives(session.Library, route.Parts[index]);
            var swap = new ComboBox { ItemsSource = others, DisplayMemberPath = "Name", ItemContainerStyle = (Style)FindResource("ComboBoxRow.Name"), Margin = new Thickness(0, 12, 0, 0) };
            HintAssist.SetHint(swap, L.T("Exchange for another part"));
            AutomationProperties.SetName(swap, L.T("Exchange for another part"));
            AutomationProperties.SetAutomationId(swap, "swap");
            swap.SelectionChanged += (_, _) =>
            {
                if (swap.SelectedItem is Part part)
                {
                    session.Try(() => PlanBuilder.Swap(Plan, session.Library, id, index, part.Id));
                }
            };
            Children.Add(swap);
        }
        else if (PlanBuilder.BranchAt(Plan, piece) is { } branch)
        {
            int axis = route.Axis(branch.End.Section);
            Children.Add(NumberField("tee", L.F($"Position {AxisName(axis)}"), branch.End.Coordinate, v => Change(PlanBuilder.MoveTee(Plan, session.Library, piece, v))));
        }
        else if (Corner(route, piece) is int corner)
        {
            // An elbow moves along the pipes on both sides of it.
            UIElement[] fields =
            [
                .. new[] { (Section: corner, Along: corner - 1), (Section: corner - 1, Along: corner) }
                    .Where(m => !route.IsSlanted(m.Along) && PlanEditor.CanMove(Plan, route, m.Section, route.Axis(m.Along)))
                    .Select(m => (m.Section, Axis: route.Axis(m.Along)))
                    .Select(m => NumberField($"elbow{m.Axis}", L.F($"Position {AxisName(m.Axis)}"), route.Points[corner][m.Axis], v => Change(PlanEditor.MoveSection(Plan, id, m.Section, m.Axis, v))))
            ];
            if (fields.Length > 0)
            {
                Children.Add(Columns(fields));
            }
        }

        if (PlanBuilder.AngleOf(Plan, piece) is double angle && !session.Library.Parts.Any(p => p.Id == piece.Article && p.Data.Kind == PartKind.PipeClip))
        {
            if (PlanBuilder.CanTurn(Plan, piece))
            {
                ShowTurn(angle, v => session.Try(() => PlanBuilder.Turn(Plan, piece, v)));
            }
            else
            {
                Note(L.F($"Angle around the pipe: {Number(angle)}°. The pipe run is connected at both ends, so they decide this angle. To turn the elbow, take out a pipe behind it and connect it again afterwards."));
            }
        }

        if (PlanBuilder.CanRemove(session.Model, piece))
        {
            Children.Add(Action(L.T("Remove this part"), () => DeletePieces?.Invoke()));
        }

        Children.Add(new Separator { Margin = new Thickness(0, 16, 0, 12) });

        static int? Corner(PipeRoute route, PlanPiece piece)
        {
            int corner = Enumerable.Range(1, Math.Max(0, route.Points.Count - 2)).FirstOrDefault(i => (route.Points[i] - piece.Place).Length < 0.02);
            return corner == 0 ? null : corner;
        }
    }

    /// <summary>The parts that fit to the chosen connection.</summary>
    private void ShowParts(PlanTarget from)
    {
        PlanSession session = _session!;
        Title(L.T("Attach a part"));
        IReadOnlyList<PartOffer> offers = PlanBuilder.Offers(Plan, session.Library, from);
        Note(offers.Count == 0 ? L.T("Click the second connection.") : L.T("These parts fit to the connection. After each part the plan continues at its free end."));
        if (session.LastAttached is { } last && PlanBuilder.AngleOf(Plan, last) is double turned)
        {
            Section(L.F($"Turn: {last.Description}"));
            ShowTurn(turned, session.TurnLast);
        }

        Vec3 opening = PlanBuilder.FreeConnections(Plan, session.Library).FirstOrDefault(f => f.Target == from)?.Direction ?? Vec3.UnitX;
        foreach (IGrouping<(string Id, bool AtBranch), PartOffer> group in offers.GroupBy(o => (o.Part.Id, o.AtBranch)))
        {
            PartOffer first = group.First();
            if (first.Direction is null)
            {
                string text = first.Part.Data.Kind == PartKind.Pipe ? L.F($"{first.Part.Name}, {Number(PlanBuilder.UsualLength / 10)} cm") : first.Part.Name;
                Children.Add(Wrapped(Action(text, () => session.Attach(first))));
                continue;
            }

            Section(first.Part.Data.Kind != PartKind.Tee ? first.Part.Name : group.Key.AtBranch ? L.F($"{first.Part.Name}: pipe in the branch, run") : L.F($"{first.Part.Name}: pipe in the run, branch"));
            Children.Add(Columns([.. group.Select(offer =>
            {
                // Behind a slanted pipe the angle around it is clearer than a direction.
                Vec3 direction = offer.Direction!.Value;
                string way = PipeRoute.IsAlongAxis(opening) ? group.Key.AtBranch ? BothWays(direction) : DirectionName(direction) : $"{Number(InlinePart.AngleOf(opening, direction))}°";
                return Small(way, $"{offer.Part.Name}: {way}", () => session.Attach(offer));
            })]));
        }

        Children.Add(Action(L.T("Stop here"), session.CancelConnection));

        static Button Wrapped(Button button)
        {
            button.Content = new TextBlock { Text = (string)button.Content, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            button.Height = double.NaN;
            button.MinHeight = 34;
            button.Padding = new Thickness(8, 6, 8, 6);
            AutomationProperties.SetName(button, ((TextBlock)button.Content).Text);
            return button;
        }

        static string BothWays(Vec3 direction) => direction.MainAxis() switch
        {
            0 => L.T("Left – right"),
            1 => L.T("Front – back"),
            _ => L.T("Down – up")
        };
    }

    private void RemovePart(int route, int index)
    {
        if (_session!.Model.Fittings.FirstOrDefault(f => f.Route == route && f.InlinePart == index) is { } fitting)
        {
            _session.Change(PlanBuilder.Remove(Plan, _session.Library, [PlanPieces.Of(fitting)]), new PlanSelection());
        }
        else
        {
            Change(PlanEditor.RemovePart(Plan, route, index));
        }
    }

    private void Change(RoomPlan plan, PlanSelection? selection = null) => _session!.Change(plan, selection);

    private void ChangeRoom(Func<Room, Room> change) => Change(PlanEditor.SetRoom(Plan, change(Plan.Room)));

    /// <summary>The sizes of frame pools; choosing one places the pool beside the room.</summary>
    private ComboBox FrameSize(FramePool? current) => Choice(
        "framePool", L.T("Frame pool in cm"), Enumerable.Range(-1, FramePool.All.Count + 1), i => i < 0 ? L.T("Own dimensions") : FramePool.All[i].Name.Replace('x', '×'),
        current is null ? -1 : FramePool.All.ToList().IndexOf(current),
        i =>
        {
            if (i >= 0)
            {
                Change(PlanEditor.SetPool(Plan, FramePool.All[i].Beside(Plan.Room)));
            }
        });

    private void ChangePool(Func<Pool, Pool> change) => Change(PlanEditor.SetPool(Plan, change(Plan.Pool!)));

    private void ChangeOpening(int index, Func<Opening, Opening> change) =>
        ChangeRoom(r => r with { Openings = [.. r.Openings.Select((o, i) => i == index ? change(o) : o)] });

    private void ChangeDevice(int id, Func<Device, Device> change)
    {
        // The device can be gone when a field loses the focus because of its deletion.
        if (Plan.FindDevice(id) is { } device)
        {
            Change(PlanEditor.Update(Plan, change(device)));
        }
    }

    private void ChangePort(int id, int index, Func<Port, Port> change) =>
        ChangeDevice(id, d => d with { Ports = [.. d.Ports.Select((p, i) => i == index ? change(p) : p)] });

    private void ChangePart(int id, int index, Func<InlinePart, InlinePart> change)
    {
        if (Plan.FindRoute(id) is { } route && index < route.Parts.Count)
        {
            Change(PlanEditor.UpdatePart(Plan, id, index, change(route.Parts[index])));
        }
    }

    private string EndName(RouteEnd end) => end switch
    {
        PortEnd port when Plan.FindDevice(port.Device) is { } device => $"{device.Name}: {device.Ports[port.Port].Name}",
        BranchEnd branch when Plan.FindRoute(branch.Route) is { } host => L.F($"Tee in {host.Name}"),
        OpenEnd open => open.Kind == OpenEndKind.Cap ? L.T("cap") : L.T("open end"),
        _ => string.Empty
    };

    private static IEnumerable<int> Axes() => Enumerable.Range(0, 3);

    private static IEnumerable<Vec3> Directions() => Axes().SelectMany(axis => new[] { Vec3.Along(axis), Vec3.Along(axis, -1) });

    private static double Middle(PipeRoute route, int section)
    {
        int axis = route.Axis(section);
        return Math.Round((route.Points[section][axis] + route.Points[section + 1][axis]) / 20) * 10;
    }

    private static string Number(double value) => value.ToString("0.#", L.Culture);

    private static string Decimals(double value) => value.ToString("0.0", L.Culture);

    private static string FlowName(PortFlow flow) => flow switch
    {
        PortFlow.In => L.T("Flows in"),
        PortFlow.Out => L.T("Flows out"),
        _ => L.T("Closed or any direction")
    };

    private static string AxisName(int axis) => axis switch { 0 => "X", 1 => "Y", _ => "Z" };

    private static string SizeName(int axis) => axis switch { 0 => L.T("Length"), 1 => L.T("Width"), _ => L.T("Height") };

    private static string DirectionName(Vec3 direction) => (direction.MainAxis(), direction[direction.MainAxis()] > 0) switch
    {
        (0, true) => L.T("Right"),
        (0, false) => L.T("Left"),
        (1, true) => L.T("Back"),
        (1, false) => L.T("Front"),
        (_, true) => L.T("Up"),
        _ => L.T("Down")
    };

    /// <summary>The direction of a section; a slanted one is named by all its directions.</summary>
    private static string Heading(Vec3 direction)
    {
        if (PipeRoute.IsAlongAxis(direction))
        {
            return DirectionName(direction);
        }

        string ways = string.Join(" / ", Axes().Where(a => Math.Abs(direction[a]) > 1e-6).OrderByDescending(a => Math.Abs(direction[a])).Select(a => DirectionName(Vec3.Along(a, direction[a]))));
        return L.F($"slanted {ways}, slope {Number(double.RadiansToDegrees(Math.Asin(Math.Abs(direction.Z))))}°");
    }

    private static string WayName(Vec3 direction) => (direction.MainAxis(), direction[direction.MainAxis()] > 0) switch
    {
        (0, true) => L.T("to the right"),
        (0, false) => L.T("to the left"),
        (1, true) => L.T("to the back"),
        (1, false) => L.T("to the front"),
        (_, true) => L.T("upwards"),
        _ => L.T("downwards")
    };

    private static string WallName(Wall wall) => wall switch
    {
        Wall.Front => L.T("Front wall"),
        Wall.Back => L.T("Back wall"),
        Wall.Left => L.T("Left wall"),
        _ => L.T("Right wall")
    };

    private static string ShapeName(DeviceShape shape) => shape switch
    {
        DeviceShape.Box => L.T("Box"),
        DeviceShape.Cylinder => L.T("Upright cylinder"),
        DeviceShape.Tube => L.T("Lying cylinder"),
        _ => L.T("Free space")
    };

    private void Title(string text) => Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("AnWaSoft.Text.Headline"), TextWrapping = TextWrapping.Wrap });

    private void Section(string text) => Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("AnWaSoft.Text.CardTitle"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 20, 0, 4) });

    private void Note(string text) => Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("AnWaSoft.Text.Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });

    private static UniformGrid Columns(params UIElement[] fields)
    {
        var grid = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 0, -4, 0) };
        foreach (UIElement field in fields)
        {
            ((FrameworkElement)field).Margin = new Thickness(4, 10, 4, 0);
            grid.Children.Add(field);
        }

        return grid;
    }

    private DockPanel WithDelete(FrameworkElement field, string tip, Action delete)
    {
        var row = new DockPanel();
        Button button = Icon(PackIconKind.DeleteOutline, tip, delete);
        button.VerticalAlignment = VerticalAlignment.Bottom;
        DockPanel.SetDock(button, Dock.Right);
        row.Children.Add(button);
        row.Children.Add(field);
        return row;
    }

    private Button Action(string text, Action action)
    {
        var button = new Button { Content = text, Style = (Style)FindResource("MaterialDesignOutlinedButton"), Margin = new Thickness(0, 10, 0, 0) };
        AutomationProperties.SetAutomationId(button, text);
        button.Click += (_, _) => action();
        return button;
    }

    private Button Small(string text, string name, Action action)
    {
        Button button = Action(text, action);
        button.Padding = new Thickness(2, 0, 2, 0);
        button.ToolTip = name;
        AutomationProperties.SetName(button, name);
        return button;
    }

    private Button Icon(PackIconKind kind, string tip, Action action)
    {
        var button = new Button
        {
            Content = new PackIcon { Kind = kind, Width = 20, Height = 20 },
            Style = (Style)FindResource("MaterialDesignIconButton"),
            Width = 34,
            Height = 34,
            ToolTip = tip
        };
        AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => action();
        return button;
    }

    private static TextBox TextField(string id, string label, string value, Action<string> set) => Field(id, label, value, text =>
    {
        string name = text.Trim();
        if (name.Length == 0)
        {
            return false;
        }

        set(name);
        return true;
    });

    /// <summary>A length in millimetres that has to be positive.</summary>
    private static TextBox SizeField(string id, string label, double value, Action<double> set) => NumberField(id, label, value, set, 1);

    internal static TextBox NumberField(string id, string label, double? value, Action<double> set, double minimum = -100_000, double maximum = 100_000) => Field(id, label, value is double known ? Number(known) : string.Empty, text =>
    {
        if (Parse(text) is not double number || number < minimum || number > maximum)
        {
            return false;
        }

        set(number);
        return true;
    });

    /// <summary>A positive number that may be unknown.</summary>
    private static TextBox OptionalField(string id, string label, double? value, Action<double?> set) => Field(id, label, value is double known ? Number(known) : string.Empty, text =>
    {
        double? number = Parse(text);
        if (text.Trim().Length > 0 && number is not (> 0 and <= 10_000))
        {
            return false;
        }

        set(number);
        return true;
    });

    private static double? Parse(string text) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number) ? number : null;

    private static TextBox Field(string id, string label, string value, Func<string, bool> set)
    {
        var box = new TextBox { Text = value, Margin = new Thickness(0, 10, 0, 0) };
        HintAssist.SetHint(box, label);
        HintAssist.SetIsFloating(box, true);
        AutomationProperties.SetName(box, label);
        AutomationProperties.SetAutomationId(box, id);
        string current = value;
        Action commit = () =>
        {
            if (box.Text == current)
            {
                return;
            }

            // What cannot be used is replaced by the last value.
            string text = box.Text;
            if (set(text))
            {
                current = text;
            }
            else
            {
                box.Text = current;
            }
        };
        box.Tag = commit;
        box.LostKeyboardFocus += (_, _) => commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                commit();
                e.Handled = true;
            }
        };
        return box;
    }

    private static ComboBox Choice<T>(string id, string label, IEnumerable<T> values, Func<T, string> name, T value, Action<T> set)
        where T : notnull
    {
        T[] items = [.. values];
        var box = new ComboBox { ItemsSource = items.Select(name).ToList(), SelectedIndex = Array.IndexOf(items, value), Margin = new Thickness(0, 10, 0, 0) };
        HintAssist.SetHint(box, label);
        HintAssist.SetIsFloating(box, true);
        AutomationProperties.SetName(box, label);
        AutomationProperties.SetAutomationId(box, id);
        box.SelectionChanged += (_, _) => set(items[box.SelectedIndex]);
        return box;
    }
}
