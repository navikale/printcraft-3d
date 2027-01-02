using System.Windows;

namespace PrintCraft3D.TiltBins;

public sealed class TiltBinsPlugin : IWorkspaceToolPlugin
{
    public string Id => "printcraft3d.tilt-bins";
    public string Name => "Tilt-Out Bins";
    public string Version { get; } = Updates.AppVersion.Of(typeof(TiltBinsPlugin).Assembly);
    public string Description => "Design cabinets with bins that tilt out. They lock onto each other on a grid, with grips, patterns, labels and locks.";
    public string Icon => "M4,3 H20 V21 H4 Z M4,7 H20 M7,18 L3,10 H15 L17,18 Z M6,12 H12";
    public IReadOnlyList<string> FileExtensions { get; } = new[] { "sctilt" };
    public IToolWorkspace CreateWorkspace() => new TiltWorkspace();
    public FrameworkElement CreateView() => CreateWorkspace().View;
}
