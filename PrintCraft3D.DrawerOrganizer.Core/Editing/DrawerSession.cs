using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Features.Inserts;
using PrintCraft3D.Geometry;
using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Features.Export;
using PrintCraft3D.DrawerOrganizer.Features.MoveBins;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Features.Projects;
using PrintCraft3D.DrawerOrganizer.Features.ResizeBins;
using PrintCraft3D.DrawerOrganizer.Features.Shapes;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.DrawerOrganizer.Editing;

/// <summary>
/// The running drawer organizer: open documents, selection, undo, drags and files. A user interface sends commands here and
/// redraws on the events; it never changes a project itself.
/// </summary>
public sealed class DrawerSession
{
    readonly CommandDispatcher<OrganizerDocument> commands;
    readonly ProjectLibrary library;
    readonly BinResizers resizers;
    readonly IUserInteraction user;
    readonly List<OrganizerDocument> documents;

    public DrawerSession(CommandDispatcher<OrganizerDocument> commands, ProjectLibrary library, BinResizers resizers, IUserInteraction user)
    {
        (this.commands, this.library, this.resizers, this.user) = (commands, library, resizers, user);
        (documents, int active) = library.LoadStartup();
        Active = documents[active];
        PrepareStartup();
    }

    /// <summary>The active project, its selection, or the active document changed.</summary>
    public event Action? Changed;
    /// <summary>A drag moved on. The project is not settled yet, so only redraw what is being dragged.</summary>
    public event Action? GestureMoved;
    /// <summary>A different document became active. Raised after <see cref="Changed"/>.</summary>
    public event Action? ActiveDocumentChanged;
    /// <summary>A document was opened, closed or renamed.</summary>
    public event Action? DocumentsChanged;
    public event Action<string>? StatusChanged;

    public IReadOnlyList<OrganizerDocument> Documents => documents;
    public OrganizerDocument Active { get; private set; }
    /// <summary>The drag in progress, if any.</summary>
    public IGesture? Gesture { get; private set; }

    void PrepareStartup()
    {
        Active.Project.Normalize();
        ProjectLibrary.NameAfterFile(Active);
        // Projects from older versions can have clearances that were never applied.
        var insets = WallInsets.Of(Active.Project);
        bool IsOutside(Bin cell) => !LayoutRules.IsInside(Active.Project, insets, cell.Area, LayoutRules.SpacingTolerance);
        if (Active.Project.Bins.SelectMany(b => b.Leaves()).Any(IsOutside))
            Active.Project = SpacingFitter.FitClearances(Active.Project, insets) ?? Active.Project;
        Active.Settle();
        library.Autosave(Active);
    }

    // ---- Editing

    /// <summary>Runs the commands as one step that can be undone.</summary>
    /// <summary>The selected bin as something that a loose block goes into. Null without a bin.</summary>
    public InsertContainer? Container => Active.SelectedBin is not { } bin ? null : new("bin", () => (BinSize.ToEntered(Active.Project, bin.Width), BinSize.ToEntered(Active.Project, bin.Depth)),
        (width, depth) =>
        {
            var tried = new OrganizerDocument(ProjectJson.Restore(Active.Snapshot()));
            if (tried.SelectedBin is not { } own) return null;
            var (oldWidth, oldDepth) = (BinSize.ToEntered(tried.Project, own.Width), BinSize.ToEntered(tried.Project, own.Depth));
            if (Math.Abs(width - oldWidth) + Math.Abs(depth - oldDepth) > 1e-6 && commands.Dispatch(new SetBinBounds(width, depth), tried).Outcome != CommandOutcome.Applied) return null;
            return tried.SelectedBin is { } sized ? BinInserts.OutlineOf(sized, tried.Project) : null;
        },
        (design, size) =>
        {
            if (size is { } s) Execute(new SetBinBounds(s.Width, s.Depth), new SetInsert(design));
            else Execute(new SetInsert(design));
        }, " Bins beside it may move or make room.");

    public CommandResult Execute(params ICommand[] steps)
    {
        Abandon();
        var result = commands.Dispatch(steps.Length == 1 ? steps[0] : new Batch(steps), Active);
        Refresh();
        if (result.Message is not null) Report(result.Message);
        if (result.Alert is { } alert) user.Inform(alert.Title, alert.Text);
        return result;
    }

    public void Undo()
    {
        Abandon();
        Restore(Active.History.Undo(Active.Snapshot()));
    }

    public void Redo()
    {
        Abandon();
        Restore(Active.History.Redo(Active.Snapshot()));
    }

    void Restore(string? snapshot)
    {
        if (snapshot is null) return;
        Active.Project = ProjectJson.Restore(snapshot);
        Refresh();
    }

    /// <summary>Turns snapping on or off. This is a preference, so it cannot be undone.</summary>
    public void SetSnap(bool snap) => Active.Project.Snap = snap;

    void Refresh()
    {
        Active.Settle(alignPartitions: Gesture is null);
        Changed?.Invoke();
        library.Autosave(Active);
    }

    void Report(string message) => StatusChanged?.Invoke(message);

    // ---- Selection

    /// <summary>What is picked in the inserts of the bins.</summary>
    public PrintCraft3D.Geometry.InsidePick Inside { get; } = new();

    /// <param name="extend">Add the bin to the selection, or take it out if it is in it.</param>
    public void SelectBin(int index, bool extend = false)
    {
        if (index < 0 || index >= Active.Project.Bins.Count) return;
        var selected = Active.SelectedBins;
        if (!extend) Active.SelectOnly(index);
        else if (!selected.Add(index) && selected.Count > 1) selected.Remove(index);
        Active.Project.SelectedBin = index;
        Refresh();
        Report(selected.Count > 1
            ? $"{selected.Count} bins selected. Choose Merge selected bins."
            : $"Selected {Active.SelectedBin?.Name}. Drag an edge or corner to resize it, or the bin itself in the top view to move it. Hold Ctrl while dragging to turn off snapping, or press Esc to cancel.");
    }

    /// <summary>Selects a partition of the selected bin, or none for -1.</summary>
    public void SelectPartition(int index)
    {
        Active.SelectedPartitionIndex = index;
        Refresh();
    }

    // ---- Drags

    /// <param name="edges">One edge, or the two that meet in a corner.</param>
    public BinResizeGesture BeginResize(int index, params BinEdge[] edges)
    {
        SelectBin(index);
        var gesture = new BinResizeGesture(Active, resizers, index, edges);
        Gesture = gesture;
        if (gesture.DividerSegments().Any()) Report("The red dotted line marks the shared divider that moves along. Ctrl turns off snapping, Esc cancels.");
        return gesture;
    }

    /// <param name="x">Where the bin was grabbed, in drawer coordinates.</param>
    /// <param name="y">Where the bin was grabbed, in drawer coordinates.</param>
    public BinMoveGesture BeginMove(int index, double x, double y)
    {
        SelectBin(index);
        var bin = Active.Project.Bins[index];
        var gesture = new BinMoveGesture(Active, index, x - bin.X, y - bin.Y);
        Gesture = gesture;
        return gesture;
    }

    public PartitionDragGesture BeginPartitionDrag(int bin, int partition, PartitionGrip grip)
    {
        Active.SelectOnly(bin);
        Active.SelectedPartitionIndex = partition;
        var gesture = new PartitionDragGesture(Active, grip);
        Gesture = gesture;
        Refresh();
        return gesture;
    }

    /// <param name="ofDrawer">Drag a point of the drawer's custom outline instead of the selected bin's.</param>
    /// <param name="insert">Add a point after the given one and drag that.</param>
    public OutlinePointGesture BeginPointDrag(bool ofDrawer, int point, bool insert)
    {
        var gesture = new OutlinePointGesture(Active, ofDrawer, point, insert);
        Gesture = gesture;
        Report("Drag the point to reshape the outline. Right-click a point to remove it.");
        return gesture;
    }

    /// <param name="x">The pointer in drawer coordinates.</param>
    /// <param name="y">The pointer in drawer coordinates.</param>
    public void ContinuePointDrag(double x, double y)
    {
        (Gesture as OutlinePointGesture)?.MoveTo(x, y);
        GestureMoved?.Invoke();
    }

    /// <param name="dx">How far the pointer is from where the drag began.</param>
    /// <param name="dy">How far the pointer is from where the drag began.</param>
    /// <param name="snapReach">Distance at which edges line up with others, or 0 for none.</param>
    public void ContinueResize(double dx, double dy, double snapReach = 0)
    {
        if (Gesture is BinResizeGesture resize && resize.MoveTo(dx, dy, Active.Project.Snap ? snapReach : 0) is { } reason) Report(reason);
        GestureMoved?.Invoke();
    }

    /// <param name="x">The pointer in drawer coordinates.</param>
    /// <param name="y">The pointer in drawer coordinates.</param>
    /// <param name="snapReach">Distance at which edges line up with others, or 0 for none.</param>
    public void ContinueMove(double x, double y, double snapReach = DropPlanner.DefaultReach)
    {
        if (Gesture is not BinMoveGesture move) return;
        if (!move.IsMoving) Report("Green shows where the bin will land; blue outlines show bins that make room. Ctrl turns off snapping, Esc cancels.");
        move.MoveTo(x, y, Active.Project.Snap ? snapReach : 0);
        GestureMoved?.Invoke();
    }

    /// <summary>Plans the drop for the last position of the pointer, if that was put off. For calling when there is time.</summary>
    public void CatchUpMove()
    {
        if (Gesture is BinMoveGesture move && move.CatchUp()) GestureMoved?.Invoke();
    }

    /// <param name="dx">How far the pointer moved since the last call.</param>
    /// <param name="dy">How far the pointer moved since the last call.</param>
    /// <param name="joinReach">Distance at which ends join walls and other partitions.</param>
    public void ContinuePartitionDrag(double dx, double dy, double joinReach)
    {
        (Gesture as PartitionDragGesture)?.MoveBy(dx, dy, joinReach);
        GestureMoved?.Invoke();
    }

    public void CompleteGesture()
    {
        if (Gesture is not { } gesture) return;
        var message = gesture.Complete();
        Gesture = null;
        Refresh();
        if (message is not null) Report(message);
    }

    /// <summary>Ends the drag as if it never began.</summary>
    public void CancelGesture()
    {
        if (Gesture is null) return;
        Abandon();
        Refresh();
        Report("Drag cancelled.");
    }

    void Abandon()
    {
        Gesture?.Cancel();
        Gesture = null;
    }

    // ---- Documents

    public void Activate(OrganizerDocument document)
    {
        if (document == Active) return;
        Abandon();
        Active = document;
        Refresh();
        ActiveDocumentChanged?.Invoke();
    }

    public void New()
    {
        Add(library.CreateUntitled(documents));
        Report("New project tab created.");
    }

    /// <summary>Opens the files, and shows the last one. Files that are open already are not opened twice.</summary>
    public void Open(IReadOnlyCollection<string> paths)
    {
        if (paths.Count == 0) return;
        OrganizerDocument? last = null;
        foreach (var path in paths.Select(Path.GetFullPath))
        {
            last = documents.FirstOrDefault(d => d.Path.Length > 0 && string.Equals(Path.GetFullPath(d.Path), path, StringComparison.OrdinalIgnoreCase));
            if (last is null) Add(last = library.Open(path));
        }
        Activate(last!);
        library.Remember(last!);
        Report($"Opened {paths.Count} project file(s) in tabs.");
    }

    void Add(OrganizerDocument document)
    {
        documents.Add(document);
        DocumentsChanged?.Invoke();
        Activate(document);
    }

    public void Save(OrganizerDocument document)
    {
        library.Save(document);
        Report("Project saved.");
    }

    public void SaveAs(OrganizerDocument document, string path)
    {
        document.Path = path;
        document.Project.Name = Path.GetFileNameWithoutExtension(path);
        library.Save(document);
        DocumentsChanged?.Invoke();
        Refresh();
        Report("PrintCraft-3D project saved.");
    }

    /// <summary>Closes a document after asking. A new one takes the place of the last.</summary>
    public void Close(OrganizerDocument document)
    {
        int index = documents.IndexOf(document);
        if (index < 0 || !user.Confirm("Close project tab", $"Close {document.Title}? Any changes not saved to a project file will be lost.")) return;
        documents.RemoveAt(index);
        if (documents.Count == 0) New();
        else
        {
            DocumentsChanged?.Invoke();
            if (document == Active) Activate(documents[Math.Clamp(index, 0, documents.Count - 1)]);
        }
    }

    /// <summary>Keeps all open work for the next start.</summary>
    public void SaveWorkspace()
    {
        library.Autosave(Active);
        library.SaveWorkspace(documents, documents.IndexOf(Active));
    }

    // ---- Export

    /// <summary>Writes the active project to a file. An existing file is only replaced once the export succeeded.</summary>
    public void Export(IProjectExporter exporter, string path)
    {
        try
        {
            using var content = new MemoryStream();
            exporter.Write(content, Active.Project);
            File.WriteAllBytes(path, content.ToArray());
            Report(exporter.Format.Done);
        }
        catch (Exception ex)
        {
            Report("The export failed.");
            user.Inform("Export failed", $"Could not save {Path.GetFileName(path)}.\n\n{ex.Message}", isError: true);
        }
    }
}
