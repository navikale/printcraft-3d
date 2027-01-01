namespace PrintCraft3D.Commands;

/// <summary>Undo and redo over serialized document states.</summary>
public sealed class SnapshotHistory
{
    readonly Stack<string> undo = new(), redo = new();

    /// <summary>Remembers the state before a change.</summary>
    public void Record(string before)
    {
        undo.Push(before);
        redo.Clear();
    }

    /// <summary>Forgets the last recorded state if it equals <paramref name="current"/>, because nothing changed after all.</summary>
    public void DiscardIfUnchanged(string current)
    {
        if (undo.TryPeek(out var last) && last == current) undo.Pop();
    }

    public string? Undo(string current) => Step(undo, redo, current);
    public string? Redo(string current) => Step(redo, undo, current);

    static string? Step(Stack<string> from, Stack<string> to, string current)
    {
        if (!from.TryPop(out var state)) return null;
        to.Push(current);
        return state;
    }
}
