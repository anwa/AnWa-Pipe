namespace AnWaPipe.Core.Rooms;

/// <summary>The open plan with its undo steps, its file and whether it has unsaved changes.</summary>
public sealed class PlanHistory
{
    private const int MaximumSteps = 200;

    private readonly List<RoomPlan> _undo = [];
    private readonly Stack<RoomPlan> _redo = [];
    private RoomPlan _saved;

    public PlanHistory(RoomPlan plan, string? file = null)
    {
        Current = _saved = plan;
        File = file;
    }

    public RoomPlan Current { get; private set; }

    public string? File { get; private set; }

    /// <summary>The plan as it is in the file.</summary>
    public RoomPlan SavedPlan => _saved;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public bool IsChanged => !ReferenceEquals(Current, _saved);

    public void Change(RoomPlan plan)
    {
        if (ReferenceEquals(plan, Current))
        {
            return;
        }

        _undo.Add(Current);
        if (_undo.Count > MaximumSteps)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
        Current = plan;
    }

    public void Undo()
    {
        if (CanUndo)
        {
            _redo.Push(Current);
            Current = _undo[^1];
            _undo.RemoveAt(_undo.Count - 1);
        }
    }

    public void Redo()
    {
        if (_redo.TryPop(out RoomPlan? plan))
        {
            _undo.Add(Current);
            Current = plan;
        }
    }

    public void Saved(string file)
    {
        _saved = Current;
        File = file;
    }
}
