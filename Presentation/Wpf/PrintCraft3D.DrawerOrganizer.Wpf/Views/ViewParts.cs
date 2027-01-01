using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;

namespace PrintCraft3D.DrawerOrganizer.Views;

/// <summary>Marks a field that is filled with the XAML element of the same name.</summary>
[AttributeUsage(AttributeTargets.Field)]
sealed class PartAttribute : Attribute { }

/// <summary>
/// Loads layouts at runtime instead of compiling them: WPF caches compiled XAML by assembly name for the life of the
/// process, so a replaced plugin could otherwise show the layout of the version it replaced.
/// </summary>
static class ViewParts
{
    public static FrameworkElement Load(string resource)
    {
        using var stream = typeof(ViewParts).Assembly.GetManifestResourceStream(resource) ?? throw new FileNotFoundException($"{resource} is missing from the plugin.");
        return (FrameworkElement)XamlReader.Load(stream);
    }

    public static void Bind(object view, FrameworkElement root)
    {
        for (var type = view.GetType(); type != typeof(object) && type is not null; type = type.BaseType)
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(f => f.IsDefined(typeof(PartAttribute))))
                field.SetValue(view, root.FindName(field.Name) ?? throw new InvalidOperationException($"The layout has no element named {field.Name}."));
    }
}
