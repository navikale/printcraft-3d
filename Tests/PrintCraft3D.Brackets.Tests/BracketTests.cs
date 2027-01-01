using PrintCraft3D.Brackets.Features.Presets;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.Brackets.Tests;

public class BracketTests
{
    static readonly BracketModelBuilder Builder = new();
    static BracketModel Build(params Bracket[] brackets) => Builder.Build(ProjectLimits.Apply(new() { Brackets = brackets }));

    static void AssertPrintable(BracketModel model, string name, bool mayHang = false)
    {
        foreach (var part in model.Parts.DistinctBy(p => p.Printed))
        {
            MeshCheck.AssertPrintable(part.Printed, $"{name}: {part.Name}");
            Assert.Equal(0, part.Printed.Vertices.Min(v => v.Z), 6);
            if (!mayHang) Assert.True(Overhang.Of(part.Printed) is not { } found, $"{name}: {part.Name} has {Overhang.Of(part.Printed)}");
        }
    }

    static Probe Turned(TriangleMesh mesh, Func<V3, V3> way) => new(BracketModelBuilder.Transformed(mesh, way));

    static void AssertApart(BracketModel model, string name)
    {
        foreach (var group in model.Parts.Where(p => p.Copy == 0).GroupBy(p => p.Owner))
        {
            var all = group.Select(p => (p.Name, Above: new Probe(p.Assembled), Front: Turned(p.Assembled, v => new(v.X, v.Z, -v.Y)))).ToList();
            for (int i = 0; i < all.Count; i++)
                for (int k = 0; k < i; k++)
                {
                    double deep = Math.Min(Probe.Interference(all[i].Above, all[k].Above, samples: 8000), Probe.Interference(all[i].Front, all[k].Front, samples: 8000));
                    Assert.True(deep < .06, $"{name}: {all[i].Name} is {deep:0.##} in {all[k].Name}.");
                }
        }
    }

    public static IEnumerable<object[]> Sets => BracketSets.All.Select(s => new object[] { s.Name });

    [Theory, MemberData(nameof(Sets))]
    public void Ready_made_brackets_are_within_the_limits_printable_and_apart(string name)
    {
        var project = new BracketProject { Brackets = new[] { BracketSets.All.Single(s => s.Name == name).Create() } };
        Assert.Equal(BracketJson.Serialize(project), BracketJson.Serialize(ProjectLimits.Apply(project)));
        var model = Builder.Build(project);
        foreach (var note in model.Brackets[0].Notes) Assert.DoesNotContain(new[] { "There is no", "There are no", "only room", "Too large", "another place", "too narrow", "do not go", "to make room" }, w => note.Contains(w));
        AssertPrintable(model, name);
        AssertApart(model, name);
    }

    static readonly HookKind[] Common = Enum.GetValues<HookKind>();

    public static IEnumerable<object[]> Kinds => Enum.GetValues<HolderKind>().Select(k => new object[] { k });

    static Bracket Small(HolderKind kind) => new() { Kind = kind, Width = 40, Height = 45, Reach = 30, Rib = RibKind.None, BoardWidth = 30, BoardHeight = 25, Diameter = 12, Gap = 20, Count = kind is HolderKind.Clip or HolderKind.Ring or HolderKind.MagnetBar ? 2 : 1 };

    [Theory, MemberData(nameof(Kinds))]
    public void Every_holder_goes_with_every_mounting_or_tells_why_not(HolderKind kind)
    {
        var all = from isUpright in new[] { true, false } from fixing in Enum.GetValues<Fixing>() from hook in fixing == Fixing.Wall ? Common : new[] { HookKind.None } select (isUpright, fixing, hook);
        Parallel.ForEach(all, c =>
        {
            var b = Small(kind) with { IsUpright = c.isUpright, Fixing = c.fixing, Hooks = new() { Kind = c.hook, Count = 1 } };
            string name = $"{kind} {c}";
            var model = Build(b);
            var layout = new BracketLayout(model.Project.Brackets[0]);
            bool isMissing = model.Brackets[0].Notes.Any(n => n.StartsWith("There is no") || n.StartsWith("There are no"));
            Assert.Equal(BracketLayout.Missing(b) is not null, isMissing);
            Assert.Equal(!isMissing && b.HasPlate ? c.fixing : Fixing.Screws, layout.Fixing);
            Assert.DoesNotContain(model.Brackets[0].Notes, n => n.Contains("only room"));
            // Fixed hooks need supports if the holder is printed standing, which their guide says.
            AssertPrintable(model, name, c.hook == HookKind.Fixed && layout.Way == Way.Standing);
            AssertApart(model, name);
        });
    }

    [Fact]
    public void Pegs_of_every_kind_go_with_holders_that_stand_and_that_lie()
    {
        var all = from kind in new[] { HolderKind.Hook, HolderKind.Clip, HolderKind.Cradle, HolderKind.Board } from isUpright in new[] { true, false } from board in Enum.GetValues<PegBoard>() from pegs in Enum.GetValues<PegStyle>() from tilt in new[] { 0.0, 20 } select (kind, isUpright, board, pegs, tilt);
        Parallel.ForEach(all, c =>
        {
            var b = Small(c.kind) with { Height = 70, IsUpright = c.isUpright, Fixing = Fixing.Wall, Hooks = new() { Kind = HookKind.Pegboard, Board = c.board, Pegs = c.pegs, Gap = PegHoles.UsualThickness(c.board), Tilt = c.tilt, Count = 1 } };
            var model = Build(b);
            Assert.Equal(BracketLayout.Missing(b) is not null, model.Brackets[0].Notes.Any(n => n.StartsWith("There are no")));
            AssertPrintable(model, c.ToString());
            AssertApart(model, c.ToString());
        });
    }

    [Fact]
    public void Nearly_every_mounting_can_be_had_for_every_holder()
    {
        // In one direction or the other, so nobody is left without a choice.
        foreach (var kind in Enum.GetValues<HolderKind>().Where(k => (Small(k) with { }).HasPlate))
        {
            int count = 0;
            foreach (var hook in Common) if (new[] { true, false }.Any(up => BracketLayout.Missing(Small(kind) with { IsUpright = up, Fixing = Fixing.Wall, Hooks = new() { Kind = hook } }) is null)) count++;
            foreach (var fixing in Enum.GetValues<Fixing>()) if (new[] { true, false }.Any(up => BracketLayout.Missing(Small(kind) with { IsUpright = up, Fixing = fixing }) is null)) count++;
            Assert.True(count >= (kind == HolderKind.Offset ? 6 : 10), $"{kind}: {count}");
        }
    }

    [Fact]
    public void Angles_can_be_built_with_every_leg_rib_and_angle()
    {
        var all = from angle in new[] { 45.0, 75, 90, 120, 135 } from rib in Enum.GetValues<RibKind>() from leg in Enum.GetValues<LegUse>() from top in new[] { false, true } select (angle, rib, leg, top);
        Parallel.ForEach(all, c =>
        {
            var model = Build(new Bracket { Angle = c.angle, Rib = c.rib, Leg = c.leg, IsLegOnTop = c.top, Width = 60, Height = 60, Reach = 60, Motor = MotorSize.Nema17 });
            // Large round openings that are printed upright have a flat arc at the top, which bridges.
            AssertPrintable(model, c.ToString(), c.angle != 90 && c.leg != LegUse.Screws);
            Assert.Equal(BracketLayout.RibObstacle(new() { Angle = c.angle, Leg = c.leg }, c.rib) is not null, model.Brackets[0].Notes.Any(n => n.StartsWith("The ribs are")));
        });
    }

    [Fact]
    public void Screw_holes_are_open_and_reachable()
    {
        foreach (var kind in Enum.GetValues<HolderKind>().Where(k => (Small(k) with { }).HasPlate))
            foreach (bool isUpright in new[] { true, false })
                foreach (var place in Enum.GetValues<ScrewPlace>())
                    foreach (int count in new[] { 1, 2, 3, 6 })
                    {
                        var layout = new BracketLayout(ProjectLimits.Apply(new() { Brackets = new[] { Small(kind) with { IsUpright = isUpright, ScrewsAt = place, Screws = count } } }).Brackets[0]);
                        Assert.Equal(count, layout.Holes.Count);
                        var seen = Turned(new HolderMesher(layout).Body(), v => new(v.X, v.Z, -v.Y));
                        double head = BracketLayout.HeadOf(layout.Bracket) / 2;
                        foreach (var (x, z) in layout.Holes)
                        {
                            Assert.True(seen.Column(x + .013, z + .017).Count == 0, $"{kind} {isUpright} {place} {count}: a hole is filled.");
                            // A screwdriver and the head have a free way from the front.
                            foreach (var (dx, dz) in new (double, double)[] { (head - .3, 0), (.3 - head, 0), (0, head - .3), (0, .3 - head) })
                                Assert.True(seen.Column(x + dx + .001, z + dz + .001).All(q => q.To <= layout.Plate + .01), $"{kind} {isUpright} {place} {count}: something is in front of a screw.");
                        }
                    }
    }

    [Fact]
    public void Clips_clamps_and_sockets_leave_room_for_what_they_hold()
    {
        foreach (double d in new[] { 4.0, 12, 25, 60 })
        {
            foreach (var kind in new[] { HolderKind.Clip, HolderKind.Clamp, HolderKind.Ring })
            {
                var model = Build(new Bracket { Kind = kind, Diameter = d, Length = 20, HasFloor = false });
                var layout = new BracketLayout(model.Project.Brackets[0]);
                var pipe = new TriangleMesh();
                double play = kind == HolderKind.Ring ? .3 : 0, middle = model.Parts[0].Assembled.Vertices.Average(v => 0) + (model.Parts[0].Assembled.Vertices.Min(v => v.X) + model.Parts[0].Assembled.Vertices.Max(v => v.X)) / 2;
                Solids.Upright(pipe, Shapes.Circle(middle, -layout.Plate - 3 - d / 2 - play, d / 2 - .1), null, -5, 60);
                foreach (var part in model.Parts) Assert.True(Probe.Interference(new(part.Assembled), new(pipe), samples: 8000) < .05, $"{kind} {d}: {part.Name}");
            }
        }
    }

    [Fact]
    public void A_cleat_hook_lies_on_the_strip()
    {
        var strip = Build(new Bracket { Kind = HolderKind.CleatStrip, Gap = 12, Height = 40, Width = 60, Screws = 1 }).Parts[0].Assembled;
        var model = Build(new Bracket { Kind = HolderKind.Hook, Width = 40, Height = 70, Fixing = Fixing.Wall, Hooks = new() { Kind = HookKind.Cleat, Gap = 12, Count = 1 } });
        var hook = model.Parts.Single().Assembled;
        // The cleat is in one piece with it. The back of both is on the wall.
        double wall = hook.Vertices.Max(v => v.Y), top = strip.Vertices.Max(v => v.Z), least = double.MaxValue;
        var held = Turned(hook, v => new(v.X, v.Y - wall, v.Z));
        var carried = new Probe(strip);
        double x = (hook.Vertices.Min(v => v.X) + hook.Vertices.Max(v => v.X)) / 2, on = (strip.Vertices.Min(v => v.X) + strip.Vertices.Max(v => v.X)) / 2;
        var gaps = new List<double>();
        for (double y = -11; y < -2; y += .5) gaps.Add(held.Column(x + .01, y)[0].From - carried.Column(on + 20.01, y)[^1].To);
        least = gaps.Min();
        Assert.True(gaps.Max() - least < .05, "The slopes are not parallel.");
        Assert.True(top > 0);
    }

    [Fact]
    public void Pegs_are_a_whole_number_of_holes_apart()
    {
        foreach (double width in new[] { 40.0, 60, 90, 133 })
            foreach (int count in new[] { 1, 2, 3, 4 })
            {
                var places = new WallHook(new() { Kind = HookKind.Pegboard, Count = count }, 4) { Room = new(width, width / 2, 0, 0, 80) }.Places(width);
                for (int i = 1; i < places.Length; i++) Assert.Equal(0, Math.IEEERemainder(places[i] - places[0], 25.4), 6);
                Assert.True(places.Length >= Math.Min(count, width >= 60 ? 2 : 1));
            }
    }

    [Fact]
    public void Copies_are_printed_and_bought_for()
    {
        var model = Build(new Bracket { Copies = 4 });
        Assert.Equal(4, model.Parts.Count);
        Assert.Equal("16 countersunk screws of 4 mm", model.Hardware.Single());
    }
}

/// <summary>Finds material that nothing below carries.</summary>
static class Overhang
{
    /// <summary>What hangs further than a printer can bridge, or null.</summary>
    public static string? Of(TriangleMesh mesh)
    {
        double wide = mesh.Vertices.Max(v => v.X), deep = mesh.Vertices.Max(v => v.Y), high = mesh.Vertices.Max(v => v.Z), step = Math.Max(.6, Math.Max(wide, Math.Max(deep, high)) / 170);
        int nx = (int)(wide / step) + 1, ny = (int)(deep / step) + 1, nz = (int)(high / step) + 1;
        var probe = new Probe(mesh);
        var solid = new bool[nx, ny, nz];
        for (int x = 0; x < nx; x++)
            for (int y = 0; y < ny; y++)
                foreach (var (from, to) in probe.Column((x + .5) * step + 1.3e-4, (y + .5) * step + .7e-4))
                    for (int z = Math.Max(0, (int)Math.Ceiling(from / step - .5)); z < nz && (z + .5) * step < to; z++) solid[x, y, z] = true;
        bool At(int x, int y, int z) => x >= 0 && y >= 0 && x < nx && y < ny && solid[x, y, z];
        const double bridge = 22, edge = 2.5;
        int most = (int)(bridge / step);
        // Below that is the first layer, which the printer presses on.
        for (int z = (int)(1 / step) + 1; z < nz; z++)
        {
            // Slopes of 45°, and one cell more for what the grid rounds
            bool Carried(int x, int y) { for (int dx = -2; dx <= 2; dx++) for (int dy = -2; dy <= 2; dy++) if (At(x + dx, y + dy, z - 1)) return true; return false; }
            for (int x = 0; x < nx; x++)
                for (int y = 0; y < ny; y++)
                {
                    if (!solid[x, y, z] || Carried(x, y)) continue;
                    // A bridge has something to rest on at both ends.
                    bool Ends(int dx, int dy)
                    {
                        int length = 0, near = (int)(edge / step);
                        // The next piece of an arc
                        foreach (int way in new[] { -1, 1 }) for (int k = 1; k <= near && At(x + way * k * dx, y + way * k * dy, z); k++) if (Carried(x + way * k * dx, y + way * k * dy)) return true;
                        foreach (int way in new[] { -1, 1 })
                        {
                            int k = 1;
                            while (At(x + way * k * dx, y + way * k * dy, z) && !Carried(x + way * k * dx, y + way * k * dy)) k++;
                            if (!At(x + way * k * dx, y + way * k * dy, z)) return false;
                            length += k;
                        }
                        return length <= most;
                    }
                    if (!Ends(1, 0) && !Ends(0, 1)) return $"nothing below ({(x + .5) * step:0.#}, {(y + .5) * step:0.#}, {(z + .5) * step:0.#}) of {wide:0} × {deep:0} × {high:0}";
                }
        }
        return null;
    }
}
