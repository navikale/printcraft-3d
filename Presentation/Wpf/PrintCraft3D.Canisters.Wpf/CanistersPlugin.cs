using System.Windows;

namespace PrintCraft3D.Canisters;

public sealed class CanistersPlugin : IWorkspaceToolPlugin
{
    public string Id => "printcraft3d.canisters";
    public string Name => "Canisters & Trays";
    public string Version { get; } = Updates.AppVersion.Of(typeof(CanistersPlugin).Assembly);
    public string Description => "Design jars that screw, twist or snap onto each other, and open containers such as trays, pen holders and desk organizers.";
    public string Icon => "M6,3 H18 V7 H6 Z M4,7 H20 V21 H4 Z M4,11 H20 M4,17 H20";
    public IReadOnlyList<string> FileExtensions { get; } = new[] { "sccan" };
    public IToolWorkspace CreateWorkspace() => new CanisterWorkspace();
    public FrameworkElement CreateView() => CreateWorkspace().View;
}
