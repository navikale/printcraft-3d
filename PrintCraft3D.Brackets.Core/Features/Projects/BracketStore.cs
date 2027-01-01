using System.Text.Json;
using PrintCraft3D.Brackets.Editing;

namespace PrintCraft3D.Brackets.Features.Projects;

/// <summary>Reads and writes project files, and keeps unsaved work between runs.</summary>
public interface IBracketStore
{
    BracketProject Open(string path);
    void Save(string path, BracketProject project);
    void Autosave(IReadOnlyList<BracketDocument> documents, int active);
    /// <summary>The projects that were open last, or null.</summary>
    (IReadOnlyList<BracketDocument> Documents, int Active)? Recover();
}

public sealed class FileBracketStore : IBracketStore
{
    sealed record Entry(string? Path, bool IsChanged, string? Project);
    /// <summary>Version 1 kept a single project, directly in the session.</summary>
    sealed record Session(IReadOnlyList<Entry>? Documents, int Active, string? Path = null, bool IsChanged = false, string? Project = null);

    readonly string sessionPath;
    public FileBracketStore(string folder) => sessionPath = Path.Combine(folder, "bracket-session.json");

    static readonly JsonSerializerOptions SessionJson = new();

    public BracketProject Open(string path) => BracketJson.Deserialize(File.ReadAllText(path));
    public void Save(string path, BracketProject project) => File.WriteAllText(path, BracketJson.Serialize(project, indented: true));

    public void Autosave(IReadOnlyList<BracketDocument> documents, int active)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(sessionPath)!);
            File.WriteAllText(sessionPath, JsonSerializer.Serialize(new Session(documents.Select(d => new Entry(d.Path, d.IsChanged, BracketJson.Serialize(d.Project))).ToList(), active), SessionJson));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public (IReadOnlyList<BracketDocument> Documents, int Active)? Recover()
    {
        try
        {
            if (!File.Exists(sessionPath)) return null;
            var saved = JsonSerializer.Deserialize<Session>(File.ReadAllText(sessionPath), SessionJson);
            if (saved is null) return null;
            var documents = (saved.Documents ?? new[] { new Entry(saved.Path, saved.IsChanged, saved.Project) })
                .Where(d => d?.Project is not null).Select(d => new BracketDocument(BracketJson.Deserialize(d.Project!), d.Path ?? "", d.IsChanged)).ToList();
            return documents.Count == 0 ? null : (documents, Math.Clamp(saved.Active, 0, documents.Count - 1));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
