using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintCraft3D.TiltBins.Domain;

/// <summary>JSON with tool-owned options, so the tool's types never enter the process-wide default cache.</summary>
public static class TiltJson
{
    static readonly JsonSerializerOptions Compact = Options(false), Indented = Options(true);

    static JsonSerializerOptions Options(bool indented) => new() { WriteIndented = indented, Converters = { new JsonStringEnumConverter() } };

    public static string Serialize(TiltProject project, bool indented = false) => JsonSerializer.Serialize(project, indented ? Indented : Compact);

    /// <exception cref="JsonException">The text is not a bin project.</exception>
    public static TiltProject Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize<TiltProject>(json, Compact);
        if (project?.Units is null || project.Units.All(c => c is null)) throw new JsonException("The file does not contain any units.");
        return ProjectLimits.Apply(project);
    }
}
