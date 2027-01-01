using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;

namespace PrintCraft3D.ToolViews;

/// <summary>Icons in a square of 24 by 24 that mean the same in all tools.</summary>
static class Icons
{
    public const string Add = "M12,4 V20 M4,12 H20", Copy = "M8,8 H20 V20 H8 Z M4,16 V4 H16", Up = "M12,20 V5 M6,11 L12,5 18,11", Down = "M12,4 V19 M6,13 L12,19 18,13",
        Left = "M20,12 H5 M11,6 L5,12 11,18", Right = "M4,12 H19 M13,6 L19,12 13,18", Delete = "M4,7 H20 M9,7 V4 H15 V7 M7,7 L8,21 H16 L17,7 M10,11 V17 M14,11 V17";
}

/// <summary>Creates elements that follow the app theme.</summary>
static class Ui
{
    public static T Styled<T>(this T element, string style) where T : FrameworkElement
    {
        element.SetResourceReference(FrameworkElement.StyleProperty, style);
        return element;
    }

    public static T Spaced<T>(this T element, double left, double top, double right, double bottom) where T : FrameworkElement
    {
        element.Margin = new(left, top, right, bottom);
        return element;
    }

    public static T Docked<T>(this T element, Dock dock) where T : UIElement
    {
        DockPanel.SetDock(element, dock);
        return element;
    }

    public static TextBlock Text(string text, string style) => new TextBlock { Text = text }.Styled(style);

    public static StackPanel Stack(params UIElement[] children) => Fill(new StackPanel(), children);
    public static StackPanel Across(params UIElement[] children) => Fill(new StackPanel { Orientation = Orientation.Horizontal }, children);

    public static T Fill<T>(T panel, IEnumerable<UIElement> children) where T : Panel
    {
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }

    public static Path Icon(string data) => new Path { Data = System.Windows.Media.Geometry.Parse(data) }.Styled("Icon");

    public static Button Button(object content, Action click, string? style = null, string? tip = null)
    {
        var button = new Button { Content = content, ToolTip = tip };
        if (style is not null) button.Styled(style);
        if (tip is not null) AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Buttons with icons side by side, such as those below a list.</summary>
    public static StackPanel ToolRow(params Button[] buttons) => Across(buttons).Spaced(0, 0, 0, PropertyRow.Gap);

    public static Button RowTool(string icon, string tip, Action click, bool isDangerous = false)
    {
        var button = Button(Icon(icon), click, "ActionButton", tip);
        if (isDangerous) button.SetResourceReference(Control.ForegroundProperty, "DangerText");
        return button;
    }

    /// <summary>A button with an icon for the toolbar.</summary>
    public static Button Tool(string icon, string tip, Action click) => Button(Icon(icon), click, "ToolbarButton", tip);
    public static Border ToolSeparator() => new Border().Styled("ToolbarSeparator");

    public static Visibility VisibleIf(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
