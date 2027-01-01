using System.Text.Json;

namespace PrintCraft3D;

/// <summary>Preferences kept in a JSON file.</summary>
public sealed class JsonPreferences : IUnitPreferences, IViewPreferences, IRecentProject
{
    sealed record PreferencesFile(UnitSystem UnitSystem, string LastProjectPath = "", bool ShowsSizes = true, IReadOnlyDictionary<string, bool>? Sections = null);

    readonly string path;
    readonly Dictionary<string, bool> sections;

    public JsonPreferences(string path)
    {
        this.path = path;
        var saved = Load(path);
        CurrentUnit = saved?.UnitSystem ?? UnitSystem.Millimeters;
        LastProjectPath = saved?.LastProjectPath ?? "";
        ShowsSizes = saved?.ShowsSizes ?? true;
        sections = new(saved?.Sections ?? new Dictionary<string, bool>());
    }

    public UnitSystem CurrentUnit { get; private set; }
    public string LastProjectPath { get; private set; }
    public bool ShowsSizes { get; private set; }
    public event Action<UnitSystem>? UnitSystemChanged;
    public event Action? ShowsSizesChanged;

    public void SetUnitSystem(UnitSystem unit)
    {
        if (CurrentUnit == unit) return;
        CurrentUnit = unit;
        Save();
        UnitSystemChanged?.Invoke(unit);
    }

    public void SetShowsSizes(bool isShown)
    {
        if (ShowsSizes == isShown) return;
        ShowsSizes = isShown;
        Save();
        ShowsSizesChanged?.Invoke();
    }

    public bool? IsSectionOpen(string section) => sections.TryGetValue(section, out bool isOpen) ? isOpen : null;

    public void SetSectionOpen(string section, bool isOpen)
    {
        if (IsSectionOpen(section) == isOpen) return;
        sections[section] = isOpen;
        Save();
    }

    public void SetLastProjectPath(string projectPath)
    {
        LastProjectPath = projectPath;
        Save();
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new PreferencesFile(CurrentUnit, LastProjectPath, ShowsSizes, sections)));
        }
        catch (IOException) { }
    }

    static PreferencesFile? Load(string path)
    {
        try { return JsonSerializer.Deserialize<PreferencesFile>(File.ReadAllText(path)); }
        catch { return null; }
    }
}
