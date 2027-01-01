using PrintCraft3D.Frames.Editing;
using PrintCraft3D.Frames.Features;
using PrintCraft3D.Frames.Features.Export;
using PrintCraft3D.Frames.Features.Presets;
using PrintCraft3D.Frames.Features.Projects;
using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.Frames;

/// <summary>What the tool needs from its surroundings.</summary>
/// <param name="DataFolder">Folder for unsaved work.</param>
public sealed record FramesPorts(IUserInteraction User, ITextOutlines Text, string DataFolder);

/// <summary>Puts the tool together. This is the only place that knows every slice.</summary>
public sealed class FramesModule
{
    public FramesModule(FramesPorts ports)
    {
        var commands = new CommandDispatcher<FrameDocument>().Use(new UndoableEdit()).Add(new IFeature<FrameDocument>[] { new FramesFeature(), new PresetsFeature() });
        Session = new(commands, new FileFrameStore(ports.DataFolder), ports.User, new(ports.Text));
    }

    public FrameSession Session { get; }
    public IReadOnlyList<IFrameExporter> Exporters { get; } = new IFrameExporter[] { new ThreeMfExporter(), new SelectedFrameExporter(), new PrintKitExporter() };
}
