using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Features.Bins;
using PrintCraft3D.DrawerOrganizer.Features.BlockedAreas;
using PrintCraft3D.DrawerOrganizer.Features.Clearances;
using PrintCraft3D.DrawerOrganizer.Features.Drawer;
using PrintCraft3D.DrawerOrganizer.Features.MergeBins;
using PrintCraft3D.DrawerOrganizer.Features.MoveBins;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Features.ResizeBins;
using PrintCraft3D.DrawerOrganizer.Features.Shapes;
using PrintCraft3D.DrawerOrganizer.Features.Spacing;
using PrintCraft3D.DrawerOrganizer.Features.SplitBins;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;
using Xunit.Abstractions;

namespace PrintCraft3D.DrawerOrganizer.Tests;

public class DrawerShapeTests
{
    readonly ITestOutputHelper output;
    public DrawerShapeTests(ITestOutputHelper output) => this.output = output;

    public static IEnumerable<object[]> Kinds => Enum.GetValues<ShapeKind>().Where(k => k != ShapeKind.Drawer).Select(k => new object[] { k });

    static void Apply(Fixture f, params ICommand[] commands)
    {
        var result = f.Session.Execute(commands);
        Assert.True(result.Outcome == CommandOutcome.Applied, result.Message);
    }

    [Theory, MemberData(nameof(Kinds))]
    public void BinsAreFittedToEveryDrawer(ShapeKind kind)
    {
        using var f = new Fixture();
        Apply(f, new ResizeDrawer(300, 200));
        Apply(f, new SetDrawerShape(kind));
        f.AssertValid();
        Apply(f, new SetClearance(BinEdge.Left, .5, true));
        Apply(f, new ApplyGrid(4, 4, 1.2));
        f.AssertValid();
        double used = f.Project.Bins.Sum(b => Polygons.Area(BinOutlines.OuterOutline(b, f.Project))), available = Polygons.Area(DrawerArea.Of(f.Project).Usable);
        output.WriteLine($"{kind}: {f.Project.Bins.Count} bins use {used / available:P0}");
        Assert.InRange(used / available, .85, 1);
        Apply(f, new SetGridTrimming(false), new ApplyGrid());
        Assert.DoesNotContain(f.Project.Bins, b => b.IsShaped);
        f.AssertValid();
    }

    [Fact]
    public void ACutoutSplitsACellIntoTwoBins()
    {
        using var f = new Fixture();
        Apply(f, new ResizeDrawer(300, 200));
        Apply(f, new SetDrawerShape(ShapeKind.UShape), new EditDrawerShape(new(CutWidth: 60, CutDepth: 110)));
        Apply(f, new ApplyGrid(2, 1, 1.2));
        Assert.Equal(3, f.Project.Bins.Count);
        f.AssertValid();
    }

    [Theory, InlineData(BlockedKind.Rectangle), InlineData(BlockedKind.Circle)]
    public void BlockedAreasStayFree(BlockedKind kind)
    {
        using var f = new Fixture();
        Apply(f, new AddBlockedArea(kind));
        Apply(f, new SetBlockedArea(0, X: 100, Y: 50, Width: 14, Depth: 14, Clearance: 3));
        f.AssertValid();
        Apply(f, new ApplyGrid(3, 4, 1.2));
        f.AssertValid();
        Assert.DoesNotContain(f.Project.Bins, b => b.Area.IsCloserThan(2.7, f.Project.BlockedAreas[0].Area, 0));
    }

    [Fact]
    public void BinsCanBeDraggedAgainstACurvedWall()
    {
        using var f = new Fixture();
        Apply(f, new ResizeDrawer(200, 200));
        Apply(f, new SetDrawerShape(ShapeKind.Ellipse));
        Apply(f, new ApplyGrid(1, 1, 1.2));
        f.Project.Bins.Clear();
        f.Project.Bins.Add(f.Project.NewBin(80, 80, 40, 30));
        f.Session.BeginMove(0, f.Bin.X, f.Bin.Y);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        f.Session.ContinueMove(20, 24);
        output.WriteLine($"Planning took {clock.ElapsedMilliseconds} ms");
        Assert.True(((BinMoveGesture)f.Session.Gesture!).CanDrop);
        f.Session.CompleteGesture();
        f.AssertValid();
        Assert.InRange(f.Bin.X, 10, 35);
        // Nothing is left between the bin and the wall.
        Assert.False(Footprints.IsInBounds(f.Project, f.Bin, f.Bin.X - .2, f.Bin.Y - .2));
    }

    [Fact]
    public void EdgesStopAtASlantedWall()
    {
        using var f = new Fixture();
        Apply(f, new SetDrawerShape(ShapeKind.Triangle));
        f.Project.Bins.Clear();
        f.Project.Bins.Add(f.Project.NewBin(90, 0, 30, 30));
        f.Session.BeginResize(0, BinEdge.Back);
        f.Session.ContinueResize(200, 200);
        f.Session.CompleteGesture();
        f.AssertValid();
        Assert.True(f.Bin.Depth > 50);
        Assert.False(Footprints.IsInBounds(f.Project, f.Bin, f.Bin.X, f.Bin.Y + 2));
    }

    [Fact]
    public void BinsThatFollowTheDrawerAdaptToIt()
    {
        using var f = new Fixture();
        Apply(f, new SetDrawerShape(ShapeKind.Corners));
        Apply(f, new ApplyGrid(2, 2, 1.2));
        Assert.All(f.Project.Bins, b => Assert.True(b.FollowsDrawer));
        Apply(f, new EditDrawerShape(new(Style: CornerStyle.Chamfer, CornerWidth: 20, CornerDepth: 20)));
        f.AssertValid();
        Apply(f, new SetClearance(BinEdge.Left, 2, true));
        f.AssertValid();
        Apply(f, new SetGap(3));
        f.AssertValid();
        // In a rectangular drawer, the same bins fill their rectangles.
        Apply(f, new SetDrawerShape(ShapeKind.Rectangle));
        f.AssertValid();
        Assert.Equal(4, f.Project.Bins.Count);
        Assert.All(f.Project.Bins, b => Assert.Equal(b.Width * b.Depth, Polygons.Area(BinOutlines.Sharp(b, f.Project)), 3));
    }

    [Fact]
    public void AddBinFillsFreeSpaceInAShapedDrawer()
    {
        using var f = new Fixture();
        Apply(f, new SetDrawerShape(ShapeKind.Ellipse));
        Apply(f, new ApplyGrid(3, 3, 1.2));
        f.Session.SelectBin(0);
        int count = f.Project.Bins.Count;
        Apply(f, new DeleteBin());
        Apply(f, new AddBin());
        Assert.Equal(count, f.Project.Bins.Count);
        f.AssertValid();
    }

    [Fact]
    public void TheDrawerOutlineCanBeEdited()
    {
        using var f = new Fixture();
        Apply(f, new SetDrawerShape(ShapeKind.Custom));
        f.Session.BeginPointDrag(true, 1, insert: true);
        f.Session.ContinuePointDrag(150, 60);
        f.Session.CompleteGesture();
        Assert.Equal(5, OutlinePoints.Of(f.Session.Active, true).Count);
        f.AssertValid();
    }

    /// <summary>Set PRINTCRAFT3D_FUZZ_SEEDS, such as 100-200, to try others.</summary>
    public static IEnumerable<object[]> Seeds
    {
        get
        {
            var range = (Environment.GetEnvironmentVariable("PRINTCRAFT3D_FUZZ_SEEDS") ?? "1-12").Split('-').Select(int.Parse).ToArray();
            return Enumerable.Range(range[0], range[^1] - range[0] + 1).Select(i => new object[] { i });
        }
    }

    /// <summary>Whatever is done in whatever order, the layout stays valid and printable.</summary>
    [Theory, MemberData(nameof(Seeds))]
    public void RandomEditingKeepsTheLayoutValid(int seed)
    {
        using var f = new Fixture();
        var random = new Random(seed);
        double Size(double max) => Math.Round(random.NextDouble() * max, 1);
        T Any<T>() where T : struct, Enum { var values = Enum.GetValues<T>(); return values[random.Next(values.Length)]; }
        Apply(f, new ResizeDrawer(260, 180));
        Apply(f, new ApplyGrid());
        var log = new Queue<string>();
        int applied = 0;
        for (int step = 0; step < 130; step++)
        {
            int bin = random.Next(f.Project.Bins.Count);
            f.Session.SelectBin(bin);
            if (random.Next(4) == 0) f.Session.SelectBin(random.Next(f.Project.Bins.Count), extend: true);
            f.NextAnswer = random.Next(2) == 0 ? Interaction.Answer.Yes : Interaction.Answer.No;
            string done;
            int kind = random.Next(22);
            if (kind == 0)
            {
                f.Session.BeginMove(bin, f.Project.Bins[bin].X, f.Project.Bins[bin].Y);
                f.Session.ContinueMove(Size(260), Size(180));
                f.Session.CompleteGesture();
                done = "move";
            }
            else if (kind == 1)
            {
                f.Session.BeginResize(bin, Any<BinEdge>());
                f.Session.ContinueResize(Size(80) - 40, Size(80) - 40, Size(10));
                f.Session.CompleteGesture();
                done = "resize";
            }
            else
            {
                ICommand command = kind switch
                {
                    2 or 3 or 4 => new SetBinShape(Any<ShapeKind>()),
                    5 or 6 => new EditBinShape(new(random.Next(4), Any<CornerStyle>(), Size(30), Size(30), Size(40), Size(40), Size(20), Sides: random.Next(5, 13))),
                    7 => new TurnBin(), 8 => new FlipBin(random.Next(2) == 0), 9 => new SetBinRadius(Size(15)),
                    10 => new SetDrawerShape(Any<ShapeKind>()),
                    11 => new EditDrawerShape(new(random.Next(4), Any<CornerStyle>(), Size(60), Size(60), Size(100), Size(90))),
                    12 => new ApplyGrid(random.Next(1, 5), random.Next(1, 5)),
                    13 => new AddBin(), 14 => new AddPartition(Any<PartitionOrientation>()), 15 => new SplitBin(Any<PartitionOrientation>()),
                    16 or 17 => new MergeSelectedBins(), 18 => new AddBlockedArea(Any<BlockedKind>()),
                    19 => new SetBlockedArea(0, Size(260), Size(180), Size(30), Size(30), Size(4)),
                    20 => new SetClearance(Any<BinEdge>(), Size(3), random.Next(2) == 0),
                    _ => new ExpandBin(bin, Any<BinEdge>())
                };
                var result = f.Session.Execute(command);
                if (result.Outcome == CommandOutcome.Applied) applied++;
                done = $"{command} -> {result.Outcome} {result.Message}";
            }
            log.Enqueue(done);
            if (log.Count > 6) log.Dequeue();
            try { f.AssertValid(); }
            catch (Exception ex) { throw new Xunit.Sdk.XunitException($"Step {step}: {ex.Message}\n{string.Join("\n", log)}"); }
        }
        output.WriteLine($"{applied} commands applied, {f.Project.Bins.Count} bins left.");
    }
}
