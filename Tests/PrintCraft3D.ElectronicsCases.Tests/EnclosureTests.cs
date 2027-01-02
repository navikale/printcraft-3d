using PrintCraft3D.ElectronicsCases.Features.Presets;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.ElectronicsCases.Tests;

public class EnclosureTests
{
    static readonly EnclosureModelBuilder Builder = new(new BlockText());
    static EnclosureModel Build(Enclosure e) => Builder.Build(ProjectLimits.Apply(new() { Enclosures = new[] { e } }));
    static Enclosure With(string board) => Boards.Of(board).ApplyTo(new());

    static void AssertPrintable(EnclosureModel model, string name, bool mayHang = false)
    {
        foreach (var part in model.Parts.DistinctBy(p => p.Printed))
        {
            MeshCheck.AssertPrintable(part.Printed, $"{name}: {part.Name}");
            Assert.Equal(0, part.Printed.Vertices.Min(v => v.Z), 6);
            if (!mayHang) Assert.True(Overhang.Of(part.Printed) is not { } found, $"{name}: {part.Name} has {Overhang.Of(part.Printed)}");
        }
    }

    static Probe Turned(TriangleMesh mesh, Func<V3, V3> way) => new(EnclosureModelBuilder.Transformed(mesh, way));

    static void AssertApart(EnclosureModel model, string name)
    {
        var all = model.Parts.Where(p => p.Copy == 0).Select(p => (p.Name, p.Assembled)).Append(("board", model.Enclosures[0].Board)).Select(p => (Name: p.Item1, Above: new Probe(p.Item2), Front: Turned(p.Item2, v => new(v.X, v.Z, -v.Y)))).ToList();
        for (int i = 0; i < all.Count; i++)
            for (int k = 0; k < i; k++)
            {
                double deep = Math.Min(Probe.Interference(all[i].Above, all[k].Above, samples: 8000), Probe.Interference(all[i].Front, all[k].Front, samples: 8000));
                Assert.True(deep < .06, $"{name}: {all[i].Name} is {deep:0.##} in {all[k].Name}.");
            }
    }

    public static IEnumerable<object[]> Sets => EnclosureSets.All.Select(s => new object[] { s.Name });

    [Theory, MemberData(nameof(Sets))]
    public void Ready_made_cases_are_within_the_limits_printable_and_apart(string name)
    {
        var project = new EnclosureProject { Enclosures = new[] { EnclosureSets.All.Single(s => s.Name == name).Create() } };
        Assert.Equal(EnclosureJson.Serialize(project), EnclosureJson.Serialize(ProjectLimits.Apply(project)));
        var model = Builder.Build(project);
        foreach (var note in model.Enclosures[0].Notes) Assert.DoesNotContain(new[] { "There is no", "There are no", "has no", "only room", "Too large", "Left out", "Cut off", "touch each other", "do not go", "may sag", "too small" }, w => note.Contains(w));
        AssertPrintable(model, name);
        AssertApart(model, name);
    }

    public static IEnumerable<object[]> AllBoards => Boards.All.Select(b => new object[] { b.Name });

    /// <summary>The board goes down into the open case without touching a wall, and a screwdriver reaches its posts.</summary>
    [Theory, MemberData(nameof(AllBoards))]
    public void Boards_go_in_from_above_and_their_connectors_reach_the_openings(string name)
    {
        var e = ProjectLimits.Apply(new() { Enclosures = new[] { With(name) } }).Enclosures[0];
        var layout = new EnclosureLayout(e);
        Assert.Empty(layout.Missing);
        Assert.Empty(layout.Smaller);
        var model = Build(e);
        var body = new Probe(model.Parts.Single(p => p.Kind == PartKind.Base).Assembled);
        // Clips bend out of the way, and ridges of the lid too.
        if (e.Hold != BoardHold.Clips)
            foreach (double up in new[] { 0, 5, 12, 20.0 })
                Assert.True(Probe.Interference(body, new Probe(EnclosureModelBuilder.Moved(model.Enclosures[0].Board, 0, 0, up))) < .06, $"{name} touches the case {up} mm above its place.");
        foreach (var port in e.Ports.Where(q => q.Side != PortSide.Lid))
        {
            var side = EnclosureLayout.SideOf(port.Side);
            double right = layout.RightOf(port), left = model.Parts[0].Assembled.Vertices.Min(v => v.X) + layout.Width / 2;
            var at = layout.At(side, 0)(-e.Wall / 2, layout.BoardTop + port.Up, -right);
            Assert.False(body.IsSolid(at.X + left, at.Y, at.Z), $"{name}: {port.Name} is closed.");
            var low = layout.At(side, 0)(-e.Wall / 2, e.Floor / 2, -right);
            Assert.True(body.IsSolid(low.X + left, low.Y, low.Z), $"{name}: there is no wall below {port.Name}.");
        }
    }

    public static IEnumerable<object[]> Hinges => Enum.GetValues<HingeSide>().Select(h => new object[] { h });

    [Theory, MemberData(nameof(Hinges))]
    public void Every_lid_goes_with_every_latch_and_closes(HingeSide hinge)
    {
        var all = from kind in Enum.GetValues<LidLatchKind>() from isScrewed in new[] { false, true } where !isScrewed || kind == LidLatchKind.None from count in new[] { 1, 2 } select (kind, isScrewed, count);
        Parallel.ForEach(all, c =>
        {
            var e = With("Board of 70 × 50 mm") with { Ports = Array.Empty<Port>(), Above = 22, Hinge = hinge, IsLidScrewed = c.isScrewed, Latch = new() { Kind = c.kind, Count = c.count, Width = 18 } };
            Assert.Null(Conflicts.Hinge(e, hinge));
            Assert.Null(Conflicts.Latch(e, c.kind));
            var model = Build(e);
            AssertPrintable(model, $"{hinge} {c}");
            AssertApart(model, $"{hinge} {c}");
            Assert.Equal(hinge != HingeSide.None, model.Parts.Any(p => p.Opened is not null));
            if (c.kind != LidLatchKind.Snap) return;
            // Pulled straight up, the ridges meet.
            var (lower, lid) = (model.Parts.Single(p => p.Kind == PartKind.Base).Assembled, model.Parts.Single(p => p.Kind == PartKind.Lid).Assembled);
            Assert.True(Enumerable.Range(1, 12).Max(k => Probe.Interference(new Probe(lower), new Probe(EnclosureModelBuilder.Moved(lid, 0, 0, k * .25)))) > .1, $"{hinge}: nothing holds the lid.");
        });
    }

    static readonly PortSide[] Sides = Enum.GetValues<PortSide>();

    public static IEnumerable<object[]> Mountings => Enum.GetValues<Fixing>().SelectMany(f => f == Fixing.Wall ? Enum.GetValues<HookKind>().Select(h => new object[] { f, h }) : new[] { new object[] { f, HookKind.None } });

    [Theory, MemberData(nameof(Mountings))]
    public void Every_mounting_goes_with_every_lid_or_tells_why_not(Fixing fixing, HookKind kind)
    {
        var all = from hinge in Enum.GetValues<HingeSide>() from above in new[] { 8, 45.0 } from isScrewed in new[] { true, false } select (hinge, above, isScrewed);
        int works = 0;
        Parallel.ForEach(all, c =>
        {
            var hooks = new HookDesign { Kind = kind, Gap = kind is HookKind.Pegboard ? 6 : 18 };
            var e = With("Board of 70 × 50 mm") with { Ports = new[] { PortKinds.Cable.At(PortSide.Front, 30) }, Standoff = 5, Hinge = c.hinge, Above = c.above, IsLidScrewed = c.isScrewed, Fixing = fixing, Hooks = hooks };
            var model = Build(e);
            string? reason = fixing == Fixing.Wall ? Conflicts.Mounting(e, hooks) : Conflicts.Mounting(e, fixing);
            string name = $"{fixing} {kind} {c}";
            Assert.Equal(reason is not null, model.Enclosures[0].Notes.Any(n => reason is not null && n.EndsWith(reason)));
            AssertPrintable(model, name, mayHang: kind == HookKind.Fixed);
            AssertApart(model, name);
            if (reason is null) Interlocked.Increment(ref works);
        });
        Assert.True(works >= (kind is HookKind.PlateAbove or HookKind.Fixed ? 8 : 10), $"Only {works} cases have {fixing} {kind}.");
    }

    [Fact]
    public void A_hinged_lid_opens_before_a_wall()
    {
        foreach (var kind in new[] { HookKind.Keyholes, HookKind.Magnets, HookKind.PlateSides, HookKind.Pegboard, HookKind.Cleat })
        {
            var e = With("Board of 70 × 50 mm") with { Ports = Array.Empty<Port>(), Above = 50, Hinge = HingeSide.Back, Hooks = new() { Kind = kind, Gap = kind == HookKind.Pegboard ? 6 : 12 } };
            Assert.Null(Conflicts.Mounting(e, e.Hooks));
            var layout = new EnclosureLayout(ProjectLimits.Apply(new() { Enclosures = new[] { e } }).Enclosures[0]);
            double wall = layout.Depth / 2 + layout.Hooks!.Value.Shape.Face;
            var lid = Build(e).Parts.Single(p => p.Kind == PartKind.Lid).Assembled;
            double back = EnclosureModelBuilder.Transformed(lid, v => layout.Hinge!.Opened(v, HingeSide.Back, layout.Middle(HingeSide.Back, layout.Top), 90)).Vertices.Max(v => v.Y);
            Assert.True(back < wall, $"{kind}: the lid meets the wall, {back:0.#} of {wall:0.#}.");
        }
    }

    [Fact]
    public void The_rail_clip_slides_into_its_holder_and_reaches_around_the_rail()
    {
        foreach (string board in new[] { "Raspberry Pi 4 B", "Arduino Mega 2560" })
        {
            var e = With(board) with { Fixing = Fixing.DinRail };
            var model = Build(e);
            var (body, clip) = (model.Parts.Single(p => p.Kind == PartKind.Base).Assembled, model.Parts.Single(p => p.Kind == PartKind.Hook).Assembled);
            foreach (double down in new[] { 0, -3, -10, -18.0 })
                Assert.True(Probe.Interference(new Probe(body), new Probe(EnclosureModelBuilder.Moved(clip, 0, 0, down))) < .06, $"{board}: the clip does not slide in from {-down} mm below.");
            Assert.True(Probe.Interference(new Probe(body), new Probe(EnclosureModelBuilder.Moved(clip, 0, 0, 2))) > .1, $"{board}: the clip goes through its holder.");
            // The rail behind the clip: 35 mm high and 1 mm thick
            var at = clip.Vertices;
            Assert.True(at.Min(v => v.Z) < -3, "The leaf cannot be reached below the case.");
            Assert.True(at.Max(v => v.Z) - at.Min(v => v.Z) > 39);
        }
    }

    [Fact]
    public void Openings_that_do_not_fit_are_reported()
    {
        var e = With("Board of 70 × 50 mm") with { Ports = new[] { PortKinds.UsbC.At(PortSide.Front, 300, name: "Far"), PortKinds.Hdmi.At(PortSide.Front, 2, name: "Near"), PortKinds.Cable.At(PortSide.Back, 30), PortKinds.Cable.At(PortSide.Back, 33) } };
        var notes = Build(e).Enclosures[0].Notes;
        Assert.Contains(notes, n => n.StartsWith("Left out") && n.Contains("Far"));
        Assert.Contains(notes, n => n.StartsWith("Cut off") && n.Contains("Near"));
        Assert.Contains(notes, n => n.Contains("one opening"));
        AssertPrintable(Build(e), "odd openings");
    }

    public static IEnumerable<object[]> AllPatterns => Enum.GetValues<PatternKind>().Select(p => new object[] { p });

    [Theory, MemberData(nameof(AllPatterns))]
    public void Patterns_leave_room_for_everything_on_the_walls(PatternKind kind)
    {
        foreach (var faces in Enum.GetValues<PatternFaces>())
        {
            var e = With("Raspberry Pi 5") with { Pattern = new() { Kind = kind, Size = Patterns.IsLarge(kind) ? 16 : 5, Gap = 2, Depth = .8, Bottom = 4, Top = 3, Faces = faces }, Above = 26, Hinge = HingeSide.Left, Latch = new() { Kind = LidLatchKind.None }, Hooks = new() { Kind = HookKind.Keyholes }, IsFloorVented = true, IsLidVented = true };
            var model = Build(e);
            Assert.DoesNotContain(model.Enclosures[0].Notes, n => n.Contains("no room"));
            AssertPrintable(model, $"{kind} {faces}");
            AssertApart(model, $"{kind} {faces}");
        }
    }

    [Fact]
    public void Ports_on_every_side_and_fans_in_the_lid_can_be_printed()
    {
        foreach (double fan in ProjectLimits.Fans)
        {
            var e = With("Raspberry Pi 4 B") with { Above = 30, Fan = fan, IsLidVented = true, Ports = Sides.Select(s => PortKinds.Toggle.At(s, s == PortSide.Lid ? 8 : 28, up: s == PortSide.Lid ? 8 : 9)).ToArray() };
            var model = Build(e);
            Assert.Equal(fan >= 60, model.Enclosures[0].Notes.Any(n => n.Contains("too small")));
            AssertPrintable(model, $"fan {fan}");
        }
    }
}
