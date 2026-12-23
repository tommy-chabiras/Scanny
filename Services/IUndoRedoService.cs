namespace BetterScan.Services;

public sealed record UndoAction(
    string Description,
    Action Undo,
    Action Redo,
    string? CoalesceKey = null);

public interface IUndoRedoService
{
    bool CanUndo { get; }
    bool CanRedo { get; }
    string? UndoDescription { get; }
    string? RedoDescription { get; }
    bool IsExecuting { get; }
    event EventHandler? StateChanged;

    void Push(UndoAction action);
    string? Undo();
    string? Redo();
    void Clear();
}
