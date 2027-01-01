using System.Globalization;

namespace PrintCraft3D;

/// <summary>The measurement units shown to the user. Stored geometry is always in millimeters.</summary>
public interface IUnitPreferences
{
    UnitSystem CurrentUnit { get; }
    event Action<UnitSystem>? UnitSystemChanged;
    void SetUnitSystem(UnitSystem unit);
}

/// <summary>What the 3D views of all tools show.</summary>
public interface IViewPreferences
{
    /// <summary>Sizes are written along the edges.</summary>
    bool ShowsSizes { get; }
    event Action? ShowsSizesChanged;
    void SetShowsSizes(bool isShown);

    /// <summary>True if the user left a section of a panel open, and null if they never touched it.</summary>
    bool? IsSectionOpen(string section);
    void SetSectionOpen(string section, bool isOpen);
}

/// <summary>The project that was saved or opened last.</summary>
public interface IRecentProject
{
    string LastProjectPath { get; }
    void SetLastProjectPath(string path);
}

public static class UnitConversion
{
    const double MillimetersPerInch = 25.4;

    public static string Label(this IUnitPreferences units) => units.CurrentUnit == UnitSystem.Inches ? "in" : "mm";
    public static double ToDisplay(this IUnitPreferences units, double millimeters) => units.CurrentUnit == UnitSystem.Inches ? millimeters / MillimetersPerInch : millimeters;
    public static double ToMillimeters(this IUnitPreferences units, double displayValue) => units.CurrentUnit == UnitSystem.Inches ? displayValue * MillimetersPerInch : displayValue;
    public static string Format(this IUnitPreferences units, double millimeters) => units.ToDisplay(millimeters).ToString("0.##", CultureInfo.InvariantCulture);
}
