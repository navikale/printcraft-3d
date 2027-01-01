using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Bins;
using PrintCraft3D.DrawerOrganizer.Features.BlockedAreas;
using PrintCraft3D.DrawerOrganizer.Features.Clearances;
using PrintCraft3D.DrawerOrganizer.Features.Drawer;
using PrintCraft3D.DrawerOrganizer.Features.Export;
using PrintCraft3D.DrawerOrganizer.Features.Clips;
using PrintCraft3D.DrawerOrganizer.Features.Inserts;
using PrintCraft3D.DrawerOrganizer.Features.Labels;
using PrintCraft3D.DrawerOrganizer.Features.Lids;
using PrintCraft3D.DrawerOrganizer.Features.Lips;
using PrintCraft3D.DrawerOrganizer.Features.MergeBins;
using PrintCraft3D.DrawerOrganizer.Features.MoveBins;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Features.Projects;
using PrintCraft3D.DrawerOrganizer.Features.ResizeBins;
using PrintCraft3D.DrawerOrganizer.Features.Shapes;
using PrintCraft3D.DrawerOrganizer.Features.Spacing;
using PrintCraft3D.DrawerOrganizer.Features.SplitBins;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Geometry;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.DrawerOrganizer;

/// <summary>What the drawer organizer needs from its surroundings.</summary>
/// <param name="DataFolder">Folder for unsaved work.</param>
public sealed record DrawerOrganizerPorts(IUserInteraction User, IRegionOperations Regions, ITextOutlines Text, IUnitPreferences Units, IRecentProject Recent, string DataFolder);

/// <summary>Puts the drawer organizer together. This is the only place that knows every slice.</summary>
public sealed class DrawerOrganizerModule
{
    public DrawerOrganizerModule(DrawerOrganizerPorts ports)
    {
        Fillets = new JointFillets(ports.Regions);
        var partitions = new PartitionSolids(ports.Regions);
        Meshes = new BinMeshes(ports.Text, ports.Regions, new OutlineBinMesher(partitions, Fillets), new RectangularBinMesher(partitions, Fillets));

        var sharedDivider = new SharedDividerResizer();
        var resizers = new BinResizers(new CompositeBinResizer(), sharedDivider, new SingleBinResizer());
        var commands = new CommandDispatcher<OrganizerDocument>().Use(new UndoableEdit()).Add(new IFeature<OrganizerDocument>[]
        {
            new DrawerFeature(), new ApplyGridFeature(), new DrawerSetsFeature(), new ClearancesFeature(ports.Units), new SpacingFeature(),
            new BinsFeature(), new AddBinFeature(ports.Units), new SetBinBoundsFeature(sharedDivider), new ExpandBinFeature(resizers), new NudgeBinFeature(resizers),
            new MergeBinsFeature(ports.User, ports.Regions), new SplitBinFeature(), new PartitionsFeature(), new LipsFeature(), new LabelsFeature(), new InsertsFeature(Meshes.Inserts), new LidsFeature(Meshes.Lids), new ClipsFeature(),
            new BinShapesFeature(), new DrawerShapesFeature(), new OutlinePointsFeature(), new BlockedAreasFeature()
        });
        Exporters = new IProjectExporter[] { new ThreeMfExporter(Meshes), new StlExporter(Meshes), new DxfExporter(Meshes), new SvgExporter(), new PrintKitExporter(Meshes) };

        var projects = new JsonProjectStore();
        Session = new(commands, new(projects, new FileWorkspaceStore(ports.DataFolder, projects), ports.Recent), resizers, ports.User);
    }

    public DrawerSession Session { get; }
    public BinMeshes Meshes { get; }
    public JointFillets Fillets { get; }
    public IReadOnlyList<IProjectExporter> Exporters { get; }
}
