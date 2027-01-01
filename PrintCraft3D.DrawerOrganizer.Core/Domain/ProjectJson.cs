using System.Text.Json;

namespace PrintCraft3D.DrawerOrganizer.Domain;

/// <summary>JSON with tool-owned options, so the tool's types never enter the process-wide default cache.</summary>
public static class ProjectJson
{
    static readonly JsonSerializerOptions Compact = new(), Indented = new() { WriteIndented = true };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Compact);
    public static string SerializeIndented<T>(T value) => JsonSerializer.Serialize(value, Indented);
    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Compact);

    public static OrganizerProject Restore(string snapshot) => Deserialize<OrganizerProject>(snapshot) ?? OrganizerProject.CreateDefault();
    public static OrganizerProject Copy(this OrganizerProject project) => Restore(Serialize(project));
}
