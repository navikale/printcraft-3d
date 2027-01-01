using PrintCraft3D.StackableBins.Features.Presets;

namespace PrintCraft3D.StackableBins.Tests;

public class PrintabilityTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());

    static StackModel Build(StackFrame frame, params BinDesign[] bins) => Builder.Build(ProjectLimits.Apply(new() { Frame = frame, Bins = bins }));

    static void AssertPrintable(StackModel model)
    {
        foreach (var part in model.Parts.DistinctBy(p => p.Name))
        {
            MeshCheck.AssertPrintable(part.Printed, part.Name);
            Assert.Equal(0, part.Printed.Vertices.Min(v => v.Z), 6);
        }
    }

    public static IEnumerable<object[]> Presets => BinPresets.All.Select(p => new object[] { p.Name });

    [Theory, MemberData(nameof(Presets))]
    public void Presets_are_printable_without_changes(string name)
    {
        var frame = new StackFrame();
        var model = Build(frame, BinPresets.All.Single(p => p.Name == name).Create(frame));
        AssertPrintable(model);
        Assert.Empty(model.Bins[0].Notes);
    }

    [Theory]
    [InlineData(40, 40, 0, .8, 0)]
    [InlineData(60, 200, 40, 2.4, 3)]
    [InlineData(300, 90, 3, 1.2, 0)]
    [InlineData(600, 600, 60, 4, 4)]
    public void Presets_are_printable_in_every_size(double width, double depth, double radius, double wall, double lip)
    {
        var frame = new StackFrame { Width = width, Depth = depth, CornerRadius = radius, Wall = wall, LipWidth = lip, LatchesPerSide = 2 };
        AssertPrintable(Build(frame, BinPresets.All.Select(p => p.Create(frame)).ToArray()));
    }

    public static IEnumerable<object[]> Shapes =>
        from shape in Enum.GetValues<OpeningShape>()
        from pattern in Enum.GetValues<HolePattern>()
        select new object[] { shape, pattern };

    [Theory, MemberData(nameof(Shapes))]
    public void Openings_and_holes_go_together_on_all_walls(OpeningShape shape, HolePattern pattern)
    {
        var bin = new BinDesign
        {
            Height = 75, HasPrintSupports = true, Ribs = new() { PerWall = 5 },
            Perforation = new() { Walls = Walls.All, Floor = true, Pattern = pattern, Size = 5, Web = 1.6 },
            Openings = FrameGeometry.EachWall.SelectMany(w => new[] { -28, 28 }.Select(u => new Opening { Wall = w, Shape = shape, Width = 32, Height = 18, Bottom = 30, Offset = u })).ToArray(),
            Label = new() { Style = LabelStyle.Insert, Text = "Bolts", Height = 10 }, Lid = new() { Style = LidStyle.Stackable, IsVented = true }
        };
        var model = Build(new(), bin);
        AssertPrintable(model);
        Assert.Equal(8, new BinLayout(new(model.Project.Frame), model.Project.Bins[0]).Openings.Count);
    }

    [Fact]
    public void Random_designs_are_printable()
    {
        Parallel.For(0, 120, seed =>
        {
            var r = new Random(seed);
            double Between(double a, double b) => a + r.NextDouble() * (b - a);
            T Any<T>() where T : struct, Enum => Enum.GetValues<T>()[r.Next(Enum.GetValues<T>().Length)];
            LidFinish Finish() => new() { Top = Any<LidTop>(), Text = r.Next(4) == 0 ? "Bolts" : "", HasHoles = r.Next(4) == 0, HoleSize = Between(1, 15), OpeningLength = r.Next(2) * Between(5, 200), OpeningWidth = Between(5, 200), Overhang = Between(-3, 6), Grip = Any<LidGrip>(), GripCount = r.Next(3, 90), GripDepth = Between(.2, 6), HasSeal = r.Next(2) == 0 };
            var frame = new StackFrame
            {
                Width = Between(40, 260), Depth = Between(40, 260), CornerRadius = Between(0, 40), Wall = Between(.8, 4), Floor = Between(.6, 6), FootHeight = Between(2, 12), Clearance = Between(.1, 1),
                LipWidth = Between(-1, 4), LipHeight = Between(1, 10), Latches = Any<LatchSides>(), LatchKind = Any<LatchKind>(), LatchesPerSide = r.Next(1, 4), LatchWidth = Between(8, 40), SideJoint = Any<SideJoint>(), SideLink = new() { Kind = Any<SideJointKind>(), IsFlat = r.Next(2) == 0, JointWall = Between(1, 6) }
            };
            var bin = new BinDesign
            {
                Height = Between(10, 160), Knob = new() { Kind = Any<DrawerKnob>(), Size = Between(8, 42), Width = Between(10, 200) }, ScoopRadius = Between(-20, 60), HasPrintSupports = r.Next(2) == 0,
                Openings = Enumerable.Range(0, r.Next(5)).Select(_ => new Opening { Wall = FrameGeometry.EachWall[r.Next(4)], Shape = Any<OpeningShape>(), Width = Between(5, 120), Height = Between(5, 60), Bottom = Between(0, 100), Offset = Between(-60, 60) }).ToArray(),
                Front = new() { IsUsed = seed % 2 == 0, Height = Between(0, 120), Reach = Between(0, 200), Extension = r.Next(2) * Between(0, 60) },
                Perforation = new() { Walls = (Walls)r.Next(16), Floor = r.Next(2) == 0, Pattern = Any<HolePattern>(), Size = Between(3, 14), Web = Between(.8, 5) },
                Label = new() { Style = Any<LabelStyle>(), Wall = FrameGeometry.EachWall[r.Next(4)], Text = "Screws", Width = Between(15, 100), Height = Between(6, 30), IsStraight = r.Next(3) == 0 },
                Partitions = Enumerable.Range(0, r.Next(4)).Select(_ => new Partition { Run = Any<Run>(), Position = Between(0, 260), Thickness = Between(.8, 4), Height = r.Next(2) * Between(5, 100) }).ToArray(),
                Slots = new() { Layout = Any<SlotLayout>(), Pitch = Between(8, 40), DividerThickness = Between(.8, 3), DividerHeight = r.Next(2) * Between(10, 100) },
                Ribs = new() { PerWall = r.Next(8), Width = Between(1.2, 6), Depth = Between(.6, 4) },
                Lid = new() { Finish = Finish(), HingedFinish = Finish(), Style = Any<LidStyle>(), Thickness = Between(.8, 5), IsVented = r.Next(2) == 0, CoversFront = r.Next(3) > 0, IsHinged = seed % 4 < 3, Hinge = (HingeSide)(seed % 5), Latch = new() { Kind = (LidLatchKind)(seed / 5 % 5), Count = 1 + seed % 2, Width = 14 + seed % 40 } }
            };
            try { AssertPrintable(Build(frame, bin)); }
            catch (Exception ex) { throw new Exception($"Seed {seed}: {ex.Message}", ex); }
        });
    }

    [Fact]
    public void Triangles_cover_polygons_with_holes_exactly()
    {
        var random = new Random(3);
        for (int round = 0; round < 60; round++)
        {
            var rings = new List<Outline> { new() { (0, 0), (100, 0), (100, 60), (70, 60), (70, 40), (40, 40), (40, 60), (0, 60) } };
            for (int x = 0; x < 9; x++)
                for (int y = 0; y < 3; y++)
                {
                    int corners = random.Next(3, 14);
                    double turn = random.Next(2) * random.NextDouble(), size = 1 + random.NextDouble() * 4;
                    rings.Add(Enumerable.Range(0, corners).Select(i => turn - 2 * Math.PI * i / corners).Select(a => (8 + x * 10 + size * Math.Cos(a), 7 + y * 11 + size * Math.Sin(a))).ToList());
                }
            var points = rings.SelectMany(r => r).ToList();
            var areas = HoledPolygons.Triangulate(rings).Select(t => Polygons.SignedArea(new[] { points[t.A], points[t.B], points[t.C] })).ToList();
            Assert.True(areas.All(a => a > -1e-7));
            Assert.Equal(rings.Sum(Polygons.SignedArea), areas.Sum(), 6);
        }
    }
}
