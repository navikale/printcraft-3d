using PrintCraft3D.Canisters.Features;
using PrintCraft3D.Geometry;
using System.Text.Json;
using PrintCraft3D.Commands;
using PrintCraft3D.Interaction;
using PrintCraft3D.Canisters.Features.Export;
using PrintCraft3D.Canisters.Features.Projects;
using PrintCraft3D.Canisters.Geometry;

namespace PrintCraft3D.Canisters.Editing;

/// <summary>
/// The running tool: open projects, selection, undo and files. A user interface sends commands here and redraws on the
/// events; it never changes a project itself.
/// </summary>
public sealed class CanisterSession
{
    readonly CommandDispatcher<CanisterDocument> commands;
    readonly ICanisterStore store;
    readonly IUserInteraction user;
    readonly List<CanisterDocument> documents = new();

    public CanisterSession(CommandDispatcher<CanisterDocument> commands, ICanisterStore store, IUserInteraction user, CanisterModelBuilder models)
    {
        (this.commands, this.store, this.user, Models) = (commands, store, user, models);
        var saved = store.Recover();
        documents.AddRange(saved?.Documents ?? new[] { NewDocument() });
        Document = documents[saved?.Active ?? 0];
    }

    public IReadOnlyList<CanisterDocument> Documents => documents;
    /// <summary>The project that is shown and edited.</summary>
    public CanisterDocument Document { get; private set; }
    public CanisterProject Project => Document.Project;
    public CanisterModelBuilder Models { get; }

    /// <summary>What is picked inside of a container.</summary>
    public InsidePick Inside { get; } = new();

    /// <summary>The project or the selection changed.</summary>
    public event Action? Changed;
    /// <summary>Another project is shown. Raised after <see cref="Changed"/>.</summary>
    public event Action? DocumentChanged;
    /// <summary>A project was opened or closed.</summary>
    public event Action? DocumentsChanged;
    public event Action<string>? StatusChanged;

    CanisterDocument NewDocument()
    {
        var project = Features.Presets.CanisterSets.All[0].Create();
        string name = project.Name;
        for (int i = 2; documents.Any(d => string.Equals(d.Title, name, StringComparison.OrdinalIgnoreCase)); i++) name = $"{project.Name} {i}";
        return new(project with { Name = name });
    }

    /// <summary>The selected canister as something that a loose block goes into. All canisters have the same size.</summary>
    public InsertContainer Container
    {
        get
        {
            var frame = Project.Frame;
            bool isLong = frame.Shape is BodyShape.Oval or BodyShape.Rectangle;
            // Round ones have a single size, and a neck of a fixed width grows along.
            CanisterFrame Sized(double width, double depth)
            {
                double size = isLong ? depth : Math.Max(width, depth), grown = isLong ? Math.Min(width - frame.Length, depth - frame.Size) : size - frame.Size;
                return frame with { Size = size, Length = isLong ? width : frame.Length, NeckWidth = frame.NeckWidth > 0 ? frame.NeckWidth + Math.Max(0, grown) : 0 };
            }
            return new(frame.IsOpen ? "container" : "canister", () => (isLong ? frame.Length : frame.Size, frame.Size),
                (width, depth) =>
                {
                    var tried = new CanisterDocument(Project) { Selected = Document.Selected };
                    commands.Dispatch(new ChangeFrame(Sized(width, depth)), tried);
                    return PartMesher.BlockOutline(tried.Project, tried.Selected);
                },
                (design, size) =>
                {
                    var change = new ChangeCanister(Document.SelectedCanister with { Insert = design });
                    Execute(size is { } s ? new Batch(new ICommand[] { new ChangeFrame(Sized(s.Width, s.Depth)), change }) : change);
                }, Project.Canisters.Count > 1 ? " All canisters get this size." : "");
        }
    }

    public CommandResult Execute(ICommand command)
    {
        var result = commands.Dispatch(command, Document);
        Refresh();
        // An empty text takes away the message of an earlier command.
        StatusChanged?.Invoke(result.Message ?? "");
        return result;
    }

    public void Undo() => Restore(Document.History.Undo(Document.Snapshot()));
    public void Redo() => Restore(Document.History.Redo(Document.Snapshot()));

    void Restore(string? snapshot)
    {
        if (snapshot is null) return;
        Document.Project = CanisterJson.Deserialize(snapshot);
        Document.IsChanged = true;
        Document.Settle();
        Refresh();
    }

    public void Select(int canister)
    {
        if (canister < 0 || canister >= Project.Canisters.Count || canister == Document.Selected) return;
        Document.Selected = canister;
        Inside.Set(null);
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

    /// <summary>Opens a file beside the other projects, or shows it if it is open already.</summary>
    public void Open(string path)
    {
        try
        {
            path = Path.GetFullPath(path);
            if (documents.FirstOrDefault(d => string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase)) is { } open)
            {
                Activate(open);
                return;
            }
            var document = new CanisterDocument(store.Open(path) with { Name = Path.GetFileNameWithoutExtension(path) }, path);
            // Takes the place of an untouched new project.
            if (documents is [{ IsChanged: false, Path.Length: 0 }]) documents.Clear();
            Add(document);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { user.Inform("Could not open the project", ex.Message, isError: true); }
    }

    void Add(CanisterDocument document)
    {
        documents.Add(document);
        Show(document);
        DocumentsChanged?.Invoke();
    }

    public void Activate(CanisterDocument document) { if (document != Document && documents.Contains(document)) Show(document); }

    /// <summary>Closes a project, after asking if it has unsaved changes. A new one takes the place of the last.</summary>
    /// <returns>False if the user wants to keep it.</returns>
    public bool Close(CanisterDocument document)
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
            store.Save(path, project);
            (Document.Project, Document.Path, Document.IsChanged) = (project, path, false);
            Refresh();
            StatusChanged?.Invoke("Project saved.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { user.Inform("Could not save the project", ex.Message, isError: true); }
    }

    void Show(CanisterDocument document)
    {
        Document = document;
        Inside.Set(null);
        Refresh();
        DocumentChanged?.Invoke();
    }

    /// <summary>Keeps all projects, saved or not, for the next start.</summary>
    public void Close() => Autosave();

    /// <summary>Writes the parts to a file. An existing file is only replaced once the export succeeded.</summary>
    public void Export(ICanisterExporter exporter, string path)
    {
        try
        {
            using var content = new MemoryStream();
            exporter.Write(content, Models.Build(Project), Document.Selected);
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
