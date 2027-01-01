using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.Interaction;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Features;
using PrintCraft3D.ShapeTracer.Geometry;
using PrintCraft3D.ShapeTracer.Imaging;

namespace PrintCraft3D.ShapeTracer;

/// <summary>What the tool needs from its surroundings.</summary>
/// <param name="DataFolder">Folder for unsaved work.</param>
/// <param name="Library">Where finished insets go.</param>
public sealed record ShapeTracerPorts(IUserInteraction User, ITextOutlines Text, IPhotoCodec Photos, string DataFolder, InsetLibrary Library);

/// <summary>Puts the tool together. This is the only place that knows every slice.</summary>
public sealed class ShapeTracerModule
{
    public ShapeTracerModule(ShapeTracerPorts ports)
    {
        var studio = new TraceStudio(ports.Photos);
        var models = new TraceModelBuilder(ports.Text, studio);
        var arranger = new Arranger(models);
        var items = new ItemsFeature(models, arranger);
        var commands = new CommandDispatcher<TraceDocument>().Use(new UndoableEdit()).Add(new IFeature<TraceDocument>[] { new PhotoFeature(studio, arranger), items, new FillFeature(models, items), new SplitFeature(models), new MergeFeature(models) });
        Session = new(commands, new FileTraceStore(ports.DataFolder), ports.User, models, studio, ports.Library);
    }

    public TraceSession Session { get; }
    public IReadOnlyList<ITraceExporter> Exporters { get; } = new ITraceExporter[] { new ThreeMfExporter(), new StlExporter(), new PieceKitExporter(), new TestPieceExporter(), new SvgExporter() };
}
