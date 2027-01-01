using PrintCraft3D.Canisters.Editing;
using PrintCraft3D.Canisters.Features;
using PrintCraft3D.Canisters.Features.Export;
using PrintCraft3D.Canisters.Features.Presets;
using PrintCraft3D.Canisters.Features.Projects;
using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.Canisters;

/// <summary>What the tool needs from its surroundings.</summary>
/// <param name="DataFolder">Folder for unsaved work.</param>
public sealed record CanistersPorts(IUserInteraction User, ITextOutlines Text, string DataFolder);

/// <summary>Puts the tool together. This is the only place that knows every slice.</summary>
public sealed class CanistersModule
{
    public CanistersModule(CanistersPorts ports)
    {
        var commands = new CommandDispatcher<CanisterDocument>().Use(new UndoableEdit()).Add(new IFeature<CanisterDocument>[] { new CanistersFeature(), new PresetsFeature() });
        Session = new(commands, new FileCanisterStore(ports.DataFolder), ports.User, new(ports.Text));
    }

    public CanisterSession Session { get; }
    public IReadOnlyList<ICanisterExporter> Exporters { get; } = new ICanisterExporter[] { new ThreeMfExporter(), new SelectedCanisterExporter(), new PrintKitExporter() };
}
