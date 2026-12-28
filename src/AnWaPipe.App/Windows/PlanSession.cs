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

    /// <summary>True when both connections lie in one line, so that one pipe without a fitting joins them.</summary>
    public bool IsStraight { get; init; }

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

    /// <summary>The pipe run that waits for the decision of the user.</summary>
    public ConnectionProposal? Proposal { get; private set; }

    /// <summary>Single pieces that are chosen in the parts list; all views highlight them.</summary>
    public IReadOnlyList<PlanPiece> Pieces { get; private set; } = [];

    public PlanModel Model { get; private set; }

    public PlanCheck Check { get; private set; }

    public PlanSelection Selection { get; private set; } = new();

    /// <summary>The first end of a pipe run while the user chooses the second one.</summary>
    public PlanTarget? ConnectFrom { get; private set; }

    /// <summary>The fitting that was attached just now, while the user chooses the part behind it.</summary>
    public PlanPiece? LastAttached { get; private set; }

    /// <summary>The plan or the selection has changed.</summary>
    public event Action? Changed;

    /// <summary>Another plan was opened.</summary>
    public event Action? Opened;

    /// <summary>A change was not possible; the text is for the user.</summary>
    public event Action<string>? Refused;

    public void Open(RoomPlan plan, string? file)
    {
        History = new PlanHistory(plan, file);
        Proposal = null;
        Pieces = [];
        Selection = new PlanSelection();
        ConnectFrom = null;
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
            Connect(proposal.From, proposal.To);
        }
    }

    public void CancelConnection()
    {
        if (ConnectFrom is not null)
        {
            ConnectFrom = null;
            Changed?.Invoke();
        }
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
                Connect(from, target);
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

    private void Connect(PlanTarget from, PlanTarget to)
    {
        try
        {
            if (to is PipeTarget pipe && (Plan.FindRoute(pipe.Route) is not { } host || pipe.Section >= host.SectionCount))
            {
                throw new PlanException(L.T("The pipe for the branch has changed. Choose the place again."));
            }

            // Beside the pool hoses are usual, in the room pipes.
            Proposal = new ConnectionProposal(from, to, PlanBuilder.Proposals(Plan, Library, from, to, IsOutside(from) && IsOutside(to) ? new HoseRun() : null), 0)
            {
                IsStraight = PlanBuilder.AreInLine(Plan, Library, from, to)
            };
            Selection = new PlanSelection(Route: Proposal.Route.Id, Section: 0);
            Pieces = [];
            if ((from is OpenTarget or TeeTarget || to is OpenTarget or TeeTarget) && Proposal.IsStraight)
            {
                // In one line there is nothing to choose: the pipe takes the length that fits.
                AcceptProposal();
                return;
            }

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
        Calculate();
        if (Pieces.Count > 0)
        {
            HashSet<PlanPiece> existing = [.. Model.Pipes.Select(PlanPieces.Of), .. Model.Fittings.Select(PlanPieces.Of)];
            Pieces = Pieces is [var single] && !existing.Contains(single)
                ? [.. existing.Where(p => IsSame(p, single)).Take(1)]
                : [.. Pieces.Where(existing.Contains)];
        }

        Changed?.Invoke();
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
