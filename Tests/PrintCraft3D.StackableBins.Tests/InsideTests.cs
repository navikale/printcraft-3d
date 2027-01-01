using PrintCraft3D.StackableBins.Features.Bins;
using PrintCraft3D.StackableBins.Features.Presets;

namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Moving dividers and groups of cells to other places.</summary>
public class InsideTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());
    static StackModel Build(StackProject p) => Builder.Build(ProjectLimits.Apply(p));
    static StackProject Of(StackKind kind, BinDesign bin)
    {
        var p = StackSets.All[0].Create();
        return p with { Drawers = p.Drawers with { IsUsed = kind == StackKind.Drawers }, FoldOut = p.FoldOut with { IsUsed = kind == StackKind.FoldOut }, Frame = p.Frame with { Width = 180, Depth = 160 }, Bins = Enumerable.Repeat(bin, 3).ToArray() };
    }
    static StackProject Moved(StackProject p, InsideStep step) => p with { Bins = p.Bins.Select((b, i) => i == step.Id.Owner ? b.With(step, SteppedStack.FrameOf(p, i)) : b).ToArray() };
    static bool IsSame(Rect2 a, Rect2 b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Width - b.Width) + Math.Abs(a.Height - b.Height) < .2;

    [Theory]
    [InlineData(StackKind.Bins, false)]
    [InlineData(StackKind.Bins, true)]
    [InlineData(StackKind.Drawers, false)]
    [InlineData(StackKind.FoldOut, false)]
    public void Dividers_go_where_they_are_dragged(StackKind kind, bool isAdjustable)
    {
        var bin = new BinDesign { Height = 60 };
        bin = isAdjustable ? bin with { Slots = new() { Layout = SlotLayout.LeftToRight, Dividers = 2 } }
            : bin with { Partitions = new Partition[] { new() { Position = 60 }, new() { Position = 120 }, new() { Run = Run.LeftToRight, Position = 70 } } };
        var project = Of(kind, bin);
        var model = Build(project);
        Assert.NotEmpty(model.Inside);
        foreach (var item in model.Inside)
            foreach (double by in new[] { -400, -20, 13, 400.0 })
            {
                var step = item.Follow(by, by, 1);
                var after = Build(Moved(model.Project, step));
                // What was promised is what is built, for the trays at both sides too.
                Assert.Contains(after.Inside, q => q.Id == step.Id && IsSame(q.Area, step.Area));
                if (step.Room is { } room) Assert.True(room.Before > 0 && room.After > 0);
            }
        // The mesh really has a plate where the item is.
        foreach (var item in model.Inside)
        {
            double x = item.Area.X + item.Area.Width / 2, y = item.Area.Y + item.Area.Height / 2, z = item.Low + (item.Top - item.Low) * .3;
            Assert.Contains(model.Parts, p => p.Bin == item.Id.Owner && new Probe(p.Assembled).IsSolid(x + .013, y + .017, z));
        }
    }

    static readonly InsertSection Holes = new() { Diameter = 15, Count = 6 }, Slots = new() { Kind = InsertCell.Slots, Diameter = 20, Thickness = 3, Count = 4, Text = "CR" }, Cells = new() { Kind = InsertCell.Compartments, Columns = 2, Rows = 3 };
    static InsertMesh Block(InsertDesign design, double width = 170, double depth = 130) =>
        InsertBlock.Build(InsertDesign.Limited(design), Polygons.RoundPolygon(Outlines.Rectangle(new(10, 20, width, depth)), 8), 0, 30, new BlockText(), new())!;
    static InsertDesign Design(params InsertSection[] sections) => new() { IsUsed = true, Sections = sections };

    [Fact]
    public void Cells_go_where_they_are_dragged_and_leave_the_others_alone()
    {
        var design = Design(Holes, Slots, new() { Diameter = 26, Count = 2 });
        var before = Block(design);
        foreach (var item in before.Inside)
            foreach (var (x, y) in new[] { (0.0, -25.0), (7, 30), (-300, -300), (300, 300), (40, 0) })
            {
                var step = item.Follow(x, y, 0);
                var notes = new List<string>();
                var after = Block(step.Block!);
                Assert.Equal(before.Cells, after.Cells);
                MeshCheck.AssertPrintable(after.Mesh, "block");
                Assert.Contains(after.Inside, q => q.Id == step.Id && IsSame(q.Area, step.Area));
                bool isSwapped = step.Id != item.Id;
                if (!isSwapped) foreach (var other in before.Inside.Where(q => q.Id != item.Id)) Assert.Contains(after.Inside, q => q.Id == other.Id && IsSame(q.Area, other.Area));
                foreach (var a in after.Inside) foreach (var b in after.Inside.Where(b => b.Id != a.Id)) Assert.False(a.Area.IsCloserThan(1.5, b.Area, .1));
            }
    }

    [Fact]
    public void Cells_change_places_where_there_is_no_room()
    {
        var design = Design(Cells, Holes with { Count = 0 });
        var block = Block(design);
        var (first, second) = (block.Inside.Single(q => q.Id == InsideId.Cells(0, 0)), block.Inside.Single(q => q.Id == InsideId.Cells(0, 1)));
        var step = first.Follow(second.Area.X - first.Area.X, 0, 1);
        Assert.Equal(new[] { InsertCell.Holes, InsertCell.Compartments }, step.Block!.Sections.Select(s => s.Kind));
        Assert.Equal(1, step.Id.Index);
    }

    [Fact]
    public void Walls_between_compartments_move_and_stay_when_the_block_grows()
    {
        var wall = Block(Design(Cells)).Inside.First(q => q.Id is { Part: InsidePart.Wall, IsAcross: false });
        var step = wall.Follow(-30, 0, 0);
        double Share(InsertMesh m, double width) => (m.Inside.First(q => q.Id == wall.Id).Area is var a ? a.X + a.Width / 2 - 10 : 0) / width;
        double at = Share(Block(step.Block!), 170);
        Assert.InRange(at, .31, .34);
        Assert.InRange(Share(Block(step.Block!, width: 240), 240), at - .01, at + .01);
    }

    [Fact]
    public void Places_follow_the_size_of_the_block_and_new_cells_find_room()
    {
        var holes = Block(Design(Holes, Slots)).Inside.Single(q => q.Id == InsideId.Cells(0, 0));
        var moved = holes.Follow(-300, -300, 0).Block!;
        Assert.True(moved.HasPlaces);
        foreach (var (width, depth) in new[] { (170.0, 130.0), (260, 130), (130, 100) })
        {
            var block = Block(moved, width, depth);
            Assert.Equal(10, block.Cells);
            // It stays in its corner.
            var area = block.Inside.Single(q => q.Id == InsideId.Cells(0, 0)).Area;
            Assert.InRange(area.X, 10, 14);
        }
        var more = moved.Adding(new() { Diameter = 20, Count = 3 }, 2);
        Assert.Equal(13, Block(more).Cells);
        Assert.Contains(Block(more).Inside, q => IsSame(q.Area, Block(moved).Inside.Single(o => o.Id == InsideId.Cells(0, 0)).Area));
        // Without room for all, the cells are arranged as if nothing was dragged.
        Assert.Equal(Block(Design(Holes, Slots), 75, 75).Cells, Block(moved, 75, 75).Cells);
        Assert.False(moved.WithoutPlaces().HasPlaces);
        var read = System.Text.Json.JsonSerializer.Deserialize<InsertDesign>(System.Text.Json.JsonSerializer.Serialize(moved))!;
        Assert.Equal(moved, read);
    }
}
