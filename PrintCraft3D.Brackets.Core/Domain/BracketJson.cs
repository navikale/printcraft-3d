using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintCraft3D.Brackets.Domain;

/// <summary>JSON with tool-owned options, so the tool's types never enter the process-wide default cache.</summary>
public static class BracketJson
{
    static readonly JsonSerializerOptions Compact = Options(false), Indented = Options(true);

    static JsonSerializerOptions Options(bool indented) => new() { WriteIndented = indented, Converters = { new JsonStringEnumConverter() } };

    public static string Serialize(BracketProject project, bool indented = false) => JsonSerializer.Serialize(project, indented ? Indented : Compact);

    /// <exception cref="JsonException">The text is not a bracket project.</exception>
    public static BracketProject Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize<BracketProject>(json, Compact);
        if (project?.Brackets is null || project.Brackets.All(c => c is null)) throw new JsonException("The file does not contain any brackets.");
        return ProjectLimits.Apply(project);
    }
}
