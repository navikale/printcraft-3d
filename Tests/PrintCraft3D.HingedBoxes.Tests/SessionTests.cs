using System.IO.Compression;
using PrintCraft3D.Interaction;
using PrintCraft3D.HingedBoxes.Features;
using PrintCraft3D.HingedBoxes.Features.Presets;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.HingedBoxes.Tests;

public sealed class SessionTests : IDisposable
{
    sealed class Silent : IUserInteraction
    {
        void IUserInteraction.Inform(string title, string text, bool isError) => throw new InvalidOperationException($"{title}: {text}");
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    readonly string folder = Directory.CreateTempSubdirectory("hinged").FullName;
    HingedBoxesModule Start() => new(new(new Silent(), new BlockText(), folder));
    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public void Files_keep_the_name_of_the_ready_made_design()
    {
        var session = Start().Session;
        session.Execute(new UseSet(BoxSets.All[1]));
        string path = Path.Combine(folder, "template" + ".project");
        session.Save(path);
        session.New();
        Assert.Null(session.Project.Template);
        session.Open(path);
        Assert.Equal(BoxSets.All[1].Name, session.Project.Template);
    }

    [Fact]
    public void A_loose_block_keeps_its_distance_to_the_walls_in_any_size()
    {
        var container = Start().Session.Container;
        var (small, large) = (Polygons.Bounds(container.Room(150, 100)!), Polygons.Bounds(container.Room(190, 160)!));
        Assert.Equal((40.0, 60.0), (Math.Round(large.Width - small.Width, 2), Math.Round(large.Height - small.Height, 2)));
    }

    [Fact]
    public void Boxes_get_larger_for_a_traced_shape()
    {
        var session = Start().Session;
        var (container, before) = (session.Container, session.Document.SelectedBox);
        var design = new InsertDesign().Adding(InsertSection.Of(TracedInset.Limited(new() { Name = "Bar", Pockets = new[] { new TracedPocket { Points = TracedInset.ToPoints(Outlines.Rectangle(new(0, 0, 230, 40))), Depth = 6 } } })!), 0);
        var size = InsertFit.Enlarged(design, 0, container, container.Size(), 0)!.Value;
        container.Apply(design, size);
        var box = session.Document.SelectedBox;
        Assert.Equal(size, (box.Width, box.Depth));
        Assert.InRange(box.Width, 231, 240);
        Assert.Equal(before.Depth, box.Depth);
        Assert.DoesNotContain(session.Models.Build(session.Project).Boxes.SelectMany(b => b.Notes), n => n.Contains("no room"));
        session.Undo();
        Assert.Equal(before.Width, session.Document.SelectedBox.Width);
    }

    [Fact]
    public void Edits_can_be_undone_and_survive_a_restart()
    {
        var session = Start().Session;
        var before = session.Project;
        session.Execute(new AddBox());
        session.Execute(new ChangeBox(session.Document.SelectedBox with { Width = 210, Insert = new() { Kind = InsertKind.Compartments } }));
        Assert.Equal(2, session.Project.Boxes.Select(b => b.Name).Distinct().Count());
        session.Execute(new MoveBox(-1));
        Assert.Equal((210, 0), (session.Project.Boxes[0].Width, session.Document.Selected));
        session.Close();
        Assert.Equal(HingedJson.Serialize(session.Project), HingedJson.Serialize(Start().Session.Project));
        for (int i = 0; i < 3; i++) session.Undo();
        Assert.Equal(HingedJson.Serialize(before), HingedJson.Serialize(session.Project));
        session.Redo();
        Assert.Equal(2, session.Project.Boxes.Count);
    }

    [Fact]
    public void Projects_and_exports_are_written_without_screws()
    {
        var module = Start();
        var session = module.Session;
        session.Execute(new UseSet(BoxSets.All[1]));
        string path = Path.Combine(folder, "case.scbox");
        session.Save(path);
        session.New();
        session.Open(path);
        Assert.Equal("Small box", session.Project.Boxes[0].Name);
        foreach (var exporter in module.Exporters)
        {
            string file = Path.Combine(folder, "out." + exporter.Extension);
            session.Export(exporter, file);
            Assert.True(new FileInfo(file).Length > 1000);
        }
        using var kit = ZipFile.OpenRead(Path.Combine(folder, "out.zip"));
        Assert.DoesNotContain(kit.Entries, e => e.Name.Contains("screw"));
        using var guide = new StreamReader(kit.GetEntry("Print list.txt")!.Open());
        string text = guide.ReadToEnd();
        Assert.Contains("TPU", text);
        Assert.Contains("× M4 ×", text);
    }

    [Fact]
    public void Broken_values_are_repaired()
    {
        var box = ProjectLimits.Apply(new() { Name = "", Boxes = new[] { null!, new HingedBox { Name = null!, Width = double.NaN, Label = null!, Insert = null! }, new HingedBox { Insert = new() { Kind = (InsertKind)9, Groups = null! } } } });
        Assert.Equal(("Untitled", 2), (box.Name, box.Boxes.Count));
        Assert.Equal(InsertKind.None, box.Boxes[1].Insert.Kind);
    }
}
