using System.Text.Json;
using PrintCraft3D.Commands;
using PrintCraft3D.Interaction;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Features;
using PrintCraft3D.ShapeTracer.Geometry;
using PrintCraft3D.ShapeTracer.Imaging;

namespace PrintCraft3D.ShapeTracer.Editing;

/// <summary>
/// The running tool: open projects, selection, undo and files. A user interface sends commands here and redraws on the
/// events; it never changes a project itself.
/// </summary>
public sealed class TraceSession
{
    public const string ProjectExtension = "sctrace";

    readonly CommandDispatcher<TraceDocument> commands;
    readonly ITraceStore store;
    readonly IUserInteraction user;
    readonly List<TraceDocument> documents = new();

    public TraceSession(CommandDispatcher<TraceDocument> commands, ITraceStore store, IUserInteraction user, TraceModelBuilder models, TraceStudio studio, InsetLibrary library)
    {
        (this.commands, this.store, this.user, Models, Studio, Library) = (commands, store, user, models, studio, library);
        var saved = store.Recover();
        documents.AddRange(saved?.Documents ?? new[] { NewDocument() });
        Document = documents[saved?.Active ?? 0];
    }

    public IReadOnlyList<TraceDocument> Documents => documents;
    /// <summary>The project that is shown and edited.</summary>
    public TraceDocument Document { get; private set; }
    public TraceProject Project => Document.Project;
    public TraceModelBuilder Models { get; }
    public TraceStudio Studio { get; }
    /// <summary>Where the insert settings of the other tools find finished insets.</summary>
    public InsetLibrary Library { get; }

    /// <summary>The project or the selection changed.</summary>
    public event Action? Changed;
    /// <summary>Another project is shown. Raised after <see cref="Changed"/>.</summary>
    public event Action? DocumentChanged;
    /// <summary>A project was opened or closed.</summary>
    public event Action? DocumentsChanged;
    public event Action<string>? StatusChanged;

    TraceDocument NewDocument()
    {
        const string stem = "Traced tools";
        string name = stem;
        for (int i = 2; documents.Any(d => string.Equals(d.Title, name, StringComparison.OrdinalIgnoreCase)); i++) name = $"{stem} {i}";
        return new(new TraceProject { Name = name });
    }

    public CommandResult Execute(ICommand command)
    {
        var (before, state) = (Project, Document.Snapshot());
        var result = commands.Dispatch(command, Document);
        if (result.Outcome != CommandOutcome.Cancelled)
        {
            bool isPlacing = IsPlacing(command, before);
            if (isPlacing && Document.Snapshot() != state)
            {
                Document.Project = FilledAreas.Joined(Project, Models.Camera(Project, Document.Photo));
                Document.Settle();
                // The material stays there, whatever is below.
                if (Document.SelectedItem is { IsFilled: true }) isPlacing = false;
            }
            var kept = isPlacing || command is ChangeBlock or ResizeBin or ArrangeItems ? SettleBin(before, state, isPlacing, command is ChangeBlock or ResizeBin) : null;
            if (kept is not null) result = kept;
            if (kept?.Outcome != CommandOutcome.Cancelled && isPlacing && SettleOverlaps(before, state, isAgain: command is Separate) is { } settled) result = settled;
        }
        Refresh();
        // An empty text takes away the message of an earlier command.
        StatusChanged?.Invoke(result.Message ?? "");
        return result;
    }

    /// <summary>Whether the selected thing came to another place, or takes another space there.</summary>
    bool IsPlacing(ICommand command, TraceProject before)
    {
        if (command is AddPocket or AddWalls or AddShape or DuplicateItem or Separate or PullEdge or EditOutline or EvenEdges or FillEdge or TraceAgain or Straighten or DrawStraightLine or DeleteStraightLine) return true;
        if (command is not ChangeItem || Document.SelectedItem is not { } now || before.Items.FirstOrDefault(i => i.Id == now.Id) is not { } then) return false;
        return (now.X, now.Y, now.Turn, now.IsMirrored, now.IsUsed, now.Use) != (then.X, then.Y, then.Turn, then.IsMirrored, then.IsUsed, then.Use) || now.IsDrawn && !now.Edge.SequenceEqual(then.Edge);
    }

    /// <summary>Asks what to do with cutouts that have come to reach beyond a bin whose size was set.</summary>
    /// <param name="isPlacing">Only the selected cutout has changed.</param>
    /// <param name="isResizing">The bin has changed, and cutouts can make way for that by themselves.</param>
    CommandResult? SettleBin(TraceProject before, string state, bool isPlacing, bool isResizing)
    {
        if (!Bin.IsSet(Project.Block)) return null;
        var camera = Models.Camera(Project, Document.Photo);
        var beyond = Bin.Beyond(Project, camera).Where(i => !Project.Items[i].IsTrimmed && (!isPlacing || Together.Unit(Project, Document.Selected).Contains(i))).ToList();
        if (beyond.Count == 0) return null;
        // What was beyond already is not brought up again when something else changes.
        if (!isPlacing && (before.Block.Width, before.Block.Depth) == (Project.Block.Width, Project.Block.Depth) && before.Items.SequenceEqual(Project.Items))
        {
            var known = Bin.Beyond(before, camera).ToHashSet();
            if (beyond.All(known.Contains)) return null;
        }
        string names = string.Join(", ", beyond.Select(i => Project.Items[i].Name)), them = beyond.Count == 1 ? "it" : "them";
        var moved = Bin.MovedInside(Project, camera, beyond);
        if (isResizing && moved is not null && beyond.All(i => Together.Overlapped(moved, camera, i) is null))
        {
            bool isKept = Document.Snapshot() == state;
            Document.Project = moved;
            Document.Settle();
            if (isKept && Document.Snapshot() != state)
            {
                Document.History.Record(state);
                Document.IsChanged = true;
            }
            return CommandResult.Applied($"{names} moved along with the edge of the bin.");
        }
        var ways = new List<(TraceProject Project, Choice Choice, string Done)>();
        if (Bin.Enlarged(Project, camera) is { } larger)
        {
            string size = string.Join(" and ", new[] { ("wide", Project.Block.Width, larger.Block.Width), ("deep", Project.Block.Depth, larger.Block.Depth) }.Where(q => q.Item2 != q.Item3).Select(q => $"{q.Item3:0.##} mm {q.Item1} instead of {q.Item2:0.##} mm"));
            ways.Add((larger, new("Make the bin larger", $"It gets {size}. All cutouts stay as they are."), "The bin is larger now."));
        }
        var trimmed = Project with { Items = Project.Items.Select((t, i) => beyond.Contains(i) ? t with { IsTrimmed = true } : t).ToArray() };
        if (beyond.All(i => Together.LeavesSomething(trimmed, camera, i)))
            ways.Add((trimmed, new($"Trim {names}", $"Ends {them} where the bin ends, with a wall of {Bin.Wall(Project.Block):0.##} mm.{(beyond.Any(i => !Project.Items[i].IsDrawn) ? " The tool itself may not fit any more." : "")}"), $"{names} {(beyond.Count == 1 ? "ends" : "end")} where the bin ends."));
        if (moved is { } inside) ways.Add((inside, new($"Move {them} into the bin", "Just as far as needed."), $"{names} moved into the bin."));
        int picked = user.Choose("There is no room in the bin", $"{names} {(beyond.Count == 1 ? "reaches" : "reach")} beyond the bin of {Side(Project.Block.Width)} × {Side(Project.Block.Depth)} mm. What should happen?", ways.Select(w => w.Choice).ToList());
        bool isRecorded = Document.Snapshot() != state;
        if (picked < 0 || picked >= ways.Count) return Abandon(state, isRecorded);
        Document.Project = ways[picked].Project;
        Document.Settle();
        if (!isRecorded && Document.Snapshot() != state)
        {
            Document.History.Record(state);
            Document.IsChanged = true;
        }
        return CommandResult.Applied(ways[picked].Done);

        static string Side(double length) => length > 0 ? $"{length:0.##}" : "any";
    }

    CommandResult Abandon(string state, bool isRecorded)
    {
        if (isRecorded) Document.History.Undo(Document.Snapshot());
        Document.Project = TraceJson.Deserialize(state);
        Document.Settle();
        return CommandResult.Cancelled("Everything is as it was before.");
    }

    /// <summary>
    /// Asks what to do where the selected cutout has come to lie over others. The answers belong to the same step for undo as the change
    /// itself, and are kept, so the walls follow when the cutouts are moved again.
    /// </summary>
    /// <param name="state">What to go back to if the question is abandoned.</param>
    /// <param name="isAgain">Also asks about overlaps that were there before.</param>
    CommandResult? SettleOverlaps(TraceProject before, string state, bool isAgain)
    {
        if (Document.SelectedItem is null) return null;
        var camera = Models.Camera(Project, Document.Photo);
        bool isRecorded = Document.Snapshot() != state;
        CommandResult? result = isAgain ? CommandResult.Applied("It does not overlap another cutout.") : null;
        IReadOnlyList<TracedPart>? earlier = null;
        while (Together.Overlapped(Project, camera, Document.Selected, isAgain ? null : WasThere) is { } other)
        {
            string own = Names(Document.Selected), its = Names(other), wall = $"{Project.Block.Wall:0.##} mm";
            var ways = new List<(OverlapChoice Way, TraceProject Project, Choice Choice)>();
            void Offer(OverlapChoice way, int cut, string name, string description)
            {
                var settled = Together.Settled(Project, Document.Selected, other, way);
                if (way != OverlapChoice.Merge && !Together.LeavesSomething(settled, camera, cut)) return;
                bool isTool = way != OverlapChoice.Merge && Together.Unit(Project, cut).Any(i => !Project.Items[i].IsDrawn);
                ways.Add((way, settled, new(name, description + (isTool ? " The tool itself may not fit any more." : ""))));
            }
            Offer(OverlapChoice.Merge, -1, "Merge both into one cutout", "Both keep their depth, and move together from now on.");
            Offer(OverlapChoice.CutBackThis, Document.Selected, $"Cut back {own}", $"{its} stays whole, with a wall of {wall} between them.");
            Offer(OverlapChoice.CutBackOther, other, $"Cut back {its}", $"{own} stays whole, with a wall of {wall} between them.");
            int picked = user.Choose("Cutouts overlap", $"{own} overlaps {its}. What should happen there?", ways.Select(w => w.Choice).ToList());
            if (picked < 0 || picked >= ways.Count)
                return Abandon(state, isRecorded);
            Document.Project = ways[picked].Project;
            Document.Settle();
            result = CommandResult.Applied(ways[picked].Way switch { OverlapChoice.Merge => $"{own} and {its} are one cutout now.", OverlapChoice.CutBackThis => $"{own} is cut back.", _ => $"{its} is cut back." });
        }
        if (!isRecorded && Document.Snapshot() != state)
        {
            Document.History.Record(state);
            Document.IsChanged = true;
        }
        return result;

        string Names(int index) => Together.Names(Project, index);

        // Overlaps that were left alone before are not brought up with every move.
        bool WasThere(int a, int b)
        {
            earlier ??= TraceModelBuilder.Whole(before, camera);
            return earlier.FirstOrDefault(p => p.Item.Id == a)?.Placed is { } first && earlier.FirstOrDefault(p => p.Item.Id == b)?.Placed is { } second && TraceModelBuilder.Overlap(first, second);
        }
    }

    /// <summary>Makes the selected cutout and a neighbor one tool, after asking which one and what happens to the wall between them.</summary>
    /// <param name="other">Null to ask.</param>
    public void Merge(int? other = null)
    {
        const int most = 5;
        if (Document.SelectedItem is not { } item) return;
        if (item.IsFilled)
        {
            StatusChanged?.Invoke("A filled area belongs to the cutout that it lies over.");
            return;
        }
        var neighbors = MergeFeature.Neighbors(Project, Models.Camera(Project, Document.Photo), Document.Selected);
        string Names(int index) => Together.Names(Project, index);
        string Wall((int Index, double Wall) n) => n.Wall <= 0 ? "They touch or overlap." : $"The wall between them is {n.Wall:0.#} mm.";
        if (neighbors.Count == 0)
        {
            StatusChanged?.Invoke("There is no other cutout to merge with.");
            return;
        }
        int which = other is { } wanted ? neighbors.ToList().FindIndex(n => Together.Unit(Project, n.Index).Contains(wanted)) : neighbors.Count == 1 ? 0 : user.Choose("Merge with a neighbor", $"Which one shall be one tool with {item.Name}?", neighbors.Take(most).Select(n => new Choice(Names(n.Index), Wall(n))).ToList());
        if (which < 0 || which >= neighbors.Count) return;
        var (index, wall) = neighbors[which];
        bool opens = false;
        if (wall is > 0 and <= MergeFeature.MostWall)
        {
            int picked = user.Choose("Merge both into one tool", $"{Names(Document.Selected)} and {Names(index)} move together from now on, and stay on one piece when the box is cut. What happens to the wall of {wall:0.#} mm between them?",
                new[] { new Choice("Open the wall", "Both become one cutout. The opening is as deep as the shallower of them."), new Choice("Keep the wall", "Each keeps its own cutout.") });
            if (picked < 0) return;
            opens = picked == 0;
        }
        Execute(new MergeItems(index, opens));
    }

    /// <summary>Adds a finished shape from the library or a file to the cutouts.</summary>
    public void AddFrom(string path) { if (Load(path) is { } inset) Execute(new AddShape(inset)); }

    /// <summary>Reads a finished shape. Null if that fails, which the user is told.</summary>
    public TracedInset? Load(string path)
    {
        try { return InsetLibrary.Read(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { user.Inform("Could not load the shape", $"{Path.GetFileName(path)}: {ex.Message}", isError: true); }
        return null;
    }

    public void Undo() => Restore(Document.History.Undo(Document.Snapshot()));
    public void Redo() => Restore(Document.History.Redo(Document.Snapshot()));

    void Restore(string? snapshot)
    {
        if (snapshot is null) return;
        Document.Project = TraceJson.Deserialize(snapshot);
        Document.IsChanged = true;
        Document.Settle();
        Refresh();
    }

    public void Select(int item)
    {
        if (item < 0 || item >= Project.Items.Count || item == Document.Selected) return;
        Document.Selected = item;
        Changed?.Invoke();
    }

    void Refresh()
    {
        Changed?.Invoke();
        Autosave();
    }

    void Autosave() => store.Autosave(documents, documents.IndexOf(Document));

    // ---- Files

    public void New() => Add(NewDocument());

    /// <summary>Opens a project beside the others, or shows it if it is open already. A photo starts a new one.</summary>
    public void Open(string path)
    {
        try
        {
            path = Path.GetFullPath(path);
            if (!path.EndsWith("." + ProjectExtension, StringComparison.OrdinalIgnoreCase))
            {
                // An untouched new project takes the photo.
                if (Document is { IsChanged: false, Path.Length: 0, Photo: null }) UsePhoto(path);
                else if (Read(path) is { } photo)
                {
                    Add(NewDocument());
                    UsePhoto(photo, path);
                }
                return;
            }
            if (documents.FirstOrDefault(d => string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase)) is { } open)
            {
                Activate(open);
                return;
            }
            var (project, content) = store.Open(path);
            // A damaged photo is noticed now, and not while the project is drawn.
            if (content is not null) Studio.Pixels(content);
            var document = new TraceDocument(project with { Name = Path.GetFileNameWithoutExtension(path) }, content, path);
            // Takes the place of an untouched new project.
            if (documents is [{ IsChanged: false, Path.Length: 0 }]) documents.Clear();
            Add(document);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { user.Inform("Could not open the project", ex.Message, isError: true); }
    }

    TracePhoto? Read(string path)
    {
        try { return Studio.Import(File.ReadAllBytes(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { user.Inform("Could not open the photo", $"{Path.GetFileName(path)}: {ex.Message}", isError: true); }
        return null;
    }

    /// <summary>Takes a photo into the open project, and traces it.</summary>
    public void UsePhoto(string path) { if (Read(path) is { } photo) UsePhoto(photo, path); }

    void UsePhoto(TracePhoto photo, string path)
    {
        // A project without a name of its own is called like its photo.
        bool isNew = Document is { Path.Length: 0, Photo: null };
        Execute(new UsePhoto(photo));
        if (!isNew || Path.GetFileNameWithoutExtension(path) is not { Length: > 0 } name) return;
        Document.Project = Document.Project with { Name = name };
        Refresh();
    }

    /// <summary>Takes a picture that is not in a file, such as one that was copied.</summary>
    public void UsePhoto(byte[] file)
    {
        try { Execute(new UsePhoto(Studio.Import(file))); }
        catch (InvalidDataException ex) { user.Inform("Could not use the picture", ex.Message, isError: true); }
    }

    /// <summary>Puts the finished pockets into the library, where the insert settings of all tools offer them.</summary>
    /// <param name="isEach">Every thing as an inset of its own, instead of all in their arrangement.</param>
    public void AddToLibrary(string name, bool isEach)
    {
        name = string.IsNullOrWhiteSpace(name) ? Project.Name : name.Trim();
        if (Models.Inset(Project, Document.Photo) is not { } inset)
        {
            user.Inform("Nothing to keep", "Trace a tool first, and make sure that it is not left out.");
            return;
        }
        var insets = isEach ? Each(inset) : new[] { inset with { Name = name } };
        var known = insets.Where(i => Library.Contains(i.Name)).Select(i => i.Name).ToList();
        if (known.Count > 0 && !user.Confirm("Replace traced shapes", $"The library already has {string.Join(", ", known)}. Replace {(known.Count == 1 ? "it" : "them")}?")) return;
        try
        {
            foreach (var i in insets) Library.Add(i);
            StatusChanged?.Invoke($"{(insets.Count == 1 ? insets[0].Name : $"{insets.Count} shapes")} can now be added to inserts in every tool, under Traced shapes.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { user.Inform("Could not keep the shape", ex.Message, isError: true); }
    }

    /// <summary>Every cutout as an inset of its own, in its own middle, with names that differ.</summary>
    IReadOnlyList<TracedInset> Each(TracedInset inset)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Merged things are one cutout.
        return inset.Pockets.GroupBy(p => Project.Items.FirstOrDefault(i => i.Name == p.Name) is { Group: > 0 } item ? $"/{item.Group}" : p.Name).Select(unit =>
        {
            string stem = string.Join(" + ", unit.Select(p => p.Name)), name = stem;
            for (int k = 2; !names.Add(name); k++) name = $"{stem} {k}";
            var area = Polygons.Bounds(unit.SelectMany(p => p.Outline).ToList());
            return inset with { Name = name, Block = null, Pockets = unit.Select(p => p.Placed(-area.X - area.Width / 2, -area.Y - area.Height / 2, 0)).ToArray() };
        }).Where(i => InsetShape.Of(i).Openings.Count > 0).ToList();
    }

    /// <summary>Writes every thing to a file of its own, named after it.</summary>
    public void SaveEach(string folder)
    {
        if (Models.Inset(Project, Document.Photo) is not { } inset)
        {
            user.Inform("Nothing to save", "Trace a tool first, and make sure that it is not left out.");
            return;
        }
        var files = new InsetLibrary(folder);
        var insets = Each(inset);
        var known = insets.Where(i => files.Contains(i.Name)).Select(i => i.Name).ToList();
        if (known.Count > 0 && !user.Confirm("Replace files", $"The folder already has {string.Join(", ", known)}. Replace {(known.Count == 1 ? "it" : "them")}?")) return;
        try
        {
            foreach (var i in insets) files.Add(i);
            StatusChanged?.Invoke($"Saved {insets.Count} {(insets.Count == 1 ? "file" : "files")}. The Insert panel of every tool can load them.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { user.Inform("Could not save the shapes", ex.Message, isError: true); }
    }

    public void RemoveFromLibrary(string name)
    {
        if (!user.Confirm("Delete traced shape", $"Delete {name} from the library? This cannot be undone.")) return;
        try
        {
            Library.Remove(name);
            StatusChanged?.Invoke($"{name} was deleted from the library.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { user.Inform("Could not delete the shape", ex.Message, isError: true); }
    }

    /// <summary>Writes just the finished pockets to a file, to pass on.</summary>
    public void SaveInset(string path)
    {
        if (Models.Inset(Project, Document.Photo) is not { } inset)
        {
            user.Inform("Nothing to save", "Trace a tool first, and make sure that it is not left out.");
            return;
        }
        try
        {
            InsetLibrary.Write(path, inset with { Name = Path.GetFileNameWithoutExtension(path) });
            StatusChanged?.Invoke($"Saved {Path.GetFileName(path)}. The Insert panel of every tool can load it.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { user.Inform("Could not save the shape", ex.Message, isError: true); }
    }

    void Add(TraceDocument document)
    {
        documents.Add(document);
        Show(document);
        DocumentsChanged?.Invoke();
    }

    public void Activate(TraceDocument document) { if (document != Document && documents.Contains(document)) Show(document); }

    /// <summary>Closes a project, after asking if it has unsaved changes. A new one takes the place of the last.</summary>
    /// <returns>False if the user wants to keep it.</returns>
    public bool Close(TraceDocument document)
    {
        int index = documents.IndexOf(document);
        if (index < 0 || document.IsChanged && !user.Confirm("Unsaved changes", $"{document.Title} has changes that are not saved to a file. Close it and lose them?")) return false;
        documents.RemoveAt(index);
        if (documents.Count == 0) documents.Add(NewDocument());
        if (document == Document) Show(documents[Math.Min(index, documents.Count - 1)]);
        else Autosave();
        DocumentsChanged?.Invoke();
        return true;
    }

    public void Save(string path)
    {
        try
        {
            var project = Project with { Name = Path.GetFileNameWithoutExtension(path) };
            store.Save(path, project, Document.Photo, Models.Inset(project, Document.Photo));
            (Document.Project, Document.Path, Document.IsChanged) = (project, path, false);
            Refresh();
            StatusChanged?.Invoke("Project saved.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { user.Inform("Could not save the project", ex.Message, isError: true); }
    }

    void Show(TraceDocument document)
    {
        Document = document;
        Refresh();
        DocumentChanged?.Invoke();
    }

    /// <summary>Keeps all projects, saved or not, for the next start.</summary>
    public void Close() => Autosave();

    /// <summary>Writes the parts to a file. An existing file is only replaced once the export succeeded.</summary>
    public void Export(ITraceExporter exporter, string path)
    {
        try
        {
            using var content = new MemoryStream();
            exporter.Write(content, Models.Build(Project, Document.Photo));
            File.WriteAllBytes(path, content.ToArray());
            StatusChanged?.Invoke($"Exported {Path.GetFileName(path)}.");
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("The export failed.");
            user.Inform("Export failed", $"Could not save {Path.GetFileName(path)}.\n\n{ex.Message}", isError: true);
        }
    }
}
