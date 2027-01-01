using PrintCraft3D.Interaction;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Features;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.ShapeTracer.Tests;

public sealed class FilledTests : IDisposable
{
    sealed class Asked : IUserInteraction
    {
        public Queue<string> Picks { get; } = new();
        int IUserInteraction.Choose(string title, string text, IReadOnlyList<Choice> choices)
        {
            string pick = Picks.Dequeue();
            return Enumerable.Range(0, choices.Count).First(i => choices[i].Name.Contains(pick));
        }
        void IUserInteraction.Inform(string title, string text, bool isError) => throw new InvalidOperationException(text);
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    readonly string folder = Directory.CreateTempSubdirectory("filled").FullName;
    readonly Asked user = new();
    public void Dispose() => Directory.Delete(folder, true);

    /// <summary>A box of 200 × 120 mm with a cutout of 80 × 60 mm in its middle.</summary>
    TraceSession Start()
    {
        var session = new ShapeTracerModule(new(user, new BlockText(), new PhotoMaker(), folder, new(Path.Combine(folder, "library")))).Session;
        session.Execute(new ChangeBlock(new() { Width = 200, Depth = 120, Wall = 4, CornerRadius = 0 }));
        session.Execute(new AddPocket(PocketForm.Rectangle, 80, 60, (0, 0)));
        return session;
    }

    static InsetShape Opening(TraceSession session, int index = 0) => TraceModelBuilder.Opening(TraceModelBuilder.Parts(session.Project, null)[index].Placed!);

    /// <summary>How high the block is at a place.</summary>
    static double Top(TraceSession session, double x, double y)
    {
        var model = session.Models.Build(session.Project, null);
        MeshCheck.AssertPrintable(model.Mesh!, "Block");
        return new Probe(model.Mesh!).Column(x, y).Max(s => s.To);
    }

    [Fact]
    public void Material_stays_where_an_area_is_filled()
    {
        var session = Start();
        double whole = Opening(session).Area;
        session.Execute(new AddPocket(PocketForm.Rectangle, 20, 20, (10, 0), AreaUse.FilledShape));
        Assert.Equal(whole - 400, Opening(session).Area, 8.0);
        var model = session.Models.Build(session.Project, null);
        Assert.Empty(model.Notes);
        Assert.Equal(model.Height, Top(session, 10.1, .2), 3);
        Assert.Equal(model.Height - 10, Top(session, -20.1, .2), 3);
        // Undo takes both steps back at once, and files keep it.
        Assert.Equal(TraceJson.Serialize(session.Project), TraceJson.Serialize(TraceJson.Deserialize(TraceJson.Serialize(session.Project))));
        session.Undo();
        Assert.Single(session.Project.Items);
        Assert.Equal(0, session.Project.Items[0].Group);
        Assert.Equal(whole, Opening(session).Area, 1.0);
    }

    [Fact]
    public void A_filled_area_goes_along_with_its_cutout_but_moves_by_itself()
    {
        var session = Start();
        session.Execute(new AddPocket(PocketForm.Rectangle, 20, 20, (10, 0), AreaUse.FilledShape));
        session.Execute(new ChangeItem(session.Project.Items[1] with { X = -15 }));
        Assert.Equal((0, -15), (session.Project.Items[0].X, session.Project.Items[1].X));
        session.Select(0);
        session.Execute(new ChangeItem(session.Project.Items[0] with { X = 30 }));
        Assert.Equal((30, 15), (session.Project.Items[0].X, session.Project.Items[1].X));
        // Beside the cutout, it fills nothing and belongs to nothing.
        session.Select(1);
        session.Execute(new ChangeItem(session.Project.Items[1] with { X = -70 }));
        Assert.Equal((0, 0), (session.Project.Items[0].Group, session.Project.Items[1].Group));
        Assert.Contains(session.Models.Build(session.Project, null).Notes, n => n.Contains("lies over no cutout"));
        session.Execute(new ArrangeItems());
        Assert.Equal(2, session.Project.Items.Count);
    }

    [Fact]
    public void A_wall_across_a_cutout_leaves_both_halves()
    {
        var session = Start();
        double whole = Opening(session).Area;
        session.Execute(new AddWalls(new[] { Outlines.Rectangle(new(-2, -31, 4, 62)) }));
        var halves = Opening(session).Openings;
        Assert.Equal(2, halves.Count);
        Assert.Equal(whole - 240, halves.Sum(o => Polygons.Area(o.Lower)), 8.0);
        Assert.Equal(4, halves.Max(o => Polygons.Bounds(o.Lower).X) - halves.Min(o => Polygons.Bounds(o.Lower).Right), .1);
        Assert.Equal(session.Models.Build(session.Project, null).Height, Top(session, .1, .2), 3);
    }

    [Fact]
    public void An_area_is_filled_with_or_without_the_clearance_and_can_be_cut_again()
    {
        var session = Start();
        double whole = Opening(session).Area;
        var tool = new TracedItem { Name = "Tool", Edge = TracedInset.ToPoints(Outlines.Rectangle(new(0, 0, 20, 30))), IsEdited = true, X = 5, Y = 3, Use = AreaUse.FilledShape };
        session.Document.Project = session.Project with { Items = session.Project.Items.Append(tool).ToArray() };
        session.Document.Settle();
        session.Select(1);
        Assert.Equal(whole - 600, Opening(session).Area, 8.0);
        session.Execute(new ChangeItem(session.Project.Items[1] with { Use = AreaUse.FilledCutout }));
        Assert.Equal(whole - 21.2 * 31.2, Opening(session).Area, 8.0);
        // What is cut out again asks like any other cutout.
        user.Picks.Enqueue("Merge");
        session.Execute(new ChangeItem(session.Project.Items[1] with { Use = AreaUse.Cutout }));
        Assert.Empty(user.Picks);
        Assert.Equal(whole, Opening(session).Area, 1.0);
    }

    [Fact]
    public void A_cutout_that_is_filled_completely_is_reported()
    {
        var session = Start();
        session.Execute(new AddPocket(PocketForm.Rectangle, 100, 80, (0, 0), AreaUse.FilledShape));
        Assert.Contains(session.Models.Build(session.Project, null).Notes, n => n.Contains("Nothing is left of Pocket"));
    }

    [Theory]
    [InlineData(50, 2, 0, 50, 0)]
    [InlineData(-1.5, 40, 0, 0, 40)]
    [InlineData(30, 30, 0, 30, 30)]
    public void A_straight_line_snaps_only_if_it_nearly_does(double x, double y, double turn, double toX, double toY)
    {
        var end = Snapping.Straight((0, 0), (x, y), new[] { turn });
        Assert.Equal(toX, end.X, .01);
        Assert.Equal(toY, end.Y, .01);
    }

    [Fact]
    public void A_straight_line_goes_square_to_a_turned_tool()
    {
        var end = Snapping.Straight((10, 5), (10 - 20, 5 + 33), new[] { 0.0, 30 });
        Assert.Equal(120, Math.Atan2(end.Y - 5, end.X - 10) * 180 / Math.PI, 6);
    }
}
