using System.Text.Json;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;

namespace PrintCraft3D.ShapeTracer.Features;

/// <summary>Reads and writes project files, and keeps unsaved work between runs.</summary>
public interface ITraceStore
{
    (TraceProject Project, TracePhoto? Photo) Open(string path);
    /// <param name="inset">The finished pockets, for the other tools.</param>
    void Save(string path, TraceProject project, TracePhoto? photo, TracedInset? inset);
    void Autosave(IReadOnlyList<TraceDocument> documents, int active);
    /// <summary>The projects that were open last, or null.</summary>
    (IReadOnlyList<TraceDocument> Documents, int Active)? Recover();
}

public sealed class FileTraceStore : ITraceStore
{
    sealed record Entry(string? Path, bool IsChanged, string? Project, string? Photo, double Focal, int Turn = 0);
    sealed record Session(IReadOnlyList<Entry>? Documents, int Active);

    static readonly JsonSerializerOptions SessionJson = new();
    readonly string sessionPath, photoFolder;

    public FileTraceStore(string folder) => (sessionPath, photoFolder) = (Path.Combine(folder, "shape-tracer-session.json"), Path.Combine(folder, "shape-tracer-photos"));

    public (TraceProject Project, TracePhoto? Photo) Open(string path) => TraceJson.DeserializeFile(File.ReadAllText(path));
    public void Save(string path, TraceProject project, TracePhoto? photo, TracedInset? inset) => File.WriteAllText(path, TraceJson.SerializeFile(project, photo, inset));

    string PhotoPath(string id) => Path.Combine(photoFolder, string.Concat(id.Where(char.IsLetterOrDigit)) + ".jpg");

    public void Autosave(IReadOnlyList<TraceDocument> documents, int active)
    {
        try
        {
            Directory.CreateDirectory(photoFolder);
            // Photos are large and never change, so each is written once.
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var photo in documents.Select(d => d.Photo))
            {
                if (photo is null) continue;
                string file = PhotoPath(photo.Id);
                used.Add(file);
                if (!File.Exists(file)) File.WriteAllBytes(file, photo.Data);
            }
            File.WriteAllText(sessionPath, JsonSerializer.Serialize(new Session(documents.Select(d => new Entry(d.Path, d.IsChanged, TraceJson.Serialize(d.Project), d.Photo?.Id, d.Photo?.Focal ?? 0, d.Photo?.Turn ?? 0)).ToList(), active), SessionJson));
            foreach (string file in Directory.GetFiles(photoFolder, "*.jpg")) if (!used.Contains(file)) File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public (IReadOnlyList<TraceDocument> Documents, int Active)? Recover()
    {
        try
        {
            if (!File.Exists(sessionPath) || JsonSerializer.Deserialize<Session>(File.ReadAllText(sessionPath), SessionJson)?.Documents is not { } entries) return null;
            var documents = entries.Where(e => e?.Project is not null).Select(e =>
            {
                var photo = e.Photo is { Length: > 0 } id && File.Exists(PhotoPath(id)) ? new TracePhoto(id, File.ReadAllBytes(PhotoPath(id)), e.Focal) { Turn = e.Turn & 3 } : null;
                return new TraceDocument(TraceJson.Deserialize(e.Project!) with { Photo = photo?.Id ?? "" }, photo, e.Path ?? "", e.IsChanged);
            }).ToList();
            return documents.Count == 0 ? null : (documents, Math.Clamp(JsonSerializer.Deserialize<Session>(File.ReadAllText(sessionPath), SessionJson)!.Active, 0, documents.Count - 1));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
