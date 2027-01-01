using System.Windows;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;

namespace PrintCraft3D.Shell;

static class ToolIcon
{
    const string Fallback = "M12,2 L21,7 21,17 12,22 3,17 3,7 Z M12,12 L12,22 M3,7 L12,12 21,7";

    public static Path Of(IToolDescriptor? tool, double size)
    {
        System.Windows.Media.Geometry data;
        // The icon comes from the plugin, so it can be anything.
        try { data = System.Windows.Media.Geometry.Parse(string.IsNullOrWhiteSpace(tool?.Icon) ? Fallback : tool.Icon); }
        catch (FormatException) { data = System.Windows.Media.Geometry.Parse(Fallback); }
        var icon = new Path { Data = data };
        icon.SetResourceReference(FrameworkElement.StyleProperty, "Icon");
        (icon.Width, icon.Height) = (size, size);
        return icon;
    }
}
