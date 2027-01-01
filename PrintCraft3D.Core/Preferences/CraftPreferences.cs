namespace PrintCraft3D;

/// <summary>
/// The app-wide preferences, shared by the host and every tool. New code should take <see cref="IUnitPreferences"/> or
/// <see cref="IRecentProject"/> instead and be given <see cref="Shared"/>.
/// </summary>
public static class CraftPreferences
{
    /// <summary>Per-user data folder. Set PRINTCRAFT3D_DATA to use a different one.</summary>
    public static string DataFolder { get; } = Environment.GetEnvironmentVariable(DataFolders.Variable) is { Length: > 0 } custom
        ? custom : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), DataFolders.Name);

    public static JsonPreferences Shared { get; } = new(Path.Combine(DataFolder, "settings.json"));

    public static event Action<UnitSystem>? UnitSystemChanged
    {
        add => Shared.UnitSystemChanged += value;
        remove => Shared.UnitSystemChanged -= value;
    }
    public static UnitSystem CurrentUnit => Shared.CurrentUnit;
    public static string UnitLabel => Shared.Label();
    public static string LastProjectPath => Shared.LastProjectPath;
    public static string RecoveryProjectPath => Path.Combine(DataFolder, "last-session.scproj");
    public static double ToDisplay(double millimeters) => Shared.ToDisplay(millimeters);
    public static double ToMillimeters(double displayValue) => Shared.ToMillimeters(displayValue);
    public static string Format(double millimeters) => Shared.Format(millimeters);
    public static void SetUnitSystem(UnitSystem unit) => Shared.SetUnitSystem(unit);
    public static void SetLastProjectPath(string path) => Shared.SetLastProjectPath(path);
}
