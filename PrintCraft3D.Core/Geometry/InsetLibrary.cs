using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrintCraft3D.Geometry;

/// <param name="Path">The file it is in.</param>
public sealed record InsetEntry(string Name, string Path);

/// <summary>
/// Traced insets as files, and a folder of them that all tools share. Whoever writes an inset into the property <c>Inset</c> of a JSON
/// file makes it readable for all tools, whatever else the file holds.
/// </summary>
public sealed class InsetLibrary
{
    /// <summary>Of files that hold just an inset, without the dot.</summary>
    public const string Extension = "sccut";

    sealed record InsetFile(TracedInset? Inset);
    static readonly JsonSerializerOptions Json = new() { WriteIndented = false, Converters = { new JsonStringEnumConverter() } };

    readonly string folder;
    public InsetLibrary(string folder) => this.folder = folder;
    /// <summary>The library of the user.</summary>
    public static InsetLibrary Shared { get; } = new(System.IO.Path.Combine(CraftPreferences.DataFolder, "Cutouts"));

    public IReadOnlyList<InsetEntry> Entries()
    {
        try
        {
            return !Directory.Exists(folder) ? Array.Empty<InsetEntry>() : Directory.EnumerateFiles(folder, "*." + Extension).Select(f => new InsetEntry(System.IO.Path.GetFileNameWithoutExtension(f), f)).OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<InsetEntry>(); }
    }

    public bool Contains(string name) => File.Exists(PathOf(name));

    /// <summary>Keeps an inset under its name, in place of an earlier one.</summary>
    public string Add(TracedInset inset)
    {
        Directory.CreateDirectory(folder);
        string path = PathOf(inset.Name);
        Write(path, inset);
        return path;
    }

    public void Remove(string name) => File.Delete(PathOf(name));

    string PathOf(string name)
    {
        var safe = string.Concat(name.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' ? '_' : c)).Trim(' ', '.');
        return System.IO.Path.Combine(folder, $"{(safe.Length > 0 ? safe : "Traced shape")}.{Extension}");
    }

    public static void Write(string path, TracedInset inset) => File.WriteAllText(path, JsonSerializer.Serialize(new InsetFile(inset), Json));

    /// <exception cref="JsonException">The file holds no usable inset.</exception>
    public static TracedInset Read(string path) =>
        TracedInset.Limited(JsonSerializer.Deserialize<InsetFile>(File.ReadAllText(path), Json)?.Inset) ?? throw new JsonException("The file does not contain a traced shape.");
}
