using System.Windows;

namespace PrintCraft3D.Brackets;

public sealed class BracketsPlugin : IWorkspaceToolPlugin
{
    public string Id => "printcraft3d.brackets";
    public string Name => "Brackets and Holders";
    public string Version { get; } = Updates.AppVersion.Of(typeof(BracketsPlugin).Assembly);
    public string Description => "Design brackets, clips, clamps, hooks and cradles for boards, pipes, cables, electronics, cabinets and machines, with screws, keyholes, magnets, pegs, cleats, DIN rails and more to mount them.";
    public string Icon => "M4,3 H8 V16 H21 V20 H4 Z M8,8 L16,16 M6,6.5 V6.6 M6,11 V11.1 M13,18 H13.1 M18,18 H18.1";
    public IReadOnlyList<string> FileExtensions { get; } = new[] { "scbracket" };
    public IToolWorkspace CreateWorkspace() => new BracketWorkspace();
    public FrameworkElement CreateView() => CreateWorkspace().View;
}
