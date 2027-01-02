using System.Windows;

namespace PrintCraft3D.WoodworkingJigs;

public sealed class WoodworkingJigsPlugin : IWorkspaceToolPlugin
{
    public string Id => "printcraft3d.woodworkingjigs";
    public string Name => "Woodworking Jigs";
    public string Version { get; } = Updates.AppVersion.Of(typeof(WoodworkingJigsPlugin).Assembly);
    public string Description => "Design jigs for woodworking: drill guides, shelf pins, dowel joints, templates for handles and hinges, router templates with the offset of bit and bushing, setup blocks, pocket holes, holders and clamping blocks for glue-ups, and a radius gauge for calipers.";
    public string Icon => "M3,9 H21 V15 H3 Z M3,15 V19 H21 V15 M7.5,12 H7.6 M12,12 H12.1 M16.5,12 H16.6 M12,3 V7 M10.5,5.5 L12,7 13.5,5.5";
    public IReadOnlyList<string> FileExtensions { get; } = new[] { "scjig" };
    public IToolWorkspace CreateWorkspace() => new JigWorkspace();
    public FrameworkElement CreateView() => CreateWorkspace().View;
}
