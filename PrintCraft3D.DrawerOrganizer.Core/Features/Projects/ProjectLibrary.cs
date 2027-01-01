using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.MergeBins;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;

namespace PrintCraft3D.DrawerOrganizer.Features.Projects;

/// <summary>Creates documents from new, saved and recovered projects.</summary>
public sealed class ProjectLibrary
{
    readonly IProjectStore projects;
    readonly IWorkspaceStore workspaces;
    readonly IRecentProject recent;

    public ProjectLibrary(IProjectStore projects, IWorkspaceStore workspaces, IRecentProject recent) =>
        (this.projects, this.workspaces, this.recent) = (projects, workspaces, recent);

    /// <summary>The documents to start with, and which of them is active.</summary>
    public (List<OrganizerDocument> Documents, int Active) LoadStartup()
    {
        if (workspaces.Take() is { } saved)
            return (saved.Documents.Select(d => new OrganizerDocument(Upgrade(d.Project), d.Path)).ToList(), Math.Clamp(saved.Active, 0, saved.Documents.Count - 1));
        OrganizerProject project;
        try { project = Upgrade(workspaces.LoadAutosave() ?? (File.Exists(recent.LastProjectPath) ? projects.Open(recent.LastProjectPath) : OrganizerProject.CreateDefault())); }
        catch { project = OrganizerProject.CreateDefault(); }
        return (new() { new(project, recent.LastProjectPath) }, 0);
    }

    /// <summary>Names the project after its file, unless the user gave it a name.</summary>
    public static void NameAfterFile(OrganizerDocument document)
    {
        var project = document.Project;
        if (!string.IsNullOrWhiteSpace(document.Path) && (string.IsNullOrWhiteSpace(project.Name) || project.Name == OrganizerProject.DefaultName))
            project.Name = Path.GetFileNameWithoutExtension(document.Path);
    }

    public OrganizerDocument CreateUntitled(IEnumerable<OrganizerDocument> open)
    {
        var used = open.Select(d => d.Project.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var project = OrganizerProject.CreateDefault();
        project.Name = "Untitled";
        for (int i = 2; used.Contains(project.Name); i++) project.Name = $"Untitled {i}";
        return new(project);
    }

    public OrganizerDocument Open(string path)
    {
        var document = new OrganizerDocument(projects.Open(path), path);
        NameAfterFile(document);
        return document;
    }

    public void Save(OrganizerDocument document)
    {
        projects.Save(document.Path, document.Project);
        recent.SetLastProjectPath(document.Path);
    }

    /// <summary>Makes this the project to start with when nothing was autosaved.</summary>
    public void Remember(OrganizerDocument document) => recent.SetLastProjectPath(document.Path);

    public void Autosave(OrganizerDocument document) => workspaces.Autosave(document.Project);

    public void SaveWorkspace(IReadOnlyList<OrganizerDocument> documents, int active) =>
        workspaces.Save(new() { Documents = documents.Select(d => new SavedWorkspace.Entry { Path = d.Path, Project = d.Project }).ToList(), Active = active });

    /// <summary>Brings merged bins from older versions up to date.</summary>
    static OrganizerProject Upgrade(OrganizerProject project)
    {
        foreach (var bin in project.Bins.Where(b => b.IsComposite))
        {
            if (!bin.CompositeLipConfigured) bin.TakeLipFrom(project);
            MergedPartitions.EnsureConverted(project, bin);
            foreach (var part in bin.Partitions)
            {
                if (part.JoinStateInitialized) continue;
                part.StartDetachedFromJoin = part.EndDetachedFromJoin = false;
                PartitionJoins.Fill(project, bin, part);
                part.JoinStateInitialized = true;
            }
        }
        return project;
    }
}
