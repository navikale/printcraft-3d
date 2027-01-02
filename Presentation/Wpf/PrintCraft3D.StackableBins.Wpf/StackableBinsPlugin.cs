using System.Windows;

namespace PrintCraft3D.StackableBins;

public sealed class StackableBinsPlugin : IWorkspaceToolPlugin
{
    public string Id => "printcraft3d.stackable-bins";
    public string Name => "Stackable Bins";
    public string Version { get; } = Updates.AppVersion.Of(typeof(StackableBinsPlugin).Assembly);
    public string Description => "Design bins that stack and latch, with openings, lids, labels, dividers and holes, or drawers in stacking sleeves.";
    public string Icon => "M3,3 H21 V9 H3 Z M3,9 H21 V15 H3 Z M3,15 H21 V21 H3 Z M9,6 H15 M9,12 H15 M9,18 H15";
    public IReadOnlyList<string> FileExtensions { get; } = new[] { "scstack" };
    public IToolWorkspace CreateWorkspace() => new StackWorkspace();
    public FrameworkElement CreateView() => CreateWorkspace().View;
}
