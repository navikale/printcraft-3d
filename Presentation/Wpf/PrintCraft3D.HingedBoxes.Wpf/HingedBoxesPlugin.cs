using System.Windows;

namespace PrintCraft3D.HingedBoxes;

public sealed class HingedBoxesPlugin : IWorkspaceToolPlugin
{
    public string Id => "printcraft3d.hinged-boxes";
    public string Name => "Hinged Boxes";
    public string Version { get; } = Updates.AppVersion.Of(typeof(HingedBoxesPlugin).Assembly);
    public string Description => "Design hinged boxes with latches and a gasket, and inserts for batteries, coin cells and parts.";
    public string Icon => "M4,11 H20 V20 H4 Z M4,11 V7 A2,2 0 0 1 6,5 H18 A2,2 0 0 1 20,7 V11 M7,9 V14 H10 V9 Z M14,9 V14 H17 V9 Z";
    public IReadOnlyList<string> FileExtensions { get; } = new[] { "scbox" };
    public IToolWorkspace CreateWorkspace() => new HingedWorkspace();
    public FrameworkElement CreateView() => CreateWorkspace().View;
}
