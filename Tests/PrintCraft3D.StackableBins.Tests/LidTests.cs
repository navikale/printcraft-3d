namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Patterns, text, openings, grips and seals of lids.</summary>
public class LidTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());
    static StackModel Build(StackFrame frame, params BinDesign[] bins) => Builder.Build(ProjectLimits.Apply(new() { Frame = frame, Bins = bins }));
    static StackPart Find(StackModel model, PartKind kind) => model.Parts.First(p => p.Kind == kind);
    static double Overlap(StackPart a, StackPart b) => Probe.Interference(new(a.Assembled), new(b.Assembled));

    public static IEnumerable<object[]> Finishes => Enum.GetValues<LidTop>().SelectMany(top => new[] { 0.0, 50 }.Select(length => new object[] { new LidFinish { Top = top, OpeningLength = length, Grip = LidGrip.Ribs, Overhang = 2 } }))
        .Concat(Enum.GetValues<LidGrip>().Select(grip => new object[] { new LidFinish { Grip = grip, Overhang = 3, HasHoles = true } })).Append(new object[] { new LidFinish { Text = "Bolts" } });

    [Theory, MemberData(nameof(Finishes))]
    public void Every_finish_is_printable_on_every_lid(LidFinish finish)
    {
        var lid = new Lid { Style = LidStyle.Flat, Finish = finish, HingedFinish = finish, IsHinged = true };
        var front = new ExtendedFront { IsUsed = true, Height = 32, Reach = 45 };
        var models = new[]
        {
            Build(new() { Latches = LatchSides.None }, new BinDesign { Lid = lid with { IsHinged = false } }), Build(new(), new BinDesign { Lid = lid with { Style = LidStyle.Stackable } }),
            Build(new(), new BinDesign { Lid = lid, Front = front, Height = 80 }), Build(new(), new BinDesign { Lid = lid with { IsHinged = false }, Front = front, Height = 80 }),
            Builder.Build(ProjectLimits.Apply(new() { Frame = new() { Width = 220, Depth = 160 }, FoldOut = new() { IsUsed = true }, Bins = new[] { new BinDesign(), new BinDesign { Lid = lid }, new BinDesign { Lid = lid, Height = 40 } } }))
        };
        Parallel.ForEach(models, model =>
        {
            foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name);
            foreach (var part in model.Parts.Where(p => p.Kind == PartKind.Lid))
                foreach (var other in model.Parts.Where(p => p != part)) Assert.True(Overlap(part, other) < .02, $"{part.Name} is in {other.Name}.");
        });
        // The cut is seen from above.
        var probe = new Probe(Find(models[0], PartKind.Lid).Assembled);
        double top = Find(models[0], PartKind.Lid).Assembled.Vertices.Max(v => v.Z);
        bool isCut = finish.Top != LidTop.Plain || finish.OpeningLength > 0 || finish.HasHoles || finish.Text.Length > 0;
        Assert.Equal(isCut, Enumerable.Range(0, 2000).Any(i => !probe.IsSolid(12 + i * 7.13 % 136, 12 + i * 3.77 % 96, top - .3)));
        Assert.Equal(finish.OpeningLength > 0 || finish.HasHoles, probe.Column(80.1, 60.1).Count == 0);
    }

    [Theory]
    [InlineData(LatchKind.SpringArm, 2, true)]
    [InlineData(LatchKind.SpringArm, 5, true)]
    [InlineData(LatchKind.SwingLever, 2, true)]
    [InlineData(LatchKind.SwingLever, 5, true)]
    [InlineData(LatchKind.Pin, 2, false)]
    [InlineData(LatchKind.Snap, 2, true)]
    public void A_lid_that_stands_out_is_clear_of_the_latches(LatchKind latch, double thickness, bool standsOut)
    {
        var frame = new StackFrame { LatchKind = latch };
        var model = Build(frame, new BinDesign { Lid = new() { Style = LidStyle.Flat, Thickness = thickness, Finish = new() { Overhang = 4, Grip = LidGrip.Scallops } } });
        var lid = Find(model, PartKind.Lid);
        foreach (var other in model.Parts.Where(p => p != lid)) Assert.True(Overlap(lid, other) < .02, $"The lid is in {other.Name}.");
        Assert.Equal(standsOut, lid.Assembled.Vertices.Min(v => v.Y) < -.3);
        Assert.Equal(latch != LatchKind.Snap, model.Bins[0].Notes.Any(n => n.Contains("stands out only")));
    }

    [Fact]
    public void A_seal_lies_in_the_lid_and_presses_on_the_bin()
    {
        var bin = new BinDesign { Lid = new() { Style = LidStyle.Flat, Finish = new() { HasSeal = true } } };
        var model = Build(new(), bin);
        var (seal, lid) = (Find(model, PartKind.Seal), Find(model, PartKind.Lid));
        MeshCheck.AssertPrintable(seal.Printed, seal.Name);
        MeshCheck.AssertPrintable(lid.Printed, lid.Name);
        Assert.True(Overlap(seal, lid) < .02);
        Assert.InRange(seal.Size.X - (160 - 2 * 1.6), .2, .4);
        Assert.True(seal.Assembled.Vertices.Max(v => v.Z) < 70);
        foreach (var without in new[] { Build(new() { LatchKind = LatchKind.Snap }, bin), Build(new(), bin with { Height = 80, Front = new() { IsUsed = true } }) })
        {
            Assert.DoesNotContain(without.Parts, p => p.Kind == PartKind.Seal);
            Assert.Contains(without.Bins[0].Notes, n => n.StartsWith("There is no seal"));
        }
    }

    [Fact]
    public void The_thickness_of_a_stackable_lid_is_used()
    {
        double Material(double thickness) => MeshMeasure.Volume(Find(Build(new(), new BinDesign { Lid = new() { Style = LidStyle.Stackable, Thickness = thickness } }), PartKind.Lid).Printed);
        Assert.True(Material(3) > Material(1.5) * 1.2);
    }
}
