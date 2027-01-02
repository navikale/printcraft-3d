using System.IO.Compression;
using PrintCraft3D.Canisters.Editing;
using PrintCraft3D.Canisters.Features;
using PrintCraft3D.Canisters.Features.Presets;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.Canisters.Tests;

public sealed class SessionTests : IDisposable
{
    sealed class Silent : IUserInteraction
    {
        public List<string> Messages { get; } = new();
        void IUserInteraction.Inform(string title, string text, bool isError) => Messages.Add(title);
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    readonly string folder = Directory.CreateTempSubdirectory("canisters").FullName;
    readonly Silent user = new();
    CanistersModule Start() => new(new(user, new BlockText(), folder));
    public void Dispose() => Directory.Delete(folder, true);

    public static IEnumerable<object[]> Sets => CanisterSets.All.Select(s => new object[] { s.Name });

    [Theory]
    [MemberData(nameof(Sets))]
    public void Sets_are_printable_as_they_are(string name)
    {
        var project = CanisterSets.All.Single(s => s.Name == name).Create();
        var limited = ProjectLimits.Apply(project);
        Assert.Equal((project.Frame, project.Lid), (limited.Frame, limited.Lid));
        Assert.Equal(project.Canisters, limited.Canisters);
        var model = Check.Builder.Build(limited);
        foreach (var part in model.Parts) Check.AssertClosed(part.Printed, part.Name);
        Assert.All(model.Canisters.SelectMany(c => c.Notes), n => Assert.True(n.Contains("print it with supports") || n.Contains("filament fits too") || n.StartsWith("Print the "), n));
    }

    [Theory]
    [InlineData(BodyShape.Round, false)]
    [InlineData(BodyShape.Round, true)]
    [InlineData(BodyShape.Rectangle, false)]
    [InlineData(BodyShape.Rectangle, true)]
    public void Canisters_get_larger_for_a_traced_shape(BodyShape shape, bool isOpen)
    {
        var session = Start().Session;
        session.Execute(new ChangeFrame(session.Project.Frame with { Shape = shape, IsOpen = isOpen }));
        session.Execute(new ChangeCanister(new() { Name = "One", Height = 60 }));
        var (container, before) = (session.Container, session.Project.Frame);
        var design = new InsertDesign().Adding(InsertSection.Of(TracedInset.Limited(new() { Name = "Bar", Pockets = new[] { new TracedPocket { Points = TracedInset.ToPoints(Outlines.Rectangle(new(0, 0, 120, 25))), Depth = 6 } } })!), 0);
        var size = InsertFit.Enlarged(design, 0, container, container.Size(), 0)!.Value;
        container.Apply(design, size);
        var frame = session.Project.Frame;
        Assert.True((shape == BodyShape.Rectangle ? frame.Length : frame.Size) is > 120 and < 170);
        var model = Check.Builder.Build(session.Project);
        Assert.Contains(model.Parts, p => p.Kind == Geometry.PartKind.Insert);
        Assert.DoesNotContain(model.Canisters.SelectMany(c => c.Notes), n => n.Contains("no room for the shape"));
        session.Undo();
        Assert.Equal((before, false), (session.Project.Frame, session.Document.SelectedCanister.Insert.IsUsed));
    }

    [Fact]
    public void Files_keep_the_name_of_the_ready_made_design()
    {
        var session = Start().Session;
        session.Execute(new UseSet(CanisterSets.All[1]));
        string path = Path.Combine(folder, "template" + ".project");
        session.Save(path);
        session.New();
        Assert.Null(session.Project.Template);
        session.Open(path);
        Assert.Equal(CanisterSets.All[1].Name, session.Project.Template);
    }

    [Fact]
    public void A_loose_block_keeps_its_distance_to_the_walls_in_any_size()
    {
        var container = Start().Session.Container;
        var (small, large) = (Polygons.Bounds(container.Room(80, 80)!), Polygons.Bounds(container.Room(120, 120)!));
        Assert.Equal((40.0, 40.0), (Math.Round(large.Width - small.Width, 2), Math.Round(large.Height - small.Height, 2)));
    }

    [Fact]
    public void Edits_can_be_undone_and_survive_a_restart()
    {
        var session = Start().Session;
        var before = session.Project;
        session.Execute(new AddCanister());
        session.Execute(new ChangeCanister(session.Document.SelectedCanister with { Height = 33, Pattern = new() { Kind = PatternKind.Weave } }));
        session.Execute(new SharePattern());
        Assert.All(session.Project.Canisters, c => Assert.Equal(PatternKind.Weave, c.Pattern.Kind));
        Assert.Equal(3, session.Project.Canisters.Select(c => c.Name).Distinct().Count());
        session.Execute(new MoveCanister(-1));
        session.Execute(new DeleteCanister());
        Assert.Equal(2, session.Project.Canisters.Count);
        session.Close();
        Assert.Equal(CanisterJson.Serialize(session.Project), CanisterJson.Serialize(Start().Session.Project));
        for (int i = 0; i < 5; i++) session.Undo();
        Assert.Equal(CanisterJson.Serialize(before), CanisterJson.Serialize(session.Project));
        session.Redo();
        Assert.Equal(3, session.Project.Canisters.Count);
    }

    [Fact]
    public void Projects_and_exports_are_written()
    {
        var module = Start();
        var session = module.Session;
        session.Execute(new UseSet(CanisterSets.All[2]));
        string path = Path.Combine(folder, "Kitchen.sccan");
        session.Save(path);
        session.New();
        Assert.Equal((2, "Untitled"), (session.Documents.Count, session.Project.Name));
        session.Open(path);
        Assert.Equal(2, session.Documents.Count);
        Assert.Equal(2, Start().Session.Documents.Count);
        Assert.Equal(("Kitchen", 90.0), (session.Project.Name, session.Project.Frame.Size));
        foreach (var exporter in module.Exporters)
        {
            string file = Path.Combine(folder, exporter.FileName(session.Project, 0) + "." + exporter.Extension);
            session.Export(exporter, file);
            Assert.True(new FileInfo(file).Length > 10000);
        }
        using (var zip = ZipFile.OpenRead(Path.Combine(folder, "Kitchen print kit.zip"))) Assert.Equal(7, zip.Entries.Count);
        Assert.Empty(user.Messages);
        foreach (var document in session.Documents.ToList()) Assert.True(session.Close(document));
        Assert.Equal("", Assert.Single(session.Documents).Path);
        File.WriteAllText(path, "{\"Canisters\":[null]}");
        session.Open(path);
        Assert.Single(user.Messages);
    }

    [Fact]
    public void New_projects_have_no_ring_and_no_separate_floor()
    {
        var model = Check.Builder.Build(Start().Session.Project);
        Assert.Equal(new[] { PartKind.Canister, PartKind.Canister, PartKind.Lid }, model.Parts.Select(p => p.Kind));
    }

    [Fact]
    public void Broken_values_are_repaired()
    {
        var project = CanisterJson.Deserialize("{\"Frame\":null,\"Lid\":null,\"Canisters\":[null,{\"Name\":\" \",\"Height\":-5,\"Pattern\":null,\"Label\":null}]}");
        Assert.NotEmpty(Check.Builder.Build(project).Parts);
    }
}
