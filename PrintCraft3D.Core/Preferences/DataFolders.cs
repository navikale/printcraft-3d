namespace PrintCraft3D;

/// <summary>Finds the data folder of the user, and brings along what the app saved under its earlier names.</summary>
public static class DataFolders
{
    public const string Name = "PrintCraft-3D", Variable = "PRINTCRAFT3D_DATA";
    // The latest first. The second text begins the ids of tools.
    static readonly (string Name, string Id)[] EarlierNames = { ("PrintCraft", "printcraft"), ("Craft3D", "craft3d") };

    /// <summary>To be called by the app when it starts, before anything reads the preferences. Tests and other programs leave the user's data alone.</summary>
    public static void Prepare()
    {
        if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 }) return;
        Environment.SetEnvironmentVariable(Variable, In(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)));
    }

    /// <summary>The folder for the app's data within another one. If only one of an earlier name exists, it is copied first and stays as it is.</summary>
    public static string In(string parent)
    {
        string folder = Path.Combine(parent, Name), partial = $"{folder}.{Guid.NewGuid():N}";
        var (name, id) = EarlierNames.FirstOrDefault(n => Directory.Exists(Path.Combine(parent, n.Name)));
        if (Directory.Exists(folder) || name is null) return folder;
        string earlier = Path.Combine(parent, name);
        try
        {
            Copy(earlier, partial);
            // The ids of tools and panels, and the DLLs of removed tools, have the new name too.
            foreach (var file in new[] { "open-tools.json", "panel-layout.json", "settings.json", "removed-tools.json" })
            {
                var path = Path.Combine(partial, file);
                if (File.Exists(path)) File.WriteAllText(path, Renamed(File.ReadAllText(path), name, id, isWithFiles: file == "removed-tools.json"));
            }
            // All at once, so that a copy that was interrupted is not taken for a complete one.
            Directory.Move(partial, folder);
            return folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { if (Directory.Exists(partial)) Directory.Delete(partial, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            // Another instance may have been faster. Otherwise nothing is lost, and the next start tries again.
            return Directory.Exists(folder) ? folder : earlier;
        }
    }

    static string Renamed(string json, string name, string id, bool isWithFiles)
    {
        json = json.Replace($"\"{id}.", "\"printcraft3d.").Replace($"\"{name}.", "\"PrintCraft3D.");
        return isWithFiles ? json.Replace($@"\{name}.", @"\PrintCraft3D.") : json;
    }

    static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var folder in Directory.GetDirectories(from)) Copy(folder, Path.Combine(to, Path.GetFileName(folder)));
    }
}
