using System.Text.Json;
using PrintCraft3D.Frames.Editing;

namespace PrintCraft3D.Frames.Features.Projects;

/// <summary>Reads and writes project files, and keeps unsaved work between runs.</summary>
public interface IFrameStore
{
    FrameProject Open(string path);
    void Save(string path, FrameProject project);
    void Autosave(IReadOnlyList<FrameDocument> documents, int active);
    /// <summary>The projects that were open last, or null.</summary>
    (IReadOnlyList<FrameDocument> Documents, int Active)? Recover();
}

public sealed class FileFrameStore : IFrameStore
{
    sealed record Entry(string? Path, bool IsChanged, string? Project);
    sealed record Session(IReadOnlyList<Entry>? Documents, int Active);

    readonly string sessionPath;
    public FileFrameStore(string folder) => sessionPath = Path.Combine(folder, "frame-session.json");

    static readonly JsonSerializerOptions SessionJson = new();

    public FrameProject Open(string path) => FrameJson.Deserialize(File.ReadAllText(path));
    public void Save(string path, FrameProject project) => File.WriteAllText(path, FrameJson.Serialize(project, indented: true));

    public void Autosave(IReadOnlyList<FrameDocument> documents, int active)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(sessionPath)!);
            File.WriteAllText(sessionPath, JsonSerializer.Serialize(new Session(documents.Select(d => new Entry(d.Path, d.IsChanged, FrameJson.Serialize(d.Project))).ToList(), active), SessionJson));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public (IReadOnlyList<FrameDocument> Documents, int Active)? Recover()
    {
        try
        {
            if (!File.Exists(sessionPath)) return null;
            var saved = JsonSerializer.Deserialize<Session>(File.ReadAllText(sessionPath), SessionJson);
            if (saved is null) return null;
            var documents = (saved.Documents ?? Array.Empty<Entry>())
                .Where(d => d?.Project is not null).Select(d => new FrameDocument(FrameJson.Deserialize(d.Project!), d.Path ?? "", d.IsChanged)).ToList();
            return documents.Count == 0 ? null : (documents, Math.Clamp(saved.Active, 0, documents.Count - 1));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
