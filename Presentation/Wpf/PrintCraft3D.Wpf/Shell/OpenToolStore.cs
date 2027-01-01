using System.IO;
using System.Text.Json;

namespace PrintCraft3D.Shell;

/// <param name="Open">IDs of the running tools, in the order of their tabs.</param>
public sealed record OpenTools(IReadOnlyList<string> Open, string? Active);

/// <summary>Remembers which tools were open, for the next start.</summary>
public sealed class OpenToolStore
{
    readonly string path;
    public OpenToolStore(string path) => this.path = path;

    public OpenTools? Load()
    {
        try { return File.Exists(path) && JsonSerializer.Deserialize<OpenTools>(File.ReadAllText(path)) is { Open: not null } saved ? saved : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public void Save(OpenTools tools)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(tools));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
