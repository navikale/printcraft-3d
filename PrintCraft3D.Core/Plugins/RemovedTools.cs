using System.Text.Json;

namespace PrintCraft3D.Plugins;

public sealed record RemovedTool(string File, string Id, string Name, string Version, string Description)
{
    /// <summary>Its DLL was deleted too. It is not off: if the file comes back, so does the tool.</summary>
    public bool IsUninstalled { get; init; }
}

/// <summary>Remembers which tools the user removed, so they stay off after a restart.</summary>
public interface IRemovedToolStore
{
    List<RemovedTool> Load();
    void Save(IReadOnlyList<RemovedTool> tools);
}

public sealed class JsonRemovedToolStore : IRemovedToolStore
{
    readonly string path;
    public JsonRemovedToolStore(string path) => this.path = path;

    public List<RemovedTool> Load()
    {
        try { return JsonSerializer.Deserialize<List<RemovedTool>>(File.ReadAllText(path)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(IReadOnlyList<RemovedTool> tools)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(tools));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
