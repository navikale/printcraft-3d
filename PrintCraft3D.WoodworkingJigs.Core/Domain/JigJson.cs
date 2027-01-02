using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintCraft3D.WoodworkingJigs.Domain;

/// <summary>JSON with tool-owned options, so the tool's types never enter the process-wide default cache.</summary>
public static class JigJson
{
    static readonly JsonSerializerOptions Compact = Options(false), Indented = Options(true);

    static JsonSerializerOptions Options(bool indented) => new() { WriteIndented = indented, Converters = { new JsonStringEnumConverter() } };

    public static string Serialize(JigProject project, bool indented = false) => JsonSerializer.Serialize(project, indented ? Indented : Compact);

    /// <exception cref="JsonException">The text is not a jig project.</exception>
    public static JigProject Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize<JigProject>(json, Compact);
        if (project?.Jigs is null || project.Jigs.All(c => c is null)) throw new JsonException("The file does not contain any jigs.");
        return ProjectLimits.Apply(project);
    }
}
