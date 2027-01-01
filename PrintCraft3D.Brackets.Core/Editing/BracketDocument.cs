using PrintCraft3D.Commands;

namespace PrintCraft3D.Brackets.Editing;

/// <summary>An open project with its selection and undo history. Commands work on this.</summary>
public sealed class BracketDocument : IToolDocument
{
    public BracketDocument(BracketProject project, string path = "", bool isChanged = false) => (Project, Path, IsChanged) = (ProjectLimits.Apply(project), path, isChanged);

    public BracketProject Project { get; set; }
    public string Title => Project.Name;
    /// <summary>Empty until the project is saved to a file.</summary>
    public string Path { get; set; }
    /// <summary>True if there are changes that are not in the file.</summary>
    public bool IsChanged { get; set; }
    public int Selected { get; set; }
    public SnapshotHistory History { get; } = new();

    public Bracket SelectedBracket => Project.Brackets[Selected];
    public string Snapshot() => BracketJson.Serialize(Project);

    public void Settle()
    {
        Project = ProjectLimits.Apply(Project);
        Selected = Math.Clamp(Selected, 0, Project.Brackets.Count - 1);
    }
}

/// <summary>Records every command for undo and keeps the values within their limits.</summary>
public sealed class UndoableEdit : ICommandBehavior<BracketDocument>
{
    public CommandResult Invoke(BracketDocument document, Func<CommandResult> next)
    {
        var before = document.Snapshot();
        var result = next();
        document.Settle();
        if (result.Outcome == CommandOutcome.Cancelled || document.Snapshot() == before) return result;
        document.History.Record(before);
        document.IsChanged = true;
        return result;
    }
}
