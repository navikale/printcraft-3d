namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Drawers in sleeves that slide onto each other.</summary>
public class DrawerTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());

    static StackProject Project(double width = 150, double depth = 200, double corner = 14, double wall = 1.8) => ProjectLimits.Apply(new()
    {
        Frame = new() { Width = width, Depth = depth, CornerRadius = corner, Wall = wall }, Drawers = new() { IsUsed = true },
        Bins = new BinDesign[]
        {
            new() { Name = "Low", Height = 70, Partitions = new Partition[] { new() { Position = width / 3 }, new() { Run = Run.LeftToRight, Position = depth / 2, Height = 25 } } },
            new() { Name = "Mid", Height = 60, Label = new() { Style = LabelStyle.RaisedText, Text = "ooo", Height = 9 } }, new() { Name = "Top", Height = 40 }
        }
    });

    static StackPart Find(StackModel m, PartKind kind, int bin) => m.Parts.Single(p => p.Kind == kind && p.Bin == bin);

    [Theory]
    [InlineData(150, 200, 14, 1.8)]
    [InlineData(60, 60, 18, 3)]
    [InlineData(300, 220, 40, .8)]
    [InlineData(90, 140, 1, 1.2)]
    public void Drawers_are_printable_with_every_knob(double width, double depth, double corner, double wall)
    {
        foreach (var knob in Enum.GetValues<DrawerKnob>())
            foreach (double rib in new[] { 0, 4.0 })
            {
                var project = Project(width, depth, corner, wall);
                var model = Builder.Build(project with { Drawers = project.Drawers with { Knob = knob, RibWidth = rib } });
                foreach (var part in model.Parts)
                {
                    MeshCheck.AssertPrintable(part.Printed, $"{part.Name}, {knob}");
                    Assert.Equal(0, part.Printed.Vertices.Min(v => v.Z), 6);
                }
                Assert.Equal(knob is DrawerKnob.Ball or DrawerKnob.Mushroom or DrawerKnob.Button ? 9 : 6, model.Parts.Count);
            }
    }

    [Fact]
    public void Drawers_slide_and_sleeves_lock()
    {
        var model = Builder.Build(Project());
        Assert.All(model.Bins, b => Assert.Empty(b.Notes));
        var probes = model.Parts.Select(p => new Probe(p.Assembled)).ToList();
        for (int a = 0; a < probes.Count; a++)
            for (int b = a + 1; b < probes.Count; b++)
                Assert.True(Probe.Interference(probes[a], probes[b]) < .02, $"{model.Parts[a].Name} and {model.Parts[b].Name}");
        for (int i = 0; i < 3; i++)
        {
            var sleeve = new Probe(Find(model, PartKind.Bin, i).Assembled);
            foreach (double pull in new[] { 20, 100, 190 }) Assert.True(Probe.Interference(sleeve, new(StackModelBuilder.Moved(Find(model, PartKind.Drawer, i).Assembled, 0, -pull, 0))) < .02);
        }
        var (lower, upper) = (new Probe(Find(model, PartKind.Bin, 0).Assembled), Find(model, PartKind.Bin, 1).Assembled);
        double Meets(double y, double z) => Probe.Interference(lower, new(StackModelBuilder.Moved(upper, 0, y, z)));
        Assert.True(Meets(100, 0) < .02, "It slides on from behind.");
        Assert.True(Meets(-3, 0) > 1, "It cannot be pulled to the front.");
        Assert.True(Meets(0, 1) > .2, "It cannot be lifted.");
    }

    [Fact]
    public void An_inserted_label_slides_into_the_front_of_a_drawer()
    {
        foreach (var knob in Enum.GetValues<DrawerKnob>())
            foreach (double rib in new[] { 0, 4.0 })
            {
                var project = Project();
                var model = Builder.Build(project with
                {
                    Drawers = project.Drawers with { Knob = knob, RibWidth = rib, KnobSize = 14 },
                    Bins = new BinDesign[] { new() { Name = "ooo", Height = 80, Label = new() { Style = LabelStyle.Insert } }, new() { Name = "Low", Height = 40, Label = new() { Style = LabelStyle.Insert } } }
                });
                var (drawer, plate) = (Find(model, PartKind.Drawer, 0), Find(model, PartKind.LabelInsert, 0));
                MeshCheck.AssertPrintable(drawer.Printed, $"Drawer, {knob}");
                MeshCheck.AssertPrintable(plate.Printed, $"Label, {knob}");
                Assert.Empty(model.Bins[0].Notes);
                Assert.True(plate.TextStart < plate.Printed.Vertices.Count && plate.Size.Z < 2.4);
                foreach (var part in model.Parts.Where(p => p.Kind is PartKind.Bin or PartKind.Drawer or PartKind.Knob))
                    foreach (double up in new[] { 0, 5, 30 })
                        if (part.Bin == 0) Assert.True(Probe.Interference(new(part.Assembled), new(StackModelBuilder.Moved(plate.Assembled, 0, 0, up))) < .02, $"{part.Name}, {knob}, {up} mm up");
                Assert.NotNull(plate.Opened);
            }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Raised_letters_can_be_printed_separately(bool areDrawers)
    {
        StackModel Of(bool isLoose) => Builder.Build(ProjectLimits.Apply(Project() with
        {
            Drawers = new() { IsUsed = areDrawers }, Bins = new BinDesign[] { new() { Name = "A", Height = 80, Label = new() { Style = LabelStyle.RaisedText, Text = "ooo", HasLooseLetters = isLoose } } }
        }));
        var (joined, loose) = (Of(false), Of(true));
        var letters = loose.Parts.Single(p => p.Kind == PartKind.Letters);
        Assert.Equal(joined.Parts.Count + 1, loose.Parts.Count);
        MeshCheck.AssertPrintable(letters.Printed, "Letters", mayBeApart: true);
        Assert.InRange(letters.Size.Z, .5, 1);
        var kind = areDrawers ? PartKind.Drawer : PartKind.Bin;
        var (with, without) = (joined.Parts.First(p => p.Kind == kind && p.TextStart < p.Assembled.Vertices.Count), loose.Parts.Where(p => p.Kind == kind));
        Assert.All(without, p => Assert.Equal(p.TextStart, p.Assembled.Vertices.Count));
        Assert.Equal(with.Assembled.Vertices.Skip(with.TextStart).Min(v => v.Y), letters.Assembled.Vertices.Min(v => v.Y), 3);
        Assert.Equal(with.Assembled.Vertices.Skip(with.TextStart).Max(v => v.X), letters.Assembled.Vertices.Max(v => v.X), 3);
    }

    [Fact]
    public void Bins_stay_bins_and_old_projects_open()
    {
        var project = StackJson.Deserialize("{\"Name\":\"Old\",\"Bins\":[{\"Name\":\"A\"}]}");
        Assert.False(ProjectLimits.Apply(project).Drawers.IsUsed);
        Assert.Single(Builder.Build(ProjectLimits.Apply(project)).Parts, p => p.Kind == PartKind.Bin);
    }
}
