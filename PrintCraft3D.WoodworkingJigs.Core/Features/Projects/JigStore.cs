using System.Text.Json;
using PrintCraft3D.WoodworkingJigs.Editing;

namespace PrintCraft3D.WoodworkingJigs.Features.Projects;

/// <summary>Reads and writes project files, and keeps unsaved work between runs.</summary>
public interface IJigStore
{
    JigProject Open(string path);
    void Save(string path, JigProject project);
    void Autosave(IReadOnlyList<JigDocument> documents, int active);
    /// <summary>The projects that were open last, or null.</summary>
    (IReadOnlyList<JigDocument> Documents, int Active)? Recover();
}

public sealed class FileJigStore : IJigStore
{
    sealed record Entry(string? Path, bool IsChanged, string? Project);
    /// <summary>Version 1 kept a single project, directly in the session.</summary>
    sealed record Session(IReadOnlyList<Entry>? Documents, int Active, string? Path = null, bool IsChanged = false, string? Project = null);

    readonly string sessionPath;
    public FileJigStore(string folder) => sessionPath = Path.Combine(folder, "jig-session.json");

    static readonly JsonSerializerOptions SessionJson = new();

    public JigProject Open(string path) => JigJson.Deserialize(File.ReadAllText(path));
    public void Save(string path, JigProject project) => File.WriteAllText(path, JigJson.Serialize(project, indented: true));

    public void Autosave(IReadOnlyList<JigDocument> documents, int active)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(sessionPath)!);
            File.WriteAllText(sessionPath, JsonSerializer.Serialize(new Session(documents.Select(d => new Entry(d.Path, d.IsChanged, JigJson.Serialize(d.Project))).ToList(), active), SessionJson));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public (IReadOnlyList<JigDocument> Documents, int Active)? Recover()
    {
        try
        {
            if (!File.Exists(sessionPath)) return null;
            var saved = JsonSerializer.Deserialize<Session>(File.ReadAllText(sessionPath), SessionJson);
            if (saved is null) return null;
            var documents = (saved.Documents ?? new[] { new Entry(saved.Path, saved.IsChanged, saved.Project) })
                .Where(d => d?.Project is not null).Select(d => new JigDocument(JigJson.Deserialize(d.Project!), d.Path ?? "", d.IsChanged)).ToList();
            return documents.Count == 0 ? null : (documents, Math.Clamp(saved.Active, 0, documents.Count - 1));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
