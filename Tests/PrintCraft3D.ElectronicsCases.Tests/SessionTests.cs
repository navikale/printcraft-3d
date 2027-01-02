using System.IO.Compression;
using PrintCraft3D.ElectronicsCases.Features;
using PrintCraft3D.ElectronicsCases.Features.Presets;
using PrintCraft3D.Interaction;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.ElectronicsCases.Tests;

public sealed class SessionTests : IDisposable
{
    sealed class Silent : IUserInteraction
    {
        void IUserInteraction.Inform(string title, string text, bool isError) => throw new InvalidOperationException($"{title}: {text}");
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    readonly string folder = Directory.CreateTempSubdirectory("cases").FullName;
    ElectronicsCasesModule Start() => new(new(new Silent(), new BlockText(), folder));
    public void Dispose() => Directory.Delete(folder, true);
    static EnclosureSet Set(string name) => EnclosureSets.All.Single(s => s.Name == name);

    [Fact]
    public void Files_keep_the_name_of_the_ready_made_design()
    {
        var session = Start().Session;
        session.Execute(new UseSet(EnclosureSets.All[1]));
        string path = Path.Combine(folder, "template" + ".project");
        session.Save(path);
        session.New();
        Assert.Null(session.Project.Enclosures[0].Template);
        session.Open(path);
        Assert.Equal(EnclosureSets.All[1].Name, session.Project.Enclosures[0].Template);
        session.Execute(new UseBoard(Boards.All[0]));
        Assert.Equal(Boards.All[0].Name, session.Project.Enclosures[0].Template);
    }

    [Fact]
    public void Edits_can_be_undone_and_survive_a_restart()
    {
        var session = Start().Session;
        var before = session.Project;
        session.Execute(new AddEnclosure());
        session.Execute(new ChangeEnclosure(session.Document.SelectedEnclosure with { Above = 33 }));
        session.Execute(new UseSet(Set("Arduino UNO"), IsAdded: true));
        Assert.Equal((3, 2, "UNO case"), (session.Project.Enclosures.Count, session.Document.Selected, session.Document.SelectedEnclosure.Name));
        Assert.Equal(3, session.Project.Enclosures.Select(b => b.Name).Distinct().Count());
        session.Execute(new MoveEnclosure(-1));
        Assert.Equal("Arduino UNO R3", session.Project.Enclosures[1].Board);
        session.Close();
        Assert.Equal(EnclosureJson.Serialize(session.Project), EnclosureJson.Serialize(Start().Session.Project));
        for (int i = 0; i < 4; i++) session.Undo();
        Assert.Equal(EnclosureJson.Serialize(before), EnclosureJson.Serialize(session.Project));
        session.Redo();
        Assert.Equal(2, session.Project.Enclosures.Count);
    }

    [Fact]
    public void Projects_and_exports_are_complete()
    {
        var module = Start();
        var session = module.Session;
        session.Execute(new UseSet(Set("Raspberry Pi 4, hinged")));
        session.Execute(new UseSet(Set("Raspberry Pi 5 with a fan"), IsAdded: true));
        session.Execute(new UseSet(Set("Raspberry Pi on a DIN rail"), IsAdded: true));
        string path = Path.Combine(folder, "shop.sccase");
        session.Save(path);
        session.New();
        session.Open(path);
        Assert.Equal(3, session.Project.Enclosures.Count);
        foreach (var exporter in module.Exporters)
        {
            string file = Path.Combine(folder, "out." + exporter.Extension);
            session.Export(exporter, file);
            Assert.True(new FileInfo(file).Length > 1000);
        }
        using var kit = ZipFile.OpenRead(Path.Combine(folder, "out.zip"));
        foreach (string part in new[] { "Pi 4 hinged case base", "hinge pin", "Pi 5 fan case lid", "rail clip" }) Assert.Contains(kit.Entries, e => e.Name.Contains(part));
        using var guide = new StreamReader(kit.GetEntry("Print list.txt")!.Open());
        string text = guide.ReadToEnd();
        foreach (string item in new[] { "To buy:", "fan of 40 mm", "screws M2.5", "mains voltage" }) Assert.Contains(item, text);
    }

    [Fact]
    public void A_board_replaces_only_what_is_about_the_board()
    {
        var session = Start().Session;
        session.Execute(new ChangeEnclosure(session.Document.SelectedEnclosure with { Hinge = HingeSide.Back, Wall = 2.8, ExtraRight = 30 }));
        session.Execute(new UseBoard(Boards.Of("Raspberry Pi 5")));
        var e = session.Document.SelectedEnclosure;
        Assert.Equal((HingeSide.Back, 2.8, 0, 85, 8), (e.Hinge, e.Wall, e.ExtraRight, e.BoardWidth, e.Ports.Count));
    }

    [Fact]
    public void Broken_values_are_repaired_and_extremes_can_be_built()
    {
        var p = ProjectLimits.Apply(new() { Name = "", Printer = null!, Enclosures = new[] { null!, new Enclosure { Name = null!, Above = double.NaN, Hooks = null!, Latch = null!, Lid = null!, Pattern = null!, Ports = null!, Holes = new BoardHole[] { null! } }, new Enclosure { Hold = (BoardHold)99, Fixing = (Fixing)99 } } });
        Assert.Equal(("Untitled", 2), (p.Name, p.Enclosures.Count));
        Assert.Equal((BoardHold.Screws, Fixing.Wall), (p.Enclosures[1].Hold, p.Enclosures[1].Fixing));
        Assert.Equal(EnclosureJson.Serialize(p), EnclosureJson.Serialize(ProjectLimits.Apply(p)));
        var builder = Start().Session.Models;
        var all = from hold in Enum.GetValues<BoardHold>() from v in new[] { 0, 30, 1e9 } from isOn in new[] { true, false } from fixing in Enum.GetValues<Fixing>() from hinge in new[] { HingeSide.None, HingeSide.Back, HingeSide.Left } where v < 1e9 || hinge != HingeSide.Left select (hold, v, isOn, fixing, hinge);
        Parallel.ForEach(all, c =>
        {
            var (hold, v, isOn, fixing, hinge) = c;
            var b = new Enclosure
            {
                Hold = hold, Fixing = fixing, Hinge = hinge, BoardWidth = v, BoardDepth = v, BoardThickness = v, HoleDiameter = v, Bolt = v, HasInserts = isOn, Standoff = v, Above = v, Room = v, ExtraLeft = v, ExtraBack = v, Wall = v, Floor = v, CornerRadius = v, IsFloorVented = isOn, IsLidVented = isOn,
                // Holes of the smallest size in the largest case would be tens of thousands.
                Pattern = WallRelief.None with { Kind = isOn ? PatternKind.HexHoles : PatternKind.None, Size = v > 60 ? 20 : v, Gap = v > 60 ? 20 : v }, LidThickness = v, LidBolt = v, IsLidScrewed = isOn, Latch = new() { Kind = v > 0 ? LidLatchKind.Lever : LidLatchKind.Snap }, Fan = isOn ? v : 0, Screw = v,
                Holes = new BoardHole[] { new(0, 0), new(v, v), new(v / 2, v / 2) }, Ports = Enum.GetValues<PortSide>().Select(s => new Port { Side = s, Along = v, Up = v, Width = v, Height = v, Overhang = v, IsRound = isOn }).ToArray(),
                Hooks = new() { Kind = isOn ? HookKind.Keyholes : HookKind.Loose, Width = v, Gap = v, Thickness = v, Screw = v }
            };
            EnclosureModel model;
            try { model = builder.Build(ProjectLimits.Apply(new() { Enclosures = new[] { b } })); }
            catch (Exception ex) { throw new InvalidOperationException($"{c} cannot be built: {ex.GetBaseException().Message}"); }
            foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, $"{c} {part.Name}");
        });
    }
}
