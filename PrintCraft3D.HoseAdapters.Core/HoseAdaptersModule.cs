using PrintCraft3D.HoseAdapters.Editing;
using PrintCraft3D.HoseAdapters.Features;
using PrintCraft3D.HoseAdapters.Features.Export;
using PrintCraft3D.HoseAdapters.Features.Presets;
using PrintCraft3D.HoseAdapters.Features.Projects;
using PrintCraft3D.Commands;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.HoseAdapters;

/// <summary>What the tool needs from its surroundings.</summary>
/// <param name="DataFolder">Folder for unsaved work.</param>
public sealed record HoseAdaptersPorts(IUserInteraction User, string DataFolder);

/// <summary>Puts the tool together. This is the only place that knows every slice.</summary>
public sealed class HoseAdaptersModule
{
    public HoseAdaptersModule(HoseAdaptersPorts ports)
    {
        var commands = new CommandDispatcher<AdapterDocument>().Use(new UndoableEdit()).Add(new IFeature<AdapterDocument>[] { new DesignsFeature(), new PresetsFeature() });
        Session = new(commands, new FileAdapterStore(ports.DataFolder), ports.User, new());
    }

    public AdapterSession Session { get; }
    public IReadOnlyList<IAdapterExporter> Exporters { get; } = new IAdapterExporter[] { new ThreeMfExporter(), new SelectedAdapterExporter(), new PrintKitExporter() };
}
