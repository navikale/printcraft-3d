using System.Text.RegularExpressions;
using PrintCraft3D.Interaction;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Features;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.ShapeTracer.Tests;

public sealed class SessionTests : IDisposable
{
    sealed class Silent : IUserInteraction
    {
        /// <summary>What to pick when cutouts overlap: words that the name of the choice has, or null to abandon.</summary>
        public Queue<string?> Picks { get; } = new();
        int IUserInteraction.Choose(string title, string text, IReadOnlyList<Choice> choices)
        {
            string? pick = Picks.Dequeue();
            return pick is null ? -1 : Enumerable.Range(0, choices.Count).First(i => choices[i].Name.Contains(pick));
        }
        void IUserInteraction.Inform(string title, string text, bool isError) => throw new InvalidOperationException($"{title}: {text}");
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    static readonly PhotoMaker Maker = new();
    static readonly TracePhoto Photo = Maker.Take(new Thing(Things.Screwdriver(150, 165, 4), 8, (200, 40, 30)), new Thing(Things.Bar(70, 60, 80, 45, 12, 8), 8, (40, 42, 46)), new Thing(Things.Disc(190, 70, 50), 8, (30, 60, 160)));

    readonly string folder = Directory.CreateTempSubdirectory("tracer").FullName;
    readonly Silent user = new();
    ShapeTracerModule Start() => new(new(user, new BlockText(), Maker, folder, new(Path.Combine(folder, "library"))));
    public void Dispose() => Directory.Delete(folder, true);

    TraceSession Traced()
    {
        var session = Start().Session;
        session.Execute(new UsePhoto(Photo));
        return session;
    }

    [Fact]
    public void A_photo_becomes_a_printable_block()
    {
        var session = Traced();
        Assert.Equal(3, session.Project.Items.Count);
        Assert.All(session.Project.Items, i => Assert.Single(i.Grabs));
        var model = session.Models.Build(session.Project, session.Document.Photo);
        Assert.Empty(model.Notes);
        MeshCheck.AssertPrintable(model.Mesh!, "Block");
        MeshCheck.AssertPrintable(model.TestPiece!, "Test piece");
        // The block is close around the things, and as high as the deepest pocket needs.
        Assert.InRange(model.Area.Width * model.Area.Height, 0, 210 * 150);
        Assert.Equal(13, model.Height, 6);
        // Every pocket is where the layout shows it.
        var probe = new Probe(model.Mesh!);
        foreach (var part in model.Parts)
        {
            var middle = FingerGrabs.Axis(part.Placed!.Outline).Middle;
            Assert.Equal(3, probe.Column(middle.X - model.Area.X - model.Area.Width / 2, middle.Y - model.Area.Y - model.Area.Height / 2).Max(s => s.To), 3);
        }
    }

    static List<Rect2> Places(TraceSession session) => session.Models.Build(session.Project, session.Document.Photo).Parts.Select(p => Polygons.Bounds(p.Placed!.Outline)).ToList();
    static void AssertSame(IEnumerable<Rect2> expected, IEnumerable<Rect2> actual, double by = .35) =>
        Assert.All(expected.Zip(actual), q => Assert.True(Math.Abs(q.First.X - q.Second.X) + Math.Abs(q.First.Y - q.Second.Y) + Math.Abs(q.First.Right - q.Second.Right) + Math.Abs(q.First.Bottom - q.Second.Bottom) < by, $"{q.First} is not {q.Second}"));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Rotating_the_photo_takes_the_trace_along_and_leaves_the_layout(bool isLeft)
    {
        var session = Traced();
        session.Select(1);
        session.Execute(new ChangeItem(session.Document.SelectedItem! with { IsMirrored = true, Turn = 20, X = 500 }));
        session.Execute(new Straighten(StraightSides.Top));
        session.Execute(new AddPocket(PocketForm.Rectangle, 30, 20));
        session.Execute(new ChangeItem(session.Document.SelectedItem! with { X = 700 }));
        var (before, places, photo) = (session.Project, Places(session), session.Document.Photo!);
        var pixels = session.Studio.Pixels(photo);
        session.Execute(new RotatePhoto(isLeft));
        var (turned, now) = (session.Project, session.Studio.Pixels(session.Document.Photo!));
        Assert.Equal((pixels.Height, pixels.Width), (now.Width, now.Height));
        Assert.Equal((before.Trace.Paper.Height, before.Trace.Paper.Width), (turned.Trace.Paper.Width, turned.Trace.Paper.Height));
        Assert.Equal(isLeft ? StraightSides.Left : StraightSides.Right, turned.Items[1].Straight);
        AssertSame(places, Places(session));
        // Tracing it in its new direction finds the same things in the same places.
        session.Execute(new ChangeTrace(session.Project.Trace with { Sensitivity = 51 }));
        Assert.Equal(before.Items.Select(i => i.Name), session.Project.Items.Select(i => i.Name));
        AssertSame(places, Places(session), 1.5);
        session.Execute(new FindPaper());
        Assert.Equal(4, session.Project.Items.Count);
        // It is kept for the next start.
        var next = Start().Session;
        Assert.Equal(now.Bytes, next.Studio.Pixels(next.Document.Photo!).Bytes);
        while (session.Document.Photo!.Turn != 0) session.Undo();
        Assert.Equal(TraceJson.Serialize(before), TraceJson.Serialize(session.Project));
        Assert.Equal(photo, session.Document.Photo);
        for (int i = 0; i < 4; i++) session.Execute(new RotatePhoto(isLeft));
        Assert.Equal(before.Photo, session.Project.Photo);
        Assert.Equal(before.Trace.Corners, session.Project.Trace.Corners);
        AssertSame(places, Places(session));
    }

    [Fact]
    public void Rotating_the_layout_turns_bin_cutouts_and_caption()
    {
        var session = Traced();
        session.Execute(new ChangeBlock(session.Project.Block with { Width = 260, Depth = 200, Text = "TOOLS", CaptionSide = CaptionSide.Back, CaptionAt = 20 }));
        var (before, places) = (session.Project, Places(session));
        var caption = session.Models.Build(before, session.Document.Photo).Caption!;
        session.Execute(new RotateLayout(true));
        Assert.Equal((200.0, 260.0), (session.Project.Block.Width, session.Project.Block.Depth));
        Rect2 Left(Rect2 r) => new(-r.Bottom, r.X, r.Height, r.Width);
        AssertSame(places.Select(Left), Places(session));
        var model = session.Models.Build(session.Project, session.Document.Photo);
        AssertSame(new[] { Left(Polygons.Bounds(caption.Frame)) }, new[] { Polygons.Bounds(model.Caption!.Frame) });
        MeshCheck.AssertPrintable(model.Mesh!, "Block");
        Assert.Equal(before.Trace, session.Project.Trace);
        session.Execute(new RotateLayout(false));
        Assert.Equal(before.Block, session.Project.Block);
        Assert.Equal(before.Items, session.Project.Items);
        for (int i = 0; i < 4; i++) session.Execute(new RotateLayout(false));
        Assert.Equal(before.Block, session.Project.Block);
    }

    [Fact]
    public void Paper_lies_as_the_corners_that_are_moved_by_hand()
    {
        var session = Traced();
        var found = session.Project.Trace;
        Assert.False(found.Paper.IsUpright);
        // Around the left half of the sheet, which stands upright.
        session.Execute(new ChangeTrace(found with { Corners = new[] { .1, .1, .4, .1, .4, .9, .1, .9 } }));
        Assert.True(session.Project.Trace.Paper.IsUpright);
        // What was chosen by hand stays when corners are only corrected.
        session.Execute(new ChangeTrace(session.Project.Trace with { Paper = session.Project.Trace.Paper with { IsUpright = false } }));
        session.Execute(new ChangeTrace(session.Project.Trace with { Corners = new[] { .1, .1, .41, .1, .4, .9, .1, .9 } }));
        Assert.False(session.Project.Trace.Paper.IsUpright);
        session.Execute(new ChangeTrace(session.Project.Trace with { Corners = found.Corners }));
        Assert.Equal(found.Paper, session.Project.Trace.Paper);
    }

    [Fact]
    public void Paper_that_is_not_found_lies_as_the_photo_does()
    {
        var session = Start().Session;
        var dark = new byte[8 + 300 * 400 * 3];
        BitConverter.GetBytes(300).CopyTo(dark, 0);
        BitConverter.GetBytes(400).CopyTo(dark, 4);
        session.Execute(new UsePhoto(new("DARK", dark, 0)));
        Assert.Equal(new TraceSettings().Corners, session.Project.Trace.Corners);
        Assert.True(session.Project.Trace.Paper.IsUpright);
        session.Execute(new RotatePhoto(true));
        Assert.False(session.Project.Trace.Paper.IsUpright);
    }

    [Theory]
    [InlineData(.8)]
    [InlineData(1.2)]
    [InlineData(6)]
    public void The_floor_is_as_thick_as_it_is_set(double floor)
    {
        var session = Traced();
        Assert.Equal(3, session.Project.Block.Floor);
        session.Execute(new ChangeBlock(session.Project.Block with { Floor = floor }));
        var model = session.Models.Build(session.Project, session.Document.Photo);
        Assert.Empty(model.Notes);
        Assert.Equal(TraceModelBuilder.Deepest(session.Project) + floor, model.Height, 6);
        MeshCheck.AssertPrintable(model.Mesh!, "Floor");
        var probe = new Probe(model.Mesh!);
        var middle = FingerGrabs.Axis(model.Parts[0].Placed!.Outline).Middle;
        Assert.Equal(floor, probe.Column(middle.X - model.Area.X - model.Area.Width / 2, middle.Y - model.Area.Y - model.Area.Height / 2).Max(s => s.To), 3);
        Assert.Equal(floor, TraceJson.Deserialize(TraceJson.Serialize(session.Project)).Block.Floor);
    }

    [Fact]
    public void Settings_survive_tracing_again()
    {
        var session = Traced();
        session.Select(1);
        session.Execute(new ChangeItem(session.Document.SelectedItem! with { Name = "Pocket knife", X = 300 }));
        session.Execute(new ChangeBlock(session.Project.Block with { Clearance = 1.5 }));
        session.Execute(new AddPocket(PocketForm.Round, 20, 20));
        session.Execute(new DeleteItem());
        session.Execute(new AddPocket(PocketForm.Rectangle, 30, 20));
        session.Execute(new ChangeTrace(session.Project.Trace with { Sensitivity = 60 }));
        Assert.Equal(4, session.Project.Items.Count);
        var knife = session.Project.Items[1];
        Assert.Equal(("Pocket knife", 1.5, 300.0), (knife.Name, knife.Clearance, knife.X));
        // Painting something new adds it beside the others.
        session.Execute(new AddStroke(new() { IsAdded = true, Width = 12, Points = new double[] { 250, 30, 280, 30 } }));
        Assert.Equal(5, session.Project.Items.Count);
        Assert.True(session.Project.Items[4].X > 300);
        session.Undo();
        session.Undo();
        Assert.Equal(4, session.Project.Items.Count);
        // A thing of the photo is only left out, since tracing finds it again.
        session.Select(0);
        session.Execute(new DeleteItem());
        Assert.Equal((4, false), (session.Project.Items.Count, session.Project.Items[0].IsUsed));
        Assert.Equal(3, session.Models.Inset(session.Project, session.Document.Photo)!.Pockets.Count);
    }

    [Fact]
    public void Grabs_copies_and_edges_can_be_changed()
    {
        var session = Traced();
        session.Execute(new AddGrab(GrabKind.Scoop));
        session.Execute(new AddGrab(GrabKind.Round));
        session.Execute(new AddGrab(GrabKind.Bar));
        Assert.Equal(4, session.Document.SelectedItem!.Grabs.Count);
        var places = session.Document.SelectedItem.Grabs.Select(g => (g.X, g.Y)).ToList();
        Assert.All(places, p => Assert.All(places.Where(q => q != p), q => Assert.True(Outlines.Length(p, q) > 4)));
        session.Execute(new DuplicateItem());
        Assert.Equal((4, true), (session.Project.Items.Count, session.Document.SelectedItem.IsDrawn));
        var camera = session.Models.Camera(session.Project, session.Document.Photo);
        var (first, copy) = (TraceModelBuilder.Part(session.Project, 0, camera), TraceModelBuilder.Part(session.Project, 3, camera));
        Assert.Equal(Polygons.Area(first.Shape.Outline), Polygons.Area(copy.Shape.Outline), 1);
        Assert.Equal(first.OnSheet.Grabs, copy.OnSheet.Grabs);

        session.Select(0);
        var edge = first.Shape.Outline.MaxBy(q => q.Y);
        session.Execute(new PullEdge(edge, (edge.X, edge.Y + 6), 15));
        Assert.InRange(TraceModelBuilder.Part(session.Project, 0, camera).Shape.Outline.Max(q => q.Y) - edge.Y, 4.5, 6.5);
        // A circle gives up its form for the pull.
        int disc = session.Project.Items.ToList().FindIndex(i => i.Style == ShapeStyle.Circle);
        session.Select(disc);
        var top = TraceModelBuilder.Part(session.Project, disc, camera).Shape.Outline.MaxBy(q => q.Y);
        session.Execute(new PullEdge(top, (top.X, top.Y + 6), 15));
        Assert.InRange(TraceModelBuilder.Part(session.Project, disc, camera).Shape.Outline.Max(q => q.Y) - top.Y, 4.5, 6.5);
        session.Execute(new ArrangeItems(IsAsOnPaper: true));
        Assert.All(session.Project.Items.Where(i => !i.IsDrawn), i => Assert.Equal(0, i.Turn));
    }

    [Fact]
    public void What_was_changed_by_hand_stays_when_tracing_again()
    {
        var session = Traced();
        session.Select(0);
        var camera = session.Models.Camera(session.Project, session.Document.Photo);
        Outline Edge() => TraceModelBuilder.Part(session.Project, 0, camera).Shape.Outline;
        var before = Edge();
        (double X, double Y) Place() => (session.Document.SelectedItem!.X, session.Document.SelectedItem.Y);
        var place = Place();
        double right = before.Max(q => q.X);
        var cut = before.ConvertAll(q => (Math.Min(q.X, right - 5), q.Y));
        session.Execute(new EditOutline(cut));
        Assert.True(session.Document.SelectedItem!.IsEdited);
        Assert.Equal(right - 5, Edge().Max(q => q.X), 3);
        Assert.Equal(Polygons.Area(cut), Polygons.Area(Edge()), 0);
        // The rest stays where it is in the layout.
        Assert.InRange(Outlines.Length(place, Place()), 2.4, 2.6);
        session.Execute(new ClearStrokes());
        Assert.Equal(right - 5, Edge().Max(q => q.X), 3);
        Assert.Equal(System.Text.Json.JsonSerializer.Deserialize<TracedItem>(System.Text.Json.JsonSerializer.Serialize(session.Project.Items[0])), session.Project.Items[0]);
        session.Execute(new TraceAgain());
        Assert.False(session.Document.SelectedItem!.IsEdited);
        Assert.Equal(right, Edge().Max(q => q.X), 1);
        Assert.Equal(PrintCraft3D.Commands.CommandOutcome.Cancelled, session.Execute(new EditOutline(new())).Outcome);
    }

    /// <summary>Two pockets of 40 by 40 mm beside each other, of which the second is selected.</summary>
    TraceSession Squares()
    {
        var session = Start().Session;
        session.Execute(new AddPocket(PocketForm.Rectangle, 40, 40));
        session.Execute(new ChangeItem(session.Document.SelectedItem! with { X = 0, Y = 0, Depth = 10 }));
        session.Execute(new AddPocket(PocketForm.Rectangle, 40, 40));
        session.Execute(new ChangeItem(session.Document.SelectedItem! with { X = 60, Y = 0, Depth = 16 }));
        return session;
    }
    static void Move(TraceSession session, double x, double y = 0) => session.Execute(new ChangeItem(session.Document.SelectedItem! with { X = x, Y = y }));
    static double Area(TraceSession session, int index) => TraceModelBuilder.Opening(TraceModelBuilder.Parts(session.Project, null)[index].Placed!).Area;
    static TraceModel Printable(TraceSession session)
    {
        var model = session.Models.Build(session.Project, null);
        Assert.Empty(model.Notes);
        MeshCheck.AssertPrintable(model.Mesh!, "Combined");
        MeshCheck.AssertPrintable(model.TestPiece!, "Combined test piece");
        return model;
    }

    [Theory]
    [InlineData("Cut back New", 1)]
    [InlineData("Cut back Pocket", 0)]
    public void An_overlapping_cutout_is_cut_back_with_a_wall(string pick, int cut)
    {
        var session = Squares();
        session.Execute(new ChangeItem(session.Document.SelectedItem! with { Name = "New" }));
        user.Picks.Enqueue(pick);
        Move(session, 30);
        Assert.Empty(user.Picks);
        double whole = Area(session, 1 - cut);
        Assert.InRange(whole, 1580, 1600);
        // 10 mm of overlap and 2 mm of wall are gone.
        Assert.InRange(Area(session, cut), 28 * 40 - 15, 28 * 40 + 5);
        var model = Printable(session);
        // Between both is a wall as high as the block.
        var probe = new Probe(model.Mesh!);
        double wall = cut == 1 ? 21 : 9;
        Assert.Equal(model.Height, probe.Column(wall - model.Area.X - model.Area.Width / 2 + 1e-4, 1e-4 - model.Area.Y - model.Area.Height / 2).Max(s => s.To), 3);
        // The answer holds for other places too, and the cutout is whole again once there is room.
        Move(session, 35);
        Assert.InRange(Area(session, cut), 33 * 40 - 15, 33 * 40 + 5);
        Move(session, 70);
        Assert.InRange(Area(session, cut), 1580, 1600);
        session.Undo();
        session.Undo();
        session.Undo();
        Assert.Equal((60.0, 0), (session.Project.Items[1].X, session.Project.Items.Sum(i => i.YieldsTo.Count)));
    }

    [Fact]
    public void Merged_cutouts_are_one_and_move_together()
    {
        var session = Squares();
        user.Picks.Enqueue("Merge");
        Move(session, 30);
        Assert.True(session.Project.Items[0].IsJoinedWith(session.Project.Items[1]));
        var model = Printable(session);
        Assert.Single(InsetShape.Of(model.Inset!).Openings);
        // Each keeps its depth.
        var probe = new Probe(model.Mesh!);
        double Bottom(double x) => probe.Column(x - model.Area.X - model.Area.Width / 2 + 1e-4, 1e-4 - model.Area.Y - model.Area.Height / 2).Max(s => s.To);
        Assert.Equal((10.0, 16.0), (Math.Round(model.Height - Bottom(-10), 2), Math.Round(model.Height - Bottom(40), 2)));
        session.Execute(new ChangeItem(session.Document.SelectedItem! with { X = 100, Y = 50, Turn = 90 }));
        Assert.Equal((100.0, 20.0, 90.0), (session.Project.Items[0].X, session.Project.Items[0].Y, session.Project.Items[0].Turn));
        session.Execute(new ArrangeItems());
        Assert.Equal(30, Outlines.Length((session.Project.Items[0].X, session.Project.Items[0].Y), (session.Project.Items[1].X, session.Project.Items[1].Y)), 2);
        session.AddToLibrary("", isEach: true);
        Assert.Equal(2, InsetLibrary.Read(Assert.Single(session.Library.Entries()).Path).Pockets.Count);
        // A finished shape comes back in one piece, beside the others.
        session.AddFrom(session.Library.Entries()[0].Path);
        Assert.Equal(4, session.Project.Items.Count);
        Assert.True(session.Project.Items[2].IsJoinedWith(session.Project.Items[3]) && !session.Project.Items[2].IsJoinedWith(session.Project.Items[1]));
        Printable(session);
    }

    [Fact]
    public void Questions_about_overlaps_can_be_abandoned_and_asked_again()
    {
        var session = Squares();
        user.Picks.Enqueue(null);
        Move(session, 30);
        Assert.Equal(60, session.Project.Items[1].X);
        // A small pocket within a large one cannot be cut back, since nothing would be left of it, but the large one can.
        session.Execute(new AddPocket(PocketForm.Round, 12, 12));
        user.Picks.Enqueue("Cut back Pocket 2");
        Move(session, 60);
        Assert.InRange(Area(session, 1), 1600 - Math.PI * 64 - 15, 1600 - Math.PI * 64 + 15);
        Printable(session);
        user.Picks.Enqueue("Merge");
        session.Execute(new Separate());
        Assert.Empty(user.Picks);
        Assert.True(session.Project.Items[1].IsJoinedWith(session.Project.Items[2]));
        Assert.All(session.Project.Items, i => Assert.Empty(i.YieldsTo));
        session.Undo();
        Assert.Equal(new[] { 3 }, session.Project.Items[1].YieldsTo);
        foreach (var form in Enum.GetValues<PocketForm>()) session.Execute(new AddPocket(form, 30, 40));
        Assert.All(session.Project.Items.Skip(3), i => Assert.Equal((30.0, 40.0), (Math.Round(Polygons.Bounds(TracedInset.ToOutline(i.Edge)).Width), Math.Round(Polygons.Bounds(TracedInset.ToOutline(i.Edge)).Height))));
    }

    /// <summary>Two pockets in a bin of 120 by 80 mm.</summary>
    TraceSession InBin()
    {
        var session = Squares();
        session.Execute(new ChangeBlock(session.Project.Block with { Width = 120, Depth = 80 }));
        return session;
    }

    [Fact]
    public void A_bin_with_a_set_size_keeps_the_places_of_cutouts()
    {
        var session = InBin();
        // The middle of both is the middle of the bin.
        Assert.Equal(new[] { -30.0, 30 }, session.Project.Items.Select(i => i.X));
        Move(session, 25, 10);
        var model = Printable(session);
        Assert.Equal(new Rect2(-60, -40, 120, 80), model.Area);
        var probe = new Probe(model.Mesh!);
        Assert.Equal(16, model.Height - probe.Column(25 + 1e-4, 10 + 1e-4).Max(s => s.To), 2);
        Assert.Equal(10, model.Height - probe.Column(-30 + 1e-4, 1e-4).Max(s => s.To), 2);
        // Dragging one side leaves the cutouts where they are to the others.
        session.Execute(new ResizeBin(new(-60, -40, 150, 80)));
        Assert.Equal((150.0, 80.0, 10.0), (session.Project.Block.Width, session.Project.Block.Depth, session.Project.Items[1].X));
        // Saved as one, another block of any size has them at the same places from its middle.
        session.AddToLibrary("Both", isEach: false);
        var inset = InsetLibrary.Read(Assert.Single(session.Library.Entries()).Path);
        Assert.Equal(new Rect2(-75, -40, 150, 80), inset.Block);
        var design = InsertDesign.Limited(new() { IsUsed = true, Sections = new[] { InsertSection.Of(inset) } });
        var notes = new List<string>();
        var placed = new Probe(InsertBlock.Build(design, Outlines.Rectangle(new(100, 100, 170, 90)), 0, 30, new BlockText(), notes)!.Mesh);
        Assert.Empty(notes);
        Assert.Equal(30 - 16, placed.Column(185 + 10 + 18, 145 + 10 + 18).Max(s => s.To), 2);
        Assert.Equal(30, placed.Column(185 + 10 + 22, 145 + 10).Max(s => s.To), 2);
        session.AddToLibrary("", isEach: true);
        Assert.Equal(3, session.Library.Entries().Count);
        Assert.All(session.Library.Entries().Where(e => e.Name != "Both"), e => Assert.Null(InsetLibrary.Read(e.Path).Block));
    }

    [Theory]
    [InlineData("larger")]
    [InlineData("Trim")]
    [InlineData("into the bin")]
    [InlineData(null)]
    public void A_cutout_beyond_the_bin_brings_up_a_question(string? pick)
    {
        var session = InBin();
        user.Picks.Enqueue(pick);
        Move(session, 50);
        Assert.Empty(user.Picks);
        var (block, item) = (session.Project.Block, session.Project.Items[1]);
        if (pick is null)
        {
            Assert.Equal((120.0, 30.0), (block.Width, item.X));
            return;
        }
        Assert.Equal(80, block.Depth);
        double wall = Bin.Wall(block), half = block.Width / 2;
        if (pick == "larger") Assert.InRange(block.Width, 132, 134);
        else Assert.Equal(120, block.Width);
        if (pick == "Trim") Assert.Equal((50.0, true), (item.X, item.IsTrimmed));
        else Assert.InRange(half - item.X - 20, wall - .1, wall + 1.2);
        Assert.InRange(Area(session, 1), pick == "Trim" ? (30 - wall) * 40 - 20 : 1580, pick == "Trim" ? (30 - wall) * 40 + 10 : 1600);
        // The wall at the edge is as high as the block.
        var model = Printable(session);
        Assert.Equal(model.Height, new Probe(model.Mesh!).Column(half - .9, 1e-4).Max(s => s.To), 3);
        session.Undo();
        Assert.Equal((120.0, 30.0), (session.Project.Block.Width, session.Project.Items[1].X));
    }

    [Fact]
    public void Added_pockets_go_where_the_bin_has_room()
    {
        var session = InBin();
        session.Execute(new AddPocket(PocketForm.Rectangle, 100, 10));
        Assert.True(Math.Abs(session.Document.SelectedItem!.Y) > 28);
        session.Execute(new AddPocket(PocketForm.Rectangle, 100, 10));
        Printable(session);
        // Now it is full.
        user.Picks.Enqueue("larger");
        session.Execute(new AddPocket(PocketForm.Round, 40, 40));
        Assert.Empty(user.Picks);
        Assert.True(session.Project.Block.Width > 150);
        Printable(session);
        // A smaller bin asks as well.
        user.Picks.Enqueue(null);
        session.Execute(new ChangeBlock(session.Project.Block with { Width = 100 }));
        Assert.True(session.Project.Block.Width > 150);
        session.Execute(new ArrangeItems());
        Printable(session);
    }

    [Theory, InlineData(0.0), InlineData(90.0)]
    public void Drawn_pockets_follow_the_edges_of_the_bin(double turn)
    {
        var session = InBin();
        // Both are 5 mm from the left and right edge, and 20 mm from the others.
        for (int i = 0; i < 2; i++)
        {
            session.Select(i);
            session.Execute(new ChangeItem(session.Document.SelectedItem! with { X = i == 0 ? -35 : 35, Turn = turn }));
        }
        Rect2 Space(int i) => TraceModelBuilder.Opening(TraceModelBuilder.Parts(session.Project, null)[i].Placed!).Bounds;
        double Gap() => session.Project.Block.Width / 2 - Space(1).Right;
        var (gap, before) = (Gap(), Space(1));
        session.Execute(new ChangeBlock(session.Project.Block with { Width = 160 }));
        Assert.Equal(gap, Gap(), 2);
        Assert.Equal(before.X, Space(1).X, 2);
        Assert.Equal(before.Height, Space(1).Height, 2);
        Assert.Equal(before.Width + 20, Space(0).Width, 2);
        Printable(session);
        // Smaller, by dragging the right edge. The left pocket keeps its size.
        var left = Space(0).Width;
        session.Execute(new ResizeBin(new(-80, -40, 145, 80)));
        Assert.Equal(gap, Gap(), 2);
        Assert.Equal(left, Space(0).Width, 2);
        Assert.Equal(before.Width + 5, Space(1).Width, 2);
        Printable(session);
        // A side that both are far from changes nothing.
        session.Execute(new ChangeBlock(session.Project.Block with { Depth = 100 }));
        Assert.Equal(before.Height, Space(1).Height, 2);
        session.Undo();
        session.Undo();
        session.Undo();
        Assert.Equal(before, Space(1));
    }

    [Fact]
    public void Round_pockets_keep_their_size_and_move_with_the_edge()
    {
        var session = Start().Session;
        session.Execute(new AddPocket(PocketForm.Round, 30, 30));
        session.Execute(new ChangeBlock(session.Project.Block with { Width = 120, Depth = 80 }));
        Move(session, 40);
        double area = Area(session, 0);
        session.Execute(new ChangeBlock(session.Project.Block with { Width = 90 }));
        Assert.Equal(area, Area(session, 0), 1);
        Assert.InRange(session.Project.Items[0].X, 20, 28);
        Assert.Equal(90, session.Project.Block.Width);
        Printable(session);
        session.Undo();
        Assert.Equal((120.0, 40.0), (session.Project.Block.Width, session.Project.Items[0].X));
    }

    [Fact]
    public void Pockets_are_resized_from_one_side()
    {
        var session = Squares();
        var slot = session.Project.Items[1];
        foreach (var form in Enum.GetValues<PocketForm>())
        {
            var item = slot with { Form = form, Edge = TracedInset.ToPoints(PocketForms.Outline(form, 20, 60)), X = 10, Y = 5, Turn = 90, Grabs = new[] { new FingerGrab { X = 10, Y = 30 } } };
            var sized = PocketForms.Dragged(item, 1, 0, 30, 60);
            Assert.Equal((30.0, 60.0), (Math.Round(PocketForms.SizeOf(sized).Width, 2), Math.Round(PocketForms.SizeOf(sized).Height, 2)));
            // Its right side points up when it is turned, so it grows there by all of it.
            Assert.Equal((10.0, 10.0), (sized.X, sized.Y));
            Assert.Equal((15.0, 30.0), (sized.Grabs[0].X, sized.Grabs[0].Y));
        }
        // The ends of a slot stay round.
        var ends = PocketForms.Outline(PocketForm.Slot, 20, 90);
        Assert.InRange(Polygons.Area(ends), 20 * 70 + Math.PI * 100 - 5, 20 * 70 + Math.PI * 100 + 5);
        session.Execute(new ChangeItem(PocketForms.Dragged(session.Document.SelectedItem!, 0, 1, 40, 70), IsAlone: true));
        Assert.Equal(15, session.Project.Items[1].Y);
        Printable(session);
    }

    [Fact]
    public void Edges_snap_to_others_also_if_they_are_turned()
    {
        Outline Turned(double x, double y, double w, double h, double turn) => Outlines.Rectangle(new(-w / 2, -h / 2, w, h)).ConvertAll(q => Snapping.Turned(q, turn)).ConvertAll(q => (q.X + x, q.Y + y));
        var other = Turned(0, 0, 40, 60, 0);
        var own = Snapping.LinesOf(new[] { Turned(50, 5, 20, 20, 0) }, 0);
        var snaps = new Snapping(new[] { other }, Outlines.Rectangle(new(-70, -50, 140, 100)), 0, 4);
        // Its left side at 40 goes to 4 mm beside the right side at 20.
        Assert.Equal(-1, snaps.Nearest(true, own, -15, 2)!.Value.By, 6);
        // Upper sides line up at 30: from 15 by 14, one is missing.
        Assert.Equal(1, snaps.Nearest(false, own, 14, 2)!.Value.By, 6);
        // The right side meets the edge of the bin, but its left side does not go beyond that.
        Assert.Equal(1, snaps.Nearest(true, own, 9, 2)!.Value.By, 6);
        Assert.Null(snaps.Nearest(true, own, 34, 3));
        Assert.Null(snaps.Nearest(true, own, -10, 2));
        // Both turned by 30 degrees: side by side in that direction.
        var tilted = new[] { Turned(0, 0, 40, 60, 30) };
        Assert.Equal(30, Snapping.Direction(tilted), 3);
        var place = Snapping.Turned((35, 0), 30);
        var beside = Snapping.LinesOf(new[] { Turned(place.X, place.Y, 20, 20, 30) }, 30);
        Assert.Equal(-1, new Snapping(tilted, null, 30, 4).Nearest(true, beside, 0, 2)!.Value.By, 6);
        // A circle has no straight edge, but ends and a middle.
        Assert.Equal(6, Snapping.LinesOf(new[] { Outlines.Ellipse(new(0, 0, 30, 30), 96) }, 0).Count);
    }

    [Fact]
    public void Straight_sides_fill_up_to_square_corners()
    {
        // A hammer: a handle to the left, a head up and a claw down.
        var hammer = new Outline { (0, 40), (60, 40), (60, 10), (75, 0), (80, 30), (90, 50), (82, 70), (80, 100), (64, 100), (64, 60), (0, 60) };
        var right = ShapeFitter.Straightened(hammer, StraightSides.Right, 0);
        Assert.True(Outlines.IsSimple(right));
        Assert.Contains((90.0, 100.0), right.Select(q => (Math.Round(q.X, 6), Math.Round(q.Y, 6))));
        Assert.Contains((90.0, 0.0), right.Select(q => (Math.Round(q.X, 6), Math.Round(q.Y, 6))));
        Assert.True(Outlines.Contains(right, (88, 5)));
        // Only this side: beside the handle it stays as it was, also under the claw.
        Assert.False(Outlines.Contains(right, (62, 2)));
        Assert.False(Outlines.Contains(right, (30, 80)));
        Assert.Equal(9000, Polygons.Area(ShapeFitter.Straightened(hammer, StraightSides.All, 0)), 3);
        // The same if all of it is turned, on any side.
        for (int i = 0; i < 4; i++)
        {
            double turn = 90 * i + 20;
            var turned = ShapeFitter.Straightened(hammer.ConvertAll(q => Snapping.Turned(q, turn)), ShapeFitter.Sides[i], 20);
            Assert.Equal(Polygons.Area(right), Polygons.Area(turned), 3);
        }
        Assert.Equal(20, ShapeFitter.StraightTurn(Outlines.Rectangle(new(0, 0, 90, 30)).ConvertAll(q => Snapping.Turned(q, 20))), 1);
        Assert.Equal(0, ShapeFitter.StraightTurn(Outlines.Rectangle(new(0, 0, 30, 90)).ConvertAll(q => Snapping.Turned(q, -1))), 1);
        Assert.Equal(-3, ShapeFitter.StraightTurn(Outlines.Rectangle(new(0, 0, 30, 90)).ConvertAll(q => Snapping.Turned(q, -3))), 1);
        // The smallest box around a real hammer is slanted by 13 degrees, but it lies straight.
        var real = new Outline { (55, 83.6), (49, 78), (43.6, 64), (42.6, 51), (47, 46), (74, 42.6), (96, 42.4), (128, 46), (164, 49.6), (174, 48.4), (184, 52.8), (197, 53), (201, 48), (200, 42), (188, 28), (178.6, 18.4), (181, 14.4), (186, 14), (200, 24), (216, 38), (223.6, 51), (224.8, 72), (223.6, 81), (216.6, 94), (217, 112), (215, 116.4), (208, 117), (195, 115.6), (192.4, 110), (197, 98), (198.4, 86), (195, 79.6), (185, 78.8), (172, 82.8), (155.6, 80), (134, 79.2), (105.6, 80.4), (80, 77.2), (73, 77.8), (58.4, 84.4) };
        Assert.Equal(0, ShapeFitter.StraightTurn(real));
        Assert.InRange(ShapeFitter.StraightTurn(real.ConvertAll(q => Snapping.Turned(q, 20))), 18, 26);
    }

    /// <summary>A handle to the left, a head up with a narrower neck, and a claw down.</summary>
    static readonly Outline Hammer = new() { (0, 40), (60, 40), (60, 10), (75, 0), (80, 30), (90, 50), (82, 70), (80, 100), (60, 100), (58, 90), (60, 82), (66, 75), (66, 60), (0, 60) };

    [Fact]
    public void A_drawn_line_replaces_only_the_edge_beside_it()
    {
        double area = Polygons.Area(Hammer);
        // Beside the neck, from the widest place of the head to the handle: drawn a bit slanted, and too long or too short.
        foreach (double end in new[] { 50.0, 59, 61.5 })
        {
            var (from, to) = ShapeFitter.Snapped(Hammer, (57, 91), (58.5, end), 0, 2.5);
            Assert.Equal(from.X, to.X, 6);
            Assert.InRange(from.X, 57.99, 58.05);
            Assert.InRange(from.Y, 89.7, 90.3);
            var changed = ShapeFitter.WithLine(Hammer, from, to);
            Assert.True(Outlines.IsSimple(changed));
            Assert.True(Outlines.Contains(changed, (59, 70)));
            Assert.False(Outlines.Contains(changed, (57, 70)));
            // What is between x = 58 and the neck: 15 high and 8 wide, a slope of 7 from 8 to 2, and one of 8 from 2 to 0.
            Assert.Equal(area + 15 * 8 + 7 * 5 + 8 * 1, Polygons.Area(changed), 1.0);
            // Level as well: under the handle, to the claw.
            var (left, right) = ShapeFitter.Snapped(changed, (30, 38), (61, 37.5), 0, 2.5);
            Assert.Equal(40, left.Y, .05);
            Assert.Equal(left.Y, right.Y, 6);
        }
        // Turned with the thing, and in either direction.
        (double X, double Y) T(double x, double y) => Snapping.Turned((x, y), 25);
        var turned = Hammer.ConvertAll(q => T(q.X, q.Y));
        var line = ShapeFitter.Snapped(turned, T(58.5, 59), T(57, 91), 25, 2.5);
        Assert.Equal(area + 163, Polygons.Area(ShapeFitter.WithLine(turned, line.From, line.To)), 1.0);
        // A slanted line stays so, and ends at the edge. This one closes the corner between handle and claw.
        var slanted = ShapeFitter.Snapped(Hammer, (40, 39), (61, 20), 0, 2.5);
        Assert.Equal(area + 20 * 20 / 2, Polygons.Area(ShapeFitter.WithLine(Hammer, slanted.From, slanted.To)), 12.0);
        // It can also take something away: the tip of the head.
        Assert.Equal(area - 5 * 20, Polygons.Area(ShapeFitter.WithLine(Hammer, (56, 95), (84, 95))), 8.0);
        // Along a wavy edge, a line goes over the bumps instead of through them, wherever it is drawn.
        var wavy = Enumerable.Range(0, 121).Select(i => (X: (double)i, Y: 30 + Math.Sin(i / 6.0) * (1 + i / 120.0))).Reverse().Concat(new[] { (0.0, 0.0), (120.0, 0.0) }).ToList();
        foreach (double y in new[] { 29.5, 31, 32.5 })
        {
            var (first, second) = ShapeFitter.Snapped(wavy, (20, y), (105, y + 2), 0, 3);
            Assert.InRange(first.Y, 31.6, 32);
            Assert.Equal(first.Y, second.Y, 6);
            var flat = ShapeFitter.WithLine(wavy, first, second);
            Assert.InRange(Polygons.Area(flat) - Polygons.Area(wavy), 100, 190);
            Assert.True(Outlines.Contains(flat, (66, 31.5)));
        }
        // Drawn deep through the thing on purpose, it stays where it is.
        Assert.Equal(22, ShapeFitter.Snapped(wavy, (-2, 22), (122, 22), 0, 3).From.Y, 6);
        // A line somewhere else does nothing.
        Assert.Same(Hammer, ShapeFitter.WithLine(Hammer, (20, 50), (20, 50.4)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    public void All_places_for_straight_lines_are_found(double turn)
    {
        var turned = Hammer.ConvertAll(q => Snapping.Turned(q, turn));
        var options = StraightOptions.Of(turned, turn);
        var lines = options.Select(o => (o.Side, From: Snapping.Turned(o.From, -turn), To: Snapping.Turned(o.To, -turn), o.Gain)).ToList();
        // Beside the neck, from the top of the head down to the handle.
        var neck = Assert.Single(lines, l => l.Side == StraightSides.Left && Math.Abs(l.From.X - 58) < .01);
        Assert.Equal((60.0, 100.0), (Math.Round(Math.Min(neck.From.Y, neck.To.Y), 1), Math.Round(Math.Max(neck.From.Y, neck.To.Y), 1)));
        Assert.Equal(163 + 10, neck.Gain, 1.0);
        double area = Polygons.Area(turned);
        Assert.All(options, o =>
        {
            var changed = ShapeFitter.WithLine(turned, o.From, o.To, isFilled: true);
            Assert.True(Outlines.IsSimple(changed));
            Assert.Equal(area + o.Gain, Polygons.Area(changed), 6);
            // Once it is straight, it is not offered again.
            Assert.DoesNotContain(StraightOptions.Of(changed, turn), a => a.Side == o.Side && Outlines.Length(a.From, o.From) < 1 && Outlines.Length(a.To, o.To) < 1);
        });
        // A plain box has nothing to make straight.
        Assert.Empty(StraightOptions.Of(Outlines.Rectangle(new(0, 0, 90, 30)).ConvertAll(q => Snapping.Turned(q, turn)), turn));
    }

    [Fact]
    public void A_chosen_straight_line_is_kept_when_the_photo_turns()
    {
        var session = Traced();
        var camera = session.Models.Camera(session.Project, session.Document.Photo);
        // The shaft of the screwdriver is thinner than its handle.
        int tool = Enumerable.Range(0, 3).MaxBy(i => StraightOptions.Of(TraceModelBuilder.Part(session.Project, i, camera).Shape.Outline, 0).Count);
        session.Select(tool);
        var before = TraceModelBuilder.Part(session.Project, tool, camera).Shape.Outline;
        var option = StraightOptions.Of(before, 0)[0];
        session.Execute(new DrawStraightLine(option.From, option.To, IsFilled: true));
        double Area() => Polygons.Area(TraceModelBuilder.Part(session.Project, tool, session.Models.Camera(session.Project, session.Document.Photo)).Shape.Outline);
        double filled = Polygons.Area(before) + option.Gain;
        Assert.Equal(filled, Area(), 1.0);
        Assert.True(TraceJson.Deserialize(TraceJson.Serialize(session.Project)).Items[tool].StraightLines.Single().IsFilled);
        session.Execute(new RotatePhoto(true));
        Assert.True(session.Project.Items[tool].StraightLines.Single().IsFilled);
        Assert.Equal(filled, Area(), 3.0);
        MeshCheck.AssertPrintable(session.Models.Build(session.Project, session.Document.Photo).Mesh!, "Filled");
    }

    [Fact]
    public void Drawn_lines_can_be_deleted_and_are_saved()
    {
        var session = Traced();
        var camera = session.Models.Camera(session.Project, session.Document.Photo);
        int tool = session.Project.Items.ToList().FindIndex(i => i.Style == ShapeStyle.Clean);
        session.Select(tool);
        var before = TraceModelBuilder.Part(session.Project, tool, camera);
        // Closes the corner between the handle and the shaft of the screwdriver.
        var right = before.Shape.Outline.MaxBy(q => q.X);
        var top = before.Shape.Outline.MaxBy(q => q.Y);
        session.Execute(new DrawStraightLine(top, right));
        var after = TraceModelBuilder.Part(session.Project, tool, camera);
        Assert.True(Polygons.Area(after.Shape.Outline) > Polygons.Area(before.Shape.Outline) + 50);
        Assert.Single(session.Project.Items[tool].StraightLines);
        MeshCheck.AssertPrintable(session.Models.Build(session.Project, session.Document.Photo).Mesh!, "Line");
        Assert.Equal(session.Project.Items[tool].StraightLines, TraceJson.Deserialize(TraceJson.Serialize(session.Project)).Items[tool].StraightLines);
        // One that does not reach the edge twice is refused.
        session.Execute(new DrawStraightLine(top, top));
        Assert.Single(session.Project.Items[tool].StraightLines);
        session.Execute(new DeleteStraightLine(0));
        Assert.Equal(Polygons.Area(before.Shape.Outline), Polygons.Area(TraceModelBuilder.Part(session.Project, tool, camera).Shape.Outline), 6);
        session.Undo();
        session.Undo();
        Assert.Equal(before.Item, session.Project.Items[tool]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Straight_sides_keep_the_place_and_can_be_undone(bool isMirrored)
    {
        var session = Traced();
        var camera = session.Models.Camera(session.Project, session.Document.Photo);
        int tool = session.Project.Items.ToList().FindIndex(i => i.Style == ShapeStyle.Clean);
        session.Select(tool);
        session.Execute(new ChangeItem(session.Document.SelectedItem! with { IsMirrored = isMirrored }));
        TracedPart Part() => TraceModelBuilder.Part(session.Project, tool, camera);
        var before = Part();
        session.Execute(new Straighten(StraightSides.Right, 20));
        var after = Part();
        Assert.True(Polygons.Area(after.Shape.Outline) > Polygons.Area(before.Shape.Outline) + 20);
        // Nothing of the old pocket is outside of the new one.
        Assert.All(before.Placed!.Outline.Where((_, i) => i % 5 == 0), q => Assert.True(DistanceField.Of(new[] { after.Placed!.Outline }, 3).Distance(q) < .3));
        MeshCheck.AssertPrintable(session.Models.Build(session.Project, session.Document.Photo).Mesh!, "Straight");
        // Tracing again and saving keep it.
        session.Execute(new ChangeTrace(session.Project.Trace with { Sensitivity = 52 }));
        Assert.Contains(session.Project.Items, i => (i.Straight, i.StraightTurn) == (StraightSides.Right, 20.0));
        Assert.Contains(TraceJson.Deserialize(TraceJson.Serialize(session.Project)).Items, i => (i.Straight, i.StraightTurn) == (StraightSides.Right, 20.0));
        session.Undo();
        session.Undo();
        Assert.Equal(before.Item, session.Project.Items[tool]);
    }

    [Fact]
    public void A_straight_side_that_reaches_another_cutout_asks()
    {
        var session = Start().Session;
        session.Execute(new AddPocket(PocketForm.Round, 60, 60));
        session.Execute(new ChangeItem(session.Document.SelectedItem! with { X = 0, Y = 0 }));
        session.Execute(new AddPocket(PocketForm.Round, 20, 20));
        session.Execute(new ChangeItem(session.Document.SelectedItem! with { X = 30, Y = 30 }));
        session.Select(0);
        user.Picks.Enqueue(null);
        session.Execute(new Straighten(StraightSides.Right));
        Assert.Empty(user.Picks);
        Assert.Equal(StraightSides.None, session.Project.Items[0].Straight);
        // The other way is free.
        session.Execute(new Straighten(StraightSides.Left));
        Assert.Equal(StraightSides.Left, session.Project.Items[0].Straight);
        Printable(session);
    }

    static readonly PhotoMaker LetterMaker = new() { Paper = (279.4, 215.9), Target = (140, 108), Camera = (150, 90, 460) };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_size_of_the_paper_is_told_by_its_proportions(bool hasFocal)
    {
        var photo = LetterMaker.Take(new Thing(Things.Bar(140, 105, 160, 50, 0, 6), 6.5, (40, 42, 46)));
        if (!hasFocal) photo = photo with { Focal = 0 };
        var session = new ShapeTracerModule(new(user, new BlockText(), LetterMaker, folder, new(Path.Combine(folder, "library")))).Session;
        session.Execute(new UsePhoto(photo));
        Assert.Equal(PaperSize.Letter, session.Project.Trace.Paper.Size);
        // Tools are as high as the box, and widest at half of that.
        Assert.Equal(13, session.Project.Items[0].Thickness);
        TracedPart Part() => session.Models.Build(session.Project, session.Document.Photo).Parts[0];
        var size = Polygons.Bounds(Part().Shape.Outline);
        // Without the camera, it looks larger by how much nearer it is.
        double larger = hasFocal ? 1 : 460 / (460 - 6.5);
        Assert.Equal(160 * larger, size.Width, .8);
        Assert.Equal(50 * larger, size.Height, .8);

        // The wrong size is noted, and what was drawn by hand follows when it is corrected.
        session.Execute(new DrawStraightLine((size.X + 20, size.Bottom + .1), (size.X + 60, size.Bottom + .1)));
        session.Execute(new AddStroke(new() { IsAdded = true, Width = 8, Points = new[] { size.X + 80, size.Bottom, size.X + 80, size.Bottom + 12 } }));
        var right = Polygons.Bounds(Part().Shape.Outline);
        var (lines, grab) = (session.Project.Items[0].StraightLines, session.Project.Items[0].Grabs[0]);
        session.Execute(new ChangeTrace(session.Project.Trace with { Paper = session.Project.Trace.Paper with { Size = PaperSize.A4 } }));
        var wrong = session.Models.Build(session.Project, session.Document.Photo);
        Assert.Equal(PaperSize.Letter, wrong.LikelyPaper);
        Assert.Equal(160 * larger * 297 / 279.4, Polygons.Bounds(wrong.Parts[0].Shape.Outline).Width, .9);
        Assert.Single(session.Project.Items);
        session.Execute(new ChangeTrace(session.Project.Trace with { Paper = session.Project.Trace.Paper with { Size = PaperSize.Letter } }));
        Assert.Null(session.Models.Build(session.Project, session.Document.Photo).LikelyPaper);
        var again = Polygons.Bounds(Part().Shape.Outline);
        Assert.Equal(right.Width, again.Width, .3);
        Assert.Equal(right.Height, again.Height, .3);
        Assert.Equal(lines[0].FromX, session.Project.Items[0].StraightLines[0].FromX, .01);
        Assert.Equal(grab.Y, session.Project.Items[0].Grabs[0].Y, .01);
    }

    [Fact]
    public void Paper_is_taken_for_letter_unless_it_looks_like_another_size()
    {
        var session = Start().Session;
        Assert.Equal(PaperSize.Letter, session.Project.Trace.Paper.Size);
        session.Execute(new UsePhoto(Photo with { Focal = 0 }));
        Assert.Equal(PaperSize.A4, session.Project.Trace.Paper.Size);
        // A size that was picked by hand stays.
        session.Execute(new ChangeTrace(session.Project.Trace with { Paper = session.Project.Trace.Paper with { Size = PaperSize.A3 } }));
        Assert.Equal(PaperSize.A3, session.Project.Trace.Paper.Size);
        session.New();
        Assert.Equal(PaperSize.Letter, session.Project.Trace.Paper.Size);
    }

    [Fact]
    public void One_clearance_holds_for_all_tools()
    {
        var session = Traced();
        session.Execute(new DuplicateItem());
        session.Execute(new ArrangeItems());
        session.Execute(new AddPocket(PocketForm.Rectangle, 40, 30, (300, 0)));
        Rect2[] Sizes() => session.Models.Build(session.Project, session.Document.Photo).Parts.Select(p => Polygons.Bounds(TraceModelBuilder.Opening(p.Placed! with { Grabs = Array.Empty<FingerGrab>() }).Openings.SelectMany(o => o.Lower).ToList())).ToArray();
        var before = Sizes();
        session.Execute(new ChangeBlock(session.Project.Block with { Clearance = 2.6 }));
        var after = Sizes();
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(before[i].Width + 4, after[i].Width, .15);
            Assert.Equal(before[i].Height + 4, after[i].Height, .15);
        }
        // What was drawn stays as large as it was drawn.
        Assert.Equal((40, 30), (Math.Round(after[4].Width, 1), Math.Round(after[4].Height, 1)));
        Assert.Equal(300, after[4].X + after[4].Width / 2, .05);
        // Files from before had a clearance for each tool.
        var old = ProjectLimits.Apply(session.Project with { Block = session.Project.Block with { Clearance = null }, Items = session.Project.Items.Select(i => i with { Clearance = i.IsExact ? 0 : 1.2, IsExact = false }).ToArray() });
        Assert.Equal((1.2, 1), (old.Block.Clearance, old.Items.Count(i => i.IsExact)));
        Assert.Equal(0, old.Items[4].Clearance);
    }

    [Theory]
    [InlineData(CaptionStyle.Raised, CaptionSide.Back)]
    [InlineData(CaptionStyle.Cut, CaptionSide.Front)]
    [InlineData(CaptionStyle.Cut, CaptionSide.Left)]
    [InlineData(CaptionStyle.Raised, CaptionSide.Right)]
    public void A_caption_goes_along_any_edge(CaptionStyle style, CaptionSide side)
    {
        var session = Squares();
        foreach (bool isSet in new[] { false, true })
        {
            if (isSet) session.Execute(new ChangeBlock(session.Project.Block with { Width = 130, Depth = 80 }));
            session.Execute(new ChangeBlock(session.Project.Block with { Text = "noon", CaptionStyle = style, CaptionSide = side, CaptionAt = -900 }));
            var model = session.Models.Build(session.Project, null);
            Assert.Empty(model.Notes);
            MeshCheck.AssertPrintable(model.Mesh!, "Captioned");
            var (caption, area) = (model.Caption!, model.Area);
            var frame = Polygons.Bounds(caption.Frame);
            Assert.True(area.Inflate(-1.2).Contains((frame.X, frame.Y)) && area.Inflate(-1.2).Contains((frame.Right, frame.Bottom)));
            Assert.InRange(caption.At, -70, -5);
            // Nothing is cut where the letters are, which are as high or deep as they should be.
            Assert.All(model.Parts, p => Assert.False(Polygons.Bounds(p.Placed!.Outline).Inflate(.5).IntersectsWith(frame)));
            var letter = Polygons.Bounds(caption.Letters[0]);
            double top = new Probe(model.Mesh!).Column(letter.X + .33 - area.X - area.Width / 2, letter.Y + .37 - area.Y - area.Height / 2).Max(s => s.To);
            Assert.Equal(model.Height + (style == CaptionStyle.Cut ? -Captions.Depth : .4), top, 3);
        }
    }

    [Fact]
    public void A_caption_is_dragged_to_the_nearest_edge()
    {
        var area = new Rect2(-50, -30, 100, 60);
        var block = new TraceBlock { Text = "A" };
        TraceBlock To(double x, double y) => Captions.Dragged(block, area, (x, y));
        Assert.Equal((CaptionSide.Back, 12.0), (To(12, 25).CaptionSide, To(12, 25).CaptionAt));
        Assert.Equal((CaptionSide.Front, -20.0), (To(-20, -28).CaptionSide, To(-20, -28).CaptionAt));
        Assert.Equal((CaptionSide.Left, 5.0), (To(-60, 5).CaptionSide, To(-60, 5).CaptionAt));
        Assert.Equal((CaptionSide.Right, -8.0), (To(47, -8).CaptionSide, To(47, -8).CaptionAt));
    }

    [Fact]
    public void New_cutouts_go_where_they_are_drawn()
    {
        var session = Squares();
        session.Execute(new AddPocket(PocketForm.Slot, 12.5, 48, (-45, 7)));
        var item = session.Document.SelectedItem!;
        Assert.Equal((-45.0, 7.0), (item.X, item.Y));
        Assert.Equal((12.5, 48.0), (Math.Round(PocketForms.SizeOf(item).Width, 2), Math.Round(PocketForms.SizeOf(item).Height, 2)));
        var inset = session.Models.Inset(session.Project, null)!;
        session.Execute(new AddShape(inset, (0, 200)));
        Assert.Equal(6, session.Project.Items.Count);
        var added = Polygons.Bounds(TraceModelBuilder.Parts(session.Project, null).Skip(3).SelectMany(p => p.Placed!.Outline).ToList());
        Assert.Equal(0, added.X + added.Width / 2, .01);
        Assert.Equal(200, added.Y + added.Height / 2, .01);
        session.Undo();
        // Drawn over another one, the question comes up as for a move.
        user.Picks.Enqueue("Merge");
        session.Execute(new AddPocket(PocketForm.Rectangle, 30, 30, (15, 15)));
        Assert.Empty(user.Picks);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public void Ends_of_a_line_meet_edges_square_to_it(double turn)
    {
        (double X, double Y) At(double x, double y) => Snapping.Turned((x, y), turn);
        // An L, whose inner corner is at (20, 20).
        var outline = new Outline { (0, 0), (60, 0), (60, 20), (20, 20), (20, 70), (0, 70) }.ConvertAll(q => At(q.X, q.Y));
        var (from, to, isFromMet, isToMet) = ShapeFitter.Squared(outline, At(25, 22), At(25, 68), 3);
        Assert.True(isFromMet && isToMet);
        Assert.True(Outlines.Length(from, At(25, 20)) < .01 && Outlines.Length(to, At(25, 70)) < .01);
        (from, to, isFromMet, isToMet) = ShapeFitter.Squared(outline, At(25, 30), At(25, 50), 3);
        Assert.False(isFromMet || isToMet);
        Assert.True(Outlines.Length(from, At(25, 30)) < 1e-6 && Outlines.Length(to, At(25, 50)) < 1e-6);
    }

    [Fact]
    public void Hidden_sizes_stay_hidden()
    {
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            // A file from before the option.
            File.WriteAllText(file, "{\"UnitSystem\":0,\"LastProjectPath\":\"a\"}");
            var preferences = new JsonPreferences(file);
            Assert.True(preferences.ShowsSizes);
            Assert.Null(preferences.IsSectionOpen("a/Size"));
            preferences.SetSectionOpen("a/Size", false);
            preferences.SetSectionOpen("a/Lid", true);
            preferences.SetShowsSizes(false);
            preferences.SetLastProjectPath("b");
            var again = new JsonPreferences(file);
            Assert.Equal((false, "b"), (again.ShowsSizes, again.LastProjectPath));
            Assert.Equal((false, true, null), (again.IsSectionOpen("a/Size"), again.IsSectionOpen("a/Lid"), again.IsSectionOpen("b/Lid")));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void A_known_distance_corrects_all_sizes()
    {
        var session = Traced();
        Rect2 Size() => Polygons.Bounds(session.Models.Build(session.Project, session.Document.Photo).Parts[0].Shape.Outline);
        var before = Size();
        // 100 mm across are really 95, and nothing is known about the other direction.
        session.Execute(new Calibrate((50, 100), (150, 102), 95));
        Assert.Equal((PaperSize.Custom, 210.0), (session.Project.Trace.Paper.Size, session.Project.Trace.Paper.Height));
        Assert.Equal(297 * .95, session.Project.Trace.Paper.Width, .1);
        Assert.Equal(before.Width * .95, Size().Width, 1.0);
        Assert.Equal(before.Height, Size().Height, 1.0);
        session.Execute(new Calibrate((50, 20), (50, 120), 102));
        Assert.Equal(210 * 1.02, session.Project.Trace.Paper.Height, .01);
        // Nonsense is refused.
        var kept = session.Project.Trace.Paper;
        session.Execute(new Calibrate((50, 20), (50, 120), 1000));
        session.Execute(new Calibrate((50, 20), (50, 20), 10));
        Assert.Equal(kept, session.Project.Trace.Paper);
        session.Undo();
        session.Undo();
        Assert.Equal(PaperSize.A4, session.Project.Trace.Paper.Size);
        Assert.Equal(before, Size());
    }

    [Fact]
    public void Projects_and_unsaved_work_come_back()
    {
        var session = Traced();
        string path = Path.Combine(folder, "drawer." + TraceSession.ProjectExtension);
        session.Save(path);
        // The insert settings of other tools read the project itself.
        Assert.Equal(3, InsetLibrary.Read(path).Pockets.Count);
        session.Execute(new ChangeBlock(session.Project.Block with { Width = 260 }));
        session.New();
        session.Close();
        var next = Start().Session;
        Assert.Equal(2, next.Documents.Count);
        Assert.Null(next.Document.Photo);
        next.Activate(next.Documents[0]);
        Assert.Equal((260.0, true), (next.Project.Block.Width, next.Document.IsChanged));
        Assert.Equal(Photo.Data, next.Document.Photo!.Data);
        next.Close(next.Documents[0]);
        next.Open(path);
        Assert.Equal(0, next.Project.Block.Width);
        Assert.NotNull(next.Models.Build(next.Project, next.Document.Photo).Mesh);
    }

    [Fact]
    public void Library_shapes_fit_the_inserts_of_other_tools()
    {
        var session = Traced();
        session.AddToLibrary("Drawer set", isEach: false);
        session.AddToLibrary("", isEach: true);
        Assert.Equal(new[] { "Drawer set", "Tool 1", "Tool 2", "Tool 3" }, session.Library.Entries().Select(e => e.Name));
        var insets = session.Library.Entries().Select(e => InsetLibrary.Read(e.Path)).ToList();
        Assert.Equal(new[] { 3, 1, 1, 1 }, insets.Select(i => i.Pockets.Count));
        var notes = new List<string>();
        var design = InsertDesign.Limited(new() { IsUsed = true, Sections = new[] { InsertSection.Of(insets[1]), new() { Kind = InsertCell.Compartments }, InsertSection.Of(insets[3]) with { IsBelow = true } } });
        var block = InsertBlock.Build(design, Outlines.Rectangle(new(0, 0, 260, 220)), 0, 30, new BlockText(), notes);
        Assert.Empty(notes);
        Assert.Equal(6, block!.Cells);
        MeshCheck.AssertPrintable(block.Mesh, "Mixed block");
        session.SaveInset(Path.Combine(folder, "pass on.sccut"));
        Assert.Equal("pass on", InsetLibrary.Read(Path.Combine(folder, "pass on.sccut")).Name);
        string each = Path.Combine(folder, "each");
        session.SaveEach(each);
        var files = Directory.GetFiles(each).OrderBy(f => f).ToList();
        Assert.Equal(new[] { "Tool 1.sccut", "Tool 2.sccut", "Tool 3.sccut" }, files.Select(Path.GetFileName));
        Assert.All(files, f => Assert.Single(InsetLibrary.Read(f).Pockets));
        // Loading into a design without a block makes one, with the shape in place of the compartments it would begin with.
        var first = new InsertDesign().Adding(InsertSection.Of(InsetLibrary.Read(files[0])), 1);
        Assert.True(first.IsUsed);
        Assert.Equal(InsertCell.Traced, Assert.Single(first.Sections).Kind);
        Assert.Equal(new[] { "Tool 1", "Tool 2" }, first.Adding(InsertSection.Of(InsetLibrary.Read(files[1])), 1).Sections.Select(s => s.Shape!.Name));
    }

    [Fact]
    public void Every_export_is_written_in_true_size()
    {
        var module = Start();
        module.Session.Execute(new UsePhoto(Photo));
        foreach (var exporter in module.Exporters)
        {
            string file = Path.Combine(folder, $"out{exporter.Suffix}.{exporter.Extension}");
            module.Session.Export(exporter, file);
            Assert.True(new FileInfo(file).Length > 1000);
        }
        string svg = File.ReadAllText(Path.Combine(folder, "out outlines.svg"));
        var area = module.Session.Models.Build(module.Session.Project, Photo).Area;
        Assert.Equal(area.Width, double.Parse(Regex.Match(svg, "width=\"([0-9.]+)mm\"").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 2);
        Assert.Equal(3, Regex.Matches(svg, "<path").Count);
    }

    [Fact]
    public void Broken_values_are_repaired()
    {
        var project = ProjectLimits.Apply(new()
        {
            Name = null!, Trace = new() { Corners = new[] { double.NaN }, Paper = null!, Strokes = new Stroke[] { null!, new() } }, Block = null!,
            Items = new[] { null!, new TracedItem(), new TracedItem { Name = null!, Edge = new double[] { 0, 0, 10, 0, 10, 10 }, Clearance = double.NaN, Grabs = null!, Holes = null! } }
        });
        Assert.Equal(("Untitled", 1, 8, 0), (project.Name, project.Items.Count, project.Trace.Corners.Count, project.Trace.Strokes.Count));
        Assert.Equal((TraceBlock.UsualClearance, 0), (project.Items[0].Clearance, project.Items[0].Grabs.Count));
        Assert.Throws<System.Text.Json.JsonException>(() => TraceJson.DeserializeFile("{}"));
    }
}
