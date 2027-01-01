using PrintCraft3D.Commands;
using PrintCraft3D.Interaction;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Features;
using PrintCraft3D.ShapeTracer.Shapes;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.ShapeTracer.Tests;

public sealed class FillTests : IDisposable
{
    sealed class Quiet : IUserInteraction
    {
        int IUserInteraction.Choose(string title, string text, IReadOnlyList<Choice> choices) => throw new InvalidOperationException(text);
        void IUserInteraction.Inform(string title, string text, bool isError) => throw new InvalidOperationException(text);
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    readonly string folder = Directory.CreateTempSubdirectory("filler").FullName;
    public void Dispose() => Directory.Delete(folder, true);

    /// <summary>A box of 200 × 120 mm with walls of 4 mm and no slope.</summary>
    TraceSession Start()
    {
        var session = new ShapeTracerModule(new(new Quiet(), new BlockText(), new PhotoMaker(), folder, new(Path.Combine(folder, "library")))).Session;
        session.Execute(new ChangeBlock(new() { Width = 200, Depth = 120, Wall = 4, Bevel = 0, CornerRadius = 0, Clearance = .6 }));
        return session;
    }

    static Rect2 Space(TraceSession session, int index) => Polygons.Bounds(TraceModelBuilder.Opening(TraceModelBuilder.Parts(session.Project, null)[index].Placed!).Openings.SelectMany(o => o.Lower).ToList());

    /// <summary>A thing with its clearance, as if it came from a photo and was edited.</summary>
    static void Add(TraceSession session, Outline outline, double x, double y, double turn = 0, bool isMirrored = false)
    {
        var project = session.Project;
        session.Document.Project = project with { Items = project.Items.Append(new TracedItem { Name = $"Tool {project.Items.Count + 1}", Edge = TracedInset.ToPoints(outline), IsEdited = true, X = x, Y = y, Turn = turn, IsMirrored = isMirrored }).ToArray() };
        session.Document.Settle();
        session.Select(session.Project.Items.Count - 1);
    }

    static Outline Box(double width, double length) => Outlines.Rectangle(new(0, 0, width, length));

    [Fact]
    public void A_drawn_pocket_fills_the_space_to_its_neighbor_and_to_the_box()
    {
        var session = Start();
        session.Execute(new AddPocket(PocketForm.Rectangle, 30, 40, (50, 0)));
        session.Execute(new AddPocket(PocketForm.Rectangle, 30, 40, (-40, 0)));
        Assert.NotEqual(CommandOutcome.Cancelled, session.Execute(new FillEdge((15, 3))).Outcome);
        Assert.Equal(Space(session, 0).X - 4, Space(session, 1).Right, 1);
        session.Execute(new FillEdge((-43, 3)));
        session.Execute(new FillEdge((0, 20)));
        session.Execute(new FillEdge((0, -20)));
        var space = Space(session, 1);
        Assert.Equal((-96, -56, 56), (Math.Round(space.X, 1), Math.Round(space.Y, 1), Math.Round(space.Bottom, 1)));
        // It is still a rectangle that can be resized, and there is nothing left to fill.
        Assert.Equal(PocketForm.Rectangle, session.Project.Items[1].Form);
        string full = TraceJson.Serialize(session.Project);
        Assert.Equal(CommandOutcome.Cancelled, session.Execute(new FillEdge((0, 27))).Outcome);
        Assert.Equal(full, TraceJson.Serialize(session.Project));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(90, false)]
    [InlineData(180, true)]
    [InlineData(270, true)]
    public void A_tool_keeps_its_clearance_and_its_other_edges(double turn, bool isMirrored)
    {
        var session = Start();
        Add(session, Box(20, 30), -10, 5, turn, isMirrored);
        var before = Space(session, 0);
        session.Execute(new FillEdge((20, 15)));
        var after = Space(session, 0);
        // Exactly one side has moved, and it is at the margin.
        var moved = new[] { (Old: before.X, New: after.X, End: -96.0), (before.Right, after.Right, 96), (before.Y, after.Y, -56), (before.Bottom, after.Bottom, 56) }.Where(s => Math.Abs(s.Old - s.New) > .1).ToList();
        var (_, now, end) = Assert.Single(moved);
        Assert.Equal(end, now, 1);
        session.Undo();
        Assert.Equal(before.Right, Space(session, 0).Right, 3);
    }

    [Fact]
    public void Round_corners_move_along_and_round_neighbors_keep_their_wall()
    {
        var session = Start();
        session.Execute(new AddPocket(PocketForm.Round, 30, 30, (60, 12)));
        Add(session, Polygons.RoundPolygon(Box(30, 30), 6, 10), -50, 0);
        session.Execute(new FillEdge((30, 15)));
        var openings = TraceModelBuilder.Parts(session.Project, null).Select(p => TraceModelBuilder.Opening(p.Placed!).Openings.Select(o => o.Lower).ToList()).ToList();
        Assert.Equal(4, new Spacing(openings[0], 4).Thinnest(openings[1], 20)!.Value.Width, 1);
        // Only the length has changed.
        var outline = TracedInset.ToOutline(session.Project.Items[1].Edge);
        var size = Polygons.Bounds(outline);
        Assert.Equal(30, size.Height, 3);
        double corners = 30 * 30 - Polygons.Area(Polygons.RoundPolygon(Box(30, 30), 6, 10));
        Assert.Equal(size.Width * 30 - corners, Polygons.Area(outline), 1);
    }

    [Fact]
    public void A_wall_that_is_thin_already_does_not_stop_an_edge_that_goes_along_it()
    {
        var session = Start();
        Add(session, Box(20, 110), 60, 0);
        // The wall beside it is 2 mm.
        Add(session, Box(20, 30), 60 - 20 - 1.2 - 2, 0);
        session.Execute(new FillEdge((10, 30)));
        Assert.Equal(56, Space(session, 1).Bottom, 1);
        Assert.Equal(2, Space(session, 0).X - Space(session, 1).Right, 1);
    }

    [Fact]
    public void A_notch_is_filled_up_to_where_it_ends()
    {
        var notched = new Outline { (0, 0), (60, 0), (60, 30), (40, 30), (40, 10), (20, 10), (20, 25), (0, 25) };
        var stretch = Stretch.Of(notched, (30, 10), n => n)!;
        Assert.Equal(15, stretch.Most, 3);
        var filled = stretch.Changed(stretch.Most)!;
        Assert.Equal(Polygons.Area(notched) + 20 * 15, Polygons.Area(filled), 2);
        // The next time, the longer edge goes on until it is as high as the other part.
        Assert.Equal(5, Stretch.Of(filled, (30, 25), n => n)!.Most, 3);
    }

    [Fact]
    public void An_edge_stops_before_another_part_of_the_same_tool()
    {
        var session = Start();
        // Like a clamp: the lower arm is shorter, so its tip faces nothing, but its upper edge faces the upper arm.
        Add(session, new() { (0, 0), (60, 0), (60, 10), (50, 10), (50, 12), (45, 12), (45, 10), (10, 10), (10, 40), (60, 40), (60, 50), (0, 50) }, 0, 0);
        session.Execute(new FillEdge((47, 12)));
        var outline = TracedInset.ToOutline(session.Project.Items[0].Edge);
        Assert.True(Outlines.IsSimple(outline));
        // 28 mm are free, less the wall and the clearance on both sides.
        Assert.Contains(outline, q => Math.Abs(q.Y - (40 - 4 - 1.2)) < .1);
    }

    [Fact]
    public void A_box_without_a_size_is_filled_as_it_is()
    {
        var session = Start();
        session.Execute(new ChangeBlock(session.Project.Block with { Width = 0, Depth = 0 }));
        Add(session, Box(40, 80), 0, 0);
        Add(session, Box(20, 20), 60, 0);
        var area = TraceModelBuilder.Area(session.Project, TraceModelBuilder.Parts(session.Project, null));
        session.Execute(new FillEdge((10, 20)));
        Assert.Equal(area.Bottom - 4, Space(session, 1).Bottom, 1);
        // Boxes that follow the cutouts have whole millimeters, so it may shift by a part of one.
        var now = TraceModelBuilder.Area(session.Project, TraceModelBuilder.Parts(session.Project, null));
        Assert.Equal((area.Width, area.Height), (now.Width, now.Height));
        Assert.InRange(Math.Abs(now.Y - area.Y), 0, .5);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(2)]
    public void Corners_where_the_box_cuts_a_pocket_get_the_radius_too(double over)
    {
        var session = Start();
        session.Execute(new AddPocket(PocketForm.Rectangle, 40, 30, (0, 0)));
        // It is cut 4 mm before the outside, so 40 mm are left. A small cut goes through what would be a round corner.
        var project = session.Project;
        session.Document.Project = project with { Items = new[] { project.Items[0] with { Edge = TracedInset.ToPoints(PocketForms.Outline(PocketForm.Rectangle, 40 + over, 30)), X = 96 - 40 + (40 + over) / 2, IsTrimmed = true } }, Block = project.Block with { PocketRadius = 6 } };
        var space = Space(session, 0);
        Assert.Equal((40, 30), (Math.Round(space.Width, 1), Math.Round(space.Height, 1)));
        double area = TraceModelBuilder.Opening(TraceModelBuilder.Parts(session.Project, null)[0].Placed!).Area;
        Assert.InRange(area, 40 * 30 - 36 * (4 - Math.PI) - 1.5, 40 * 30 - 36 * (4 - Math.PI) + 1.5);
        MeshCheck.AssertPrintable(session.Models.Build(session.Project, null).Mesh!, "Block");
    }

    [Fact]
    public void One_corner_radius_counts_for_all_cutouts()
    {
        var session = Start();
        session.Execute(new AddPocket(PocketForm.Rectangle, 40, 30, (50, 0)));
        Add(session, Box(40, 30), -50, 0);
        session.Execute(new ChangeBlock(session.Project.Block with { PocketRadius = 6 }));
        double cut = 36 * (1 - Math.PI / 4) * 4;
        double Open(int i) => TraceModelBuilder.Opening(TraceModelBuilder.Parts(session.Project, null)[i].Placed!).Area;
        Assert.InRange(Open(0), 40 * 30 - cut - 1, 40 * 30 - cut + 1);
        Assert.InRange(Open(1), 41.2 * 31.2 - cut - 1.5, 41.2 * 31.2 - cut + 1.5);
        // The corners can still be edited, and come back without a radius.
        Assert.Equal(4, OutlineEdits.CornersOf(TraceModelBuilder.Parts(session.Project, null)[1].Shape.Outline).Count);
        MeshCheck.AssertPrintable(session.Models.Build(session.Project, null).Mesh!, "Block");
        Assert.Equal(6, TraceJson.Deserialize(TraceJson.Serialize(session.Project)).Block.PocketRadius);
    }

    [Fact]
    public void Older_files_with_three_walls_keep_the_form_of_their_block()
    {
        static TraceBlock Read(TraceBlock block) => TraceJson.Deserialize(TraceJson.Serialize(new() { Block = block })).Block;
        // The outside was 5 mm beside the slope of the cutouts.
        var free = Read(new() { Margin = 5, Gap = 4, Wall = 2, Bevel = 1 });
        Assert.Equal((6, null, null), (free.Wall, free.Margin, free.Gap));
        Assert.Equal(new(-10, -10, 20, 20), Bin.Area(free, new(-5, -5, 10, 10)));
        // In a box with a size, cutouts were trimmed at the least wall.
        Assert.Equal(2, Read(new() { Margin = 5, Gap = 4, Wall = 2, Width = 100, Depth = 80 }).Wall);
        Assert.Equal(7, Read(new() { Wall = 7 }).Wall);
    }

    [Fact]
    public void Tools_are_as_high_as_the_box_unless_their_edge_was_changed_by_hand()
    {
        var session = Start();
        Add(session, Box(20, 30), 40, 0);
        Add(session, Box(20, 30), -40, 0);
        session.Document.Project = session.Project with { Items = session.Project.Items.Select((t, i) => i == 0 ? t with { IsEdited = false } : t with { Thickness = 9 }).ToArray() };
        session.Execute(new ChangeBlock(session.Project.Block with { Height = 25 }));
        Assert.Equal(new[] { 25.0, 9 }, session.Project.Items.Select(i => i.Thickness));
        Assert.Equal(new[] { 10.0, 10 }, session.Project.Items.Select(i => i.Depth));
        session.Execute(new ChangeBlock(session.Project.Block with { Height = 0, Floor = 4 }));
        Assert.Equal(14, session.Project.Items[0].Thickness);
        // Depths of older files that followed from the height of the tool stay as they were.
        var old = session.Project with { Items = session.Project.Items.Select(i => i with { Depth = 0, Thickness = 20 }).ToArray() };
        Assert.All(TraceJson.Deserialize(TraceJson.Serialize(old)).Items, i => Assert.Equal(12, i.Depth));
    }
}
