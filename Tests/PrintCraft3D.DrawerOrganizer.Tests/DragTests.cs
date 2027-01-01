using PrintCraft3D.DrawerOrganizer.Domain;
using PrintCraft3D.DrawerOrganizer.Features.MergeBins;
using PrintCraft3D.DrawerOrganizer.Features.MoveBins;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Features.ResizeBins;
using PrintCraft3D.DrawerOrganizer.Features.Drawer;
using PrintCraft3D.DrawerOrganizer.Layout;
using Xunit.Abstractions;

namespace PrintCraft3D.DrawerOrganizer.Tests;

/// <summary>Dragging bins and their edges: snapping, stopping, cancelling.</summary>
public sealed class DragTests
{
    readonly ITestOutputHelper output;
    public DragTests(ITestOutputHelper output) => this.output = output;

    /// <summary>A drawer of 300 × 200 with a gap of 2 and these bins.</summary>
    static Fixture With(bool shared, params (double X, double Y, double Width, double Depth)[] bins)
    {
        var f = new Fixture();
        f.Session.Execute(new ResizeDrawer(300, 200));
        (f.Project.Gap, f.Project.SharedDivider) = (2, shared);
        f.Project.Bins.Clear();
        foreach (var b in bins) f.Project.Bins.Add(f.Project.NewBin(b.X, b.Y, b.Width, b.Depth));
        return f;
    }

    static void Resize(Fixture f, double dx, double dy, double reach, params BinEdge[] edges)
    {
        f.Session.BeginResize(0, edges);
        f.Session.ContinueResize(dx, dy, reach);
        f.Session.CompleteGesture();
    }

    static BinMoveGesture Move(Fixture f, double x, double y, double reach)
    {
        f.Session.BeginMove(0, f.Bin.X, f.Bin.Y);
        f.Session.ContinueMove(x, y, reach);
        f.Session.CatchUpMove();
        return (BinMoveGesture)f.Session.Gesture!;
    }

    // ---- Resizing

    [Theory, InlineData(false), InlineData(true)]
    public void AnEdgeFollowsThePointerAgainAfterItWasStopped(bool shared)
    {
        using var f = With(shared, (0, 0, 60, 50), (100, 0, 60, 50));
        f.Session.BeginResize(0, BinEdge.Right);
        f.Session.ContinueResize(90, 0);
        Assert.Equal(98, f.Bin.Width, 2);
        f.Session.ContinueResize(20, 0);
        Assert.Equal(80, f.Bin.Width, 6);
        f.Session.CompleteGesture();
        f.AssertValid();
    }

    [Fact]
    public void EdgesLineUpWithOtherBins()
    {
        using var f = With(false, (0, 0, 60, 50), (0, 100, 75, 50));
        Resize(f, 13, 0, 4, BinEdge.Right);
        Assert.Equal(75, f.Bin.Width, 6);
    }

    [Fact]
    public void WithoutReachAnEdgeStaysAtThePointer()
    {
        using var f = With(false, (0, 0, 60, 50), (0, 100, 75, 50));
        Resize(f, 13, 0, 0, BinEdge.Right);
        Assert.Equal(73, f.Bin.Width, 6);
    }

    [Fact]
    public void TurningSnappingOffAppliesToDrags()
    {
        using var f = With(false, (0, 0, 60, 50), (0, 100, 75, 50));
        f.Session.SetSnap(false);
        Resize(f, 13, 0, 4, BinEdge.Right);
        Assert.Equal(73, f.Bin.Width, 6);
    }

    [Fact]
    public void ACornerResizesBothWaysAndStopsEachWayOnItsOwn()
    {
        using var f = With(false, (0, 0, 60, 50), (100, 0, 60, 200));
        Resize(f, 70, 30, 0, BinEdge.Right, BinEdge.Back);
        Assert.Equal(98, f.Bin.Width, 2);
        Assert.Equal(80, f.Bin.Depth, 6);
        f.AssertValid();
    }

    [Fact]
    public void ALockedCornerKeepsTheOppositeOneInPlace()
    {
        using var f = With(false, (100, 100, 60, 30));
        f.Bin.Shape = FootprintShape.Preset(ShapeKind.Ellipse, 60, 30) with { LockedRatio = 2 };
        Resize(f, -20, 0, 0, BinEdge.Left, BinEdge.Front);
        Assert.Equal((80, 90, 80, 40), (Math.Round(f.Bin.X, 6), Math.Round(f.Bin.Y, 6), Math.Round(f.Bin.Width, 6), Math.Round(f.Bin.Depth, 6)));
    }

    [Fact]
    public void ASharedDividerStopsAtBinsThatDoNotTakePart()
    {
        using var f = With(true, (100, 0, 60, 100), (162, 0, 60, 100), (0, 0, 78, 100), (230, 0, 40, 40));
        f.Session.BeginResize(1, BinEdge.Right);
        f.Session.ContinueResize(50, 0);
        f.Session.CompleteGesture();
        Assert.Equal(66, f.Project.Bins[1].Width, 6);
        // Without a neighbor at the divider, the next bin is still in the way.
        Resize(f, -90, 0, 0, BinEdge.Left);
        Assert.Equal((80, 80), (f.Project.Bins[0].X, f.Project.Bins[0].Width));
        f.AssertValid();
    }

    /// <summary>Two rows of two and a third bin in front, with walls between them. The second bin at the back is deeper than the first.</summary>
    static Fixture Stepped(double secondDepth = 60)
    {
        var f = With(false, (0, 0, 60, 50), (62, 0, 60, 50), (124, 0, 60, 50), (0, 52, 60, 50), (62, 52, 60, secondDepth));
        for (int i = 0; i < 5; i++) f.Session.Active.SelectedBins.Add(i);
        f.NextAnswer = Interaction.Answer.Yes;
        Assert.Equal(Commands.CommandOutcome.Applied, f.Session.Execute(new MergeSelectedBins()).Outcome);
        AssertPartitionsInside(f);
        return f;
    }

    static void AssertPartitionsInside(Fixture f)
    {
        foreach (var bin in f.Project.Bins)
            foreach (var part in bin.Partitions)
            {
                var across = LayoutAxis.CrossedBy(part.Orientation);
                double wall = f.Project.Wall, start = across.Other.Start(bin) + wall + part.Start;
                var spans = Geometry.BinOutlines.PartitionSpans(bin, f.Project, part.Orientation, across.Start(bin) + wall + part.Offset);
                Assert.True(spans.Any(s => start >= s.Start - 1 && start + part.Length <= s.End + 1), $"{part.Name} {part.Orientation} at {part.Offset:0.##}: {start:0.##} to {start + part.Length:0.##} leaves {string.Join(", ", spans)}");
            }
        f.AssertValid();
    }

    static double Reach(Fixture f) => f.Bin.Partitions.Where(p => p.Orientation == PartitionOrientation.Vertical).Max(p => f.Bin.Y + f.Project.Wall + p.Start + p.Length);

    [Fact]
    public void PartitionsOfMergedBinsEndAtTheStepThatResizingMakes()
    {
        using var f = Stepped();
        double before = Reach(f);
        // The deeper cell becomes shallower than the one beside it.
        f.Session.BeginResize(0, BinEdge.Back);
        f.Session.ContinueResize(0, -35);
        Assert.InRange(Reach(f), 70, 77 + f.Project.Radius);
        AssertPartitionsInside(f);
        f.Session.ContinueResize(0, 0);
        Assert.Equal(before, Reach(f), 3);
        f.Session.ContinueResize(0, -35);
        f.Session.CompleteGesture();
        Assert.Equal(102, f.Bin.Y + f.Bin.Depth, 3);
        Assert.InRange(Reach(f), 70, 77 + f.Project.Radius);
        AssertPartitionsInside(f);
        f.Session.Undo();
        Assert.Equal(before, Reach(f), 3);
    }

    static Fixture Merged(params (double X, double Y, double Width, double Depth)[] bins) => MergedAfter(_ => { }, bins);

    static Fixture MergedAfter(Action<Fixture> prepare, params (double X, double Y, double Width, double Depth)[] bins)
    {
        var f = With(false, bins);
        prepare(f);
        for (int i = 0; i < bins.Length; i++) f.Session.Active.SelectedBins.Add(i);
        f.NextAnswer = Interaction.Answer.Yes;
        Assert.Equal(Commands.CommandOutcome.Applied, f.Session.Execute(new MergeSelectedBins()).Outcome);
        AssertPartitionsInside(f);
        return f;
    }

    /// <summary>Where the partitions of one direction stand in the drawer: center line, start and end.</summary>
    static List<(double At, double Start, double End)> Lines(Fixture f, PartitionOrientation orientation)
    {
        var across = LayoutAxis.CrossedBy(orientation);
        double x = across.Start(f.Bin) + f.Project.Wall, y = across.Other.Start(f.Bin) + f.Project.Wall;
        return f.Bin.Partitions.Where(p => p.Orientation == orientation).Select(p => (x + p.Offset, y + p.Start, y + p.Start + p.Length)).OrderBy(l => l.Item1).ThenBy(l => l.Item2).ToList();
    }

    [Fact]
    public void MergingDoesNotDivideTheBinsBesideABoundary()
    {
        // The bin in the middle of the right column is narrower than the ones above and below it.
        using var f = Merged((90, 52, 56, 50), (141, 0, 75, 50), (148, 52, 68, 50), (141, 104, 75, 50));
        var line = Assert.Single(Lines(f, PartitionOrientation.Vertical));
        var rows = Lines(f, PartitionOrientation.Horizontal);
        Assert.Equal(2, rows.Count);
        Assert.Equal(147, line.At, 3);
        Assert.Equal(rows[0].At, line.Start, 3);
        Assert.Equal(rows[1].At, line.End, 3);
        // In line with the walls of the bin on the left.
        Assert.Equal((53, 101), (Math.Round(rows[0].At, 3), Math.Round(rows[1].At, 3)));
    }

    [Fact]
    public void ARectangleKeepsAllCompartmentsOfItsBins()
    {
        using var f = Merged((0, 0, 122, 50), (0, 52, 60, 50), (62, 52, 60, 50));
        Assert.False(f.Bin.IsComposite);
        var row = Assert.Single(Lines(f, PartitionOrientation.Horizontal));
        var line = Assert.Single(Lines(f, PartitionOrientation.Vertical));
        Assert.Equal((51, 2, 120), row);
        Assert.Equal((61, 51, 100), line);
    }

    [Fact]
    public void AMergedGridHasDividersFromWallToWall()
    {
        using var f = Merged((0, 0, 60, 50), (62, 0, 60, 50), (0, 52, 60, 50), (62, 52, 60, 50));
        Assert.Equal((61, 2, 100), Assert.Single(Lines(f, PartitionOrientation.Vertical)));
        Assert.Equal((51, 2, 120), Assert.Single(Lines(f, PartitionOrientation.Horizontal)));
    }

    [Theory, InlineData(50), InlineData(80)]
    public void PartitionsOfTheOriginalBinsStayInTheirCompartment(double secondDepth)
    {
        using var f = MergedAfter(f => f.Session.Execute(new AddPartition(PartitionOrientation.Horizontal)), (0, 0, 60, 50), (62, 0, 60, secondDepth));
        var seam = Assert.Single(Lines(f, PartitionOrientation.Vertical));
        var own = Assert.Single(Lines(f, PartitionOrientation.Horizontal));
        Assert.Equal(2, own.Start, 3);
        Assert.Equal(seam.At, own.End, 3);
    }

    [Theory, InlineData(0), InlineData(-35)]
    public void PartitionsContinueTheWallsOfASteppedBin(double change)
    {
        using var f = Stepped();
        double Center(PartitionOrientation o, int i) => f.Bin.Partitions.Where(p => p.Orientation == o).Select(p => p.Offset).OrderBy(v => v).ElementAt(i) + f.Project.Wall;
        double half = f.Project.Wall / 2;
        f.Session.BeginResize(0, BinEdge.Back);
        f.Session.ContinueResize(0, change);
        for (int i = 0; i < 2; i++)
        {
            // Beside the first step: the deeper cell's own wall. The other corner has a wall both above and beside it.
            Assert.Equal(change < 0 ? 60 - half : 62 + half, Center(PartitionOrientation.Vertical, 0), 3);
            Assert.Equal(122 - half, Center(PartitionOrientation.Vertical, 1), 3);
            Assert.Equal(50 - half, Center(PartitionOrientation.Horizontal, 0), 3);
            if (i == 0) f.Session.CompleteGesture();
        }
        AssertPartitionsInside(f);
    }

    [Fact]
    public void AStepCutsAPartitionInTwo()
    {
        using var f = With(false, (0, 0, 184, 50), (0, 52, 60, 50), (62, 52, 60, 60), (124, 52, 60, 50));
        for (int i = 0; i < 4; i++) f.Session.Active.SelectedBins.Add(i);
        f.NextAnswer = Interaction.Answer.No;
        f.Session.Execute(new MergeSelectedBins());
        f.Session.Execute(new AddPartition(PartitionOrientation.Horizontal));
        f.Session.Execute(new SetPartitionSize(Offset: 85));
        Assert.Single(f.Bin.Partitions);
        Resize(f, 0, -40, 0, BinEdge.Back);
        Assert.Equal(2, f.Bin.Partitions.Count);
        AssertPartitionsInside(f);
    }

    [Theory, InlineData(BinEdge.Left), InlineData(BinEdge.Right), InlineData(BinEdge.Front), InlineData(BinEdge.Back)]
    public void PartitionsOfMergedBinsStayInsideWhereverTheEdgesGo(BinEdge edge)
    {
        using var f = Stepped();
        var axis = edge.Axis();
        f.Session.BeginResize(0, edge);
        for (double d = -60; d <= 60; d += 7.3)
        {
            f.Session.ContinueResize(axis == LayoutAxis.X ? d : 0, axis == LayoutAxis.X ? 0 : d);
            AssertPartitionsInside(f);
        }
        f.Session.CompleteGesture();
        AssertPartitionsInside(f);
    }

    [Fact]
    public void PartitionsKeepTheirPlaceWhenOnlySomeCellsReachTheEdge()
    {
        // The front bin reaches further left than the one behind it.
        using var f = With(false, (0, 0, 122, 50), (20, 52, 102, 50));
        for (int i = 0; i < 2; i++) f.Session.Active.SelectedBins.Add(i);
        f.Session.Execute(new MergeSelectedBins());
        f.Session.Execute(new AddPartition(PartitionOrientation.Vertical));
        double At() => f.Bin.X + f.Bin.Partitions[0].Offset;
        double before = At();
        Resize(f, 40, 0, 0, BinEdge.Left);
        Assert.Equal(20, f.Bin.X, 3);
        Assert.Equal(before, At(), 3);
        AssertPartitionsInside(f);
    }

    [Fact]
    public void PartitionsOutsideOfMergedBinsAreCutOffOnTheNextChange()
    {
        using var f = Stepped(30);
        var part = f.Bin.Partitions.Where(p => p.Orientation == PartitionOrientation.Vertical).MaxBy(p => p.Length)!;
        part.Length = 98;
        f.Session.Execute(new SetSharedDivider(true));
        AssertPartitionsInside(f);
    }

    [Fact]
    public void GuidesLeaveOutBinsThatMoveAlong()
    {
        using var f = With(true, (0, 0, 60, 50), (62, 0, 60, 50), (0, 52, 60, 50), (62, 52, 60, 50), (0, 120, 75, 50));
        var gesture = f.Session.BeginResize(0, BinEdge.Right);
        f.Session.ContinueResize(8, 0, 3);
        Assert.Empty(gesture.Guides);
        f.Session.ContinueResize(14, 0, 3);
        Assert.Single(gesture.Guides);
        Assert.Equal(75, gesture.Bin.Width, 6);
    }

    [Fact]
    public void ASharedDividerMovesBothBins()
    {
        using var f = With(true, (0, 0, 60, 50), (62, 0, 60, 50));
        Resize(f, 10, 0, 0, BinEdge.Right);
        Assert.Equal((70, 72, 50), (f.Bin.Width, f.Project.Bins[1].X, f.Project.Bins[1].Width));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void PartitionsStayWhereTheyAreWhenALowEdgeMoves(bool shared)
    {
        using var f = With(shared, (100, 0, 80, 50));
        f.Session.Execute(new AddPartition(PartitionOrientation.Vertical));
        double before = f.Bin.X + f.Bin.Partitions[0].Offset;
        Resize(f, -30, 0, 0, BinEdge.Left);
        Assert.Equal(before, f.Bin.X + f.Bin.Partitions[0].Offset, 6);
        Resize(f, 15, 0, 0, BinEdge.Left);
        Assert.Equal(before, f.Bin.X + f.Bin.Partitions[0].Offset, 6);
    }

    [Fact]
    public void SmallDifferencesBetweenNeighborsAreKept()
    {
        using var f = With(false, (0, 0, 60, 50), (62, 0, 60, 50));
        Resize(f, 0, 1, 0, BinEdge.Back);
        Assert.Equal((51, 50), (f.Bin.Depth, f.Project.Bins[1].Depth));
        f.Session.Execute(new NudgeBin(BinEdge.Back, .1, Resize: true));
        Assert.Equal(51.1, f.Bin.Depth, 6);
        Assert.Equal(50, f.Project.Bins[1].Depth, 6);
    }

    // ---- Moving

    [Fact]
    public void AMovedBinLinesUpInFreeSpace()
    {
        using var f = With(false, (0, 0, 60, 50), (100, 100, 80, 50));
        var move = Move(f, 103, 20, 5);
        Assert.Equal((100, 20), move.Landing);
        Assert.NotEmpty(move.Guides);
        f.Session.CompleteGesture();
        Assert.Equal((100, 20), (f.Bin.X, f.Bin.Y));
        // The right edges, 180 - 60.
        Assert.Equal(120, Move(f, 118, 20, 5).Landing!.Value.X, 6);
    }

    [Fact]
    public void ACloserPointerWinsOverTheOldPlace()
    {
        using var f = With(false, (0, 0, 60, 50), (100, 100, 60, 50));
        Assert.Equal((90, 20), Move(f, 90, 20, 5).Landing);
    }

    [Fact]
    public void WithoutReachABinStaysAtThePointer()
    {
        using var f = With(false, (0, 0, 60, 50), (100, 100, 80, 50));
        Assert.Equal((103, 20), Move(f, 103, 20, 0).Landing);
    }

    [Fact]
    public void ASlightOverlapMovesTheBinAsideAndNotItsNeighbor()
    {
        using var f = With(false, (0, 0, 60, 50), (100, 100, 80, 50));
        var move = Move(f, 45, 110, 0);
        Assert.Equal((38, 110), move.Landing);
        Assert.Empty(move.Displaced);
    }

    [Fact]
    public void EqualBinsSwapPlaces()
    {
        using var f = With(false, (0, 0, 149, 99), (151, 0, 149, 99), (0, 101, 149, 99), (151, 101, 149, 99));
        Move(f, 148, 4, 6);
        f.Session.CompleteGesture();
        Assert.Equal((151, 0, 0, 0), (f.Bin.X, f.Bin.Y, f.Project.Bins[1].X, f.Project.Bins[1].Y));
        f.AssertValid();
    }

    // ---- Typed values

    [Fact]
    public void TypedValuesAreKeptExactly()
    {
        using var f = With(false, (10, 10, 60, 50), (100, 100, 60, 50));
        f.Session.Execute(new SetBinBounds(X: 33.3));
        Assert.Equal((33.3, 10), (f.Bin.X, f.Bin.Y));
        f.Session.Execute(new SetBinBounds(X: 97));
        Assert.Equal((97, 10), (f.Bin.X, f.Bin.Y));
    }

    // ---- Undo and cancelling

    [Fact]
    public void ACancelledDragLeavesNothingBehind()
    {
        using var f = With(false, (0, 0, 60, 50));
        f.Session.Execute(new SetBinBounds(X: 5));
        f.Session.Undo();
        var before = f.Session.Active.Snapshot();
        f.Session.BeginResize(0, BinEdge.Right);
        f.Session.ContinueResize(30, 0);
        f.Session.CancelGesture();
        Assert.Equal(before, f.Session.Active.Snapshot());
        Move(f, 80, 80, 0);
        f.Session.CancelGesture();
        Assert.Equal(before, f.Session.Active.Snapshot());
        // Neither did it cost the redo step, and nor does a press without a drag.
        f.Session.BeginResize(0, BinEdge.Right);
        f.Session.CompleteGesture();
        f.Session.Redo();
        Assert.Equal(5, f.Bin.X, 6);
    }

    [Fact]
    public void ADragIsOneStepToUndo()
    {
        using var f = With(false, (0, 0, 60, 50));
        f.Session.BeginResize(0, BinEdge.Right);
        for (int i = 1; i <= 20; i++) f.Session.ContinueResize(i, 0);
        f.Session.CompleteGesture();
        Assert.Equal(80, f.Bin.Width, 6);
        f.Session.Undo();
        Assert.Equal(60, f.Bin.Width, 6);
    }

    // ---- Speed

    [Theory, InlineData(3, 3, false), InlineData(6, 8, false), InlineData(4, 5, true)]
    public void DragsKeepUp(int rows, int columns, bool shaped)
    {
        using var f = new Fixture();
        f.Session.Execute(new ResizeDrawer(500, 400));
        if (shaped) f.Session.Execute(new Features.Shapes.SetDrawerShape(ShapeKind.Trapezoid));
        f.Session.Execute(new ApplyGrid(rows, columns, 1.2));
        var worst = (Move: 0.0, Resize: 0.0);
        double total = 0;
        for (int i = 0; i < 40; i++)
        {
            f.Session.BeginMove(0, f.Project.Bins[0].X, f.Project.Bins[0].Y);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            f.Session.ContinueMove(20 + i * 9, 20 + i * 6, 4);
            worst.Move = Math.Max(worst.Move, clock.Elapsed.TotalMilliseconds);
            total += clock.Elapsed.TotalMilliseconds;
            f.Session.CancelGesture();
        }
        f.Session.BeginResize(rows * columns / 2 < f.Project.Bins.Count ? rows * columns / 2 : 0, BinEdge.Right, BinEdge.Back);
        for (int i = 0; i < 40; i++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            f.Session.ContinueResize(i * 2, i * 1.5, 4);
            worst.Resize = Math.Max(worst.Resize, clock.Elapsed.TotalMilliseconds);
        }
        f.Session.CompleteGesture();
        output.WriteLine($"{f.Project.Bins.Count} bins: moving {total / 40:0.0} ms on average, {worst.Move:0} at most; resizing {worst.Resize:0} at most");
        f.AssertValid();
    }
}
