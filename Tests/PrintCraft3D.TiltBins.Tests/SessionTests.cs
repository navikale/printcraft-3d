using System.IO.Compression;
using PrintCraft3D.Interaction;
using PrintCraft3D.StackableBins.Tests;
using PrintCraft3D.TiltBins.Features;
using PrintCraft3D.TiltBins.Features.Presets;

namespace PrintCraft3D.TiltBins.Tests;

public sealed class SessionTests : IDisposable
{
    sealed class Silent : IUserInteraction
    {
        void IUserInteraction.Inform(string title, string text, bool isError) => throw new InvalidOperationException($"{title}: {text}");
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    readonly string folder = Directory.CreateTempSubdirectory("tilt").FullName;
    TiltBinsModule Start() => new(new(new Silent(), new BlockText(), folder));
    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public void Files_keep_the_name_of_the_ready_made_design()
    {
        var session = Start().Session;
        session.Execute(new UseSet(TiltSets.All[1]));
        string path = Path.Combine(folder, "template" + ".project");
        session.Save(path);
        session.New();
        Assert.Null(session.Project.Template);
        session.Open(path);
        Assert.Equal(TiltSets.All[1].Name, session.Project.Template);
    }

    [Fact]
    public void Edits_can_be_undone_and_survive_a_restart()
    {
        var session = Start().Session;
        var before = session.Project;
        session.Execute(new AddUnit());
        session.Execute(new ChangeUnit(session.Document.SelectedUnit with { Height = 120 }));
        session.Execute(new ChangeJoints(session.Project.Joints with { Stacked = StackJoint.Keys }));
        Assert.Equal(2, session.Project.Units.Select(u => u.Name).Distinct().Count());
        session.Execute(new MoveUnit(-1));
        Assert.Equal((120, 0), (session.Project.Units[0].Height, session.Document.Selected));
        session.Close();
        Assert.Equal(TiltJson.Serialize(session.Project), TiltJson.Serialize(Start().Session.Project));
        for (int i = 0; i < 4; i++) session.Undo();
        Assert.Equal(TiltJson.Serialize(before), TiltJson.Serialize(session.Project));
        session.Redo();
        Assert.Equal(2, session.Project.Units.Count);
    }

    [Fact]
    public void Projects_and_exports_are_complete()
    {
        var module = Start();
        var session = module.Session;
        session.Execute(new UseSet(TiltSets.All.Single(s => s.Name == "Locked cabinet")));
        string path = Path.Combine(folder, "cabinet.sctilt");
        session.Save(path);
        session.New();
        session.Open(path);
        Assert.Equal("Large bin", session.Project.Units[0].Name);
        foreach (var exporter in module.Exporters)
        {
            string file = Path.Combine(folder, "out." + exporter.Extension);
            session.Export(exporter, file);
            Assert.True(new FileInfo(file).Length > 1000);
        }
        using var kit = ZipFile.OpenRead(Path.Combine(folder, "out.zip"));
        foreach (string part in new[] { "cabinet", "Large bin bin", "handle", "axle pin", "lock knob", "lock cam" }) Assert.Contains(kit.Entries, e => e.Name.Contains(part));
        using var guide = new StreamReader(kit.GetEntry("Print list.txt")!.Open());
        Assert.Contains("lock knob", guide.ReadToEnd());
    }

    [Fact]
    public void Broken_values_are_repaired_and_extremes_can_be_built()
    {
        var p = ProjectLimits.Apply(new() { Name = "", Joints = null!, Printer = null!, Units = new[] { null!, new TiltUnit { Name = null!, Height = double.NaN, Label = null!, Front = null!, Sides = null!, Top = null!, Hooks = null! }, new TiltUnit { Pivot = (TiltPivot)9 } } });
        Assert.Equal(("Untitled", 2), (p.Name, p.Units.Count));
        Assert.Equal(TiltPivot.Slots, p.Units[1].Pivot);
        Assert.Equal(TiltJson.Serialize(p), TiltJson.Serialize(ProjectLimits.Apply(p)));
        var builder = Start().Session.Models;
        foreach (double v in new[] { 0, 1e9 })
            foreach (double rows in new[] { 1, 6 })
            {
                var pattern = WallRelief.None with { Kind = PatternKind.Diamonds, Size = 20 };
                var unit = new TiltUnit { Width = v > 0 ? 126 : 0, Depth = 42 * rows, Height = v, Wall = v, Floor = v, BinWall = v, Angle = v, Compartments = 99, Scoop = v, MagnetDiameter = v, MagnetThickness = v, HandleWidth = v, LabelWidth = v, LabelHeight = v, LabelStyle = LabelStyle.Insert, Front = pattern, Sides = pattern };
                var model = builder.Build(ProjectLimits.Apply(new() { Joints = new() { Stacked = v > 0 ? StackJoint.Magnets : StackJoint.Keys, Sides = SideJoint.Both, StackLink = new() { Play = v, MagnetDiameter = v, MagnetThickness = v }, SideLink = new() { Kind = v > 0 ? SideJointKind.Magnets : SideJointKind.Rail, Play = v, MagnetDiameter = v, MagnetThickness = v } }, Units = Enum.GetValues<TiltLatch>().Select(l => unit with { Latch = l, IsOnTop = l is TiltLatch.Snap or TiltLatch.TurnLock }).ToArray() }));
                foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, $"{v} {rows} {part.Name}");
            }
    }
}
