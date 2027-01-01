using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.Brackets.Tests;

public class PegTests
{
    static HookDesign On(PegBoard board, PegStyle style, double? gap = null) => new() { Kind = HookKind.Pegboard, Board = board, Pegs = style, Gap = gap ?? PegHoles.UsualThickness(board), Count = 1 };
    static WallHook Hook(HookDesign design, double down = 100) => new(design, 3) { Room = new(80, 40, 0, 0, down) };

    public static IEnumerable<object[]> All => from board in Enum.GetValues<PegBoard>() from style in Enum.GetValues<PegStyle>() where On(board, style).Obstacle is null select new object[] { board, style };

    [Fact]
    public void Every_board_has_pegs_and_the_rest_is_told()
    {
        foreach (var board in Enum.GetValues<PegBoard>())
        {
            Assert.Null(On(board, PegHanger.BestFor(board)).Obstacle);
            Assert.Null(On(board, PegStyle.Swing).Obstacle);
            Assert.Null(On(board, PegStyle.Bolts).Obstacle);
        }
        Assert.Contains("too small", On(PegBoard.Quarter, PegStyle.Drop).Obstacle);
        Assert.Contains("too thin", On(PegBoard.Square, PegStyle.Snap).Obstacle);
        Assert.Null(On(PegBoard.Quarter, PegStyle.Snap).Obstacle);
        Assert.Contains("too thick", On(PegBoard.Small, PegStyle.Swing, 18).Obstacle);
    }

    /// <summary>What is in the board is in one of its holes, also at the edges of a round one.</summary>
    [Theory, MemberData(nameof(All))]
    public void Pegs_fit_into_the_holes(PegBoard board, PegStyle style)
    {
        var shape = Hook(On(board, style));
        var pegs = shape.Pegs;
        var holes = pegs.Holes;
        var mesh = new TriangleMesh();
        pegs.AddTo(mesh, (x, y, u) => new(x, y, u), 0);
        if (style == PegStyle.Bolts) { Assert.Empty(mesh.Vertices); Assert.True(pegs.BoltSize < Math.Min(holes.Width, holes.Height)); return; }
        // They hang together by the plate.
        Solids.Prism(mesh, new() { (0, 0), (-4, 0), (-4, -pegs.Length), (0, -pegs.Length) }, null, (x, y, u) => new(x, y, u), 0, 10);
        MeshCheck.AssertPrintable(mesh, $"{board} {style}");
        Assert.Contains(mesh.Vertices, v => v.X > shape.Design.Gap || style == PegStyle.Swing);
        var probe = new Probe(BracketModelBuilder.Transformed(mesh, v => new(v.Y, v.Z, v.X)));
        for (double y = -120; y < 5; y += .11)
            for (double u = .013; u < pegs.Width; u += .1)
            {
                double near = pegs.Heights.Min(h => Math.Abs(y - h)), side = u - pegs.Width / 2;
                bool isHole = holes.IsRound ? Math.Sqrt(near * near + side * side) < holes.Width / 2 : near < holes.Height / 2 && Math.Abs(side) < holes.Width / 2;
                if (!isHole) Assert.DoesNotContain(probe.Column(y, u), c => c.From < shape.Design.Gap - .01 && c.To > .01);
            }
    }

    /// <summary>Moves the section into a board, with a little play for the hand that does it.</summary>
    [Theory]
    [InlineData(PegBoard.Quarter, 6)]
    [InlineData(PegBoard.Quarter, 4.8)]
    [InlineData(PegBoard.Quarter, 3.2)]
    [InlineData(PegBoard.Small, 3.2)]
    [InlineData(PegBoard.Skadis, 5)]
    [InlineData(PegBoard.Square, 1.5)]
    [InlineData(PegBoard.Custom, 5)]
    public void Curled_pegs_swing_into_the_board(PegBoard board, double gap)
    {
        var pegs = Hook(On(board, PegStyle.Swing, gap)).Pegs;
        var pivot = (pegs.Pivot.X, Y: pegs.Pivot.Y - pegs.First);
        // With the plate at the front of the board
        var points = pegs.Sections(0).Append(new() { (0, 0), (-4, 0), (-4, -pegs.Length), (0, -pegs.Length) }).SelectMany(Dense).ToList();
        for (int degrees = 0; degrees <= 85; degrees += 5)
        {
            double cos = Math.Cos(degrees * Math.PI / 180), sin = Math.Sin(degrees * Math.PI / 180);
            var turned = points.Select(q => (X: q.X - pivot.X, Y: q.Y - pivot.Y)).Select(q => (X: pivot.X + q.X * cos + q.Y * sin, Y: pivot.Y - q.X * sin + q.Y * cos)).ToList();
            double Deep(double dx, double dy) => turned.Max(q =>
            {
                double x = q.X + dx, y = q.Y + dy, inside = Math.Min(x, gap - x);
                return inside <= 0 ? 0 : Math.Min(inside, pegs.Heights.Min(h => Math.Abs(y - h)) - pegs.Room / 2);
            });
            double least = (from dx in Enumerable.Range(-6, 10) from dy in Enumerable.Range(-8, 17) select Deep(dx * .25, dy * .1)).Min();
            Assert.True(least < .06, $"At {degrees}° the pegs are {least:0.##} mm in the board.");
        }
    }

    static IEnumerable<(double X, double Y)> Dense(Outline o)
    {
        for (int i = 0; i < o.Count; i++)
        {
            var (a, b) = (o[i], o[(i + 1) % o.Count]);
            int pieces = 1 + (int)(Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)) / .2);
            for (int k = 0; k < pieces; k++) yield return (a.X + (b.X - a.X) * k / pieces, a.Y + (b.Y - a.Y) * k / pieces);
        }
    }

    [Theory]
    [InlineData(PegBoard.Skadis)]
    [InlineData(PegBoard.Square)]
    public void Hooks_drop_in_and_grip_behind_the_board(PegBoard board)
    {
        var pegs = Hook(On(board, PegStyle.Drop)).Pegs;
        foreach (var (section, height) in pegs.Sections(0).Zip(pegs.Heights))
        {
            double low = section.Min(q => q.Y), high = section.Max(q => q.Y), neck = section.Where(q => q.X < 0).Min(q => q.Y);
            Assert.True(high - low < pegs.Room);
            Assert.True(neck - low > 4);
            Assert.InRange(neck, height - pegs.Room / 2 - .001, height - pegs.Room / 2 + .5);
        }
    }

    [Fact]
    public void Parts_with_pegs_print_without_supports_in_every_form()
    {
        var all = from board in Enum.GetValues<PegBoard>() from style in Enum.GetValues<PegStyle>() where On(board, style).Obstacle is null
                  from rows in new[] { 1, 2, 3 } from tilt in new[] { 0.0, 15, 45 } select On(board, style) with { Rows = rows, Tilt = tilt };
        Parallel.ForEach(all, design =>
        {
            var hook = Hook(design, 150);
            Assert.Null(hook.Lack(1));
            var mesh = BracketModelBuilder.OnPrintBed(hook.Loose(null, 0)!);
            string name = $"{design.Board} {design.Pegs} rows {design.Rows} tilt {design.Tilt}";
            MeshCheck.AssertPrintable(mesh, name);
            Assert.True(Overhang.Of(mesh) is not { } found, $"{name}: {Overhang.Of(mesh)}");
            if (design.Pegs != PegStyle.Bolts) Assert.Equal(hook.Reach, hook.Loose(null, 0)!.Vertices.Max(v => v.X), 6);
        });
    }

    [Fact]
    public void Low_backs_have_fewer_rows_and_say_so()
    {
        var hook = Hook(On(PegBoard.Skadis, PegStyle.Drop) with { Rows = 3 }, 60);
        Assert.Equal(2, hook.Pegs.Rows);
        Assert.Contains("only room for 2 rows", hook.Lack(1));
        Assert.True(hook.Pegs.Length <= 60);
    }

    [Fact]
    public void What_leans_stays_in_front_of_the_board()
    {
        // The back goes 100 mm down, far below the pegs.
        var hook = Hook(On(PegBoard.Quarter, PegStyle.Swing) with { Tilt = 20 });
        var mesh = hook.Loose(null, 0)!;
        double tan = Math.Tan(20 * Math.PI / 180);
        double foot = mesh.Vertices.Where(v => Math.Abs(v.Y + hook.Pegs.Length) < .001).Max(v => v.X);
        Assert.True(foot - (100 - hook.Pegs.Length) * tan >= 3.4);
    }
}
