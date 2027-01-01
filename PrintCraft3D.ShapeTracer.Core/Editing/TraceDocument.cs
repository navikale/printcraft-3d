using PrintCraft3D.Commands;

namespace PrintCraft3D.ShapeTracer.Editing;

/// <summary>An open project with its photos, selection and undo history. Commands work on this.</summary>
public sealed class TraceDocument : IToolDocument
{
    /// <summary>Photos are kept beside the project, so undoing a change does not copy them.</summary>
    readonly Dictionary<string, TracePhoto> photos = new();

    public TraceDocument(TraceProject project, TracePhoto? photo = null, string path = "", bool isChanged = false)
    {
        (Project, Path, IsChanged) = (ProjectLimits.Apply(project), path, isChanged);
        if (photo is not null) photos[photo.Id] = photo;
    }

    public TraceProject Project { get; set; }
    public string Title => Project.Name;
    /// <summary>Empty until the project is saved to a file.</summary>
    public string Path { get; set; }
    /// <summary>True if there are changes that are not in the file.</summary>
    public bool IsChanged { get; set; }
    public int Selected { get; set; }
    public SnapshotHistory History { get; } = new();

    public TracePhoto? Photo => photos.GetValueOrDefault(Project.Photo);
    public TracedItem? SelectedItem => Selected >= 0 && Selected < Project.Items.Count ? Project.Items[Selected] : null;
    public string Snapshot() => TraceJson.Serialize(Project);

    public void Use(TracePhoto photo)
    {
        photos[photo.Id] = photo;
        Project = Project with { Photo = photo.Id };
    }

    public void Settle()
    {
        Project = ProjectLimits.Apply(Project);
        Selected = Math.Clamp(Selected, 0, Math.Max(0, Project.Items.Count - 1));
    }
}

/// <summary>Records every command for undo and keeps the values within their limits.</summary>
public sealed class UndoableEdit : ICommandBehavior<TraceDocument>
{
    public CommandResult Invoke(TraceDocument document, Func<CommandResult> next)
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
