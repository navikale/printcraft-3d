using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintCraft3D.Frames.Domain;

/// <summary>JSON with tool-owned options, so the tool's types never enter the process-wide default cache.</summary>
public static class FrameJson
{
    static readonly JsonSerializerOptions Compact = Options(false), Indented = Options(true);

    static JsonSerializerOptions Options(bool indented) => new() { WriteIndented = indented, Converters = { new JsonStringEnumConverter() } };

    public static string Serialize(FrameProject project, bool indented = false) => JsonSerializer.Serialize(project, indented ? Indented : Compact);

    /// <exception cref="JsonException">The text is not a frame project.</exception>
    public static FrameProject Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize<FrameProject>(json, Compact);
        if (project?.Frames is null || project.Frames.All(c => c is null)) throw new JsonException("The file does not contain any frames.");
        return ProjectLimits.Apply(project);
    }
}
