using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PrintCraft3D.Shell;

/// <summary>The menu bar: the menus of the app, with the entries of the open tool in them.</summary>
sealed class MainMenu
{
    readonly Menu bar;
    readonly ToolHost tools;
    readonly DockArea docks;
    readonly IUnitPreferences units;
    readonly AppThemes themes;
    readonly Action openFiles, manageTools, exit;
    readonly Action<bool> about;

    /// <param name="about">Shows the version, and looks for a newer one right away if it is true.</param>
    public MainMenu(Menu bar, ToolHost tools, DockArea docks, IUnitPreferences units, AppThemes themes, Action openFiles, Action manageTools, Action exit, Action<bool> about) =>
        (this.bar, this.tools, this.docks, this.units, this.themes, this.openFiles, this.manageTools, this.exit, this.about) = (bar, tools, docks, units, themes, openFiles, manageTools, exit, about);

    /// <summary>Builds the menus for the open tool.</summary>
    public void Refresh()
    {
        // The entries of a tool can only be in one place, so they leave the old menus first.
        foreach (var old in bar.Items.OfType<MenuItem>()) old.Items.Clear();
        bar.Items.Clear();
        var own = (tools.ActiveWorkspace as IDockedWorkspace)?.Menus;
        var none = Array.Empty<Control>();
        var installed = tools.Tools.Where(t => t.IsLoaded).ToList();

        var file = new List<Control> { MenuEntry.Group("_New", installed.Select(t => MenuEntry.Create(t.Name, () => tools.New(t), tools.IsActive(t) ? "Ctrl+N" : null, IconOf(t.Instance)))), MenuEntry.Create("_Open…", openFiles, "Ctrl+O") };
        if (tools.ActiveTab is not null) file.Add(MenuEntry.Create("_Close", () => { if (tools.ActiveTab is { } tab) tools.Close(tab); }, "Ctrl+W"));
        Add("_File", file, own?.File ?? none, new Control[] { MenuEntry.Create("E_xit", exit, "Alt+F4") });

        Add("_Edit", own?.Edit ?? none);

        MenuItem Unit(string name, UnitSystem unit)
        {
            var item = MenuEntry.Create(name, () => units.SetUnitSystem(unit));
            item.IsChecked = units.CurrentUnit == unit;
            return item;
        }
        MenuItem Theme(string name, string id)
        {
            var item = MenuEntry.Create(name, () => themes.Choose(id));
            item.IsChecked = themes.Choice == id;
            return item;
        }
        MenuItem Accent(string name, string id)
        {
            var item = MenuEntry.Create(name, () => themes.ChooseAccent(id));
            item.IsChecked = themes.AccentChoice == id;
            if (themes.SampleOf(id) is { } color) item.Icon = new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(color) };
            return item;
        }
        var accents = Accents.All.Select(a => Accent(a.Name, a.Id)).Prepend<Control>(new Separator()).Prepend(Accent("Of the theme", Accents.OfTheme)).Append(new Separator()).Append(Accent("Same as Windows", Accents.FollowWindows));
        var view = new List<Control> { MenuEntry.Group("T_heme", AppThemes.All.Select(t => Theme(t.Name, t.Id)).Append<Control>(new Separator()).Append(Theme("Same as Windows", AppThemes.FollowWindows))), MenuEntry.Group("_Accent color", accents), MenuEntry.Group("_Units", new[] { Unit("Inches", UnitSystem.Inches), Unit("Millimeters", UnitSystem.Millimeters) }) };
        if (docks.Panes.Count > 0) view.Add(MenuEntry.Create("_Reset panel layout", docks.Reset));
        Add("_View", docks.Panes.Select(p => MenuEntry.Create($"{p.Title} panel", () => docks.Reveal(p))), own?.View ?? none, view);

        Add("_Tools", installed.Select(tool =>
        {
            var item = MenuEntry.Create(tool.Name, () => tools.Open(tool));
            item.IsChecked = tools.IsActive(tool);
            return item;
        }), new[] { MenuEntry.Create("_Manage tools…", manageTools) });

        // The tabs change often, so this one is filled when it opens.
        var window = Add("_Window", new[] { MenuEntry.Create("Next tab", () => tools.Step(1)) });
        window.SubmenuOpened += (_, _) =>
        {
            window.Items.Clear();
            window.Items.Add(MenuEntry.Create("_Next tab", () => tools.Step(1), "Ctrl+Tab"));
            window.Items.Add(MenuEntry.Create("_Previous tab", () => tools.Step(-1), "Ctrl+Shift+Tab"));
            if (tools.Tabs.Count > 0) window.Items.Add(new Separator());
            foreach (var tab in tools.Tabs)
            {
                // An underscore in a file name is not an access key.
                var item = MenuEntry.Create(tab.Title.Replace("_", "__"), () => tools.Show(tab));
                item.IsChecked = tab == tools.ActiveTab;
                window.Items.Add(item);
            }
        };

        Add("_Help", own?.Help ?? none, new[] { MenuEntry.Create("Check for _updates…", () => about(true)), MenuEntry.Create("_About PrintCraft-3D", () => about(false)) });
    }

    static string? IconOf(IToolPlugin? tool)
    {
        // The icon comes from the plugin, so it can be anything.
        try { return string.IsNullOrWhiteSpace(tool?.Icon) || System.Windows.Media.Geometry.Parse(tool.Icon) is null ? null : tool.Icon; }
        catch (FormatException) { return null; }
    }

    /// <summary>Adds a menu with separators between its groups, unless it would be empty.</summary>
    MenuItem Add(string header, params IEnumerable<Control>[] groups)
    {
        var menu = new MenuItem { Header = header };
        foreach (var group in groups.Select(g => g.ToList()).Where(g => g.Count > 0))
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            foreach (var entry in group) menu.Items.Add(entry);
        }
        if (menu.Items.Count > 0) bar.Items.Add(menu);
        return menu;
    }
}
