using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Editing;

/// <summary>An open project with its selection and undo history. Commands work on this.</summary>
public sealed class OrganizerDocument : IToolDocument
{
    public OrganizerDocument(OrganizerProject project, string path = "")
    {
        Project = project;
        Path = path;
        SelectedBins.Add(project.SelectedBin);
    }

    /// <summary>Replaced as a whole when a change is taken back, so do not hold on to bins across commands.</summary>
    public OrganizerProject Project { get; set; }
    public string Path { get; set; }
    public SnapshotHistory History { get; } = new();
    public HashSet<int> SelectedBins { get; } = new();
    public int SelectedPartitionIndex { get; set; } = -1;

    public string Title => string.IsNullOrWhiteSpace(Project.Name) ? "Untitled" : Project.Name;

    public Bin? SelectedBin => Project.Bins.Count == 0 ? null : Project.Bins[Math.Clamp(Project.SelectedBin, 0, Project.Bins.Count - 1)];

    public BinPartition? SelectedPartition =>
        SelectedBin is { } bin && SelectedPartitionIndex >= 0 && SelectedPartitionIndex < bin.Partitions.Count ? bin.Partitions[SelectedPartitionIndex] : null;

    public string Snapshot() => ProjectJson.Serialize(Project);

    /// <summary>Makes a drag one step that can be undone. One that changed nothing leaves undo and redo alone.</summary>
    public void RecordIfChanged(string before)
    {
        if (Snapshot() != before) History.Record(before);
    }

    /// <summary>Selects one bin and deselects the others.</summary>
    public void SelectOnly(int index)
    {
        Project.SelectedBin = index;
        SelectedBins.Clear();
        SelectedBins.Add(index);
    }

    /// <summary>Brings the project and selection into a consistent state after any change.</summary>
    public void Settle(bool alignPartitions = true)
    {
        Project.Normalize();
        if (alignPartitions)
        {
            PlacedPartitions.Trim(Project);
            PartitionAlignment.AlignToWalls(Project);
            DrawerFitter.Tighten(Project);
            PartitionJoins.RefitShaped(Project);
        }
        DrawerFitter.Unshape(Project);
        SelectedBins.RemoveWhere(i => i < 0 || i >= Project.Bins.Count);
        if (SelectedBins.Count == 0 && Project.Bins.Count > 0) SelectedBins.Add(Project.SelectedBin);
        SelectedPartitionIndex = Math.Min(SelectedPartitionIndex, (SelectedBin?.Partitions.Count ?? 0) - 1);
    }
}

/// <summary>Records every command for undo.</summary>
public sealed class UndoableEdit : ICommandBehavior<OrganizerDocument>
{
    public CommandResult Invoke(OrganizerDocument document, Func<CommandResult> next)
    {
        var before = document.Snapshot();
        var result = next();
        if (result.Outcome == CommandOutcome.Cancelled) return result;
        document.History.Record(before);
        return result;
    }
}
