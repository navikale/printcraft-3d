namespace PrintCraft3D.DrawerOrganizer.Features.Projects;

/// <summary>Reads and writes project files.</summary>
public interface IProjectStore
{
    OrganizerProject Open(string path);
    void Save(string path, OrganizerProject project);
}

public sealed class JsonProjectStore : IProjectStore
{
    public void Save(string path, OrganizerProject project) => File.WriteAllText(path, ProjectJson.SerializeIndented(project));

    public OrganizerProject Open(string path)
    {
        var project = ProjectJson.Restore(File.ReadAllText(path));
        project.Lip = Migrate(project.Lip);
        foreach (var bin in project.Bins) bin.Lip = Migrate(bin.Lip);
        return project;
    }

    static LipContour Migrate(LipContour lip) => lip switch { (LipContour)0 => LipContour.Outside, LipContour.LegacyInside => LipContour.Inside, _ => lip };
}
