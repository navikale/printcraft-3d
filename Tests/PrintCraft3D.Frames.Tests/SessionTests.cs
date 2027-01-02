using System.IO.Compression;
using PrintCraft3D.Frames.Features;
using PrintCraft3D.Frames.Features.Presets;
using PrintCraft3D.Interaction;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.Frames.Tests;

public sealed class SessionTests : IDisposable
{
    sealed class Silent : IUserInteraction
    {
        void IUserInteraction.Inform(string title, string text, bool isError) => throw new InvalidOperationException($"{title}: {text}");
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    readonly string folder = Directory.CreateTempSubdirectory("frames").FullName;
    FramesModule Start() => new(new(new Silent(), new BlockText(), folder));
    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public void Files_keep_the_name_of_the_ready_made_design()
    {
        var session = Start().Session;
        session.Execute(new UseSet(FrameSets.All[1]));
        string path = Path.Combine(folder, "template" + ".project");
        session.Save(path);
        session.New();
        Assert.Null(session.Project.Template);
        session.Open(path);
        Assert.Equal(FrameSets.All[1].Name, session.Project.Template);
    }

    [Fact]
    public void Edits_can_be_undone_and_survive_a_restart()
    {
        var session = Start().Session;
        var before = session.Project;
        session.Execute(new AddFrame());
        session.Execute(new ChangeFrame(session.Document.SelectedFrame with { Width = 210 }));
        Assert.Equal(2, session.Project.Frames.Select(f => f.Name).Distinct().Count());
        session.Execute(new MoveFrame(-1));
        Assert.Equal((210, 0), (session.Project.Frames[0].Width, session.Document.Selected));
        session.Close();
        Assert.Equal(FrameJson.Serialize(session.Project), FrameJson.Serialize(Start().Session.Project));
        for (int i = 0; i < 3; i++) session.Undo();
        Assert.Equal(FrameJson.Serialize(before), FrameJson.Serialize(session.Project));
        session.Redo();
        Assert.Equal(2, session.Project.Frames.Count);
    }

    [Fact]
    public void Projects_and_exports_hold_only_what_is_printed()
    {
        var module = Start();
        var session = module.Session;
        session.Execute(new UseSet(FrameSets.All.Single(s => s.Name == "Wall clock")));
        string path = Path.Combine(folder, "clock.scframe");
        session.Save(path);
        session.New();
        session.Open(path);
        Assert.Equal("Wall clock", session.Project.Frames[0].Name);
        foreach (var exporter in module.Exporters)
        {
            string file = Path.Combine(folder, "out." + exporter.Extension);
            session.Export(exporter, file);
            Assert.True(new FileInfo(file).Length > 1000);
        }
        using var kit = ZipFile.OpenRead(Path.Combine(folder, "out.zip"));
        Assert.DoesNotContain(kit.Entries, e => e.Name.Contains("hands"));
        using var guide = new StreamReader(kit.GetEntry("Print list.txt")!.Open());
        Assert.Contains("quartz movement", guide.ReadToEnd());
    }

    [Fact]
    public void Broken_values_are_repaired()
    {
        var p = ProjectLimits.Apply(new() { Name = "", Frames = new[] { null!, new FrameDesign { Name = null!, Width = double.NaN, Label = null!, Mat = null!, Pattern = null! }, new FrameDesign { Shape = (FrameShape)9, Pieces = 5, SignText = null! } } });
        Assert.Equal(("Untitled", 2), (p.Name, p.Frames.Count));
        Assert.Equal((FrameShape.Rectangle, 4), (p.Frames[1].Shape, p.Frames[1].Pieces));
        Assert.Equal(FrameJson.Serialize(p), FrameJson.Serialize(ProjectLimits.Apply(p)));
        // The extremes of all values can still be built.
        foreach (double v in new[] { 0, 1e9 })
            Assert.NotEmpty(Start().Session.Models.Build(ProjectLimits.Apply(new() { Frames = Enum.GetValues<FrameShape>().Select(s => new FrameDesign { Shape = s, Width = v, Height = v, Face = v, Lip = v, Depth = v, CornerRadius = v, ContentRadius = v, Clearance = v, Glass = v, Space = v, Behind = v, BackThickness = v }).ToArray() })).Parts);
    }
}
