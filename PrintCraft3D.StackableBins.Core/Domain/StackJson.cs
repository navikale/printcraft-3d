using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintCraft3D.StackableBins.Domain;

/// <summary>JSON with tool-owned options, so the tool's types never enter the process-wide default cache.</summary>
public static class StackJson
{
    static readonly JsonSerializerOptions Compact = Options(false), Indented = Options(true);

    static JsonSerializerOptions Options(bool indented) => new() { WriteIndented = indented, Converters = { new JsonStringEnumConverter() } };

    public static string Serialize(StackProject project, bool indented = false) => JsonSerializer.Serialize(project, indented ? Indented : Compact);

    /// <exception cref="JsonException">The text is not a stack project.</exception>
    public static StackProject Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize<StackProject>(json, Compact);
        if (project?.Bins is null || project.Bins.All(b => b is null)) throw new JsonException("The file does not contain any stackable bins.");
        return ProjectLimits.Apply(project);
    }
}
