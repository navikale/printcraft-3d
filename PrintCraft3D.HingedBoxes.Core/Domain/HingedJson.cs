using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintCraft3D.HingedBoxes.Domain;

/// <summary>JSON with tool-owned options, so the tool's types never enter the process-wide default cache.</summary>
public static class HingedJson
{
    static readonly JsonSerializerOptions Compact = Options(false), Indented = Options(true);

    static JsonSerializerOptions Options(bool indented) => new() { WriteIndented = indented, Converters = { new JsonStringEnumConverter() } };

    public static string Serialize(HingedProject project, bool indented = false) => JsonSerializer.Serialize(project, indented ? Indented : Compact);

    /// <exception cref="JsonException">The text is not a box project.</exception>
    public static HingedProject Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize<HingedProject>(json, Compact);
        if (project?.Boxes is null || project.Boxes.All(c => c is null)) throw new JsonException("The file does not contain any boxes.");
        return ProjectLimits.Apply(project);
    }
}
