using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintCraft3D.HoseAdapters.Domain;

/// <summary>JSON with tool-owned options, so the tool's types never enter the process-wide default cache.</summary>
public static class AdapterJson
{
    static readonly JsonSerializerOptions Compact = Options(false), Indented = Options(true);

    static JsonSerializerOptions Options(bool indented) => new() { WriteIndented = indented, Converters = { new JsonStringEnumConverter() } };

    public static string Serialize(AdapterProject project, bool indented = false) => JsonSerializer.Serialize(project, indented ? Indented : Compact);

    /// <exception cref="JsonException">The text is not a adapter project.</exception>
    public static AdapterProject Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize<AdapterProject>(json, Compact);
        if (project?.Adapters is null || project.Adapters.All(c => c is null)) throw new JsonException("The file does not contain any adapters.");
        return ProjectLimits.Apply(project);
    }
}
