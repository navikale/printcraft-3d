using PrintCraft3D.HingedBoxes.Editing;
using PrintCraft3D.HingedBoxes.Features;
using PrintCraft3D.HingedBoxes.Features.Export;
using PrintCraft3D.HingedBoxes.Features.Presets;
using PrintCraft3D.HingedBoxes.Features.Projects;
using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.HingedBoxes;

/// <summary>What the tool needs from its surroundings.</summary>
/// <param name="DataFolder">Folder for unsaved work.</param>
public sealed record HingedBoxesPorts(IUserInteraction User, ITextOutlines Text, string DataFolder);

/// <summary>Puts the tool together. This is the only place that knows every slice.</summary>
public sealed class HingedBoxesModule
{
    public HingedBoxesModule(HingedBoxesPorts ports)
    {
        var commands = new CommandDispatcher<HingedDocument>().Use(new UndoableEdit()).Add(new IFeature<HingedDocument>[] { new BoxesFeature(), new PresetsFeature() });
        Session = new(commands, new FileHingedStore(ports.DataFolder), ports.User, new(ports.Text));
    }

    public HingedSession Session { get; }
    public IReadOnlyList<IHingedExporter> Exporters { get; } = new IHingedExporter[] { new ThreeMfExporter(), new SelectedBoxExporter(), new PrintKitExporter() };
}
