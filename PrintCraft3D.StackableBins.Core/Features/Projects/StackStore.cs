using System.Text.Json;
using PrintCraft3D.StackableBins.Editing;

namespace PrintCraft3D.StackableBins.Features.Projects;

/// <summary>Reads and writes project files, and keeps unsaved work between runs.</summary>
public interface IStackStore
{
    StackProject Open(string path);
    void Save(string path, StackProject project);
    void Autosave(IReadOnlyList<StackDocument> documents, int active);
    /// <summary>The projects that were open last, or null.</summary>
    (IReadOnlyList<StackDocument> Documents, int Active)? Recover();
}

public sealed class FileStackStore : IStackStore
{
    sealed record Entry(string? Path, bool IsChanged, string? Project);
    /// <summary>Version 1 kept a single project, directly in the session.</summary>
    sealed record Session(IReadOnlyList<Entry>? Documents, int Active, string? Path = null, bool IsChanged = false, string? Project = null);

    readonly string sessionPath;
    public FileStackStore(string folder) => sessionPath = Path.Combine(folder, "stack-session.json");

    static readonly JsonSerializerOptions SessionJson = new();

    public StackProject Open(string path) => StackJson.Deserialize(File.ReadAllText(path));
    public void Save(string path, StackProject project) => File.WriteAllText(path, StackJson.Serialize(project, indented: true));

    public void Autosave(IReadOnlyList<StackDocument> documents, int active)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(sessionPath)!);
            File.WriteAllText(sessionPath, JsonSerializer.Serialize(new Session(documents.Select(d => new Entry(d.Path, d.IsChanged, StackJson.Serialize(d.Project))).ToList(), active), SessionJson));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public (IReadOnlyList<StackDocument> Documents, int Active)? Recover()
    {
        try
        {
            if (!File.Exists(sessionPath)) return null;
            var saved = JsonSerializer.Deserialize<Session>(File.ReadAllText(sessionPath), SessionJson);
            if (saved is null) return null;
            var documents = (saved.Documents ?? new[] { new Entry(saved.Path, saved.IsChanged, saved.Project) })
                .Where(d => d?.Project is not null).Select(d => new StackDocument(StackJson.Deserialize(d.Project!), d.Path ?? "", d.IsChanged)).ToList();
            return documents.Count == 0 ? null : (documents, Math.Clamp(saved.Active, 0, documents.Count - 1));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
