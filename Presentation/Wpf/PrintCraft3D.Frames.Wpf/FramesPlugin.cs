using System.Windows;

namespace PrintCraft3D.Frames;

public sealed class FramesPlugin : IWorkspaceToolPlugin
{
    public string Id => "printcraft3d.frames";
    public string Name => "Frames";
    public string Version { get; } = Updates.AppVersion.Of(typeof(FramesPlugin).Assembly);
    public string Description => "Design frames for photos, clocks, mirrors, signs, displays, canvases and more, with backs, stands and hangers.";
    public string Icon => "M3,3 H21 V21 H3 Z M7,7 H17 V17 H7 Z M3,3 L7,7 M21,3 L17,7 M21,21 L17,17 M3,21 L7,17";
    public IReadOnlyList<string> FileExtensions { get; } = new[] { "scframe" };
    public IToolWorkspace CreateWorkspace() => new FrameWorkspace();
    public FrameworkElement CreateView() => CreateWorkspace().View;
}
