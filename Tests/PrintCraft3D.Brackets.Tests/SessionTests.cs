using System.IO.Compression;
using PrintCraft3D.Brackets.Features;
using PrintCraft3D.Brackets.Features.Presets;
using PrintCraft3D.Interaction;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.Brackets.Tests;

public sealed class SessionTests : IDisposable
{
    sealed class Silent : IUserInteraction
    {
        void IUserInteraction.Inform(string title, string text, bool isError) => throw new InvalidOperationException($"{title}: {text}");
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    readonly string folder = Directory.CreateTempSubdirectory("brackets").FullName;
    BracketsModule Start() => new(new(new Silent(), folder));
    public void Dispose() => Directory.Delete(folder, true);
    static BracketSet Set(string name) => BracketSets.All.Single(s => s.Name == name);

    [Fact]
    public void Files_keep_the_name_of_the_ready_made_design()
    {
        var session = Start().Session;
        session.Execute(new UseSet(BracketSets.All[1]));
        string path = Path.Combine(folder, "template" + ".project");
        session.Save(path);
        session.New();
        Assert.Null(session.Project.Brackets[0].Template);
        session.Open(path);
        Assert.Equal(BracketSets.All[1].Name, session.Project.Brackets[0].Template);
    }

    [Fact]
    public void Edits_can_be_undone_and_survive_a_restart()
    {
        var session = Start().Session;
        var before = session.Project;
        session.Execute(new AddBracket());
        session.Execute(new ChangeBracket(session.Document.SelectedBracket with { Reach = 70 }));
        session.Execute(new UseSet(Set("Pipe clamp"), IsAdded: true));
        Assert.Equal((3, 2, "Pipe clamp"), (session.Project.Brackets.Count, session.Document.Selected, session.Document.SelectedBracket.Name));
        Assert.Equal(3, session.Project.Brackets.Select(b => b.Name).Distinct().Count());
        session.Execute(new MoveBracket(-1));
        Assert.Equal(HolderKind.Clamp, session.Project.Brackets[1].Kind);
        session.Close();
        Assert.Equal(BracketJson.Serialize(session.Project), BracketJson.Serialize(Start().Session.Project));
        for (int i = 0; i < 4; i++) session.Undo();
        Assert.Equal(BracketJson.Serialize(before), BracketJson.Serialize(session.Project));
        session.Redo();
        Assert.Equal(2, session.Project.Brackets.Count);
    }

    [Fact]
    public void Projects_and_exports_are_complete()
    {
        var module = Start();
        var session = module.Session;
        session.Execute(new UseSet(Set("Headphone hook for a table")));
        session.Execute(new UseSet(Set("Pipe clamp"), IsAdded: true));
        session.Execute(new UseSet(Set("Parts bin"), IsAdded: true));
        string path = Path.Combine(folder, "shop.scbracket");
        session.Save(path);
        session.New();
        session.Open(path);
        Assert.Equal(3, session.Project.Brackets.Count);
        foreach (var exporter in module.Exporters)
        {
            string file = Path.Combine(folder, "out." + exporter.Extension);
            session.Export(exporter, file);
            Assert.True(new FileInfo(file).Length > 1000);
        }
        using var kit = ZipFile.OpenRead(Path.Combine(folder, "out.zip"));
        foreach (string part in new[] { "Headphone hook.stl", "clamp knob", "Pipe clamp cap", "Parts bin hook" }) Assert.Contains(kit.Entries, e => e.Name.Contains(part));
        using var guide = new StreamReader(kit.GetEntry("Print list.txt")!.Open());
        string text = guide.ReadToEnd();
        foreach (string item in new[] { "To buy:", "hexagon bolt M6", "nut M6", "screws M4" }) Assert.Contains(item, text);
    }

    [Fact]
    public void Broken_values_are_repaired_and_extremes_can_be_built()
    {
        var p = ProjectLimits.Apply(new() { Name = "", Printer = null!, Brackets = new[] { null!, new Bracket { Name = null!, Height = double.NaN, Hooks = null! }, new Bracket { Kind = (HolderKind)99, Fixing = (Fixing)99 } } });
        Assert.Equal(("Untitled", 2), (p.Name, p.Brackets.Count));
        Assert.Equal((HolderKind.Angle, Fixing.Screws), (p.Brackets[1].Kind, p.Brackets[1].Fixing));
        Assert.Equal(BracketJson.Serialize(p), BracketJson.Serialize(ProjectLimits.Apply(p)));
        var builder = Start().Session.Models;
        var all = from kind in Enum.GetValues<HolderKind>() from v in new[] { 0, 60, 1e9 } from isOn in new[] { true, false } from fixing in Enum.GetValues<Fixing>() select (kind, v, isOn, fixing);
        Parallel.ForEach(all, c =>
        {
            var (kind, v, isOn, fixing) = c;
            var b = new Bracket
            {
                Kind = kind, Fixing = fixing, Width = v, Height = v, Thickness = v, Diameter = v, Reach = v, Gap = v, Length = v, Lip = v, Wall = v, Play = v, Count = v > 60 ? 12 : 1, Mouth = v, IsUpright = isOn, HasFloor = isOn, IsOpen = isOn, IsRound = isOn, IsOneSided = isOn,
                Rib = isOn ? RibKind.BothSides : RibKind.None, IsLegOnTop = isOn, LegScrews = v > 0 ? 8 : 0, Shape = isOn ? FlatShape.Cross : FlatShape.Corner, Offset = v, BoardWidth = v, BoardHeight = v, Standoff = v, MagnetDiameter = v, MagnetThickness = v, Bolt = v, HasInserts = isOn,
                Screw = v, Screws = v > 60 ? 12 : 1, SlotLength = v, Edge = v, ClampDepth = v, ClampBolt = v, TieWidth = v, Hooks = new() { Kind = isOn ? HookKind.Keyholes : HookKind.Loose, Width = v, Gap = v, Thickness = v, Screw = v }
            };
            BracketModel model;
            try { model = builder.Build(ProjectLimits.Apply(new() { Brackets = new[] { b } })); }
            catch (Exception ex) { throw new InvalidOperationException($"{c} cannot be built: {ex.GetBaseException().Message}"); }
            foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, $"{c} {part.Name}");
        });
    }
}
