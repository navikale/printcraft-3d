using System.Windows;

namespace PrintCraft3D.Shell;

/// <summary>Wraps a tool that only provides a view.</summary>
sealed class SimpleWorkspace : IToolWorkspace
{
    readonly IUnitPreferences units;
    readonly IUnitPreferenceAwareTool? unitAware;

    public SimpleWorkspace(IToolPlugin tool, IUnitPreferences units)
    {
        this.units = units;
        View = tool.CreateView();
        Title = tool.Name;
        unitAware = tool as IUnitPreferenceAwareTool;
        if (unitAware is null) return;
        unitAware.OnUnitSystemChanged(units.CurrentUnit);
        units.UnitSystemChanged += unitAware.OnUnitSystemChanged;
    }

    public FrameworkElement View { get; }
    public FrameworkElement? HeaderContent => null;
    public FrameworkElement? RailContent => null;
    public string Title { get; }
    public event Action<string>? TitleChanged { add { } remove { } }
    public void Close() { if (unitAware is not null) units.UnitSystemChanged -= unitAware.OnUnitSystemChanged; }
}
