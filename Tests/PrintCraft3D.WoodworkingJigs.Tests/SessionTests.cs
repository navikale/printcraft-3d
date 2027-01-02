using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using PrintCraft3D.Interaction;
using PrintCraft3D.StackableBins.Tests;
using PrintCraft3D.WoodworkingJigs.Features;
using PrintCraft3D.WoodworkingJigs.Features.Presets;

namespace PrintCraft3D.WoodworkingJigs.Tests;

public sealed class SessionTests : IDisposable
{
    sealed class Silent : IUserInteraction
    {
        void IUserInteraction.Inform(string title, string text, bool isError) => throw new InvalidOperationException($"{title}: {text}");
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    readonly string folder = Directory.CreateTempSubdirectory("jigs").FullName;
    WoodworkingJigsModule Start() => new(new(new Silent(), new BlockText(), folder));
    public void Dispose() => Directory.Delete(folder, true);
    static JigSet Set(string name) => JigSets.All.Single(s => s.Name == name);

    [Fact]
    public void Long_jigs_of_any_measure_are_cut_into_closed_pieces()
    {
        int cut = 0;
        Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            var random = new Random(i);
            double Between(double low, double high) => Math.Round(low + random.NextDouble() * (high - low), 1);
            var jig = new Jig
            {
                Kind = (JigKind)(i % 5), Thickness = Between(6, 25), Margin = Between(8, 40), CornerRadius = Between(0, 10), Board = Between(12, 40), Joint = (DowelJoint)random.Next(3),
                Drill = new() { Bit = Between(3, 20), HasSleeve = random.Next(2) == 1, Sleeve = Between(8, 16), Columns = random.Next(5, 20), SpacingX = Between(16, 100), Rows = random.Next(1, 3), SpacingY = Between(20, 60), Angle = random.Next(3) == 0 ? Between(-45, 45) : 0 },
                Fence = new() { Kind = (FenceKind)random.Next(3), Front = Between(20, 60), Side = Between(20, 100), Height = Between(5, 15), Thickness = Between(3, 10), IsMirrored = random.Next(2) == 1 },
                Hardware = new() { Kind = HardwareKind.Handle, Spacing = Between(200, 700) },
                Router = new() { Shape = (RouterShape)random.Next(5), Use = (RouterUse)random.Next(3), Width = Between(200, 600), Depth = Between(40, 200), Radius = Between(5, 60), HasScrews = true },
                Split = new() { Link = new() { Kind = (SideJointKind)(i / 5 % 4) } }
            };
            foreach (var part in new JigModelBuilder(new BlockText()).Build(ProjectLimits.Apply(new() { Jigs = new[] { jig } })).Parts)
            {
                if (part.Name.Contains("piece")) Interlocked.Increment(ref cut);
                MeshCheck.AssertPrintable(part.Printed, $"{i} {jig.Kind} {part.Name}", mayBeApart: jig.Kind == JigKind.Router);
            }
        });
        Assert.True(cut > 400, $"Only {cut} pieces");
    }

    [Fact]
    public void Edits_can_be_undone_and_survive_a_restart()
    {
        var session = Start().Session;
        var before = session.Project;
        session.Execute(new AddJig());
        session.Execute(new ChangeJig(session.Document.SelectedJig with { Margin = 33 }));
        session.Execute(new UseSet(Set("Shelf pins, 32 mm system"), IsAdded: true));
        Assert.Equal((3, 2, "Shelf pins 32"), (session.Project.Jigs.Count, session.Document.Selected, session.Document.SelectedJig.Name));
        Assert.Equal(3, session.Project.Jigs.Select(b => b.Name).Distinct().Count());
        session.Execute(new MoveJig(-1));
        Assert.Equal(JigKind.ShelfPins, session.Project.Jigs[1].Kind);
        session.Close();
        Assert.Equal(JigJson.Serialize(session.Project), JigJson.Serialize(Start().Session.Project));
        for (int i = 0; i < 4; i++) session.Undo();
        Assert.Equal(JigJson.Serialize(before), JigJson.Serialize(session.Project));
        session.Redo();
        Assert.Equal(2, session.Project.Jigs.Count);
    }

    [Fact]
    public void Jigs_know_the_ready_made_one_they_began_with()
    {
        var session = Start().Session;
        session.Execute(new UseSet(Set("Corner holder with a drill guide")));
        session.Execute(new ChangeJig(session.Document.SelectedJig with { Name = "Mine", Board = 22 }));
        Assert.Equal("Corner holder with a drill guide", session.Document.SelectedJig.Template);
        string path = Path.Combine(folder, "template.scjig");
        session.Save(path);
        session.New();
        session.Open(path);
        Assert.Equal(("Mine", "Corner holder with a drill guide"), (session.Document.SelectedJig.Name, session.Document.SelectedJig.Template));
        // Without a choice for the kind of jig, there has to be a ready-made one of each.
        Assert.Equal(Enum.GetValues<JigKind>().Length, JigSets.All.Select(s => s.Create().Kind).Distinct().Count());
    }

    [Fact]
    public void Projects_and_exports_are_complete()
    {
        var module = Start();
        var session = module.Session;
        session.Execute(new UseSet(Set("Row of holes with sleeves")));
        session.Execute(new UseSet(Set("Corner joint, 18 mm board"), IsAdded: true));
        session.Execute(new UseSet(Set("Long row of shelf pins"), IsAdded: true));
        string path = Path.Combine(folder, "shop.scjig");
        session.Save(path);
        session.New();
        session.Open(path);
        Assert.Equal(3, session.Project.Jigs.Count);
        foreach (var exporter in module.Exporters)
        {
            string file = Path.Combine(folder, "out." + exporter.Extension);
            session.Export(exporter, file);
            Assert.True(new FileInfo(file).Length > 1000);
        }
        using var kit = ZipFile.OpenRead(Path.Combine(folder, "out.zip"));
        foreach (string part in new[] { "Sleeve guide 5.stl", "Sleeve guide 5 - test piece.stl", "Dowel corner 18 - end.stl", "Dowel corner 18 - face.stl", "Shelf pins long - piece 2.stl", "Shelf pins long - index pin.stl" }) Assert.Contains(kit.Entries, e => e.Name == part);
        using var guide = new StreamReader(kit.GetEntry("Print list.txt")!.Open());
        string text = guide.ReadToEnd();
        foreach (string item in new[] { "To buy:", "4 drill sleeves 5 x 8 mm", "Stop on the drill: 28 mm", "rails of the other", "eye protection" }) Assert.Contains(item, text);
    }

    [Fact]
    public void Paper_templates_have_the_true_size()
    {
        var module = Start();
        module.Session.Execute(new UseSet(Set("Shelf pins, 32 mm system")));
        string file = Path.Combine(folder, "paper.svg");
        module.Session.Export(module.Exporters.Single(e => e.Extension == "svg"), file);
        var svg = XDocument.Load(file).Root!;
        string[] box = svg.Attribute("viewBox")!.Value.Split(' ');
        Assert.Equal((box[2] + "mm", box[3] + "mm"), (svg.Attribute("width")!.Value, svg.Attribute("height")!.Value));
        // Crosses are as far apart as the holes.
        var crosses = svg.Elements().Select(e => e.Attribute("d")?.Value ?? "").Where(d => d.Contains("h6M")).Select(d => double.Parse(d[1..d.IndexOf(',')], CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(7, crosses.Count);
        for (int i = 1; i < 7; i++) Assert.Equal(32, crosses[i] - crosses[i - 1], 3);
    }

    [Fact]
    public void Broken_values_are_repaired_and_extremes_can_be_built()
    {
        var p = ProjectLimits.Apply(new() { Name = "", Printer = null!, Jigs = new[] { null!, new Jig { Name = null!, Margin = double.NaN, Drill = null!, Fence = null!, Router = null!, Hardware = null!, Setup = null!, Split = null!, Pocket = null!, Holder = null!, Holes = null!, Front = null!, Clamp = null!, Gauge = null!, Label = null! }, new Jig { Kind = (JigKind)99, Joint = (DowelJoint)99, Router = new() { Shape = (RouterShape)99 } } } });
        Assert.Equal(("Untitled", 2), (p.Name, p.Jigs.Count));
        Assert.Equal((JigKind.Drill, DowelJoint.Edge, RouterShape.Rectangle), (p.Jigs[1].Kind, p.Jigs[1].Joint, p.Jigs[1].Router.Shape));
        Assert.Equal(JigJson.Serialize(p), JigJson.Serialize(ProjectLimits.Apply(p)));
        var builder = Start().Session.Models;
        var all = from kind in Enum.GetValues<JigKind>() from fence in Enum.GetValues<FenceKind>() where kind < JigKind.Setup || fence == FenceKind.None from v in new[] { 0, 25, 1e9 }
                  from more in Enumerable.Range(0, kind == JigKind.Router ? 15 : 4)
                  select (kind, fence, v, more);
        // Checking a plate of several meters takes a lot of memory.
        Parallel.ForEach(all, new ParallelOptions { MaxDegreeOfParallelism = 4 }, c =>
        {
            var (kind, fence, v, more) = c;
            int n = v > 30 ? 9999 : (int)(v / 5);
            var jig = new Jig
            {
                Kind = kind, Thickness = v, Margin = v, CornerRadius = v, Board = v, DowelOffset = v, Joint = (DowelJoint)(more % 3), HasTest = true, Label = more == 1 ? new string('o', 99) : "",
                // Grids of hundreds of holes take long to check, and say no more.
                Drill = new() { Bit = v, HasSleeve = more % 2 == 1, Sleeve = v, Columns = Math.Min(n, 6), SpacingX = v, Rows = Math.Min(n, 2), SpacingY = v, Angle = more < 2 ? -v : v, Depth = v, SleeveLength = v, HasInsert = more > 1, Insert = v, InsertLength = v },
                Holes = new() { IsOn = true, Count = n, First = v, Spacing = v, Guide = v },
                Fence = new() { Kind = fence, Front = v, Side = v, Height = v, Thickness = v, IsMirrored = more > 1 },
                Hardware = new() { Kind = (HardwareKind)(more % 4), Spacing = v, IsUpright = v > 0, Cup = v, CupEdge = v, CupScrews = v, CupScrewsBack = v },
                Router = new() { Shape = (RouterShape)(more % 5), Use = (RouterUse)(more / 5), Width = v, Depth = v, Radius = v, Sides = n, Bit = v, Guide = v, HasScrews = true, Screw = v },
                Setup = new() { Kind = (SetupKind)(more % 3), First = v, Step = v, Count = n, Length = v, Width = v, Angle = v },
                Pocket = new() { Base = v, Bit = v, Angle = v, Distance = v }, Holder = new() { Joint = (PanelJoint)(more % 3), Arm = v, Height = v, Wall = v, Play = v, HasLever = more % 2 == 0 },
                Front = new() { Gap = v, Length = v, Reach = v, Wall = v, Play = v, HasBack = more > 1 }, Clamp = new() { Kind = (ClampKind)(more % 2), Angle = v, Length = v },
                Gauge = new() { IsNarrow = more > 1, Largest = v, Beam = v, Thickness = v, Rod = v, RodOffset = more % 2 == 0 ? v : -v, Sleeve = v, Play = v },
                Split = new() { Link = new() { Kind = more % 2 == 0 ? SideJointKind.Magnets : SideJointKind.RailClick, Play = v, MagnetDiameter = v, MagnetThickness = v }, Joints = n > 0 ? 2 : 0 }
            };
            JigModel model;
            try { model = builder.Build(ProjectLimits.Apply(new() { Jigs = new[] { jig } })); }
            catch (Exception ex) { throw new InvalidOperationException($"{c} cannot be built: {ex.GetBaseException().Message}"); }
            // The middle of a long frame is two bars, one at each side of the opening.
            foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, $"{c} {part.Name}", mayBeApart: kind == JigKind.Router);
        });
    }
}
