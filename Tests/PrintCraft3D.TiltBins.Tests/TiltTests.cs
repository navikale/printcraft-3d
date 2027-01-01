using PrintCraft3D.StackableBins.Tests;
using PrintCraft3D.TiltBins.Features.Presets;

namespace PrintCraft3D.TiltBins.Tests;

public class TiltTests
{
    static readonly TiltModelBuilder Builder = new(new BlockText());
    static TiltModel Build(params TiltUnit[] units) => Builder.Build(ProjectLimits.Apply(new() { Units = units }));
    static readonly WallPattern Plain = WallRelief.None;
    static TiltUnit Bare => new() { Front = Plain, Sides = Plain };

    static void AssertPrintable(TiltModel model, string name)
    {
        foreach (var part in model.Parts.DistinctBy(p => p.Printed).ToList())
        {
            MeshCheck.AssertPrintable(part.Printed, $"{name}: {part.Name}", mayBeApart: part.Kind == PartKind.Letters);
            Assert.Equal(0, part.Printed.Vertices.Min(v => v.Z), 6);
        }
    }

    // Parts are compared with many others.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TriangleMesh, Tuple<Probe, Probe>> Probes = new();
    static (Probe Above, Probe Front) Seen(TriangleMesh mesh)
    {
        var (above, front) = Probes.GetValue(mesh, m => new(new(m), new(TiltModelBuilder.Transformed(m, v => new(v.X, v.Z, -v.Y)))));
        return (above, front);
    }

    static double Depth(TriangleMesh a, TriangleMesh b, int samples = 6000)
    {
        // Seen from above and from the front. What only touches in one of them is thin in the other.
        return Math.Min(Probe.Interference(Seen(a).Above, Seen(b).Above, samples: samples), Probe.Interference(Seen(a).Front, Seen(b).Front, samples: samples));
    }

    static void AssertApart(TiltModel model, string name)
    {
        for (int i = 0; i < model.Parts.Count; i++)
            for (int k = 0; k < i; k++)
            {
                var (a, b) = (model.Parts[i], model.Parts[k]);
                foreach (var (p, q, state) in new[] { (a.Assembled, b.Assembled, "closed"), (a.Opened, b.Opened, "open") })
                {
                    double found = Depth(p, q);
                    Assert.True(found < .06, $"{name}, {state}: {a.Name} is {found:0.##} in {b.Name}.");
                }
            }
    }

    public static IEnumerable<object[]> Sets => TiltSets.All.Select(s => new object[] { s.Name });

    [Theory, MemberData(nameof(Sets))]
    public void Ready_made_sets_are_within_the_limits_printable_and_apart(string name)
    {
        var project = TiltSets.All.Single(s => s.Name == name).Create();
        Assert.Equal(TiltJson.Serialize(project), TiltJson.Serialize(ProjectLimits.Apply(project)));
        var model = Builder.Build(project);
        foreach (var note in model.Units.SelectMany(u => u.Notes)) Assert.DoesNotContain(new[] { "no latch", "stay empty", "Nothing stops", "no room", "Too large", "nothing below" }, w => note.Contains(w));
        AssertPrintable(model, name);
        AssertApart(model, name);
    }

    const DrawerKnob Grip = (DrawerKnob)(-1);

    [Fact]
    public void Every_kind_of_pivot_latch_handle_and_label_can_be_built()
    {
        var all = from pivot in Enum.GetValues<TiltPivot>() from latch in Enum.GetValues<TiltLatch>() from handle in Enum.GetValues<DrawerKnob>().Append(Grip) select (pivot, latch, handle);
        Parallel.ForEach(all, c =>
        {
            var label = (LabelStyle)(((int)c.latch + (int)c.handle + 1) % 3);
            var unit = Bare with { Name = "Box", Width = 126, Height = 90, Pivot = c.pivot, Latch = c.latch, HasGrip = c.handle == Grip, Knob = c.handle, LabelStyle = label, HasLooseHandle = c.pivot == TiltPivot.Pins, HasLooseLetters = c.pivot == TiltPivot.Pins, Compartments = 1 + (int)c.latch };
            var model = Build(unit);
            Assert.DoesNotContain(model.Units[0].Notes, n => n.Contains("no latch") || n.Contains("no room"));
            Assert.Equal(c.latch == TiltLatch.TurnLock ? 1 : 0, model.Parts.Count(p => p.Kind == PartKind.Cam));
            AssertPrintable(model, c.ToString());
            if (c.latch != TiltLatch.Snap) AssertApart(model, c.ToString());
        });
    }

    public static IEnumerable<object[]> Sizes => new[] { (1, 1, 45), (1, 1, 120), (2, 1, 50), (1, 2, 110), (2, 2, 85), (3, 3, 70), (1, 4, 60), (4, 2, 200) }.Select(s => new object[] { s.Item1, s.Item2, (double)s.Item3 });

    [Theory, MemberData(nameof(Sizes))]
    public void Bins_of_every_size_turn_freely_and_stop(int columns, int rows, double height)
    {
        foreach (var pivot in Enum.GetValues<TiltPivot>())
            foreach (double angle in new[] { 15.0, 40, 60 })
            {
                var model = Build(Bare with { Width = 42 * columns, Depth = 42 * rows, Height = height, Pivot = pivot, Angle = angle, HasGrip = false });
                var layout = new TiltLayout(model.Project, model.Project.Units[0]);
                string name = $"{pivot} {angle}, opens {layout.Angle}";
                Assert.True(layout.IsStopped, name);
                Assert.InRange(layout.Angle, 8, angle);
                var place = TiltModelBuilder.PlaceOf(model.Project, 0);
                var (cabinet, bin) = (model.Parts.Single(p => p.Kind == PartKind.Cabinet).Assembled, model.Parts.Single(p => p.Kind == PartKind.Bin).Assembled);
                TriangleMesh At(double a) => TiltModelBuilder.Transformed(bin, v => { var t = layout.Turned(new(v.X - place.X, v.Y, v.Z - place.Z), a); return new(t.X + place.X, t.Y, t.Z + place.Z); });
                for (int k = 0; k <= 6; k++) Assert.True(Depth(cabinet, At(layout.Angle * k / 6)) < .06, $"{name}: hits at {layout.Angle * k / 6:0.#}°.");
                // A thin back of a high bin would be past the lintel after a few degrees, so every step counts.
                Assert.True(new[] { 1, 2, 3, 4 }.Any(more => Depth(cabinet, At(layout.Angle + more), 40000) > .4), $"{name}: does not stop.");
                // It goes in from the front, lifted by as much as the slots need.
                foreach (double y in new[] { -.6, -3, -8, -20, -40 }) Assert.True(Depth(cabinet, TiltModelBuilder.Moved(bin, 0, y, layout.Lift)) < .06, $"{name}: does not slide in at {y}.");
                // Studs in their seats keep it from being pulled out.
                if (pivot == TiltPivot.Slots) Assert.True(Depth(cabinet, TiltModelBuilder.Moved(bin, 0, -2, 0), 40000) > .3, $"{name}: can be pulled out.");
            }
    }

    /// <summary>A tall and deep unit beside two low ones, a wide one on two others, and one that is less deep on top.</summary>
    static TiltProject Mixed(TiltJoints joints) => ProjectLimits.Apply(new()
    {
        Joints = joints,
        Units = new[]
        {
            Bare with { Name = "Tall", Width = 50, Height = 120 }, Bare with { Name = "Low", Width = 90, Depth = 50, Height = 60 }, Bare with { Name = "Middle", Width = 90, Depth = 50, Height = 60, IsOnTop = true },
            Bare with { Name = "Last", Width = 120, Depth = 84, Height = 120 }, Bare with { Name = "Small", Width = 45, Depth = 50, IsOnTop = true }, Bare with { Name = "Next", Width = 45, Depth = 60, IsOnTop = true, Offset = 47 }
        }
    });

    static readonly StackJoint[] Working = { StackJoint.Loose, StackJoint.Rail, StackJoint.RailClick, StackJoint.Keys, StackJoint.Magnets };
    public static IEnumerable<object[]> Joints => Working.SelectMany(s => new[] { SideJointKind.Rail, SideJointKind.RailClick, SideJointKind.Keys, SideJointKind.Magnets }.Select(k => new object[] { s, k, false })).Append(new object[] { StackJoint.Rail, SideJointKind.Magnets, true });

    static TriangleMesh Placed(TiltModel m, string name) => m.Parts.Single(p => p.Name == name + " cabinet").Assembled;

    [Theory, MemberData(nameof(Joints))]
    public void Units_of_different_sizes_are_joined(StackJoint stacked, SideJointKind sides, bool isFlat)
    {
        var project = Mixed(new() { Stacked = stacked, Sides = SideJoint.Both, SideLink = new() { Kind = sides, IsFlat = isFlat, JointWall = 5 } });
        Assert.Null(Conflicts.Stacked(project, stacked));
        Assert.Null(Conflicts.Sides(project, sides));
        var model = Builder.Build(project);
        Assert.DoesNotContain(model.Units.SelectMany(u => u.Notes), n => n.Contains("no joint") || n.Contains("%"));
        var joined = model with { Parts = model.Parts.Where(p => p.Kind is PartKind.Cabinet or PartKind.Key).ToList() };
        AssertPrintable(joined, $"{stacked}, {sides}");
        for (int i = 0; i < joined.Parts.Count; i++)
            for (int k = 0; k < i; k++) Assert.True(Depth(joined.Parts[i].Assembled, joined.Parts[k].Assembled) < .06, $"{joined.Parts[i].Name} is in {joined.Parts[k].Name}.");

        // The tall one beside both low ones, these beside the last, and the two on top of it
        var inner = CabinetJoints.Sides(project with { Joints = project.Joints with { HasPlainEnds = true } }).Places;
        Assert.Equal(new[] { 0, 0, 1, 2, 4 }, inner.Where(p => p.IsRight).Select(p => p.Unit).OrderBy(u => u));
        Assert.Equal(new[] { 1, 2, 3, 3, 5 }, inner.Where(p => !p.IsRight).Select(p => p.Unit).OrderBy(u => u));
        static double Hits(TriangleMesh a, TriangleMesh b, double x, double y, double z) => Depth(a, TiltModelBuilder.Moved(b, x, y, z), 40000);
        var (tall, low, middle) = (Placed(model, "Tall"), Placed(model, "Low"), Placed(model, "Middle"));
        if (stacked is StackJoint.Rail or StackJoint.RailClick)
        {
            Assert.True(Hits(low, middle, 0, 0, 1) > .3, "It can be lifted.");
            Assert.True(Hits(low, middle, 1, 0, 0) > .3, "It can be shifted.");
            Assert.True(Hits(low, middle, 0, -1, 0) > .3, "Its way does not end.");
            if (stacked == StackJoint.Rail) foreach (double y in new[] { 3, 12, 30 }) Assert.True(Hits(low, middle, 0, y, 0) < .06, $"It does not slide in at {y}.");
            else Assert.InRange(Hits(low, middle, 0, 1, 0), .1, .5);
        }
        if (stacked == StackJoint.Loose)
        {
            Assert.True(Hits(low, middle, 1, 0, 0) > .3);
            Assert.True(Hits(low, middle, 0, 0, 3) < .06);
        }
        if (sides is SideJointKind.Rail or SideJointKind.RailClick)
            foreach (var next in new[] { low, middle })
            {
                Assert.True(Hits(tall, next, 1.5, 0, 0) > .3, "It can be pulled off.");
                Assert.True(Hits(tall, next, 0, 0, 1) > .3, "It can be lifted.");
                if (sides == SideJointKind.Rail) foreach (double y in new[] { 3, 12, 30 }) Assert.True(Hits(tall, next, 0, y, 0) < .06, $"It does not slide in at {y}.");
            }
        if (sides == SideJointKind.Keys) Assert.Contains(model.Parts, p => p.Name == "Tall side key");
        if (stacked == StackJoint.Keys) Assert.Equal(6, model.Parts.Count(p => p.Name.StartsWith("Low stack key") || p.Name.StartsWith("Last stack key")));
        if (sides == SideJointKind.Magnets || stacked == StackJoint.Magnets) Assert.NotEmpty(model.Magnets);
    }

    [Fact]
    public void Spring_arms_hold_equal_units()
    {
        var project = ProjectLimits.Apply(new() { Joints = new() { Stacked = StackJoint.SpringArm, Sides = SideJoint.Both }, Units = new[] { Bare with { Name = "A" }, Bare with { Name = "B", IsOnTop = true }, Bare with { Name = "C" } } });
        Assert.Null(Conflicts.Stacked(project, StackJoint.SpringArm));
        var model = Builder.Build(project);
        AssertPrintable(model, "arms");
        AssertApart(model, "arms");
        Assert.True(Depth(Placed(model, "A"), TiltModelBuilder.Moved(Placed(model, "B"), 0, 0, 1.5), 40000) > .3, "It can be lifted.");
        Assert.Contains("same width", Conflicts.Stacked(Mixed(new()), StackJoint.SpringArm));
        foreach (var kind in new[] { StackJoint.Snap, StackJoint.SwingLever, StackJoint.Pin }) Assert.NotNull(Conflicts.Stacked(project, kind));
        Assert.NotNull(Conflicts.FlatWall(project));
    }

    [Fact]
    public void Ends_can_be_plain_and_heights_add_up()
    {
        var project = Mixed(new() { Sides = SideJoint.Both, HasPlainEnds = true });
        Assert.Equal(new[] { 0.0, 0, 60, 0, 120, 120 }, Arrangement.Of(project).Select(s => s.Base));
        var all = CabinetJoints.Sides(project).Places;
        Assert.All(all, p => Assert.Contains(all, q => q.IsRight != p.IsRight && q.Unit != p.Unit && q.Z == p.Z));
        var cabinets = Builder.Build(project).Parts.Where(p => p.Kind == PartKind.Cabinet).ToList();
        Assert.Equal(0, cabinets.Min(p => p.Assembled.Vertices.Min(v => v.X)), 6);
        Assert.Contains(CabinetJoints.Sides(Mixed(new() { Sides = SideJoint.LeftOnly })).Places, p => p.Unit == 0 && !p.IsRight);
        Assert.DoesNotContain(CabinetJoints.Sides(Mixed(new() { Sides = SideJoint.RightOnly })).Places, p => p.Unit == 0 && !p.IsRight);
    }

    [Fact]
    public void Mountings_go_with_magnets_at_the_sides_only()
    {
        TiltProject With(SideJointKind kind, bool isFlat = false) => ProjectLimits.Apply(new() { Joints = new() { Sides = SideJoint.Both, SideLink = new() { Kind = kind, IsFlat = isFlat } }, Units = new[] { Bare with { Hooks = new() { Kind = HookKind.Keyholes } }, Bare } });
        Assert.Contains("Magnets", Builder.Build(With(SideJointKind.Rail)).Units[0].Notes.Single(n => n.Contains("Joint - sides")), StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(Conflicts.Sides(With(SideJointKind.Rail), SideJointKind.Keys));
        foreach (bool isFlat in new[] { false, true })
        {
            var model = Builder.Build(With(SideJointKind.Magnets, isFlat));
            Assert.DoesNotContain(model.Units[0].Notes, n => n.Contains("Joint - "));
            AssertPrintable(model, "magnets");
            AssertApart(model, "magnets");
        }
    }

    [Fact]
    public void Files_of_the_first_version_still_open()
    {
        var p = TiltJson.Deserialize("""{"Name":"Old","Grid":{"HasSockets":true,"Cell":50},"HasBasePlate":true,"Units":[{"Name":"A","Columns":2,"Rows":1,"Height":60,"Shift":0,"Handle":"Ledge","HasFlatTop":true},{"Name":"B","Columns":1,"Rows":1,"IsOnTop":true,"Shift":1}]}""");
        Assert.Equal((100.0, 50.0, DrawerKnob.Bar, false), (p.Units[0].Width, p.Units[0].Depth, p.Units[0].Knob, p.Units[0].HasGrip));
        Assert.Equal((50.0, true), (p.Units[1].Offset, p.Units[1].HasGrip));
        Assert.DoesNotContain("Columns", TiltJson.Serialize(p));
    }

    [Fact]
    public void Nothing_reaches_beyond_a_cabinet_at_its_sides()
    {
        foreach (var kind in new[] { PatternKind.Diamonds, PatternKind.Leather, PatternKind.Slashes })
        {
            var project = ProjectLimits.Apply(new() { Units = new[] { new TiltUnit { Latch = TiltLatch.Snap, Sides = Plain with { Kind = kind, Size = 6, Depth = 9 } } } });
            var layout = new TiltLayout(project, project.Units[0]);
            var cabinet = Builder.Build(project).Parts[0].Printed;
            Assert.Equal(84, cabinet.Vertices.Max(v => v.X), 6);
            Assert.True(project.Units[0].Sides.Depth <= layout.Outer + 1e-9);
        }
    }

    [Fact]
    public void Mountings_stay_behind_the_back_and_let_the_cabinet_stand()
    {
        foreach (var kind in Enum.GetValues<HookKind>().Where(k => k != HookKind.None))
        {
            var model = Build(Bare with { Hooks = new() { Kind = kind, Gap = kind == HookKind.Pegboard ? 6 : 20 } });
            var cabinet = model.Parts.Single(p => p.Kind == PartKind.Cabinet);
            Assert.DoesNotContain(model.Units[0].Notes, n => n.StartsWith("There "));
            Assert.True(cabinet.Assembled.Vertices.Max(v => v.Y) > 85, kind.ToString());
            if (kind != HookKind.PlateAbove) Assert.Equal(85, cabinet.Size.Z, 6);
            AssertPrintable(model, kind.ToString());
            AssertApart(model, kind.ToString());
        }
        var stacked = ProjectLimits.Apply(new() { Units = new[] { Bare with { Hooks = new() { Kind = HookKind.PlateAbove } }, Bare with { IsOnTop = true } } });
        Assert.Contains("stands in front", Conflicts.Hooks(stacked, 0));
        Assert.Contains(Builder.Build(stacked).Units[0].Notes, n => n.Contains("stands in front"));
    }

    [Fact]
    public void Finishes_of_the_top_are_printable()
    {
        Parallel.ForEach(Enum.GetValues<LidTop>(), top =>
        {
            var project = ProjectLimits.Apply(new() { Joints = new() { Stacked = StackJoint.Loose }, Units = new[] { Bare with { Top = new() { Top = top } }, Bare with { Top = new() { Text = "Go" } } } });
            var model = Builder.Build(project);
            Assert.Equal(85, model.Units[0].Outside.Z);
            AssertPrintable(model, top.ToString());
            Assert.True(Depth(model.Parts.First(p => p.Kind == PartKind.Cabinet).Assembled, model.Parts.Last(p => p.Kind == PartKind.Cabinet).Assembled) < .06);
        });
    }

    [Fact]
    public void Slanted_bars_repeat_around()
    {
        for (double x = 0; x < 1; x += .07)
            for (double y = 0; y < 3; y += .11)
            {
                double at = Patterns.Wall(PatternKind.Slashes, x, y);
                Assert.InRange(at, 0, 1);
                Assert.Equal(at, Patterns.Wall(PatternKind.Slashes, x + 1, y), 6);
            }
    }
}
