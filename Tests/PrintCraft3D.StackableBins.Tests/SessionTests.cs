using System.IO.Compression;
using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.Interaction;
using PrintCraft3D.StackableBins.Editing;
using PrintCraft3D.StackableBins.Features.Bins;
using PrintCraft3D.StackableBins.Features.Frame;
using PrintCraft3D.StackableBins.Features.Presets;

namespace PrintCraft3D.StackableBins.Tests;

public sealed class SessionTests : IUserInteraction, IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "printcraft-3d-tests", Guid.NewGuid().ToString("N"));
    readonly List<string> errors = new();
    bool confirms = true;
    readonly StackableBinsModule module;
    StackSession Session => module.Session;

    public SessionTests()
    {
        Directory.CreateDirectory(folder);
        module = Start();
    }

    StackableBinsModule Start() => new(new(this, new BlockText(), folder));
    public void Dispose() => Directory.Delete(folder, recursive: true);
    void IUserInteraction.Inform(string title, string text, bool isError) => errors.Add(title);
    bool IUserInteraction.Confirm(string title, string text) => confirms;
    Answer IUserInteraction.Ask(string title, string text) => Answer.Cancel;

    [Theory]
    [InlineData(StackKind.Bins)]
    [InlineData(StackKind.Drawers)]
    [InlineData(StackKind.FoldOut)]
    public void Bins_get_larger_for_a_traced_shape(StackKind kind)
    {
        Session.Execute(new ArrangeStack(kind));
        Session.Execute(new ChangeBin(Session.Document.SelectedBin with { Partitions = Array.Empty<Partition>(), Slots = new() { Layout = SlotLayout.None }, ScoopRadius = 0, Insert = new() }));
        var (container, before) = (Session.Container, Session.Project.Frame);
        var design = new InsertDesign().Adding(InsertSection.Of(TracedInset.Limited(new() { Name = "Bar", Pockets = new[] { new TracedPocket { Points = TracedInset.ToPoints(Outlines.Rectangle(new(0, 0, 230, 60))), Depth = 6 } } })!), 0);
        var size = InsertFit.Enlarged(design, 0, container, container.Size(), 0)!.Value;
        container.Apply(design, size);
        Assert.Equal(size, (Session.Project.Frame.Width, Session.Project.Frame.Depth));
        Assert.True(size.Width > 230);
        var model = Session.Models.Build(Session.Project);
        Assert.Contains(model.Parts, p => p.Kind == Geometry.PartKind.Insert);
        Assert.DoesNotContain(model.Bins.SelectMany(b => b.Notes), n => n.Contains("no room for the shape"));
        // One step brings back both.
        Session.Undo();
        Assert.Equal((before, false), (Session.Project.Frame, Session.Document.SelectedBin.Insert.IsUsed));
    }

    [Fact]
    public void Files_keep_the_name_of_the_ready_made_design()
    {
        var session = Start().Session;
        session.Execute(new UseStackSet(StackSets.All[1]));
        string path = Path.Combine(folder, "template" + ".project");
        session.Save(path);
        session.New();
        Assert.Null(session.Project.Template);
        session.Open(path);
        Assert.Equal(StackSets.All[1].Name, session.Project.Template);
        session.Execute(new UsePreset(BinPresets.For(session.Project.Kind)[^1]));
        Assert.Equal(BinPresets.For(session.Project.Kind)[^1].Name, session.Project.Bins[0].Template);
    }

    [Fact]
    public void Changes_can_be_undone_and_redone()
    {
        double before = Session.Document.SelectedBin.Height;
        Session.Execute(new ChangeBin(Session.Document.SelectedBin with { Height = 123 }));
        Session.Undo();
        Assert.Equal(before, Session.Document.SelectedBin.Height);
        Session.Redo();
        Assert.Equal(123, Session.Document.SelectedBin.Height);
    }

    [Fact]
    public void Values_stay_within_limits()
    {
        Session.Execute(new ChangeFrame(new() { Width = -5, Depth = double.NaN, Wall = 99, CornerRadius = 500, LatchesPerSide = 99 }));
        Session.Execute(new ChangeBin(new() { Height = 0, Openings = new[] { new Opening { Wall = Walls.All, Width = 1e9 } }, Slots = new() { Pitch = 0 } }));
        Assert.Equal(40, Session.Project.Frame.Width);
        Assert.Equal(Walls.Front, Session.Document.SelectedBin.Openings[0].Wall);
        Assert.NotEmpty(Session.Models.Build(Session.Project).Parts);
    }

    [Fact]
    public void Bins_are_added_moved_and_deleted()
    {
        Session.Execute(new UseStackSet(StackSets.All[0]));
        Session.Execute(new AddBin(BinPresets.All[0]));
        Assert.Equal((3, 1, "Bin"), (Session.Project.Bins.Count, Session.Document.Selected, Session.Document.SelectedBin.Name));
        Session.Execute(new DuplicateBin());
        Session.Execute(new DuplicateBin());
        Assert.Equal("Bin 3", Session.Document.SelectedBin.Name);
        Session.Execute(new MoveBin(-1));
        Assert.Equal(2, Session.Document.Selected);
        while (Session.Project.Bins.Count > 1) Session.Execute(new DeleteBin());
        Assert.Equal(CommandOutcome.Cancelled, Session.Execute(new DeleteBin()).Outcome);
    }

    [Fact]
    public void New_projects_begin_with_the_parts_bin_tower()
    {
        Assert.Equal((4, true, new StackProject().Name), (Session.Project.Bins.Count, Session.Project.IsStepped, Session.Project.Name));
        Assert.All(Session.Models.Build(Session.Project).Bins, b => Assert.Empty(b.Notes));
    }

    [Theory]
    [InlineData(StackKind.Bins)]
    [InlineData(StackKind.Drawers)]
    [InlineData(StackKind.FoldOut)]
    public void One_choice_sets_what_is_inside(StackKind kind)
    {
        Session.Execute(new UseStackSet(StackSets.All[0]));
        Session.Execute(new ArrangeStack(kind));
        Session.Execute(new ChangeBin(Session.Document.SelectedBin with { ScoopRadius = 0 }));
        Session.Execute(new SetInside(InsideKind.Empty));
        InsideKind Now() => SetInside.Of(Session.Project, Session.Document.SelectedBin);
        // From everything to everything, and nothing of what was there stays in the way.
        var kinds = new[] { InsideKind.Empty, InsideKind.Fixed, InsideKind.Adjustable, InsideKind.Block }.Where(k => k != InsideKind.Adjustable || kind == StackKind.Bins).ToArray();
        foreach (var from in kinds)
            foreach (var to in kinds)
            {
                Session.Execute(new SetInside(from));
                Assert.Null(Conflicts.Inside(Session.Project, Session.Document.SelectedBin, to));
                Session.Execute(new SetInside(to));
                Assert.Equal(to, Now());
                var bin = Session.Document.SelectedBin;
                Assert.Equal((to == InsideKind.Fixed ? 1 : 0, to == InsideKind.Adjustable, to == InsideKind.Block), (bin.Partitions.Count, bin.Slots.Layout != SlotLayout.None, bin.Insert.IsUsed));
            }
        if (kind != StackKind.Bins) Assert.NotNull(Conflicts.Inside(Session.Project, Session.Document.SelectedBin, InsideKind.Adjustable));
        // Another number of dividers keeps their look.
        Session.Execute(new SetInside(InsideKind.Fixed));
        Session.Execute(new ChangeBin(Session.Document.SelectedBin with { Partitions = Session.Document.SelectedBin.Partitions.Select(p => p with { Thickness = 2.4, Height = 20 }).ToArray() }));
        Session.Execute(new DividePartitions(3, 2));
        Assert.All(Session.Document.SelectedBin.Partitions, p => Assert.Equal((2.4, 20), (p.Thickness, p.Height)));
        Assert.Equal(3, Session.Document.SelectedBin.Partitions.Count);
    }

    [Fact]
    public void Drawers_have_designs_of_their_own()
    {
        Assert.Same(BinPresets.All, BinPresets.For(StackKind.Bins));
        foreach (var preset in BinPresets.For(StackKind.Drawers))
        {
            // Nothing that only bins have.
            var plain = new BinDesign();
            var design = preset.Create(new());
            Assert.Equal((plain.Front, plain.Knob, plain.Perforation, plain.Slots, plain.Ribs, plain.Lid, plain.ScoopRadius, 0), (design.Front, design.Knob, design.Perforation, design.Slots, design.Ribs, design.Lid, design.ScoopRadius, design.Openings.Count));
            Session.Execute(new ArrangeStack(StackKind.Drawers));
            Session.Execute(new AddBin(preset));
            Assert.Matches("^Drawer [0-9]+$", Session.Document.SelectedBin.Name);
            Session.Execute(new UsePreset(preset));
        }
        Assert.Equal(Session.Project.Bins.Count, Session.Project.Bins.Select(b => b.Name).Distinct().Count());
        var model = Session.Models.Build(Session.Project);
        Assert.All(model.Bins.Skip(1).Take(BinPresets.Drawers.Count), b => Assert.Empty(b.Notes));
        foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name);
    }

    [Fact]
    public void Partitions_are_spread_evenly()
    {
        Session.Execute(new UseStackSet(StackSets.All[0]));
        Session.Execute(new UsePreset(BinPresets.All[0]));
        Session.Execute(new DividePartitions(4, 2));
        Assert.Equal(new[] { 39.2, 78.4, 117.6, 58.4 }, Session.Document.SelectedBin.Partitions.Select(p => Math.Round(p.Position, 6)));
    }

    [Fact]
    public void What_is_inside_follows_the_size_of_the_bins()
    {
        Session.Execute(new UseStackSet(StackSets.All[0]));
        Session.Execute(new UsePreset(BinPresets.All[0]));
        Session.Execute(new DividePartitions(4, 2));
        var (frame, before) = (Session.Project.Frame, Session.Document.SelectedBin.Partitions);
        void AssertEven()
        {
            var now = Session.Project.Frame;
            Assert.Equal(new[] { 1, 2, 3 }.Select(i => Math.Round((now.Width - 2 * now.Wall) * i / 4, 2)).Append(Math.Round(now.Depth / 2 - now.Wall, 2)), Session.Document.SelectedBin.Partitions.Select(p => Math.Round(p.Position, 2)));
        }
        foreach (var (width, depth) in new[] { (260.0, 90.0), (70, 200), (400, 300) })
        {
            Session.Execute(new ChangeFrame(frame with { Width = width, Depth = depth }));
            AssertEven();
        }
        Session.Execute(new ChangeFrame(Session.Project.Frame with { Wall = 3 }));
        AssertEven();
        for (int i = 0; i < 4; i++) Session.Undo();
        Assert.Equal(before, Session.Document.SelectedBin.Partitions);
        // A loose block keeps its distance to the walls.
        var (small, large) = (Polygons.Bounds(Session.Container.Room(150, 100)!), Polygons.Bounds(Session.Container.Room(190, 160)!));
        Assert.Equal((40.0, 60.0), (Math.Round(large.Width - small.Width, 6), Math.Round(large.Height - small.Height, 6)));
    }

    [Fact]
    public void Projects_survive_saving_and_restarting()
    {
        Session.Execute(new ChangeBin(Session.Document.SelectedBin with { Slots = new() { Layout = SlotLayout.Both }, Partitions = new[] { new Partition { Position = 50 } } }));
        var path = Path.Combine(folder, "My stack.scstack");
        Session.Save(path);
        Assert.False(Session.Document.IsChanged);
        var saved = Session.Document.Snapshot();
        Session.Execute(new MoveBin(1));
        var changed = Session.Document.Snapshot();
        Assert.Equal(changed, Start().Session.Document.Snapshot());
        // An open file is shown as it is, with its changes.
        Session.Open(path);
        Assert.Equal(changed, Session.Document.Snapshot());
        Session.Close(Session.Document);
        Session.Open(path);
        Assert.Equal(saved, Session.Document.Snapshot());
        Assert.Equal("My stack", Session.Project.Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[1]")]
    [InlineData("{\"Bins\":[null]}")]
    [InlineData("{\"Bins\":[{\"Openings\":[{\"Shape\":\"Heart\"}]}]}")]
    public void Broken_files_leave_the_project_alone(string content)
    {
        var (path, before) = (Path.Combine(folder, "broken.scstack"), Session.Document.Snapshot());
        File.WriteAllText(path, content);
        Session.Open(path);
        Assert.Equal("Could not open the project", Assert.Single(errors));
        Assert.Equal(before, Session.Document.Snapshot());
    }

    [Fact]
    public void Several_projects_are_open_at_once()
    {
        var first = Session.Document;
        Session.Execute(new DuplicateBin());
        Session.New();
        var second = Session.Document;
        Assert.Equal((2, 4), (Session.Documents.Count, Session.Project.Bins.Count));
        Assert.NotEqual(first.Title, second.Title);
        Session.Activate(first);
        Session.Undo();
        Assert.Equal(4, Session.Project.Bins.Count);
        Session.Redo();
        var path = Path.Combine(folder, "Shelf.scstack");
        Session.Save(path);
        Session.Activate(second);
        Session.Open(path);
        Assert.Equal((first, 2), (Session.Document, Session.Documents.Count));

        var restarted = Start().Session;
        Assert.Equal(new[] { "Shelf", second.Title }, restarted.Documents.Select(d => d.Title));
        Assert.Equal(("Shelf", path), (restarted.Document.Title, restarted.Document.Path));
    }

    [Fact]
    public void Unsaved_changes_are_kept_unless_confirmed()
    {
        Session.Execute(new DuplicateBin());
        var changed = Session.Document;
        confirms = false;
        Assert.False(Session.Close(changed));
        Assert.Same(changed, Session.Document);
        confirms = true;
        Assert.True(Session.Close(changed));
        Assert.Equal(4, Assert.Single(Session.Documents).Project.Bins.Count);
    }

    [Fact]
    public void Work_from_version_1_3_comes_back()
    {
        Session.Execute(new DuplicateBin());
        var project = Session.Document.Snapshot();
        File.WriteAllText(Path.Combine(folder, "stack-session.json"), System.Text.Json.JsonSerializer.Serialize(new { Path = "", IsChanged = true, Project = project }));
        var restarted = Start().Session;
        Assert.Equal((project, true), (Assert.Single(restarted.Documents).Snapshot(), restarted.Document.IsChanged));
    }

    [Fact]
    public void Exports_hold_every_part()
    {
        Session.Execute(new UseStackSet(StackSets.All[0]));
        Session.Execute(new UsePreset(BinPresets.All.Single(p => p.Name == "Adjustable organizer")));
        foreach (var exporter in module.Exporters)
        {
            var path = Path.Combine(folder, $"out.{exporter.Extension}");
            Session.Export(exporter, path);
            Assert.True(new FileInfo(path).Length > 10000);
        }
        Assert.Empty(errors);
        using var zip = ZipFile.OpenRead(Path.Combine(folder, "out.zip"));
        // Organizer, two kinds of dividers, label, box with lid, and the list.
        Assert.Equal(7, zip.Entries.Count);
        using var list = new StreamReader(zip.GetEntry("Print list.txt")!.Open());
        Assert.Contains("2 x Parts bin divider left-right.stl", list.ReadToEnd());
    }

    [Fact]
    public void Conflicts_are_reported()
    {
        IReadOnlyList<string> Notes(BinDesign bin, StackFrame? frame = null) => Session.Models.Build(ProjectLimits.Apply(new() { Frame = frame ?? new(), Bins = new[] { bin } })).Bins[0].Notes;
        Assert.Contains(Notes(new() { Openings = new Opening[] { new(), new() } }), n => n.Contains("overlaps another opening"));
        Assert.Contains(Notes(new() { Openings = new Opening[] { new() { Wall = Walls.Left } } }), n => n.Contains("latch arm"));
        Assert.Contains(Notes(new() { Height = 25 }), n => n.Contains("need a bin height"));
        Assert.Contains(Notes(new(), new() { Width = 300, Depth = 300 }), n => n.Contains("Too large for the printer"));
        Assert.Contains(Notes(new() { Partitions = new[] { new Partition { Position = 60 } }, Slots = new() { Layout = SlotLayout.LeftToRight } }), n => n.Contains("fixed partition is in their way"));
    }
}
