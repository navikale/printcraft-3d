using System.IO.Compression;
using PrintCraft3D.Interaction;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Features;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.ShapeTracer.Tests;

/// <summary>Boxes that are cut for the printer, and tools that are merged.</summary>
public sealed class SplitTests : IDisposable
{
    sealed class Picking : IUserInteraction
    {
        public Queue<string> Picks { get; } = new();
        int IUserInteraction.Choose(string title, string text, IReadOnlyList<Choice> choices)
        {
            string pick = Picks.Dequeue();
            return Enumerable.Range(0, choices.Count).First(i => choices[i].Name.Contains(pick));
        }
        void IUserInteraction.Inform(string title, string text, bool isError) => throw new InvalidOperationException($"{title}: {text}");
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    readonly string folder = Directory.CreateTempSubdirectory("split").FullName;
    readonly Picking user = new();
    readonly ShapeTracerModule module;
    TraceSession Session => module.Session;
    public SplitTests() => module = new(new(user, new BlockText(), new PhotoMaker(), folder, new(Path.Combine(folder, "library"))));
    public void Dispose() => Directory.Delete(folder, true);

    /// <summary>Two rows of three pockets, with some wall between them.</summary>
    void Fill(double wall, double width = 80, double length = 70, double floor = 3, double depth = 10)
    {
        Session.Execute(new ChangeBlock(Session.Project.Block with { Floor = floor }));
        for (int i = 0; i < 6; i++)
        {
            Session.Execute(new AddPocket(PocketForm.Rectangle, width, length, ((i % 3 - 1) * (width + wall), (i / 3 - .5) * (length + wall))));
            Session.Execute(new ChangeItem(Session.Document.SelectedItem! with { Name = $"T{i}", Depth = depth }));
        }
    }
    void Split(SplitMode mode, SideJointKind? kind = null, params BoxCut[] cuts) =>
        Session.Execute(new ChangeSplit(new() { Mode = mode, Cuts = cuts, IsGlued = kind is null, Link = new SplitDesign().Link with { Kind = kind ?? SideJointKind.Rail } }));
    TraceModel Model => Session.Models.Build(Session.Project, null);

    /// <summary>All pieces are printable, fit the bed, do not reach into each other, and are the whole block together.</summary>
    static void AssertPieces(TraceModel model, bool isWhole = false)
    {
        var printer = model.Project.Printer;
        Assert.All(model.Pieces, p => MeshCheck.AssertPrintable(p.Mesh, p.Name));
        foreach (var p in model.Pieces)
        {
            var (_, width, depth) = PieceEdges.Laid(p.Mesh);
            Assert.True(width <= printer.Width + .01 && depth <= printer.Depth + .01 || width <= printer.Depth + .01 && depth <= printer.Width + .01, $"{p.Name}: {width} x {depth}");
        }
        var (whole, pieces) = (new Probe(model.Mesh!), model.Pieces.Select(p => new Probe(p.Mesh)).ToList());
        double missing = 0, all = 0;
        for (double x = -model.Area.Width / 2 + .613; x < model.Area.Width / 2; x += 1.37)
            for (double y = -model.Area.Height / 2 + .457; y < model.Area.Height / 2; y += 1.29)
            {
                // The slits are thinner than the steps.
                if (model.Split!.Lines.Any(l => Math.Abs((l.IsUpright ? x + model.Area.X + model.Area.Width / 2 : y + model.Area.Y + model.Area.Height / 2) - l.At) < .06)) continue;
                var spans = pieces.SelectMany(p => p.Column(x, y)).OrderBy(s => s.From).ToList();
                for (int i = 0; i + 1 < spans.Count; i++) Assert.True(spans[i].To <= spans[i + 1].From + 1e-3, $"Pieces overlap at {x}, {y}: {string.Join(" ", spans)}");
                double solid = whole.Column(x, y).Sum(s => s.To - s.From), left = spans.Sum(s => s.To - s.From);
                Assert.True(left <= solid + 1e-3, $"There is more than before at {x}, {y}.");
                (missing, all) = (missing + solid - left, all + solid);
            }
        Assert.InRange(missing / all, -1e-6, isWhole ? .003 : .03);
    }

    [Fact]
    public void A_block_that_fits_the_printer_is_not_cut()
    {
        Fill(4, 60, 50);
        Assert.Empty(Model.Pieces);
        Assert.Empty(Model.Notes);
        Session.Execute(new ChangePrinter(new() { Width = 100, Depth = 100 }));
        Assert.NotEmpty(Model.Pieces);
        Split(SplitMode.OnePiece);
        Assert.Empty(Model.Pieces);
        Assert.Contains(Model.Notes, n => n.Contains("too large"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(SideJointKind.Rail)]
    [InlineData(SideJointKind.RailClick)]
    [InlineData(SideJointKind.Keys)]
    [InlineData(SideJointKind.Magnets)]
    public void A_large_block_is_cut_between_the_tools(SideJointKind? kind)
    {
        Fill(26);
        Session.Execute(new ChangePrinter(new() { Width = 180, Depth = 180 }));
        Split(SplitMode.AsNeeded, kind);
        var model = Model;
        Assert.InRange(model.Pieces.Count, 2, 4);
        Assert.Empty(model.Notes);
        Assert.All(model.Split!.Lines, l => Assert.True(l.Crossed == 0 && Math.Min(l.LowWall, l.HighWall) >= model.Split.Wall - .02));
        AssertPieces(model, kind is null);
        Assert.Equal(kind is not null, model.Joints.Count > 0);
        Assert.Equal(kind == SideJointKind.Keys, model.Keys.Count > 0);
        Assert.All(model.Keys, k => MeshCheck.AssertPrintable(k.Mesh, k.Name));
        if (kind is null) return;
        // Nothing is seen of the joints from above, and the walls have room for high ones.
        var (whole, probes) = (new Probe(model.Mesh!), model.Pieces.Select(p => new Probe(p.Mesh)).ToList());
        Assert.Contains(model.Joints, j => whole.Column(j.X + j.Width / 2 - model.Area.X - model.Area.Width / 2 + .07, j.Y + j.Height / 2 - model.Area.Y - model.Area.Height / 2 + .07).Max(s => s.To) > model.Height - .01);
        foreach (var joint in model.Joints)
        {
            double x = joint.X + joint.Width / 2 - model.Area.X - model.Area.Width / 2, y = joint.Y + joint.Height / 2 - model.Area.Y - model.Area.Height / 2;
            foreach (var (dx, dy) in new[] { (2.03, .07), (-2.03, .07), (.07, 2.03), (.07, -2.03) }) Assert.Equal(whole.Column(x + dx, y + dy).Max(s => s.To), probes.SelectMany(p => p.Column(x + dx, y + dy)).Max(s => s.To), 3);
        }
    }

    [Fact]
    public void Rails_hold_and_have_play()
    {
        Fill(26);
        Session.Execute(new ChangePrinter(new() { Width = 180, Depth = 180 }));
        foreach (var kind in new[] { SideJointKind.Rail, SideJointKind.RailClick })
        {
            Split(SplitMode.AsNeeded, kind);
            var model = Model;
            var probes = model.Pieces.Select(p => new Probe(p.Mesh)).ToList();
            // A piece that is pulled away from another one meets the rail.
            var line = model.Split!.Lines.First(l => l.IsUpright);
            double at = line.At - model.Area.X - model.Area.Width / 2;
            var joint = model.Joints.First(j => Math.Abs(j.X + j.Width / 2 - line.At) < .01);
            double y = joint.Y + joint.Height / 2 - model.Area.Y - model.Area.Height / 2;
            double Reach(double off, double z) => Enumerable.Range(0, 80).Select(k => at + .06 + k * .1).TakeWhile(x => probes.Any(p => p.Column(x, y + off).Any(s => s.From < z && s.To > z))).Count() * .1;
            Assert.InRange(Reach(.03, 1.1), 3.7, 4.2);
            // Behind the neck there is material of the other piece, and the head is wider than that.
            bool Has(double deep, double off, bool isRail) => model.Pieces.Zip(probes).Where(p => isRail == p.First.Area.Right < line.At + .1).Any(p => p.Second.Column(at + deep, y + off).Any(s => s.From < 1.1 && s.To > 1.1));
            foreach (double off in new[] { 5.03, -5.03 }) Assert.True(Has(1, off, false) && Has(3.7, off, true) && !Has(1, off, true) && !Has(3.7, off, false));
            // The rail ends below what covers it.
            Assert.Equal(kind == SideJointKind.RailClick, Reach(.03, (model.Height - 1) / 2) > 4.15);
        }
    }

    [Fact]
    public void Joints_fit_below_the_cutouts_if_the_walls_are_thin()
    {
        Fill(4);
        Session.Execute(new ChangePrinter(new() { Width = 180, Depth = 180 }));
        Split(SplitMode.AsNeeded, SideJointKind.Rail);
        Assert.NotEmpty(Model.Joints);
        AssertPieces(Model);
        // Without the height for a click, the rails only slide in.
        int rails = Model.Joints.Count;
        Split(SplitMode.AsNeeded, SideJointKind.RailClick);
        Assert.Equal(rails, Model.Joints.Count);
        Assert.Contains(Model.Notes, n => n.Contains("do not click"));
        Split(SplitMode.AsNeeded, SideJointKind.Magnets);
        Assert.Empty(Model.Joints);
        Assert.Contains(Model.Notes, n => n.Contains("no room for a joint"));
        AssertPieces(Model, true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_tool_gets_a_piece_with_walls_on_all_sides(bool isSet)
    {
        Fill(2);
        if (isSet) Session.Execute(new ChangeBlock(Session.Project.Block with { Width = 260, Depth = 160 }));
        Split(SplitMode.EachTool, SideJointKind.Rail);
        var model = Model;
        Assert.Equal(6, model.Pieces.Count);
        Assert.All(model.Pieces, p => Assert.Single(p.Things));
        Assert.Equal(Enumerable.Range(0, 6), model.Pieces.SelectMany(p => p.Things).Order());
        Assert.Contains(model.Notes, n => n.Contains("wall"));
        var before = Session.Project;
        double beside = model.Parts.Min(p => Polygons.Bounds(p.Placed!.Outline).X) - model.Area.X;
        Session.Execute(new MakeRoomForCuts());
        model = Model;
        Assert.Empty(model.Notes);
        Assert.Equal(6, model.Pieces.Count);
        Assert.All(model.Split!.Lines, l => Assert.True(Math.Min(l.LowWall, l.HighWall) >= model.Split.Wall - .02));
        // Tools keep their size, and the outer walls stay.
        Assert.Equal(before.Items.Select(i => i.Edge.Count), Session.Project.Items.Select(i => i.Edge.Count));
        Assert.Equal(beside, model.Parts.Min(p => Polygons.Bounds(p.Placed!.Outline).X) - model.Area.X, .6);
        AssertPieces(model);
        Session.Undo();
        Assert.Equal(before, Session.Project with { Items = before.Items });
        Assert.Equal(before.Items, Session.Project.Items);
    }

    [Fact]
    public void Own_cuts_go_where_they_are_put()
    {
        Fill(10);
        Split(SplitMode.Own, SideJointKind.Rail, new BoxCut(false, 0), new BoxCut(true, 45, 40), new BoxCut(true, 0, -40), new BoxCut(true, 5000));
        var model = Model;
        // One through the block, and one through each half, of which one goes through a tool.
        Assert.Equal(4, model.Pieces.Count);
        Assert.Contains(model.Notes, n => n.Contains("goes through T1"));
        Assert.Contains(model.Notes, n => n.Contains("nothing to cut"));
        AssertPieces(model);
        var again = TraceJson.Deserialize(TraceJson.Serialize(Session.Project));
        Assert.Equal(Session.Project.Split, again.Split);
        Assert.Equal(Session.Project.Printer, again.Printer);
        // They turn with the box, and four turns are none.
        var cuts = Session.Project.Split.Cuts;
        Session.Execute(new RotateLayout(true));
        Assert.Equal(4, Model.Pieces.Count);
        Assert.Contains(Model.Notes, n => n.Contains("goes through T1"));
        for (int i = 0; i < 3; i++) Session.Execute(new RotateLayout(true));
        Assert.Equal(cuts.Select(c => (c.IsUpright, c.At + 0.0, c.Beside)), Session.Project.Split.Cuts.Select(c => (c.IsUpright, c.At + 0.0, c.Beside)));
    }

    [Fact]
    public void Automatic_cuts_can_be_taken_over_and_added_to()
    {
        Fill(10);
        Session.Execute(new ChangePrinter(new() { Width = 180, Depth = 180 }));
        int count = Model.Pieces.Count;
        Session.Execute(new ChangeSplit(Session.Project.Split with { Mode = SplitMode.Own }));
        Assert.Equal(count, Model.Pieces.Count);
        Session.Execute(new AddCut(true));
        Session.Execute(new AddCut(false));
        Assert.Equal(count + 2, Model.Pieces.Count);
        Assert.All(Model.Split!.Lines, l => Assert.Equal(0, l.Crossed));
    }

    [Fact]
    public void A_tool_that_is_too_long_is_cut_through()
    {
        Session.Execute(new AddPocket(PocketForm.Rectangle, 300, 40));
        Session.Execute(new ChangePrinter(new() { Width = 200, Depth = 200 }));
        var model = Model;
        Assert.Equal(2, model.Pieces.Count);
        Assert.Contains(model.Notes, n => n.Contains("goes through"));
        AssertPieces(model);
    }

    [Fact]
    public void Pieces_are_exported()
    {
        Fill(26);
        Session.Execute(new ChangePrinter(new() { Width = 180, Depth = 180 }));
        Split(SplitMode.AsNeeded, SideJointKind.Keys);
        var model = Model;
        foreach (var exporter in module.Exporters)
        {
            using var file = new MemoryStream();
            exporter.Write(file, model);
            Assert.True(file.Length > 100, exporter.Label);
            if (exporter is not PieceKitExporter) continue;
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            Assert.Equal(model.Pieces.Count + model.Keys.Count + 1, zip.Entries.Count);
        }
    }

    [Theory]
    [InlineData(true, PocketForm.Rectangle)]
    [InlineData(true, PocketForm.Round)]
    [InlineData(false, PocketForm.Rectangle)]
    public void Neighbors_become_one_tool(bool opens, PocketForm form)
    {
        Session.Execute(new AddPocket(form, 50, 50, (-27, 0)));
        Session.Execute(new AddPocket(form, 50, 50, (27, 0)));
        Session.Execute(new AddPocket(form, 50, 50, (81, 0)));
        Session.Select(0);
        user.Picks.Enqueue("Pocket 2");
        user.Picks.Enqueue(opens ? "Open" : "Keep");
        Session.Merge();
        Assert.Empty(user.Picks);
        var model = Model;
        Assert.Empty(model.Notes);
        Assert.Equal(opens ? 4 : 3, Session.Project.Items.Count);
        Assert.Equal(opens ? 2 : 3, InsetShape.Of(model.Inset!).Openings.Count);
        MeshCheck.AssertPrintable(model.Mesh!, "Merged");
        // The wall is gone down to the floor, and the one to the third stays.
        var probe = new Probe(model.Mesh!);
        double Top(double x) => probe.Column(x - model.Area.X - model.Area.Width / 2 + 1e-4, .013 - model.Area.Y - model.Area.Height / 2).Max(s => s.To);
        Assert.Equal(opens ? model.Height - 10 : model.Height, Top(0), 2);
        Assert.Equal(model.Height, Top(54), 2);
        // They move together, and stay on one piece.
        Split(SplitMode.EachTool, SideJointKind.Rail);
        Assert.Equal(2, Model.Pieces.Count);
        Session.Execute(new ChangeItem(Session.Project.Items[0] with { X = -40, Y = 20 }));
        Assert.Equal((14.0, 20.0), (Session.Project.Items[1].X, Session.Project.Items[1].Y));
        Assert.Equal(opens ? 2 : 3, InsetShape.Of(Model.Inset!).Openings.Count);
        // Separated, each is as before.
        Session.Execute(new Separate());
        Assert.Equal(3, Session.Project.Items.Count);
        Assert.Equal(3, InsetShape.Of(Model.Inset!).Openings.Count);
    }
}
