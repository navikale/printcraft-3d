using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;

namespace PrintCraft3D;

/// <summary>A panel of a tool. The app docks it at a side of the document, where the user can move, hide and close it.</summary>
public sealed class ToolPane
{
    readonly Action? picked;

    /// <param name="id">Unique within the tool. The place of the panel is remembered by it.</param>
    /// <param name="content">The app adds the title and scrolling.</param>
    /// <param name="picked">Called when the user brings the panel to the front.</param>
    public ToolPane(string id, string title, FrameworkElement content, Action? picked = null) => (Id, Title, Content, this.picked) = (id, title, content, picked);

    public string Id { get; }
    public string Title { get; }
    public FrameworkElement Content { get; }
    public void OnPicked() => picked?.Invoke();
}

/// <summary>What a tool adds to the menus of the app: menu items and separators.</summary>
public sealed record WorkspaceMenus(IReadOnlyList<Control> File, IReadOnlyList<Control> Edit, IReadOnlyList<Control> View, IReadOnlyList<Control> Help);

/// <summary>Optional contract for tools with docked panels, menus and a status line. <see cref="IToolWorkspace.HeaderContent"/> is their part of the toolbar.</summary>
public interface IDockedWorkspace : IToolWorkspace
{
    /// <summary>The first one is in front at the first start.</summary>
    IReadOnlyList<ToolPane> Panes { get; }
    WorkspaceMenus Menus { get; }
    string Status { get; }
    event Action? StatusChanged;

    /// <summary>Gets the keys pressed anywhere in the window while the tool is open, except those the app uses itself.</summary>
    void HandleKey(KeyEventArgs e);

    /// <summary>The colors have changed. Only needed for drawings, since elements follow their resource references.</summary>
    void OnThemeChanged() { }
}

/// <summary>Creates menu items that follow the theme.</summary>
public static class MenuEntry
{
    /// <param name="keys">Shown next to the text. The key itself is handled elsewhere.</param>
    /// <param name="icon">Path data in a 24 by 24 square.</param>
    public static MenuItem Create(string header, Action click, string? keys = null, string? icon = null)
    {
        var item = new MenuItem { Header = header, InputGestureText = keys ?? "" };
        if (icon is not null)
        {
            var path = new Path { Data = System.Windows.Media.Geometry.Parse(icon) };
            path.SetResourceReference(FrameworkElement.StyleProperty, "Icon");
            (path.Width, path.Height) = (14, 14);
            item.Icon = path;
        }
        item.Click += (_, _) => click();
        return item;
    }

    public static MenuItem Group(string header, IEnumerable<Control> entries)
    {
        var item = new MenuItem { Header = header };
        foreach (var entry in entries) item.Items.Add(entry);
        return item;
    }
}
