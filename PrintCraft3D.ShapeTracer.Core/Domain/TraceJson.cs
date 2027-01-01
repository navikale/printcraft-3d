using System.Text.Json;
using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Domain;

/// <summary>A photo as a file of its own.</summary>
/// <param name="Id">Differs between photos with different content.</param>
/// <param name="Data">A JPEG file, turned upright.</param>
/// <param name="Focal">Focal length as on 35 mm film, or 0 if the camera did not tell.</param>
public sealed record TracePhoto(string Id, byte[] Data, double Focal)
{
    /// <summary>Quarter turns to the left by which it is shown. The file stays as it is, so turning takes nothing away.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Turn { get; init; }

    /// <summary>The number of the photo before it was turned.</summary>
    public static string SourceOf(string id) => id.Split('-')[0];
    public TracePhoto Turned(int quarters)
    {
        int turn = ((Turn + quarters) % 4 + 4) % 4;
        return this with { Turn = turn, Id = turn == 0 ? SourceOf(Id) : $"{SourceOf(Id)}-r{turn}" };
    }
}

/// <summary>JSON with tool-owned options, so the tool's types never enter the process-wide default cache.</summary>
public static class TraceJson
{
    /// <param name="Inset">The finished pockets, where the insert settings of all other tools find them. See <see cref="InsetLibrary"/>.</param>
    sealed record File(TraceProject? Project, TracePhoto? Photo, TracedInset? Inset);

    static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };

    public static string Serialize(TraceProject project) => JsonSerializer.Serialize(project, Options);
    /// <exception cref="JsonException">The text is not a project.</exception>
    public static TraceProject Deserialize(string json) => ProjectLimits.Apply(JsonSerializer.Deserialize<TraceProject>(json, Options) ?? throw new JsonException("The file is empty."));

    public static string SerializeFile(TraceProject project, TracePhoto? photo, TracedInset? inset) => JsonSerializer.Serialize(new File(project, photo, inset), Options);

    /// <exception cref="JsonException">The text is not a project.</exception>
    public static (TraceProject Project, TracePhoto? Photo) DeserializeFile(string json)
    {
        var file = JsonSerializer.Deserialize<File>(json, Options);
        if (file?.Project is null) throw new JsonException("The file does not contain a traced photo.");
        var photo = file.Photo is { Data.Length: > 0, Id.Length: > 0 } ? file.Photo : null;
        return (ProjectLimits.Apply(file.Project with { Photo = photo?.Id ?? "" }), photo);
    }
}
