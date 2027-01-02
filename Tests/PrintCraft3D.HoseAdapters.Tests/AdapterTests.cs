using PrintCraft3D.HoseAdapters.Features.Presets;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.HoseAdapters.Tests;

public class AdapterTests
{
    static readonly AdapterModelBuilder Builder = new();
    static Adapter Limited(Adapter a) => ProjectLimits.Apply(new() { Adapters = new[] { a } }).Adapters[0];
    static AdapterModel Build(Adapter a) => Builder.Build(ProjectLimits.Apply(new() { Adapters = new[] { a } }));

    static void AssertPrintable(AdapterModel model, string name, bool mayHang = false)
    {
        foreach (var part in model.Parts.DistinctBy(p => p.Printed))
        {
            MeshCheck.AssertPrintable(part.Printed, name);
            Assert.Equal(0, part.Printed.Vertices.Min(v => v.Z), 6);
            if (!mayHang) Assert.True(Overhang.Of(part.Printed) is not { } found, $"{name} has {Overhang.Of(part.Printed)}");
        }
    }

    /// <summary>The wall is nowhere thinner than it should be, and air goes through.</summary>
    static void AssertWalls(Adapter a, string name)
    {
        var layout = new AdapterLayout(a);
        double least = Math.Min(layout.Below.Wall, layout.Above.Wall);
        foreach (double s in layout.Stops())
            foreach (double angle in layout.Angles.Where((_, i) => i % 5 == 0))
            {
                double outer = layout.Radius(true, angle, s), inner = layout.Radius(false, angle, s);
                // Tips are beveled on one side.
                bool isTip = s < .7 || s > layout.Length - .7;
                Assert.True(outer - inner > least * .7 - (isTip ? .75 : .1), $"{name}: the wall is {outer - inner:0.##} mm thick at {s:0.#} of {layout.Length:0.#}.");
                Assert.True(inner > .4, $"{name}: closed at {s:0.#}.");
            }
    }

    public static IEnumerable<object[]> Sets => AdapterSets.All.Select(s => new object[] { s.Name });

    [Theory, MemberData(nameof(Sets))]
    public void Ready_made_adapters_are_within_the_limits_and_printable(string name)
    {
        var project = new AdapterProject { Adapters = new[] { AdapterSets.All.Single(s => s.Name == name).Create() } };
        Assert.Equal(AdapterJson.Serialize(project), AdapterJson.Serialize(ProjectLimits.Apply(project)));
        var model = Builder.Build(project);
        Assert.Empty(model.Adapters[0].Notes);
        AssertPrintable(model, name);
        AssertWalls(project.Adapters[0], name);
    }

    public static IEnumerable<object[]> Kinds => Enum.GetValues<EndKind>().Select(k => new object[] { k });

    [Theory, MemberData(nameof(Kinds))]
    public void Every_end_goes_with_every_other(EndKind below)
    {
        var all = from above in Enum.GetValues<EndKind>() from shape in Enum.GetValues<EndShape>() from other in Enum.GetValues<EndShape>() from bend in new[] { 0, 40.0 } from size in new[] { 14, 60.0 }
                  // Threads and barbs are round, and small ends are tested with one shape.
                  where (shape == EndShape.Round || size > 30 && Conflicts.Shape(new() { Kind = below }, shape) is null) && (other == EndShape.Round || size > 30 && Conflicts.Shape(new() { Kind = above }, other) is null)
                  select (above, shape, other, bend, size);
        Parallel.ForEach(all, c =>
        {
            End Of(EndKind kind, EndShape shape, double size) => new() { Kind = kind, Shape = shape, Size = size, Depth = size * .6, Length = 20, Steps = size > 30 && kind is EndKind.Over or EndKind.Into ? 2 : 1, PlateSize = size + 40, Spacing = size + 22, Thread = size > 30 ? ThreadSize.Pipe1 : ThreadSize.Pipe12, Taper = .5 };
            var a = Limited(new() { Below = Of(below, c.shape, c.size), Above = Of(c.above, c.other, c.size * .8), Bend = c.bend, BendRadius = 30 });
            string name = $"{below} {c}";
            var model = Build(a);
            // In a bend, the outside of a slope leans more, and so does a flange at the other end.
            AssertPrintable(model, name, mayHang: c.bend > 0 || below == EndKind.Flange && c.above == EndKind.Flange);
            AssertWalls(a, name);
        });
    }

    [Fact]
    public void Ends_fit_what_was_measured()
    {
        foreach (double size in new[] { 12, 32, 100.0 })
            foreach (bool isAbove in new[] { false, true })
            {
                EndLayout Of(End e) { var l = new AdapterLayout(Limited(isAbove ? new() { Above = e } : new() { Below = e })); return isAbove ? l.Above : l.Below; }
                double Middle(EndLayout e, bool isOuter) => e.Base.Grown(isOuter ? e.Outer(e.Length / 2, 1, 0) : e.Inner(e.Length / 2, 1, 0)).At(1);
                Assert.Equal(size / 2 + .2, Middle(Of(new() { Kind = EndKind.Over, Size = size }), false), 6);
                Assert.Equal(size / 2 - .2, Middle(Of(new() { Kind = EndKind.Into, Size = size }), true), 6);
                Assert.Equal(size / 2, Middle(Of(new() { Kind = EndKind.Flange, Size = size }), false), 6);
                var barb = Of(new() { Kind = EndKind.Barb, Size = size });
                var radii = Enumerable.Range(0, 400).Select(k => barb.Base.Grown(barb.Outer(k * barb.Length / 400, 0, 0)).At(0)).ToList();
                Assert.InRange(radii.Max(), size / 2 + .3, size / 2 + 1.3);
                Assert.InRange(radii.Skip(20).Min(), size / 2 - .2, size / 2);
            }
    }

    [Fact]
    public void Steps_go_from_one_size_to_the_next()
    {
        var sleeve = new AdapterLayout(Limited(new() { Below = new() { Kind = EndKind.Over, Size = 30, Steps = 3, Step = 4, Length = 45, Play = 0 } })).Below;
        var plug = new AdapterLayout(Limited(new() { Above = new() { Kind = EndKind.Into, Size = 40, Steps = 3, Step = 4, Length = 45, Play = 0 } })).Above;
        double[] Sizes(Func<double, double> at) => new[] { 7, 22.5, 42 }.Select(t => Math.Round(2 * at(t), 3)).ToArray();
        Assert.Equal(new double[] { 38, 34, 30 }, Sizes(t => 15 + sleeve.Inner(t, 0, 0)));
        Assert.Equal(new double[] { 32, 36, 40 }, Sizes(t => 20 + plug.Outer(t, 0, 0)));
    }

    public static IEnumerable<object[]> AllThreads => Enum.GetValues<ThreadSize>().Select(t => new object[] { t });

    /// <summary>An outside and an inside thread, one screwed on the other, do not touch, and hold against a pull.</summary>
    [Theory, MemberData(nameof(AllThreads))]
    public void Threads_go_into_each_other_and_hold(ThreadSize size)
    {
        End Of(EndKind kind) => new() { Kind = kind, Thread = size, Size = 30, Pitch = 4, ThreadDepth = 1.5, Starts = 2, Length = 14, Play = .3, Grip = LidGrip.Smooth };
        var lower = Build(new() { Below = new() { Size = 30 }, Above = Of(EndKind.ThreadOutside) });
        var upper = Build(new() { Below = Of(EndKind.ThreadInside), Above = new() { Size = 30 } });
        var (male, female) = (lower.Parts[0].Assembled, upper.Parts[0].Assembled);
        double At(TriangleMesh m) => (m.Vertices.Min(v => v.X) + m.Vertices.Max(v => v.X)) / 2;
        double lead = new AdapterLayout(upper.Project.Adapters[0]).Below.Thread!.Lead, top = male.Vertices.Max(v => v.Z), deep = Math.Floor(11 / lead) * lead;
        TriangleMesh On(double up) => AdapterModelBuilder.Moved(female, At(male) - At(female), 0, top - deep + up);
        var probe = new Probe(male);
        Assert.True(Probe.Interference(probe, new Probe(On(0))) < .05, $"{size}: the threads touch.");
        double pitch = new AdapterLayout(upper.Project.Adapters[0]).Below.Thread!.Pitch;
        Assert.True(Probe.Interference(probe, new Probe(On(pitch / 2))) > .2, $"{size}: nothing holds.");
    }

    [Fact]
    public void Slopes_are_made_longer_and_problems_reported()
    {
        var model = Build(new() { Below = new() { Size = 100 }, Above = new() { Kind = EndKind.Into, Size = 30 }, Middle = 0 });
        Assert.Contains(model.Adapters[0].Notes, n => n.Contains("45° at most"));
        AssertPrintable(model, "steep");
        Assert.Contains(Build(new() { Bend = 90 }).Adapters[0].Notes, n => n.Contains("supports"));
        Assert.Contains(Build(new() { Below = new() { Kind = EndKind.Flange, Size = 60, PlateSize = 70, Spacing = 62 } }).Adapters[0].Notes, n => n.Contains("No screw hole fits"));
        Assert.Contains(Build(new() { Below = new() { Kind = EndKind.Into, Size = 6 }, Wall = 4 }).Adapters[0].Notes, n => n.Contains("no opening"));
    }

    [Fact]
    public void A_flange_at_the_upper_end_is_printed_below()
    {
        foreach (double bend in new[] { 0, 30.0 })
        {
            var model = Build(new() { Below = new() { Kind = EndKind.Into, Size = 40 }, Above = new() { Kind = EndKind.Flange, Size = 36, PlateSize = 80, Spacing = 62 }, Bend = bend, BendRadius = 50 });
            Assert.True(model.Adapters[0].IsTurnedOver);
            var probe = new Probe(model.Parts[0].Printed);
            var on = Enumerable.Range(0, 8000).Count(k => probe.IsSolid(model.Parts[0].Size.X * (k % 100 + .5) / 100, model.Parts[0].Size.Y * (k / 100 + .5) / 80, .3));
            Assert.True(on * model.Parts[0].Size.X * model.Parts[0].Size.Y / 8000 > 3000, "The flange is not on the printer.");
            AssertPrintable(model, $"flange {bend}");
        }
    }
}
