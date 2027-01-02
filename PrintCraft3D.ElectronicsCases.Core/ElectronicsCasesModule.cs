using PrintCraft3D.ElectronicsCases.Editing;
using PrintCraft3D.ElectronicsCases.Features;
using PrintCraft3D.ElectronicsCases.Features.Export;
using PrintCraft3D.ElectronicsCases.Features.Presets;
using PrintCraft3D.ElectronicsCases.Features.Projects;
using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.ElectronicsCases;

/// <summary>What the tool needs from its surroundings.</summary>
/// <param name="DataFolder">Folder for unsaved work.</param>
public sealed record ElectronicsCasesPorts(IUserInteraction User, ITextOutlines Text, string DataFolder);

/// <summary>Puts the tool together. This is the only place that knows every slice.</summary>
public sealed class ElectronicsCasesModule
{
    public ElectronicsCasesModule(ElectronicsCasesPorts ports)
    {
        var commands = new CommandDispatcher<EnclosureDocument>().Use(new UndoableEdit()).Add(new IFeature<EnclosureDocument>[] { new DesignsFeature(), new PresetsFeature() });
        Session = new(commands, new FileEnclosureStore(ports.DataFolder), ports.User, new(ports.Text));
    }

    public EnclosureSession Session { get; }
    public IReadOnlyList<IEnclosureExporter> Exporters { get; } = new IEnclosureExporter[] { new ThreeMfExporter(), new SelectedEnclosureExporter(), new PrintKitExporter() };
}
