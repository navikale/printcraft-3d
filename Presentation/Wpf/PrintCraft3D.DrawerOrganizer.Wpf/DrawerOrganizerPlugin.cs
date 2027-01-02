using System.Windows;

namespace PrintCraft3D.DrawerOrganizer;

public sealed class DrawerOrganizerPlugin : IWorkspaceToolPlugin
{
    public string Id => "printcraft3d.drawer-organizer";
    public string Name => "Drawer Organizer";
    public string Version { get; } = Updates.AppVersion.Of(typeof(DrawerOrganizerPlugin).Assembly);
    public string Description => "Lay out printable drawer bins, then export them as STL, 3MF, or a print kit.";
    public string Icon => "M3,4 H21 V20 H3 Z M12,4 V20 M3,11 H12 M12,14 H21";
    public IReadOnlyList<string> FileExtensions { get; } = new[] { "scproj", "json" };
    public IToolWorkspace CreateWorkspace() => new DrawerWorkspace();
    public FrameworkElement CreateView() => CreateWorkspace().View;
}
