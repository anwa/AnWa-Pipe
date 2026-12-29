using System.Diagnostics.CodeAnalysis;

using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Windows;

/// <summary>What is selected in the plan; nothing selected stands for the room.</summary>
/// <param name="Part">Index in the parts of the pipe run.</param>
public sealed record PlanSelection(int? Device = null, int? Route = null, int? Section = null, int? Part = null);

/// <summary>A new pipe run that is shown with several courses until the user accepts one.</summary>
/// <param name="Plans">The plan with each of the courses, and the id of the new or continued run in it.</param>
public sealed record ConnectionProposal(PlanTarget From, PlanTarget To, IReadOnlyList<(RoomPlan Plan, int Route)> Plans, int Index)
{
    public RoomPlan Plan => Plans[Index].Plan;

    public PipeRoute Route => Course(Index);

    public PipeRoute Course(int index) => Plans[index].Plan.FindRoute(Plans[index].Route)!;
}

/// <summary>The open plan with its calculated parts and the selection. All views of the plan show the same session.</summary>
public sealed class PlanSession
{
    public PlanSession(PartLibrary parts, FlowSettings flowSettings)
    {
        Library = parts;
        FlowSettings = flowSettings;
        Calculate();
    }

    public PartLibrary Library { get; private set; }

    public FlowSettings FlowSettings { get; private set; }

    public PlanHistory History { get; private set; } = new(PlanTemplates.Example());

    /// <summary>The plan that all views show: the open one, or the preview of a new pipe run in it.</summary>
    public RoomPlan Plan => Proposal?.Plan ?? History.Current;

    /// <summary>The plan while the mouse moves something in it, with the lines it has snapped to.</summary>
    public (RoomPlan Plan, IReadOnlyList<Guide> Guides)? Moving { get; private set; }

    /// <summary>True when the connections hold what the mouse wants to move.</summary>
    public bool IsHeld => Moving is { } moving && PlanMover.IsSame(moving.Plan, Plan);

    /// <summary>What the drawing and the 3D view show; <see cref="Model"/> belongs to it.</summary>
    public RoomPlan Shown => Moving?.Plan ?? Plan;

    /// <summary>The chosen pieces at the places where they are shown.</summary>
    public IReadOnlyList<PlanPiece> ShownPieces => Moving is null ? Pieces : Follow(Pieces);

    /// <summary>The pipe run that waits for the decision of the user.</summary>
    public ConnectionProposal? Proposal { get; private set; }

    /// <summary>Single pieces that are chosen in the parts list; all views highlight them.</summary>
    public IReadOnlyList<PlanPiece> Pieces { get; private set; } = [];

    public PlanModel Model { get; private set; }

    public PlanCheck Check { get; private set; }

    public PlanSelection Selection { get; private set; } = new();

    /// <summary>The first end of a pipe run while the user chooses the second one.</summary>
    public PlanTarget? ConnectFrom { get; private set; }

    /// <summary>Both ends when the user has chosen two connections that one straight pipe did not join.</summary>
    public ConnectionLink? Link { get; private set; }

    /// <summary>The fitting that was attached just now, while the user chooses the part behind it.</summary>
    public PlanPiece? LastAttached { get; private set; }

    /// <summary>The plan or the selection has changed.</summary>
    public event Action? Changed;

    /// <summary>The mouse moves something; the plan itself is not changed yet.</summary>
    public event Action? Moved;

    /// <summary>Another plan was opened.</summary>
    public event Action? Opened;

    /// <summary>A change was not possible; the text is for the user.</summary>
    public event Action<string>? Refused;

    public void Open(RoomPlan plan, string? file)
    {
        History = new PlanHistory(plan, file);
        Proposal = null;
        Moving = null;
        Pieces = [];
        Selection = new PlanSelection();
        ConnectFrom = null;
        Link = null;
        Calculate();
        Opened?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>Calculates the plan again with other dimensions of the parts.</summary>
    public void Use(PartLibrary library)
    {
        Library = library;
        Calculate();
        Changed?.Invoke();
    }

    /// <summary>Checks the plan with other limits.</summary>
    public void Use(FlowSettings settings)
    {
        FlowSettings = settings;
        Calculate();
        Changed?.Invoke();
    }

    /// <summary>Makes a change that finds its own places and may not be possible.</summary>
    public void Try(Func<RoomPlan> change, PlanSelection? selection = null)
    {
        try
        {
            Change(change(), selection);
        }
        catch (PlanException exception)
        {
            Refused?.Invoke(exception.Message);
        }
    }

    public void Change(RoomPlan plan, PlanSelection? selection = null)
    {
        Proposal = null;
        History.Change(plan);
        if (selection is not null)
        {
            Selection = selection;
            Pieces = [];
        }

        Refresh();
    }

    public void Undo()
    {
        if (Proposal is not null)
        {
            CancelProposal();
            return;
        }

        History.Undo();
        Refresh();
    }

    public void Redo()
    {
        Proposal = null;
        History.Redo();
        Refresh();
    }

    /// <summary>Takes over a plan that another program has written to the open file, as one step that can be undone.</summary>
    public void Reload(RoomPlan plan)
    {
        Proposal = null;
        History.Change(plan);
        History.Saved(History.File!);
        Refresh();
    }

    public void Saved(string file)
    {
        History.Saved(file);
        Changed?.Invoke();
    }

    public void Select(PlanSelection selection)
    {
        if (Proposal is { } proposal)
        {
            // The new pipe run stays selected until it is accepted or discarded.
            Selection = selection.Route == proposal.Route.Id ? selection : Selection;
            Changed?.Invoke();
        }
        else if (selection != Selection || Pieces.Count > 0)
        {
            Selection = selection;
            Pieces = [];
            Changed?.Invoke();
        }
    }

    /// <summary>Chooses pieces of the parts list. A single one is also selected in its pipe run.</summary>
    public void SelectPieces(IReadOnlyList<PlanPiece> pieces)
    {
        Proposal = null;
        Pieces = pieces;
        Selection = pieces is [var piece] ? new PlanSelection(Route: piece.Route, Section: piece.Section, Part: piece.InlinePart) : new PlanSelection();
        Refresh();
    }

    /// <summary>Adds a piece to the chosen ones, or takes it away again.</summary>
    public void Toggle(PlanPiece piece) => SelectPieces(Pieces.Contains(piece) ? [.. Pieces.Where(p => p != piece)] : [.. Pieces, piece]);

    /// <summary>What the mouse holds after a click, or null when it cannot move now.</summary>
    public DragGrip? Grip(object picked, Vec3 point)
    {
        if (ConnectFrom is not null)
        {
            return null;
        }

        DragGrip? grip = picked switch
        {
            // A hose is one piece over all of its sections.
            PlanPiece { IsPipe: true } pipe when Plan.FindRoute(pipe.Route) is { } run && !double.IsNaN(point.X + point.Y + point.Z) => new DragGrip(Route: pipe.Route, Section: PlanEditor.Nearest(run.Points, point).Section),
            PlanPiece piece => new DragGrip(Route: piece.Route, Section: piece.Section, Part: piece.InlinePart, Piece: piece),
            PlanSelection { Device: int device } => new DragGrip(device),

            // Seen along its axis, a connection can hide the whole device.
            PortTarget port => new DragGrip(port.Device),
            PlanSelection { Route: int route } section => new DragGrip(Route: route, Section: section.Section ?? 0, Part: section.Part),
            _ => null
        };
        return Proposal is { } proposal && grip is { Device: null } && grip.Route != proposal.Route.Id ? null : grip;
    }

    /// <summary>Shows a movement with the mouse, measured from the place where it began.</summary>
    public void Move(DragGrip grip, Vec3 by, IReadOnlyList<int> axes, double reach)
    {
        const double Grid = 10;
        if (ConnectFrom is not null)
        {
            // It began on a connection, but it was not a click.
            ConnectFrom = null;
            Selection = new PlanSelection(Device: grip.Device);
            Changed?.Invoke();
        }

        Moving = PlanMover.Move(Plan, Library, grip, by, axes, reach, Grid);
        Model = PlanModel.Create(Shown, Library);
        Moved?.Invoke();
    }

    /// <summary>Ends a movement: takes it over as one step, or puts everything back.</summary>
    public void EndMove(DragGrip grip, bool accept)
    {
        if (Moving is not { Plan: var moved })
        {
            return;
        }

        accept &= !IsHeld;
        Moving = null;
        if (!accept)
        {
            Model = PlanModel.Create(Plan, Library);
            Moved?.Invoke();
        }
        else if (Proposal is not null && grip.Device is int id)
        {
            Adjust(moved.FindDevice(id)!);
        }
        else
        {
            // Moving a section of a new pipe run accepts it.
            Change(moved);
        }
    }

    /// <summary>Puts a part to the connection that is chosen, and continues with the connection behind it.</summary>
    public void Attach(PartOffer offer)
    {
        if (ConnectFrom is not { } from)
        {
            return;
        }

        try
        {
            (RoomPlan plan, int route, PlanTarget? next) = PlanBuilder.Attach(History.Current, Library, from, offer);
            Change(plan, new PlanSelection(Route: route, Section: from is OpenTarget { AtStart: true } ? 0 : plan.FindRoute(route)!.SectionCount - 1));
            if (next is not null)
            {
                StartConnection(next);
                LastAttached = offer.Direction is null ? null : Attached(offer.Part.Id, next);
                Changed?.Invoke();
            }
        }
        catch (PlanException exception)
        {
            Refused?.Invoke(exception.Message);
        }
    }

    /// <summary>Turns the fitting that was attached just now; the plan still continues at its free end.</summary>
    public void TurnLast(double angle)
    {
        if (LastAttached is not { } piece || ConnectFrom is not { } from)
        {
            return;
        }

        try
        {
            Change(PlanBuilder.Turn(History.Current, piece, angle));
            StartConnection(from);
            LastAttached = Attached(piece.Article, from);
            Changed?.Invoke();
        }
        catch (PlanException exception)
        {
            Refused?.Invoke(exception.Message);
        }
    }

    /// <summary>The connections that are chosen, in their order, with the place and the direction of each.</summary>
    public IEnumerable<(Vec3 Place, Vec3 Direction, string Number)> Chosen(RoomPlan plan)
    {
        int number = 1;
        foreach (PlanTarget target in new[] { ConnectFrom, Link?.To }.OfType<PlanTarget>())
        {
            if (target is PipeTarget pipe && plan.FindRoute(pipe.Route) is { } route)
            {
                yield return (route.PointAt(pipe.Section, pipe.Coordinate), Vec3.Zero, $"{number}");
            }
            else if (PlanBuilder.FreeConnections(plan, Library).FirstOrDefault(f => f.Target == target) is { } free)
            {
                yield return (free.Point, free.Direction, $"{number}");
            }

            number++;
        }
    }

    /// <summary>The fitting of an article that a free connection belongs to.</summary>
    private PlanPiece? Attached(string article, PlanTarget next) =>
        PlanBuilder.FreeConnections(Plan, Library).FirstOrDefault(f => f.Target == next) is { } free
            ? Model.Fittings.Select(PlanPieces.Of).Where(p => p.Article == article && PlanBuilder.CanTurn(Plan, p)).MinBy(p => (p.Place - free.Point).Length) : null;

    /// <summary>Tells the user why something is not possible.</summary>
    public void Refuse(string message) => Refused?.Invoke(message);

    public void StartConnection(PlanTarget from)
    {
        LastAttached = null;
        CancelProposal();
        ConnectFrom = from;
        Link = null;
        Changed?.Invoke();
    }

    public void ShowProposal(int index)
    {
        if (Proposal is { } proposal && index != proposal.Index)
        {
            Proposal = proposal with { Index = index };
            Selection = new PlanSelection(Route: Proposal.Route.Id, Section: 0);
            Refresh();
        }
    }

    public void AcceptProposal()
    {
        if (Proposal is { } proposal)
        {
            Change(proposal.Plan, Selection);
        }
    }

    public void CancelProposal()
    {
        if (Proposal is not null)
        {
            Proposal = null;
            Selection = new PlanSelection();
            Refresh();
        }
    }

    /// <summary>Moves a device while a new pipe run is shown. The movement is a step of its own, and the courses are proposed again.</summary>
    public void Adjust(Device moved)
    {
        if (Proposal is { } proposal)
        {
            Proposal = null;
            History.Change(PlanEditor.Update(History.Current, moved));
            Propose(proposal.From, proposal.To);
        }
    }

    public void CancelConnection()
    {
        if (ConnectFrom is not null)
        {
            ConnectFrom = null;
            Link = null;
            Changed?.Invoke();
        }
    }

    /// <summary>Lays the straight pipe between the two connections that are chosen.</summary>
    public void JoinStraight()
    {
        if (Link?.Straight is { } straight)
        {
            Change(straight.Plan, new PlanSelection(Route: straight.Route, Section: 0));
        }
    }

    /// <summary>Moves what the user has chosen to align the two connections; both stay chosen.</summary>
    public void Align(AlignmentMove move)
    {
        if (Link is { } link)
        {
            Change(move.Plan);
            Choose(link.From, link.To, false);
        }
    }

    /// <summary>Shows courses with elbows between the two connections. This only happens when the user asks for it.</summary>
    public void ProposeCourses()
    {
        if (Link is { } link)
        {
            Propose(link.From, link.To);
        }
    }

    /// <summary>A click beside everything: nothing stays chosen, also no connection. A previewed course stays until the user decides.</summary>
    public void PickNothing()
    {
        CancelConnection();
        Select(new PlanSelection());
    }

    /// <summary>A click on something in a view: selects it, or starts or finishes a connection.</summary>
    public void Pick(object picked, Vec3 point)
    {
        PlanPiece? piece = picked as PlanPiece;
        if (piece is not null)
        {
            picked = new PlanSelection(Route: piece.Route, Section: piece.Section, Part: piece.InlinePart);
        }

        PlanTarget? target = picked switch
        {
            PlanTarget free => free,
            PlanSelection { Route: int id, Section: int section } when Plan.FindRoute(id) is { } route => new PipeTarget(id, section, TeePosition(route, section, point)),
            _ => null
        };
        if (ConnectFrom is { } from)
        {
            if (target is not null && target != from)
            {
                Choose(from, target, true);
            }
        }
        else if (target is OpenTarget or TeeTarget)
        {
            StartConnection(target);
        }
        else if (piece is not null && Proposal is null)
        {
            SelectPieces([piece]);
        }
        else if (target is PortTarget port)
        {
            PipeRoute? connected = Plan.Routes.FirstOrDefault(r => IsAt(r.Start, port) || IsAt(r.End, port));
            if (connected is null)
            {
                StartConnection(port);
            }
            else
            {
                Select(new PlanSelection(Route: connected.Id, Section: 0));
            }
        }
        else if (picked is PlanSelection selection)
        {
            Select(selection);
        }
    }

    /// <summary>The clicked place, or the middle of a section that a drawing shows from its end.</summary>
    private static double TeePosition(PipeRoute route, int section, Vec3 point)
    {
        int axis = route.Axis(section);
        double place = double.IsNaN(point[axis]) ? (route.Points[section][axis] + route.Points[section + 1][axis]) / 2 : point[axis];
        return Math.Round(place / 10) * 10;
    }

    private static bool IsAt(RouteEnd end, PortTarget port) => end is PortEnd p && p.Device == port.Device && p.Port == port.Port;

    /// <summary>Two connections are chosen. In one line they are joined by one pipe; otherwise nothing is laid and the user decides.</summary>
    /// <param name="join">False to leave also the straight pipe to the user.</param>
    private void Choose(PlanTarget from, PlanTarget to, bool join)
    {
        try
        {
            ConnectionLink link = PlanBuilder.Link(Plan, Library, from, to, Hose(from, to));
            if (join && link is { Straight: { } straight, Obstacle: null })
            {
                Change(straight.Plan, new PlanSelection(Route: straight.Route, Section: 0));
                return;
            }

            ConnectFrom = from;
            Link = link;
            Selection = new PlanSelection();
            Pieces = [];
            Changed?.Invoke();
        }
        catch (PlanException exception)
        {
            Refused?.Invoke(exception.Message);
        }
    }

    /// <summary>Beside the pool hoses are usual, in the room pipes.</summary>
    private HoseRun? Hose(PlanTarget from, PlanTarget to) => IsOutside(from) && IsOutside(to) ? new HoseRun() : null;

    private void Propose(PlanTarget from, PlanTarget to)
    {
        try
        {
            if (to is PipeTarget pipe && (Plan.FindRoute(pipe.Route) is not { } host || pipe.Section >= host.SectionCount))
            {
                throw new PlanException(L.T("The pipe for the branch has changed. Choose the place again."));
            }

            Proposal = new ConnectionProposal(from, to, PlanBuilder.Proposals(Plan, Library, from, to, Hose(from, to)), 0);
            Selection = new PlanSelection(Route: Proposal.Route.Id, Section: 0);
            Pieces = [];
            Refresh();
        }
        catch (PlanException exception)
        {
            if (ConnectFrom is null)
            {
                Refresh();
            }

            Refused?.Invoke(exception.Message);
        }
    }

    private bool IsOutside(PlanTarget target)
    {
        int? host = target switch
        {
            PipeTarget pipe => pipe.Route,
            OpenTarget open => open.Route,
            TeeTarget tee => tee.Route,
            _ => null
        };
        if (host is int id)
        {
            return Plan.FindRoute(id)!.Hose is not null;
        }

        var port = (PortTarget)target;
        Vec3 point = Plan.FindDevice(port.Device)!.PortPoint(port.Port);
        return Plan.IsOutside(Box3.Around(point, point));
    }

    private void Refresh()
    {
        // An undo step can remove what is selected.
        if (Selection.Device is int device && Plan.FindDevice(device) is null
            || Selection.Route is int id && Plan.FindRoute(id) is null)
        {
            Selection = new PlanSelection();
        }
        else if (Selection.Route is int run)
        {
            PipeRoute route = Plan.FindRoute(run)!;
            Selection = Selection with
            {
                Section = Math.Clamp(Selection.Section ?? 0, 0, route.SectionCount - 1),
                Part = Selection.Part < route.Parts.Count ? Selection.Part : null
            };
        }

        ConnectFrom = null;
        Link = null;
        Moving = null;
        Calculate();
        Pieces = Follow(Pieces);
        Changed?.Invoke();
    }

    /// <summary>The same pieces in the present model, also when they have moved.</summary>
    private IReadOnlyList<PlanPiece> Follow(IReadOnlyList<PlanPiece> pieces)
    {
        if (pieces.Count == 0)
        {
            return pieces;
        }

        HashSet<PlanPiece> existing = [.. Model.Pipes.Select(PlanPieces.Of), .. Model.Fittings.Select(PlanPieces.Of)];
        return [.. pieces.Select(old => existing.Contains(old) ? old : existing.Where(p => IsSame(p, old)).MinBy(p => (p.Place - old.Place).Length)).OfType<PlanPiece>().Distinct()];
    }

    /// <summary>True for a piece that is the chosen one with another length or at another place.</summary>
    private static bool IsSame(PlanPiece piece, PlanPiece old) =>
        piece.IsPipe == old.IsPipe && piece.Route == old.Route && piece.Section == old.Section && piece.InlinePart == old.InlinePart
        && (piece.IsPipe || piece.InlinePart is not null || piece.Article == old.Article);

    [MemberNotNull(nameof(Model), nameof(Check))]
    private void Calculate()
    {
        Model = PlanModel.Create(Plan, Library);
        Check = PlanCheck.Create(Plan, Model, Library, FlowSettings);
    }
}
