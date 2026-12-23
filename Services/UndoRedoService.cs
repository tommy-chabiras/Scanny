namespace BetterScan.Services;

public sealed class UndoRedoService : IUndoRedoService
{
    private const int MaxUndoDepth = 100;
    private const long CoalesceWindowMs = 1000;

    private readonly record struct StackEntry(UndoAction Action, long TimestampMs);

    private readonly List<StackEntry> _undoStack = new();
    private readonly Stack<UndoAction> _redoStack = new();

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public string? UndoDescription => _undoStack.Count > 0 ? _undoStack[^1].Action.Description : null;
    public string? RedoDescription => _redoStack.Count > 0 ? _redoStack.Peek().Description : null;
    public bool IsExecuting { get; private set; }

    public event EventHandler? StateChanged;

    public void Push(UndoAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (IsExecuting) return;

        _redoStack.Clear();

        var now = Environment.TickCount64;
        if (!string.IsNullOrEmpty(action.CoalesceKey) && _undoStack.Count > 0)
        {
            var top = _undoStack[^1];
            if (string.Equals(top.Action.CoalesceKey, action.CoalesceKey, StringComparison.Ordinal) &&
                now - top.TimestampMs <= CoalesceWindowMs)
            {
                var merged = new UndoAction(action.Description, top.Action.Undo, action.Redo, action.CoalesceKey);
                _undoStack[^1] = new StackEntry(merged, now);
                StateChanged?.Invoke(this, EventArgs.Empty);
                return;
            }
        }

        _undoStack.Add(new StackEntry(action, now));
        if (_undoStack.Count > MaxUndoDepth)
        {
            _undoStack.RemoveAt(0);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public string? Undo()
    {
        if (IsExecuting || _undoStack.Count == 0) return null;

        var entry = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);

        IsExecuting = true;
        try
        {
            entry.Action.Undo();
            _redoStack.Push(entry.Action);
        }
        finally
        {
            IsExecuting = false;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        return entry.Action.Description;
    }

    public string? Redo()
    {
        if (IsExecuting || _redoStack.Count == 0) return null;

        var action = _redoStack.Pop();

        IsExecuting = true;
        try
        {
            action.Redo();
            _undoStack.Add(new StackEntry(action, Environment.TickCount64));
            if (_undoStack.Count > MaxUndoDepth)
            {
                _undoStack.RemoveAt(0);
            }
        }
        finally
        {
            IsExecuting = false;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        return action.Description;
    }

    public void Clear()
    {
        if (_undoStack.Count == 0 && _redoStack.Count == 0) return;

        _undoStack.Clear();
        _redoStack.Clear();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
