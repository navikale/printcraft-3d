using System.Windows;

namespace PrintCraft3D.ElectronicsCases;

public sealed class ElectronicsCasesPlugin : IWorkspaceToolPlugin
{
    public string Id => "printcraft3d.electronicscases";
    public string Name => "Electronics Cases";
    public string Version { get; } = Updates.AppVersion.Of(typeof(ElectronicsCasesPlugin).Assembly);
    public string Description => "Design cases for Raspberry Pi, Arduino, ESP32 and your own boards, with openings for every connector, posts or clips, vents, fans, snap-on, hinged or screwed lids, and mounts for walls, pegboards and DIN rails.";
    public string Icon => "M7,7 H17 V17 H7 Z M10.5,10.5 H13.5 V13.5 H10.5 Z M9.5,3.5 V7 M14.5,3.5 V7 M9.5,17 V20.5 M14.5,17 V20.5 M3.5,9.5 H7 M3.5,14.5 H7 M17,9.5 H20.5 M17,14.5 H20.5";
    public IReadOnlyList<string> FileExtensions { get; } = new[] { "sccase" };
    public IToolWorkspace CreateWorkspace() => new EnclosureWorkspace();
    public FrameworkElement CreateView() => CreateWorkspace().View;
}
