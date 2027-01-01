namespace PrintCraft3D.StackableBins.Tests;

public class WallPatternTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());
    static WallPattern Of(PatternKind kind) => new() { Kind = kind, Size = 20, Depth = 1, IsRaised = true, Bottom = 1, Top = 1 };

    [Theory, InlineData(LatchKind.SwingLever), InlineData(LatchKind.Pin), InlineData(LatchKind.Snap)]
    public void Patterns_stay_clear_of_everything_on_the_walls(LatchKind latch)
    {
        Parallel.ForEach(new[] { LatchSides.LeftAndRight, LatchSides.FrontAndBack }, sides =>
        {
            var bin = new BinDesign
            {
                Height = 70, Pattern = Of(PatternKind.Tripods), Label = new() { Style = LabelStyle.Insert, Text = "oo", Width = 40, Height = 14 },
                Openings = new Opening[] { new() { Wall = Walls.Back, Shape = OpeningShape.Window, Width = 40, Height = 20, Bottom = 25 } }
            };
            var project = ProjectLimits.Apply(new() { Frame = new() { Width = 160, Depth = 130, LatchKind = latch, Latches = sides }, Bins = new[] { bin, bin with { Name = "B", Front = new() { IsUsed = true } } } });
            var (model, plain) = (Builder.Build(project), Builder.Build(project with { Bins = project.Bins.Select(b => b with { Pattern = WallRelief.None }).ToArray() }));
            foreach (var part in model.Parts.Where(p => p.Kind == PartKind.Bin)) MeshCheck.AssertPrintable(part.Assembled, part.Name);
            Assert.Equal(plain.Parts.Count, model.Parts.Count);
            Assert.True(model.Parts[0].Assembled.Vertices.Count > plain.Parts[0].Assembled.Vertices.Count + 1000);
            // Whatever parts meet, they meet no more than without a pattern.
            for (int i = 0; i < model.Parts.Count; i++)
                for (int k = 0; k < i; k++)
                {
                    double with = Probe.Interference(new(model.Parts[i].Assembled), new(model.Parts[k].Assembled), samples: 8000), without = Probe.Interference(new(plain.Parts[i].Assembled), new(plain.Parts[k].Assembled), samples: 8000);
                    Assert.True(with < without + .05, $"{model.Parts[i].Name} is {with:0.##} in {model.Parts[k].Name}, not {without:0.##}.");
                }
        });
    }

    [Theory]
    [InlineData(LatchKind.SpringArm, true), InlineData(LatchKind.SwingLever, true), InlineData(LatchKind.Pin, true)]
    [InlineData(LatchKind.SpringArm, false), InlineData(LatchKind.SwingLever, false), InlineData(LatchKind.Pin, false)]
    public void Latches_do_not_run_into_the_label_or_front_above(LatchKind latch, bool hasOpenFront)
    {
        var bin = new BinDesign { Height = 70, Label = new() { Style = LabelStyle.Insert, Text = "oo", Width = 40, Height = 14 } };
        var upper = hasOpenFront ? bin with { Name = "B", Front = new() { IsUsed = true } } : bin with { Name = "B", Label = bin.Label with { Height = 60 } };
        var model = Builder.Build(ProjectLimits.Apply(new() { Frame = new() { Width = 160, Depth = 130, LatchKind = latch, Latches = LatchSides.FrontAndBack }, Bins = new[] { bin with { Label = new() }, upper } }));
        Assert.Contains(model.Bins[0].Notes, n => n.StartsWith("A latch arm on the front wall was left out") && n.Contains("above"));
        Assert.DoesNotContain(model.Bins[0].Notes, n => n.Contains("back wall"));
        var (lower, above) = (model.Parts.Where(p => p.Bin == 0), model.Parts.Where(p => p.Bin == 1).ToList());
        foreach (var a in lower)
            foreach (var b in above)
                Assert.True(Probe.Interference(new(a.Assembled), new(b.Assembled), samples: 8000) < .3, $"{a.Name} is in {b.Name}.");
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Patterns_go_around_corners_and_open_fronts(bool hasLid)
    {
        var bin = new BinDesign { Height = 80, Pattern = Of(PatternKind.Rings) with { Size = 5 }, Front = new() { IsUsed = true, Height = 35, Reach = 50, Extension = 14 }, Lid = new() { Style = hasLid ? LidStyle.Flat : LidStyle.None } };
        var project = ProjectLimits.Apply(new() { Frame = new() { Width = 150, Depth = 150, CornerRadius = 10, Latches = LatchSides.None }, Bins = new[] { bin } });
        var layout = new BinLayout(new FrameGeometry(project.Frame), project.Bins[0]);
        var mesh = new TriangleMesh();
        layout.AddPattern(mesh);
        MeshCheck.AssertPrintable(mesh, "pattern", mayBeApart: true);
        // Rings stand out as far at every place around, from the wall as it leans there.
        double Ahead(V3 v) => layout.Front!.Lean(v.Z);
        Assert.Contains(mesh.Vertices, v => v.Z is > 20 and < 30 && Math.Abs(v.X - 75) < 5 && v.Y + Ahead(v) < -.95);
        Assert.Contains(mesh.Vertices, v => v.Z is > 20 and < 30 && Math.Abs(v.X - 140 - 11 * Math.Sqrt(.5)) < .3 && Math.Abs(v.Y + Ahead(v) - 10 + 11 * Math.Sqrt(.5)) < .3);
        Assert.Contains(mesh.Vertices, v => v.Z > 60 && v.X > 150.95 && v.Y > 60);
        // None is above the slanted edge.
        Assert.DoesNotContain(mesh.Vertices, v => v.Z > layout.Front!.EdgeHeight(v.Y) + .01 && v.X is > 149 or < 1 && v.Y > 11);
        foreach (var part in Builder.Build(project).Parts) MeshCheck.AssertPrintable(part.Printed, part.Name);
        // Without the corners there is less of it.
        var flat = new TriangleMesh();
        new BinLayout(new FrameGeometry(project.Frame), project.Bins[0] with { Pattern = project.Bins[0].Pattern with { Faces = PatternFaces.Flat } }).AddPattern(flat);
        Assert.True(flat.Vertices.Count < mesh.Vertices.Count && !flat.Vertices.Any(v => v.X > 143 && v.Y + Ahead(v) < 7 && v.Z > 0));
    }

    [Fact]
    public void Every_kind_is_printable()
    {
        Parallel.ForEach(Enum.GetValues<PatternKind>(), kind =>
        {
            var model = Builder.Build(ProjectLimits.Apply(new() { Bins = new[] { new BinDesign { Pattern = Of(kind) } } }));
            foreach (var part in model.Parts.Where(p => p.Kind == PartKind.Bin)) MeshCheck.AssertPrintable(part.Printed, $"{kind} {part.Name}");
        });
    }
}
