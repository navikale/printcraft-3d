using System.Windows;

namespace PrintCraft3D.HoseAdapters;

public sealed class HoseAdaptersPlugin : IWorkspaceToolPlugin
{
    public string Id => "printcraft3d.hoseadapters";
    public string Name => "Hose Adapters";
    public string Version { get; } = Updates.AppVersion.Of(typeof(HoseAdaptersPlugin).Assembly);
    public string Description => "Design adapters between hoses, pipes, vacuum cleaners, machines, fans, faucets and bottles, with sleeves, steps, barbs, threads, flanges, nozzles and bends in round, oval and rectangular shapes.";
    public string Icon => "M7,3.5 H17 V10 L14.5,14 V20.5 H9.5 V14 L7,10 Z M7,6.5 H17 M9.5,17 H14.5";
    public IReadOnlyList<string> FileExtensions { get; } = new[] { "scadapter" };
    public IToolWorkspace CreateWorkspace() => new AdapterWorkspace();
    public FrameworkElement CreateView() => CreateWorkspace().View;
}
