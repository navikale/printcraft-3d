using PrintCraft3D.WoodworkingJigs.Editing;
using PrintCraft3D.WoodworkingJigs.Features;
using PrintCraft3D.WoodworkingJigs.Features.Export;
using PrintCraft3D.WoodworkingJigs.Features.Presets;
using PrintCraft3D.WoodworkingJigs.Features.Projects;
using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.WoodworkingJigs;

/// <summary>What the tool needs from its surroundings.</summary>
/// <param name="DataFolder">Folder for unsaved work.</param>
public sealed record WoodworkingJigsPorts(IUserInteraction User, ITextOutlines Text, string DataFolder);

/// <summary>Puts the tool together. This is the only place that knows every slice.</summary>
public sealed class WoodworkingJigsModule
{
    public WoodworkingJigsModule(WoodworkingJigsPorts ports)
    {
        var commands = new CommandDispatcher<JigDocument>().Use(new UndoableEdit()).Add(new IFeature<JigDocument>[] { new DesignsFeature(), new PresetsFeature() });
        Session = new(commands, new FileJigStore(ports.DataFolder), ports.User, new(ports.Text));
    }

    public JigSession Session { get; }
    public IReadOnlyList<IJigExporter> Exporters { get; } = new IJigExporter[] { new ThreeMfExporter(), new SelectedJigExporter(), new PrintKitExporter(), new PaperExporter() };
}
