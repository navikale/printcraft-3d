using PrintCraft3D.Brackets.Editing;
using PrintCraft3D.Brackets.Features;
using PrintCraft3D.Brackets.Features.Export;
using PrintCraft3D.Brackets.Features.Presets;
using PrintCraft3D.Brackets.Features.Projects;
using PrintCraft3D.Commands;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.Brackets;

/// <summary>What the tool needs from its surroundings.</summary>
/// <param name="DataFolder">Folder for unsaved work.</param>
public sealed record BracketsPorts(IUserInteraction User, string DataFolder);

/// <summary>Puts the tool together. This is the only place that knows every slice.</summary>
public sealed class BracketsModule
{
    public BracketsModule(BracketsPorts ports)
    {
        var commands = new CommandDispatcher<BracketDocument>().Use(new UndoableEdit()).Add(new IFeature<BracketDocument>[] { new DesignsFeature(), new PresetsFeature() });
        Session = new(commands, new FileBracketStore(ports.DataFolder), ports.User, new());
    }

    public BracketSession Session { get; }
    public IReadOnlyList<IBracketExporter> Exporters { get; } = new IBracketExporter[] { new ThreeMfExporter(), new SelectedBracketExporter(), new PrintKitExporter() };
}
