using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintCraft3D.Canisters.Domain;

/// <summary>JSON with tool-owned options, so the tool's types never enter the process-wide default cache.</summary>
public static class CanisterJson
{
    static readonly JsonSerializerOptions Compact = Options(false), Indented = Options(true);

    static JsonSerializerOptions Options(bool indented) => new() { WriteIndented = indented, Converters = { new JsonStringEnumConverter() } };

    public static string Serialize(CanisterProject project, bool indented = false) => JsonSerializer.Serialize(project, indented ? Indented : Compact);

    /// <exception cref="JsonException">The text is not a canister project.</exception>
    public static CanisterProject Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize<CanisterProject>(json, Compact);
        if (project?.Canisters is null || project.Canisters.All(c => c is null)) throw new JsonException("The file does not contain any canisters.");
        return ProjectLimits.Apply(project);
    }
}
