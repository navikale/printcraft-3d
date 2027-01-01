using System.Text.Json;

namespace PrintCraft3D.DrawerOrganizer.Features.Projects;

/// <summary>Every open project, kept so removing the tool or closing the app does not lose unsaved work.</summary>
public sealed class SavedWorkspace
{
    public sealed class Entry
    {
        public string Path { get; set; } = "";
        public OrganizerProject Project { get; set; } = new();
    }
    public List<Entry> Documents { get; set; } = new();
    public int Active { get; set; }
}

/// <summary>Keeps unsaved work between runs.</summary>
public interface IWorkspaceStore
{
    void Save(SavedWorkspace workspace);
    /// <summary>Reads the workspace once. It is removed so a later crash falls back to the autosaved project, not stale tabs.</summary>
    SavedWorkspace? Take();
    /// <summary>Saves the active project after each change.</summary>
    void Autosave(OrganizerProject project);
    OrganizerProject? LoadAutosave();
}

public sealed class FileWorkspaceStore : IWorkspaceStore
{
    readonly IProjectStore projects;
    readonly string workspacePath, autosavePath;

    public FileWorkspaceStore(string folder, IProjectStore projects)
    {
        this.projects = projects;
        workspacePath = Path.Combine(folder, "drawer-session.json");
        autosavePath = Path.Combine(folder, "last-session.scproj");
    }

    public void Save(SavedWorkspace workspace)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(workspacePath)!);
            File.WriteAllText(workspacePath, ProjectJson.Serialize(workspace));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public SavedWorkspace? Take()
    {
        try
        {
            if (!File.Exists(workspacePath)) return null;
            var workspace = ProjectJson.Deserialize<SavedWorkspace>(File.ReadAllText(workspacePath));
            File.Delete(workspacePath);
            return workspace is { Documents.Count: > 0 } ? workspace : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public void Autosave(OrganizerProject project)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(autosavePath)!);
            projects.Save(autosavePath, project);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public OrganizerProject? LoadAutosave() => File.Exists(autosavePath) ? projects.Open(autosavePath) : null;
}
