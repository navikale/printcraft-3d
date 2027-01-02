using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintCraft3D.ElectronicsCases.Domain;

/// <summary>JSON with tool-owned options, so the tool's types never enter the process-wide default cache.</summary>
public static class EnclosureJson
{
    static readonly JsonSerializerOptions Compact = Options(false), Indented = Options(true);

    static JsonSerializerOptions Options(bool indented) => new() { WriteIndented = indented, Converters = { new JsonStringEnumConverter() } };

    public static string Serialize(EnclosureProject project, bool indented = false) => JsonSerializer.Serialize(project, indented ? Indented : Compact);

    /// <exception cref="JsonException">The text is not a enclosure project.</exception>
    public static EnclosureProject Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize<EnclosureProject>(json, Compact);
        if (project?.Enclosures is null || project.Enclosures.All(c => c is null)) throw new JsonException("The file does not contain any cases.");
        return ProjectLimits.Apply(project);
    }
}
