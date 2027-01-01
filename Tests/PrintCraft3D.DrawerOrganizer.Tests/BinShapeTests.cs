using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Features.Drawer;
using PrintCraft3D.DrawerOrganizer.Features.Export;
using PrintCraft3D.DrawerOrganizer.Features.Lips;
using PrintCraft3D.DrawerOrganizer.Features.MergeBins;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Features.ResizeBins;
using PrintCraft3D.DrawerOrganizer.Features.Shapes;
using PrintCraft3D.DrawerOrganizer.Features.SplitBins;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Tests;

public class BinShapeTests
{
    public static IEnumerable<object[]> Kinds => Enum.GetValues<ShapeKind>().Select(k => new object[] { k });

    static void Apply(Fixture f, params ICommand[] commands)
    {
        var result = f.Session.Execute(commands);
        Assert.True(result.Outcome == CommandOutcome.Applied, result.Message);
    }

    [Theory, MemberData(nameof(Kinds))]
    public void EveryShapeIsPrintable(ShapeKind kind)
    {
        using var f = new Fixture();
        Apply(f, new ApplyGrid(1, 2, 1.2));
        Apply(f, new SetBinShape(kind, AllBins: true));
        foreach (double radius in new[] { 0.0, 1, 5, 12 })
            foreach (var lip in new[] { LipContour.Inside, LipContour.Outside })
            {
                Apply(f, new SetPrintGeometry(Radius: radius));
                foreach (var bin in f.Project.Bins)
                {
                    (bin.Lip, bin.LipWalls, bin.LipWidth) = (lip, LipWalls.All, 1.5);
                    double volume = MeshCheck.AssertPrintable(f.Module.Meshes.Build(bin, f.Project), $"{kind} r{radius} {lip}");
                    var (outer, inner) = (BinOutlines.OuterOutline(bin, f.Project), BinOutlines.InnerOutline(bin, f.Project));
                    double shell = Polygons.Area(outer) * bin.Height - Polygons.Area(inner) * (bin.Height - f.Project.Floor);
                    Assert.InRange(volume, shell * .98, shell * 1.1);
                    if (!bin.IsShaped) continue;
                    foreach (var q in inner) Assert.True(Enumerable.Range(0, outer.Count).Min(i => Outlines.DistanceToSegment(q, outer[i], outer[(i + 1) % outer.Count])) > f.Project.Wall - .01);
                }
            }
    }

    [Theory, MemberData(nameof(Kinds))]
    public void PartitionsEndAtTheWalls(ShapeKind kind)
    {
        using var f = new Fixture();
        Apply(f, new ApplyGrid(1, 2, 1.2));
        Apply(f, new AddPartition(PartitionOrientation.Vertical));
        Apply(f, new AddPartition(PartitionOrientation.Horizontal));
        Apply(f, new SetBinShape(kind));
        f.AssertValid();
        Assert.NotEmpty(f.Bin.Partitions);
        var outer = BinOutlines.OuterOutline(f.Bin, f.Project);
        var mesh = f.Module.Meshes.Build(f.Bin, f.Project);
        // Nothing that belongs to a partition may come through the outside of the wall.
        foreach (var v in mesh.Vertices.Skip(mesh.SolidStarts[0])) Assert.True(Outlines.Contains(outer, (v.X, v.Y)), $"{kind}: {v}");
    }

    [Fact]
    public void AnOvalLeavesRoomInItsCornersButKeepsTheGap()
    {
        using var f = new Fixture();
        Apply(f, new ApplyGrid(1, 1, 1.2));
        Apply(f, new SetBinShape(ShapeKind.Ellipse));
        var small = f.Project.NewBin(f.Project.DrawerWidth - 14, 0, 14, 14);
        f.Project.Bins.Add(small);
        Assert.True(LayoutRules.IsValid(f.Project));
        DrawerFitter.SetBounds(small, new(f.Project.DrawerWidth - 60, 0, 60, 60));
        Assert.False(LayoutRules.IsValid(f.Project));
    }

    [Fact]
    public void TurningFourTimesChangesNothing()
    {
        using var f = new Fixture();
        Apply(f, new SetBinShape(ShapeKind.LShape), new EditBinShape(new(CutWidth: 20, CutDepth: 12)));
        Apply(f, new AddPartition(PartitionOrientation.Horizontal));
        Apply(f, new FlipBin(true));
        var before = ProjectJson.Serialize(f.Bin);
        double volume = MeshCheck.AssertPrintable(f.Module.Meshes.Build(f.Bin, f.Project), "L");
        for (int i = 0; i < 4; i++)
        {
            BinTurner.Turn(f.Project, f.Bin);
            Assert.Equal(volume, MeshCheck.AssertPrintable(f.Module.Meshes.Build(f.Bin, f.Project), "L"), 2);
        }
        foreach (bool sideways in new[] { true, false, true, false }) BinTurner.Flip(f.Project, f.Bin, sideways);
        var old = ProjectJson.Deserialize<Bin>(before)!;
        Assert.Equal(old.Shape, f.Bin.Shape);
        Assert.Equal(old.LipWalls, f.Bin.LipWalls);
        Assert.Equal((old.Partitions[0].Orientation, Math.Round(old.Partitions[0].Offset, 6), Math.Round(old.Partitions[0].Start, 6)),
            (f.Bin.Partitions[0].Orientation, Math.Round(f.Bin.Partitions[0].Offset, 6), Math.Round(f.Bin.Partitions[0].Start, 6)));
    }

    [Fact]
    public void TooNarrowShapesAreRefused()
    {
        using var f = new Fixture();
        Apply(f, new SetBinShape(ShapeKind.LShape));
        var before = f.Session.Active.Snapshot();
        Assert.Equal(CommandOutcome.Rejected, f.Session.Execute(new EditBinShape(new(CutDepth: f.Bin.Depth - 3))).Outcome);
        Assert.Equal(before, f.Session.Active.Snapshot());
        Apply(f, new EditBinShape(new(CutDepth: f.Bin.Depth - 8)));
        Assert.Equal(CommandOutcome.Rejected, f.Session.Execute(new SetPrintGeometry(Wall: 5)).Outcome);
    }

    [Fact]
    public void LockedProportionsSurviveResizing()
    {
        using var f = new Fixture();
        Apply(f, new SetBinShape(ShapeKind.Ellipse));
        Apply(f, new MakeBinRegular());
        Apply(f, new LockBinProportions(true));
        Assert.Equal(f.Bin.Width, f.Bin.Depth, 6);
        Apply(f, new SetBinBounds(Width: 24));
        Assert.Equal((28, 28), (Math.Round(f.Bin.Width, 6), Math.Round(f.Bin.Depth, 6)));
        f.Session.BeginResize(0, BinEdge.Right);
        f.Session.ContinueResize(4, 4);
        f.Session.CompleteGesture();
        Assert.Equal(32, f.Bin.Width, 2);
        Assert.Equal(f.Bin.Width, f.Bin.Depth, 6);
    }

    [Fact]
    public void ShapedBinsCanBeMergedAndSplit()
    {
        using var f = new Fixture();
        Apply(f, new ApplyGrid(1, 3, 1.2));
        Apply(f, new SetBinShape(ShapeKind.LShape));
        double area = f.Project.Bins.Take(2).Sum(b => Polygons.Area(BinOutlines.Sharp(b, f.Project)));
        f.Session.SelectBin(0);
        f.Session.SelectBin(1, extend: true);
        Apply(f, new MergeSelectedBins());
        Assert.Equal(2, f.Project.Bins.Count);
        Assert.Equal(ShapeKind.Custom, f.Bin.Shape!.Kind);
        // The gap along the straight part of the L was filled.
        Assert.InRange(Polygons.Area(BinOutlines.Sharp(f.Bin, f.Project)) - area, 50, 160);
        f.AssertValid();
        Apply(f, new SplitBin(PartitionOrientation.Vertical));
        Assert.Equal(3, f.Project.Bins.Count);
        f.AssertValid();
    }

    [Fact]
    public void OvalsThatBarelyTouchAreNotMerged()
    {
        using var f = new Fixture();
        Apply(f, new ApplyGrid(1, 2, 1.2));
        Apply(f, new SetBinShape(ShapeKind.Ellipse, AllBins: true));
        f.Session.SelectBin(0);
        f.Session.SelectBin(1, extend: true);
        Assert.Equal(CommandOutcome.Cancelled, f.Session.Execute(new MergeSelectedBins()).Outcome);
        Assert.Equal(2, f.Project.Bins.Count);
        Assert.Equal(ShapeKind.Ellipse, f.Project.Bins[0].Shape!.Kind);
    }

    [Fact]
    public void CustomPointsCanBeDraggedAddedAndRemoved()
    {
        using var f = new Fixture();
        Apply(f, new ApplyGrid(1, 1, 1.2));
        f.Project.Snap = false;
        Apply(f, new SetBinBounds(Width: 100, Depth: 80, X: 20, Y: 10));
        Apply(f, new SetBinShape(ShapeKind.Custom));
        int Points() => OutlinePoints.Of(f.Session.Active, false).Count;
        Assert.Equal(4, Points());
        f.Session.BeginPointDrag(false, 1, insert: true);
        f.Session.ContinuePointDrag(140, 40);
        f.Session.CompleteGesture();
        Assert.Equal(5, Points());
        Assert.Equal(140, f.Bin.Area.Right, 6);
        f.AssertValid();
        // A point cannot leave the drawer.
        f.Session.BeginPointDrag(false, 2, insert: false);
        f.Session.ContinuePointDrag(400, 40);
        f.Session.CompleteGesture();
        Assert.Equal(140, f.Bin.Area.Right, 6);
        Apply(f, new DeleteOutlinePoint(false, 2));
        Assert.Equal(4, Points());
        f.Session.Undo();
        Assert.Equal(5, Points());
    }

    [Fact]
    public void EveryExporterWritesShapes()
    {
        using var f = new Fixture();
        Apply(f, new SetBinShape(ShapeKind.Polygon, AllBins: true));
        foreach (var exporter in f.Module.Exporters)
        {
            using var stream = new MemoryStream();
            exporter.Write(stream, f.Project);
            Assert.True(stream.Length > 500);
            if (exporter is SvgExporter) Assert.Equal(10, System.Text.Encoding.UTF8.GetString(stream.ToArray()).Split("<path").Length - 1);
        }
    }

    [Fact]
    public void ProjectsFromBeforeShapesStillOpen()
    {
        const string old = """{"Name":"Old","DrawerWidth":100,"DrawerDepth":80,"Rows":1,"Columns":1,"Lip":2,"LipWalls":0,"Bins":[{"Name":"B01","X":0,"Y":0,"Width":100,"Depth":80,"Height":30,"Partitions":[]}]}""";
        var project = ProjectJson.Restore(old);
        project.Normalize();
        Assert.False(project.HasShapes);
        Assert.False(project.Bins[0].HasOutline);
        Assert.True(LayoutRules.IsValid(project));
    }

    [Fact]
    public void ShapesSurviveSaving()
    {
        using var f = new Fixture();
        Apply(f, new SetBinShape(ShapeKind.Corners, AllBins: true), new EditBinShape(new(Corner: 2, Style: CornerStyle.Notch, CornerWidth: 8, CornerDepth: 6)));
        var copy = f.Project.Copy();
        Assert.Equal(BinOutlines.OuterOutline(f.Bin, f.Project), BinOutlines.OuterOutline(copy.Bins[f.Project.SelectedBin], copy));
    }

    [Theory]
    [InlineData(ShapeKind.Ellipse)]
    [InlineData(ShapeKind.Polygon)]
    [InlineData(ShapeKind.LShape)]
    public void ShapedBinsGetTheLipOnlyOnTheSelectedWalls(ShapeKind kind)
    {
        using var f = new Fixture();
        Apply(f, new SetBinShape(kind, AllBins: true));
        Apply(f, new ApplyLip(LipContour.Inside, LipWalls.Front | LipWalls.Left, 2, 2, AllBins: true));
        foreach (var bin in f.Project.Bins)
        {
            var rings = BinOutlines.Rings(bin, f.Project);
            var b = Polygons.Bounds(rings.Inner);
            var top = Polygons.Bounds(rings.InnerTop);
            Assert.True(top.X > b.X + 1 && top.Y > b.Y + 1, $"{bin.Name}: no lip on the front or left.");
            Assert.Equal(b.Right, top.Right, 3);
            Assert.Equal(b.Bottom, top.Bottom, 3);
        }
        f.AssertValid();
    }

    [Fact]
    public void BinsFollowingTheDrawerBecomePlainWhereNothingIsCutOff()
    {
        using var f = new Fixture();
        Apply(f, new SetDrawerShape(ShapeKind.Ellipse));
        Assert.Contains(f.Project.Bins, b => b.FollowsDrawer);
        Apply(f, new SetDrawerShape(ShapeKind.Rectangle));
        Assert.DoesNotContain(f.Project.Bins, b => b.FollowsDrawer);
    }
}
