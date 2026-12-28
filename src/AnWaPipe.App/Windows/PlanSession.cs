using System.Diagnostics.CodeAnalysis;

using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Windows;

/// <summary>What is selected in the plan; nothing selected stands for the room.</summary>
/// <param name="Part">Index in the parts of the pipe run.</param>
public sealed record PlanSelection(int? Device = null, int? Route = null, int? Section = null, int? Part = null);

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

    public RoomPlan Plan => History.Current;

    public PlanModel Model { get; private set; }

    public PlanCheck Check { get; private set; }

    public PlanSelection Selection { get; private set; } = new();

    /// <summary>The first end of a pipe run while the user chooses the second one.</summary>
    public PlanTarget? ConnectFrom { get; private set; }

    /// <summary>The plan or the selection has changed.</summary>
    public event Action? Changed;

    /// <summary>Another plan was opened.</summary>
    public event Action? Opened;

    /// <summary>A change was not possible; the text is for the user.</summary>
    public event Action<string>? Refused;

    public void Open(RoomPlan plan, string? file)
    {
        History = new PlanHistory(plan, file);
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
        History.Change(plan);
        Selection = selection ?? Selection;
        Refresh();
    }

    public void Undo()
    {
        History.Undo();
        Refresh();
    }

    public void Redo()
    {
        History.Redo();
        Refresh();
    }

    /// <summary>Takes over a plan that another program has written to the open file, as one step that can be undone.</summary>
    public void Reload(RoomPlan plan)
    {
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
        if (selection != Selection)
        {
            Selection = selection;
            Changed?.Invoke();
        }
    }

    public void StartConnection(PlanTarget from)
    {
        ConnectFrom = from;
        Changed?.Invoke();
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
        PlanTarget? target = picked switch
        {
            PortTarget port => port,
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
            // Beside the pool hoses are usual, in the room pipes.
            RoomPlan plan = PlanEditor.Connect(Plan, from, to, IsOutside(from) && IsOutside(to) ? new HoseRun() : null);
            ConnectFrom = null;
            Change(plan, new PlanSelection(Route: plan.Routes[^1].Id, Section: 0));
        }
        catch (PlanException exception)
        {
            Refused?.Invoke(exception.Message);
        }
    }

    private bool IsOutside(PlanTarget target)
    {
        if (target is PipeTarget pipe)
        {
            return Plan.FindRoute(pipe.Route)!.Hose is not null;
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
        Changed?.Invoke();
    }

    [MemberNotNull(nameof(Model), nameof(Check))]
    private void Calculate()
    {
        Model = PlanModel.Create(Plan, Library);
        Check = PlanCheck.Create(Plan, Model, Library, FlowSettings);
    }
}
