using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.Interaction;
using PrintCraft3D.StackableBins.Editing;
using PrintCraft3D.StackableBins.Features.Bins;
using PrintCraft3D.StackableBins.Features.Export;
using PrintCraft3D.StackableBins.Features.Frame;
using PrintCraft3D.StackableBins.Features.Presets;
using PrintCraft3D.StackableBins.Features.Projects;
using PrintCraft3D.StackableBins.Geometry;

namespace PrintCraft3D.StackableBins;

/// <summary>What the tool needs from its surroundings.</summary>
/// <param name="DataFolder">Folder for unsaved work.</param>
public sealed record StackableBinsPorts(IUserInteraction User, ITextOutlines Text, string DataFolder);

/// <summary>Puts the tool together. This is the only place that knows every slice.</summary>
public sealed class StackableBinsModule
{
    public StackableBinsModule(StackableBinsPorts ports)
    {
        var commands = new CommandDispatcher<StackDocument>().Use(new UndoableEdit()).Add(new IFeature<StackDocument>[] { new FrameFeature(), new BinsFeature(), new PresetsFeature(), new StackSetsFeature() });
        Session = new(commands, new FileStackStore(ports.DataFolder), ports.User, new(ports.Text));
    }

    public StackSession Session { get; }
    public IReadOnlyList<IStackExporter> Exporters { get; } = new IStackExporter[] { new ThreeMfExporter(), new SelectedBinExporter(), new PrintKitExporter() };
}
