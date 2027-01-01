using PrintCraft3D.TiltBins.Editing;
using PrintCraft3D.TiltBins.Features;
using PrintCraft3D.TiltBins.Features.Export;
using PrintCraft3D.TiltBins.Features.Presets;
using PrintCraft3D.TiltBins.Features.Projects;
using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.TiltBins;

/// <summary>What the tool needs from its surroundings.</summary>
/// <param name="DataFolder">Folder for unsaved work.</param>
public sealed record TiltBinsPorts(IUserInteraction User, ITextOutlines Text, string DataFolder);

/// <summary>Puts the tool together. This is the only place that knows every slice.</summary>
public sealed class TiltBinsModule
{
    public TiltBinsModule(TiltBinsPorts ports)
    {
        var commands = new CommandDispatcher<TiltDocument>().Use(new UndoableEdit()).Add(new IFeature<TiltDocument>[] { new UnitsFeature(), new PresetsFeature() });
        Session = new(commands, new FileTiltStore(ports.DataFolder), ports.User, new(ports.Text));
    }

    public TiltSession Session { get; }
    public IReadOnlyList<ITiltExporter> Exporters { get; } = new ITiltExporter[] { new ThreeMfExporter(), new SelectedUnitExporter(), new PrintKitExporter() };
}
