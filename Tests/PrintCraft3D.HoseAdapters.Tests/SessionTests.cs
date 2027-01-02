using System.IO.Compression;
using PrintCraft3D.HoseAdapters.Features;
using PrintCraft3D.HoseAdapters.Features.Presets;
using PrintCraft3D.Interaction;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.HoseAdapters.Tests;

public sealed class SessionTests : IDisposable
{
    sealed class Silent : IUserInteraction
    {
        void IUserInteraction.Inform(string title, string text, bool isError) => throw new InvalidOperationException($"{title}: {text}");
        bool IUserInteraction.Confirm(string title, string text) => true;
        Answer IUserInteraction.Ask(string title, string text) => Answer.Yes;
    }

    readonly string folder = Directory.CreateTempSubdirectory("adapters").FullName;
    HoseAdaptersModule Start() => new(new(new Silent(), folder));
    public void Dispose() => Directory.Delete(folder, true);
    static AdapterSet Set(string name) => AdapterSets.All.Single(s => s.Name == name);

    [Fact]
    public void Files_keep_the_name_of_the_ready_made_design()
    {
        var session = Start().Session;
        session.Execute(new UseSet(AdapterSets.All[1]));
        string path = Path.Combine(folder, "template" + ".project");
        session.Save(path);
        session.New();
        Assert.Null(session.Project.Adapters[0].Template);
        session.Open(path);
        Assert.Equal(AdapterSets.All[1].Name, session.Project.Adapters[0].Template);
    }

    [Fact]
    public void Edits_can_be_undone_and_survive_a_restart()
    {
        var session = Start().Session;
        var before = session.Project;
        session.Execute(new AddAdapter());
        session.Execute(new ChangeAdapter(session.Document.SelectedAdapter with { Middle = 33 }));
        session.Execute(new UseSet(Set("Crevice nozzle"), IsAdded: true));
        Assert.Equal((3, 2, "Crevice nozzle"), (session.Project.Adapters.Count, session.Document.Selected, session.Document.SelectedAdapter.Name));
        Assert.Equal(3, session.Project.Adapters.Select(b => b.Name).Distinct().Count());
        session.Execute(new MoveAdapter(-1));
        Assert.Equal(EndKind.Open, session.Project.Adapters[1].Above.Kind);
        session.Close();
        Assert.Equal(AdapterJson.Serialize(session.Project), AdapterJson.Serialize(Start().Session.Project));
        for (int i = 0; i < 4; i++) session.Undo();
        Assert.Equal(AdapterJson.Serialize(before), AdapterJson.Serialize(session.Project));
        session.Redo();
        Assert.Equal(2, session.Project.Adapters.Count);
    }

    [Fact]
    public void Projects_and_exports_are_complete()
    {
        var module = Start();
        var session = module.Session;
        session.Execute(new UseSet(Set("Flange for a machine")));
        session.Execute(new UseSet(Set("Hose reducer, 16 to 12 mm"), IsAdded: true));
        session.Execute(new UseSet(Set("Thread adapter, G 3/4 to G 1/2"), IsAdded: true));
        string path = Path.Combine(folder, "shop.scadapter");
        session.Save(path);
        session.New();
        session.Open(path);
        Assert.Equal(3, session.Project.Adapters.Count);
        foreach (var exporter in module.Exporters)
        {
            string file = Path.Combine(folder, "out." + exporter.Extension);
            session.Export(exporter, file);
            Assert.True(new FileInfo(file).Length > 1000);
        }
        using var kit = ZipFile.OpenRead(Path.Combine(folder, "out.zip"));
        foreach (string part in new[] { "Machine flange.stl", "Hose 16 to 12.stl", "G34 to G12.stl" }) Assert.Contains(kit.Entries, e => e.Name.Contains(part));
        using var guide = new StreamReader(kit.GetEntry("Print list.txt")!.Open());
        string text = guide.ReadToEnd();
        foreach (string item in new[] { "To buy:", "screws M4 for the flange", "hose clamp", "rubber washer", "Not for gas" }) Assert.Contains(item, text);
    }

    [Fact]
    public void Broken_values_are_repaired_and_extremes_can_be_built()
    {
        var p = ProjectLimits.Apply(new() { Name = "", Printer = null!, Adapters = new[] { null!, new Adapter { Name = null!, Wall = double.NaN, Below = null! }, new Adapter { Above = new() { Kind = (EndKind)99, Shape = (EndShape)99, Thread = (ThreadSize)99 } } } });
        Assert.Equal(("Untitled", 2), (p.Name, p.Adapters.Count));
        Assert.Equal((EndKind.Over, EndShape.Round, ThreadSize.Custom), (p.Adapters[1].Above.Kind, p.Adapters[1].Above.Shape, p.Adapters[1].Above.Thread));
        Assert.Equal(AdapterJson.Serialize(p), AdapterJson.Serialize(ProjectLimits.Apply(p)));
        var builder = Start().Session.Models;
        var all = from kind in Enum.GetValues<EndKind>() from other in Enum.GetValues<EndKind>() from v in new[] { 0, 25, 1e9 } from shape in Enum.GetValues<EndShape>()
                  where shape == EndShape.Round || Conflicts.Shape(new() { Kind = kind }, shape) is null || Conflicts.Shape(new() { Kind = other }, shape) is null
                  select (kind, other, v, shape);
        Parallel.ForEach(all, c =>
        {
            var (kind, other, v, shape) = c;
            End Of(EndKind k) => new()
            {
                Kind = k, Shape = shape, Size = v, Depth = v, CornerRadius = v, Length = v, Play = v, Taper = v, Steps = v > 0 ? 9 : 0, Step = v, Barbs = v > 0 ? 99 : 0, Thread = ThreadSize.Custom, Pitch = v, ThreadDepth = v, Starts = v > 0 ? 9 : 0,
                Grip = v > 0 ? LidGrip.Panels : LidGrip.Ribs, GripCount = v > 0 ? 999 : 0, Plate = v, PlateSize = v, Screws = v > 0 ? 99 : 0, Spacing = v, Screw = v, IsPlateSquare = v > 0
            };
            AdapterModel model;
            try { model = builder.Build(ProjectLimits.Apply(new() { Adapters = new[] { new Adapter { Below = Of(kind), Above = Of(other), Wall = v, Middle = v, Bend = v, BendRadius = v } } })); }
            catch (Exception ex) { throw new InvalidOperationException($"{c} cannot be built: {ex.GetBaseException().Message}"); }
            foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, $"{c} {part.Name}");
        });
    }
}
