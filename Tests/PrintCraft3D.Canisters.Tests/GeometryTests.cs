namespace PrintCraft3D.Canisters.Tests;

/// <summary>Letters are plain blocks; an "o" has a hole.</summary>
sealed class BlockText : ITextOutlines
{
    public IReadOnlyList<Outline> Outline(string text) => text.Where(c => c != ' ').SelectMany((c, i) => c == 'o'
        ? new[] { Outlines.Rectangle(new(i * 8, 0, 6, 10)), Outlines.Rectangle(new(i * 8 + 2, 2, 2, 6)) }
        : new[] { Outlines.Rectangle(new(i * 8, 0, 6, 10)) }).ToList();
}

static class Check
{
    public static readonly CanisterModelBuilder Builder = new(new BlockText());
    public static CanisterModel Build(CanisterProject project) => Builder.Build(ProjectLimits.Apply(project));

    /// <summary>Every solid must be closed and face outwards.</summary>
    public static void AssertClosed(TriangleMesh mesh, string name)
    {
        var starts = mesh.SolidStarts.Prepend(0).Append(mesh.Vertices.Count).ToList();
        var key = mesh.Vertices.Select(v => ((long)Math.Round(v.X * 1e5), (long)Math.Round(v.Y * 1e5), (long)Math.Round(v.Z * 1e5))).ToList();
        int solid = 0;
        var edges = new Dictionary<((long, long, long), (long, long, long)), int>();
        double volume = 0;
        foreach (var f in mesh.Faces.OrderBy(f => f.A).Append((-1, 0, 0)))
        {
            while (f.Item1 < 0 && solid < starts.Count - 1 || f.Item1 >= starts[Math.Min(solid + 1, starts.Count - 1)])
            {
                Assert.True(edges.Values.All(v => v == 0), $"{name}: solid {solid} has {edges.Values.Count(v => v != 0)} open edges.");
                Assert.True(volume > 0, $"{name}: solid {solid} has volume {volume / 6}.");
                (edges, volume, solid) = (new(), 0, solid + 1);
            }
            if (f.Item1 < 0) break;
            var (a, b, c) = (mesh.Vertices[f.Item1], mesh.Vertices[f.Item2], mesh.Vertices[f.Item3]);
            var n = V3.Cross(b, c);
            volume += a.X * n.X + a.Y * n.Y + a.Z * n.Z;
            Edge(f.Item1, f.Item2);
            Edge(f.Item2, f.Item3);
            Edge(f.Item3, f.Item1);
        }
        void Edge(int p, int q)
        {
            var (a, b) = (key[p], key[q]);
            if (a == b) return;
            edges[(a, b)] = edges.GetValueOrDefault((a, b)) + 1;
            edges[(b, a)] = edges.GetValueOrDefault((b, a)) - 1;
        }
    }

    /// <summary>The largest height that two parts share, at places all over them and most around the neck.</summary>
    public static double Shared(TriangleMesh a, TriangleMesh b, Func<double, double> neck)
    {
        var (first, second) = (new Column(a), new Column(b));
        var random = new Random(5);
        double middle = a.Vertices.Average(v => v.X), worst = 0;
        for (int i = 0; i < 30000; i++)
        {
            double angle = random.NextDouble() * 2 * Math.PI, near = neck(angle), r = i % 3 == 0 ? random.NextDouble() * near * 1.3 : near - 5 + random.NextDouble() * 9;
            double x = middle + r * Math.Cos(angle), y = r * Math.Sin(angle);
            foreach (var p in first.At(x, y)) foreach (var q in second.At(x, y)) worst = Math.Max(worst, Math.Min(p.To, q.To) - Math.Max(p.From, q.From));
        }
        return worst;
    }

    sealed class Column
    {
        const double Cell = 1.5;
        readonly TriangleMesh mesh;
        readonly Dictionary<(int, int), List<(int A, int B, int C)>> cells = new();
        public Column(TriangleMesh mesh)
        {
            this.mesh = mesh;
            foreach (var f in mesh.Faces)
            {
                var v = new[] { mesh.Vertices[f.A], mesh.Vertices[f.B], mesh.Vertices[f.C] };
                for (int x = Of(v.Min(q => q.X)); x <= Of(v.Max(q => q.X)); x++)
                    for (int y = Of(v.Min(q => q.Y)); y <= Of(v.Max(q => q.Y)); y++)
                        (cells.TryGetValue((x, y), out var list) ? list : cells[(x, y)] = new()).Add(f);
            }
        }
        static int Of(double x) => (int)Math.Floor(x / Cell);
        public List<(double From, double To)> At(double x, double y)
        {
            var crossings = new List<(double Z, int Entering)>();
            if (cells.TryGetValue((Of(x), Of(y)), out var faces))
                foreach (var (ia, ib, ic) in faces)
                {
                    var (a, b, c) = (mesh.Vertices[ia], mesh.Vertices[ib], mesh.Vertices[ic]);
                    double area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                    if (Math.Abs(area) < 1e-10) continue;
                    double u = ((b.X - x) * (c.Y - y) - (b.Y - y) * (c.X - x)) / area, v = ((c.X - x) * (a.Y - y) - (c.Y - y) * (a.X - x)) / area;
                    if (u >= 0 && v >= 0 && u + v <= 1) crossings.Add((u * a.Z + v * b.Z + (1 - u - v) * c.Z, area < 0 ? 1 : -1));
                }
            var result = new List<(double, double)>();
            int depth = 0;
            double start = 0;
            foreach (var (z, entering) in crossings.OrderBy(q => q.Z).ThenByDescending(q => q.Entering))
            {
                if (depth == 0) start = z;
                depth += entering;
                if (depth == 0) result.Add((start, z));
            }
            return result;
        }
    }
}

public class GeometryTests
{
    public static IEnumerable<object[]> Joints => Enum.GetValues<JointKind>().Select(k => new object[] { k });

    static CanisterFrame Limited(CanisterFrame f) => ProjectLimits.Apply(new() { Frame = f }).Frame;
    static Joint JointOf(CanisterFrame f) => new(Limited(f), Body.SmallestRadius(Limited(f)));

    /// <summary>The largest overlap of a neck and a socket that is turned and lifted.</summary>
    static double Overlap(Joint joint, double neckHeight, double turned, double lifted)
    {
        double worst = double.MinValue;
        for (double z = Math.Max(0, lifted); z <= neckHeight; z += .1)
            for (int i = 0; i < 720; i++)
            {
                double a = i * Math.PI / 360;
                worst = Math.Max(worst, joint.Neck(a, z) - joint.Socket(a - turned, z - lifted));
            }
        return worst;
    }

    [Theory]
    [InlineData(4, 2)]
    [InlineData(3.4, 1)]
    [InlineData(8, 4)]
    public void Threads_screw_off_but_do_not_pull_off(double pitch, int starts)
    {
        var frame = new CanisterFrame { Pitch = pitch, Starts = starts };
        var joint = JointOf(frame);
        for (double turn = 0; turn < 2 * Math.PI; turn += .3) Assert.True(Overlap(joint, 10, turn, joint.Lead * turn / (2 * Math.PI)) < -.1);
        Assert.True(Overlap(joint, 10, 0, pitch / 2) > .5);
    }

    [Theory]
    [InlineData(80, 2, 60)]
    [InlineData(80, 3, 40)]
    [InlineData(80, 4, 400)]
    [InlineData(80, 6, 0)]
    [InlineData(35, 2, 400)]
    [InlineData(35, 3, 0)]
    [InlineData(35, 6, 0)]
    [InlineData(200, 6, 400)]
    public void Twist_locks_hold_until_they_are_turned(double size, int lugs, int turn)
    {
        var frame = Limited(new() { Size = size, Joint = JointKind.TwistLock, Lugs = lugs, Turn = turn });
        var joint = JointOf(frame);
        double open = frame.Turn * Math.PI / 180;
        Assert.True(Overlap(joint, 10, 0, 0) < -.05);
        Assert.True(Overlap(joint, 10, 0, 2.5) > .5, "The closed lock lets go.");
        for (double z = 0; z < 12; z += .5) Assert.True(Overlap(joint, 10, open, z) < -.05, $"The open lock holds at {z}.");
        // On the way there is only the small ridge that keeps it closed.
        double most = Enumerable.Range(1, 40).Max(i => Overlap(joint, 10, open * i / 41, 0));
        Assert.InRange(most, .01, .4);
    }

    [Fact]
    public void Snap_joints_click_and_slip_joints_slide()
    {
        var (snap, slip) = (JointOf(new() { Joint = JointKind.Snap }), JointOf(new() { Joint = JointKind.Slip }));
        Assert.True(Overlap(snap, 10, 0, 0) < -.1);
        Assert.InRange(Enumerable.Range(1, 40).Max(i => Overlap(snap, 10, 0, i * .25)), .1, .5);
        for (double z = 0; z < 10; z += .5) Assert.True(Overlap(slip, 10, 0, z) < -.1);
    }

    [Theory]
    [MemberData(nameof(Joints))]
    public void Parts_go_together(JointKind kind)
    {
        foreach (var (shape, isSeparate, hasRing, isShaped, width) in new[]
        {
            (BodyShape.Round, true, true, false, 0), (BodyShape.Polygon, false, false, false, 0), (BodyShape.Oval, true, false, false, 0), (BodyShape.Round, true, false, false, 40), (BodyShape.Rectangle, false, false, false, 50),
            (BodyShape.Rectangle, true, true, true, 0), (BodyShape.Rectangle, true, false, true, 50), (BodyShape.Polygon, true, false, true, 0), (BodyShape.Oval, false, false, true, 0)
        })
        {
            var canister = new CanisterDesign { Height = 50, Compartments = 4, Label = "Coo", Twist = shape == BodyShape.Polygon ? 60 : 0 };
            var model = Check.Build(new()
            {
                Frame = new() { Joint = kind, Shape = shape, HasSeparateFloor = isSeparate, HasBaseRing = hasRing, HasShapedNeck = isShaped, NeckWidth = width }, Canisters = new[] { canister, canister with { Form = BodyForm.Waisted } }, Lid = new() { HasSeal = hasRing }
            });
            foreach (var part in model.Parts) Check.AssertClosed(part.Printed, part.Name);
            var joint = new Joint(model.Project.Frame, Body.SmallestRadius(model.Project.Frame));
            if (width > 0) Assert.Equal(width, 2 * joint.Outer, 6);
            var pairs = from a in Enumerable.Range(0, model.Parts.Count) from b in Enumerable.Range(a + 1, model.Parts.Count - a - 1) select (a, b);
            Parallel.ForEach(pairs, p =>
            {
                double shared = Check.Shared(model.Parts[p.a].Assembled, model.Parts[p.b].Assembled, a => joint.At(a, joint.Outer));
                Assert.True(shared < .02, $"{kind} {shape} {isShaped} {width}: {model.Parts[p.a].Name} and {model.Parts[p.b].Name} share {shared:0.###} mm.");
            });
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Every_pattern_is_printable_on_every_shape(BodyShape shape)
    {
        Parallel.ForEach(Enum.GetValues<PatternKind>(), kind =>
        {
            var model = Check.Build(new()
            {
                Frame = new() { Shape = shape, IsStack = false },
                Canisters = new[] { false, true }.Select(raised => new CanisterDesign { Height = 40, Pattern = new() { Kind = kind, IsRaised = raised, Size = 5, Depth = 1 }, Label = raised ? "Tea" : "" }).ToArray()
            });
            foreach (var part in model.Parts) Check.AssertClosed(part.Printed, $"{shape} {kind} {part.Name}");
        });
    }
    public static IEnumerable<object[]> Shapes => Enum.GetValues<BodyShape>().Select(k => new object[] { k });

    [Fact]
    public void Every_lid_is_printable()
    {
        var lids = from grip in Enum.GetValues<LidGrip>() from top in Enum.GetValues<LidTop>() select new LidDesign { Grip = grip, Top = top };
        lids = lids.Concat(new LidDesign[] { new() { Text = "Coo" }, new() { HasHoles = true }, new() { HasHoles = true, Text = "Salt", HasSeal = true }, new() { Overhang = 0, GripDepth = 6, Thickness = 1.2 } });
        lids = lids.Concat(from shape in Enum.GetValues<LidShape>() from holes in new[] { false, true } select new LidDesign { Shape = shape, Sides = 5, HasHoles = holes });
        Parallel.ForEach(lids, lid =>
        {
            var part = Check.Build(new() { Canisters = new[] { new CanisterDesign { Height = 30, Pattern = new() { Kind = PatternKind.None } } }, Lid = lid }).Parts.Single(p => p.Kind == PartKind.Lid);
            Check.AssertClosed(part.Printed, $"{lid.Grip} {lid.Top}");
            Assert.True(part.Printed.Vertices.Count > 1000);
        });
    }

    [Theory]
    [InlineData(BodyShape.Round)]
    [InlineData(BodyShape.Rectangle)]
    public void Holes_go_through_the_wall_and_leave_the_label_free(BodyShape shape)
    {
        foreach (var kind in new[] { PatternKind.CircleHoles, PatternKind.HexHoles })
        {
            CanisterModel Of(PatternKind pattern, string label) => Check.Build(new()
            {
                Frame = new() { Shape = shape, IsStack = false }, Lid = new() { IsUsed = false }, Canisters = new[] { new CanisterDesign { Height = 80, Label = label, Pattern = new() { Kind = pattern, Size = 6 } } }
            });
            static int HolesOf(CanisterModel m) => new PartMesher(m.Project.Frame, new BlockText()).Canister(new(m.Project.Frame, m.Project.Canisters[0], false, 0)).Holes;
            // Euler's formula counts the holes, as a closed canister is a ball.
            static int Holes(CanisterModel m) => 1 - (m.Parts[0].Assembled.Vertices.Count - m.Parts[0].Assembled.Faces.Count / 2) / 2;
            var (closed, open, labeled) = (Of(PatternKind.None, ""), Of(kind, ""), Of(kind, "Tea"));
            Assert.Equal(0, Holes(closed));
            Assert.InRange(Holes(open), 100, 500);
            Assert.InRange(open.Canisters[0].Material, closed.Canisters[0].Material * .5, closed.Canisters[0].Material * .9);
            Assert.InRange(HolesOf(labeled), 50, HolesOf(open) - 5);
            Assert.Empty(open.Canisters[0].Notes);
        }
    }

    [Fact]
    public void Rectangles_have_the_size_that_is_set()
    {
        foreach (var (size, length) in new[] { (60.0, 120.0), (120.0, 60.0) })
        {
            var parts = Check.Build(new() { Frame = new() { Shape = BodyShape.Rectangle, Size = size, Length = length, Joint = JointKind.Snap, HasShapedNeck = true }, Canisters = new[] { new CanisterDesign { Pattern = new() { Kind = PatternKind.None } } }, Lid = new() { Overhang = 0, Grip = LidGrip.Smooth } }).Parts;
            Assert.Equal(new[] { PartKind.Canister, PartKind.Lid }, parts.Select(p => p.Kind));
            Assert.All(parts, p => Assert.True(Math.Abs(p.Size.X - length) < .1 && Math.Abs(p.Size.Y - size) < .1, $"{p.Name}: {p.Size}"));
        }
    }

    [Fact]
    public void Leather_repeats_around_and_has_creases()
    {
        var heights = new List<double>();
        for (double x = 0; x < 1; x += .013)
            for (double y = 0; y < 2; y += .017)
            {
                double at = Patterns.Wall(PatternKind.Leather, x, y);
                Assert.InRange(at, 0, 1);
                Assert.Equal(at, Patterns.Wall(PatternKind.Leather, x + 1, y), 6);
                heights.Add(at);
            }
        Assert.InRange(heights.Count(h => h < .3) / (double)heights.Count, .03, .35);
        Assert.True(heights.Count(h => h > .75) > heights.Count / 3);
    }

    [Fact]
    public void Random_designs_are_printable()
    {
        Parallel.For(0, 160, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, seed =>
        {
            var r = new Random(seed);
            double Between(double a, double b) => a + r.NextDouble() * (b - a);
            T Any<T>() where T : struct, Enum => Enum.GetValues<T>()[r.Next(Enum.GetValues<T>().Length)];
            DividerGrid AnyGrid() => new() { Columns = r.Next(0, 5), Rows = r.Next(0, 5), Thickness = Between(0, 6), Drop = Between(0, 60), IsSeparate = r.Next(2) == 0 };
            var project = ProjectLimits.Apply(new()
            {
                Frame = new()
                {
                    IsStack = r.Next(3) > 0, IsOpen = seed % 3 == 0, Shape = Any<BodyShape>(), Size = Between(30, 140), Length = Between(30, 250), Sides = r.Next(2, 14), CornerRadius = Between(0, 40), Flutes = r.Next(2, 40), FluteDepth = Between(0, 9),
                    Wall = Between(.5, 6), Floor = Between(.5, 6), IsStraightInside = r.Next(2) == 0, Joint = Any<JointKind>(), NeckHeight = Between(3, 25), Pitch = Between(1, 12), Starts = r.Next(0, 7), Depth = Between(.3, 4),
                    Lugs = r.Next(1, 8), Turn = r.Next(0, 200), Clearance = Between(0, 1), HasSeparateFloor = r.Next(3) > 0, HasBaseRing = r.Next(2) == 0, BaseRingHeight = Between(1, 12), NeckWidth = r.Next(2) * Between(5, 140), HasShapedNeck = r.Next(3) > 0
                },
                Canisters = Enumerable.Range(0, 2).Select(_ => new CanisterDesign
                {
                    Height = Between(5, 90), Form = Any<BodyForm>(), FormAmount = Between(0, 30), Twist = r.Next(2) * r.Next(-400, 400), Label = r.Next(2) == 0 ? "" : "Room", LabelHeight = Between(3, 40), Compartments = r.Next(0, 8),
                    LabelStyle = Any<LabelStyle>(), IsLabelStraight = r.Next(2) == 0, HasLooseLetters = r.Next(2) == 0, LabelDepth = Between(0, 12), IsLabelUpright = r.Next(2) == 0, LabelAcross = Between(-60, 60), LabelUp = Between(-60, 60), CoreWidth = r.Next(2) * Between(5, 60),
                    FrontHeight = r.Next(2) * Between(5, 90), RimLevel = r.Next(2) * Between(0, 40), Lean = r.Next(2) * Between(0, 90), TabLength = r.Next(2) * Between(0, 90), ScrewHoles = r.Next(2) * r.Next(0, 6), ScrewDiameter = Between(2, 7), TabThickness = Between(0, 9), LabelWidth = Between(5, 150),
                    Feet = new() { Count = seed % 2 == 0 ? r.Next(0, 10) : 0, Width = Between(5, 60), Height = Between(2, 40), Inset = Between(0, 30), Taper = Between(0, 20), Mount = Any<FootMount>() },
                    Dividers = AnyGrid(), Inner = new() { Side = Any<InnerSide>(), Width = Between(10, 200), IsLevel = r.Next(2) == 0, HasLid = r.Next(2) == 0, Dividers = AnyGrid() }, RimLid = new() { IsUsed = seed % 3 > 0, Hinge = (HingeSide)(seed % 5), Latch = new() { Kind = (LidLatchKind)(seed / 5 % 5), Count = 1 + seed % 2, Width = 14 + seed % 40 }, Thickness = 1 + seed % 7 },
                    Pattern = new() { Kind = Any<PatternKind>(), Gap = Between(0, 6), Size = Between(2.5, 20), Depth = Between(0, 4), IsRaised = r.Next(2) == 0, Bottom = Between(0, 20), Top = Between(0, 20) }
                }).ToArray(),
                Lid = new() { IsUsed = r.Next(5) > 0, Shape = Any<LidShape>(), Sides = r.Next(2, 14), Thickness = Between(.5, 6), Overhang = Between(0, 6), Grip = Any<LidGrip>(), GripCount = r.Next(2, 60), GripDepth = Between(0, 6), Top = Any<LidTop>(), Text = r.Next(3) == 0 ? "Coo" : "", HasHoles = r.Next(3) == 0, HoleSize = Between(1, 16), OpeningLength = r.Next(3) == 0 ? Between(0, 300) : 0, OpeningWidth = Between(0, 200), HasSeal = r.Next(2) == 0 }
            });
            try
            {
                var model = Check.Builder.Build(project);
                foreach (var part in model.Parts) Check.AssertClosed(part.Printed, part.Name);
                Assert.All(model.Canisters, c => Assert.True(c.Capacity > 0 && c.Opening > 5));
                if (project.Frame.IsOpen)
                {
                    foreach (var design in project.Canisters)
                    {
                        var open = new OpenLayout(project.Frame, design);
                        for (double a = 0; a < 6.3; a += .1)
                            foreach (double z in new[] { open.FloorTop, open.LowestRim, design.Height }) Assert.True(open.Inside(a, z) > 3 && open.Inside(a, z) < open.Body.Inset(a, z, project.Frame.Wall * .99));
                    }
                    return;
                }
                // The wall must be left everywhere, at the height of the pattern too.
                double phase = 0;
                for (int i = 0; i < 2; i++)
                {
                    var layout = new CanisterLayout(project.Frame, project.Canisters[i], project.Frame.IsStack && i > 0, phase);
                    for (double z = layout.FloorTop; z < layout.Design.Height; z += 1)
                        for (double a = 0; a < 6.3; a += .1) Assert.True(layout.Inside(a, z) > 3 && layout.Inside(a, z) < layout.Body.Inset(a, z, project.Frame.Wall * .99));
                    if (project.Frame.IsStack) phase = layout.Body.EndPhase;
                }
            }
            catch (Exception ex) { throw new Exception($"Seed {seed}: {ex.Message}", ex); }
        });
    }
}
