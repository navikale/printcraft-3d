using System.Windows;

namespace PrintCraft3D.ShapeTracer;

public sealed class ShapeTracerPlugin : IWorkspaceToolPlugin
{
    public string Id => "printcraft3d.shape-tracer";
    public string Name => "Shape Tracer";
    public string Version { get; } = Updates.AppVersion.Of(typeof(ShapeTracerPlugin).Assembly);
    public string Description => "Trace tools from a photo on a sheet of paper, and make cutouts with finger grabs that fit the inserts of every tool.";
    public string Icon => "M4,8 V4 H8 M16,4 H20 V8 M20,16 V20 H16 M8,20 H4 V16 M8,16 L13,11 M12.5,8 A3,3 0 1 0 16,11.5 L14,11 13,10 Z";
    /// <summary>Photos are opened like projects.</summary>
    public IReadOnlyList<string> FileExtensions { get; } = new[] { "sctrace", "jpg", "jpeg", "png", "bmp", "heic", "webp" };
    public IToolWorkspace CreateWorkspace() => new ShapeTracerWorkspace();
    public FrameworkElement CreateView() => CreateWorkspace().View;
}
