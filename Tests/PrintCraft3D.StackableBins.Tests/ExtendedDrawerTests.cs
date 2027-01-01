namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Drawers that open all the way and stay in their sleeve.</summary>
public class ExtendedDrawerTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());
    static StackProject Project(double width, double depth, double corner, double wall, StackJoint joint = StackJoint.Rail, double height = 60) => ProjectLimits.Apply(new()
    {
        Frame = new() { Width = width, Depth = depth, CornerRadius = corner, Wall = wall }, Drawers = new() { IsUsed = true, Opening = DrawerOpening.Extended, Joint = joint },
        Bins = new BinDesign[] { new() { Height = height, Label = new() { Style = LabelStyle.Insert } }, new() { Height = height + 20, Partitions = new Partition[] { new() { Position = width / 2 } } } }
    });

    [Theory]
    [InlineData(160, 120, 8, 1.6, StackJoint.Rail, 60)]
    [InlineData(150, 200, 14, 1.8, StackJoint.Keys, 45)]
    [InlineData(300, 220, 40, .8, StackJoint.Magnets, 90)]
    [InlineData(90, 90, 1, 3, StackJoint.SpringArm, 60)]
    [InlineData(70, 300, 0, 1.2, StackJoint.Loose, 30)]
    public void They_come_out_fully_and_stop(double width, double depth, double corner, double wall, StackJoint joint, double height)
    {
        var project = Project(width, depth, corner, wall, joint, height);
        Assert.Null(Conflicts.Opening(project, DrawerOpening.Extended));
        var model = Builder.Build(project);
        foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name);
        for (int i = 0; i < 2; i++)
        {
            TriangleMesh Of(PartKind kind) => model.Parts.Single(p => p.Bin == i && p.Kind == kind).Assembled;
            var (sleeve, carriage, drawer) = (Of(PartKind.Bin), Of(PartKind.Carriage), Of(PartKind.Drawer));
            double Meets(TriangleMesh a, TriangleMesh b, double y, double z = 0) => Probe.Interference(new(a), new(StackModelBuilder.Moved(b, 0, y, z)), samples: 30000);
            var opened = model.Parts.Single(p => p.Bin == i && p.Kind == PartKind.Drawer).Opened!;
            double travel = drawer.Vertices.Min(v => v.Y) - opened.Vertices.Min(v => v.Y), half = travel / 2;
            // Everything inside is in front of the sleeve.
            double wide = Math.Max(1.2, wall);
            Assert.True(opened.Vertices.Max(v => v.Y) <= wide + 1e-6, "The drawer does not come out fully.");
            // Half of each part is still in the next one.
            Assert.True(carriage.Vertices.Max(v => v.Y) - half > .38 * depth, "The sleeve holds too little of the carriage.");
            Assert.True(drawer.Vertices.Max(v => v.Y) - half - carriage.Vertices.Min(v => v.Y) > .3 * depth, "The carriage holds too little of the drawer.");
            foreach (double way in new[] { 0, .1, .35, .7, .98 })
            {
                Assert.True(Meets(sleeve, carriage, -way * half) < .02, $"The carriage collides at {way}.");
                Assert.True(Meets(carriage, drawer, -way * half) < .02, $"The drawer collides at {way}.");
                foreach (double other in new[] { 0, .5, .98 }) Assert.True(Meets(sleeve, drawer, -(way + other) * half) < .02, $"The drawer collides with the sleeve at {way}.");
            }
            // The stops, and what keeps a drawer from tipping
            Assert.True(Meets(sleeve, carriage, -half - 1.5) > .5, "Nothing stops the carriage.");
            Assert.True(Meets(carriage, drawer, -half - 1.5) > .5, "Nothing stops the drawer.");
            Assert.True(Meets(carriage, drawer, -.9 * half, .8) > .2, "The drawer can be lifted off its carriage.");
            // Large round corners touch a little later.
            Assert.True(Meets(sleeve, carriage, -.9 * half, 1) > .2, "The carriage can tip in the sleeve.");
        }
    }

    [Fact]
    public void Small_drawers_pull_out_freely()
    {
        var shallow = Project(100, 60, 4, 1.6);
        Assert.Contains("deep", Conflicts.Opening(shallow, DrawerOpening.Extended));
        Assert.Null(Conflicts.Opening(shallow, DrawerOpening.Free));
        var model = Builder.Build(shallow);
        Assert.DoesNotContain(model.Parts, p => p.Kind == PartKind.Carriage);
        Assert.Contains(model.Bins[0].Notes, n => n.Contains("freely"));
        Assert.Equal(DrawerOpening.Free, new DrawerStyle().Opening);
    }

    [Fact]
    public void Loose_blocks_fit_into_drawers_on_a_carriage()
    {
        var project = Project(160, 120, 8, 1.6);
        project = ProjectLimits.Apply(project with { Bins = new BinDesign[] { new() { Height = 60, Insert = new() { IsUsed = true } } } });
        var model = Builder.Build(project);
        var (block, drawer, carriage) = (model.Parts.Single(p => p.Kind == PartKind.Insert), model.Parts.Single(p => p.Kind == PartKind.Drawer), model.Parts.Single(p => p.Kind == PartKind.Carriage));
        Assert.True(Probe.Interference(new(drawer.Assembled), new(block.Assembled)) < .02);
        Assert.True(Probe.Interference(new(carriage.Assembled), new(block.Assembled)) < .02);
    }
}
