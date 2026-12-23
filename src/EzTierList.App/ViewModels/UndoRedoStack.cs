namespace EzTierList.App.ViewModels;

public sealed class UndoRedoStack<T>
{
    private readonly int _maxDepth;
    private readonly LinkedList<T> _undo = new();
    private readonly Stack<T> _redo = new();

    public UndoRedoStack(int maxDepth = 50)
    {
        _maxDepth = Math.Max(1, maxDepth);
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Push(T snapshot)
    {
        _undo.AddLast(snapshot);
        while (_undo.Count > _maxDepth)
        {
            _undo.RemoveFirst();
        }

        _redo.Clear();
    }

    public T? Undo(T currentSnapshot)
    {
        if (_undo.Count == 0)
        {
            return default;
        }

        var previous = _undo.Last!.Value;
        _undo.RemoveLast();
        _redo.Push(currentSnapshot);
        return previous;
    }

    public T? Redo(T currentSnapshot)
    {
        if (_redo.Count == 0)
        {
            return default;
        }

        var next = _redo.Pop();
        _undo.AddLast(currentSnapshot);
        return next;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }
}
