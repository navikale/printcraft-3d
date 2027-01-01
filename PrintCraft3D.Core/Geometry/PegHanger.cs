namespace PrintCraft3D.Geometry;

/// <summary>Boards with holes for pegs: hardboard with round holes every inch, large or small, that of IKEA with upright slots, tool walls of steel with square holes, or any other.</summary>
public enum PegBoard { Quarter, Small, Skadis, Square, Custom }

/// <summary>How pegs hold in a board: they swing in and curl up behind it, drop in and grip down behind it, click in straight, or bolts go through the holes.</summary>
public enum PegStyle { Swing, Drop, Snap, Bolts }

/// <summary>The holes of a pegboard.</summary>
/// <param name="Across">Distance between their middles from left to right.</param>
/// <param name="Up">The same from below to above, in one column.</param>
public readonly record struct PegHoles(double Width, double Height, double Across, double Up, bool IsRound)
{
    public static PegHoles Of(HookDesign d) => d.Board switch
    {
        PegBoard.Quarter => new(6.35, 6.35, 25.4, 25.4, true),
        PegBoard.Small => new(4.76, 4.76, 25.4, 25.4, true),
        PegBoard.Skadis => new(5, 15, 40, 40, false),
        PegBoard.Square => new(10, 10, 38, 38, false),
        _ => new(d.HoleWidth, d.IsHoleRound ? d.HoleWidth : d.HoleHeight, d.PitchAcross, d.PitchUp, d.IsHoleRound)
    };
    /// <summary>How thick a board usually is.</summary>
    public static double UsualThickness(PegBoard board) => board switch { PegBoard.Small => 3.2, PegBoard.Skadis => 5, PegBoard.Square => 1.5, _ => 6 };
}

/// <summary>
/// The pegs that go into a pegboard, and the plate they stand on. Places are given as distance into the board from its front, and height from the upper end of the plate.
/// Everything is one section that is printed lying, with the pegs at the side that is on the printer.
/// </summary>
/// <param name="Down">How far down the plate may reach. 0 for any length.</param>
/// <param name="Bolt">Height of the uppermost place for a bolt.</param>
public sealed record PegHanger(HookDesign Design, double Down, double Bolt)
{
    const double Soft = .5, Barb = .4;

    public PegHoles Holes { get; } = PegHoles.Of(Design);
    double Gap => Design.Gap;
    /// <summary>Size of a peg along the board. In a round hole its edges are cut, so that it fills more of it.</summary>
    public double Width => Holes.IsRound ? Math.Min(Holes.Width * .63, 7) : Math.Min(Holes.Width - .6, 7);
    /// <summary>How much is cut from the edges of a peg.</summary>
    double Cut => Holes.IsRound ? Width * .2 : Soft;
    /// <summary>Height of the hole where the peg is highest.</summary>
    public double Room => Holes.IsRound ? 2 * Math.Sqrt(Math.Pow(Holes.Height / 2, 2) - Math.Pow(Width / 2 - Cut, 2)) : Holes.Height;

    // ---- Pegs that curl up. They turn around a place above the hole.

    double Thick => Math.Min(.72 * Room, 6.5);
    double Turn => Gap / 2 + Thick / 2 + 3.5;
    double Inner => Math.Sqrt(Math.Pow(Turn - Thick / 2, 2) - Gap * Gap / 4);
    /// <summary>What they turn around on their way in, seen from the middle of the hole.</summary>
    public (double X, double Y) Pivot => (Gap / 2, (Turn + Thick / 2 + Inner) / 2);

    // ---- Pegs that click

    /// <summary>Thickness of the halves of a peg that bend. Longer ones may be thicker.</summary>
    double Leg => Math.Min(1.8, .035 * Math.Pow(Gap + .2, 2) / (1.5 * Barb));

    /// <summary>The diameter of bolts that go through the holes.</summary>
    public double BoltSize => new[] { 5.0, 4, 3, 2.5 }.FirstOrDefault(d => d <= Math.Min(Holes.Width, Holes.Height) - .3, 2.5);

    /// <summary>What is in the way of this kind of pegs, or null.</summary>
    public string? Obstacle => Design.Pegs switch
    {
        PegStyle.Drop when Room < 9 => "The holes are too small for pegs that drop in. They need holes that are 9 mm high.",
        PegStyle.Snap when Leg < 1.3 => "The board is too thin for pegs that click, which bend along its thickness. It needs 4.6 mm.",
        PegStyle.Swing when (Turn + Thick / 2 - Inner) > Room - .25 => "The board is too thick for its holes, so pegs cannot swing in. Pegs that click or bolts go with it.",
        _ => null
    };

    /// <summary>The style that suits a board best.</summary>
    public static PegStyle BestFor(PegBoard board) => board is PegBoard.Skadis or PegBoard.Square ? PegStyle.Drop : PegStyle.Swing;

    /// <summary>How far the middle of the upper holes is below the upper end.</summary>
    public double First => Design.Pegs switch { PegStyle.Bolts => Bolt, PegStyle.Swing => Pivot.Y - .4 * Gap - .2, _ => Room / 2 + 1.5 };
    double Margin => Design.Pegs == PegStyle.Bolts ? WallHook.HeadOf(BoltSize) / 2 + 2 : Math.Min(Room / 2, 6) + 1.5;
    double LengthOf(int rows) => First + (rows - 1) * Holes.Up + Margin;
    /// <summary>Rows of holes that are used.</summary>
    public int Rows { get { int rows = Design.Rows; while (rows > 1 && Down > 0 && LengthOf(rows) > Down) rows--; return rows; } }
    /// <summary>Length of the plate along the board.</summary>
    public double Length => Math.Max(LengthOf(Rows), 20);
    /// <summary>How far down the back would have to reach for all rows.</summary>
    public double Wanted => LengthOf(Design.Rows);
    public IEnumerable<double> Heights => Enumerable.Range(0, Rows).Select(i => -First - i * Holes.Up);

    /// <summary>The sections of all pegs at a depth along the board, from 0 at the printer to the whole width of a peg. All depths have the same number of points.</summary>
    /// <param name="inset">What is cut from the edges there.</param>
    public IEnumerable<Outline> Sections(double inset)
    {
        if (Design.Pegs == PegStyle.Bolts) yield break;
        int row = 0;
        foreach (double y in Heights)
        {
            Outline At(params (double X, double Y)[] points) => points.Select(q => (q.X, q.Y + y)).ToList();
            switch (Design.Pegs)
            {
                case PegStyle.Swing when row == 0: yield return Curl(y, inset); break;
                case PegStyle.Swing:
                {
                    double half = Math.Min(.72 * Room, 6.5) / 2 - inset, end = Math.Min(Gap - .3, 6) - inset, soft = Math.Min(1, end / 3);
                    yield return At((-1, -half), (end - soft, -half), (end, -half + soft), (end, half - soft), (end - soft, half), (-1, half));
                    break;
                }
                case PegStyle.Drop:
                {
                    double low = -Room / 2 + inset, neck = Math.Min((Room - .5) / 2, 6.5), high = -Room / 2 + neck - inset, tip = low - Math.Min(Room - .5 - neck, 8) + 2 * inset, from = Gap + .4 + inset, to = Gap + .4 + Math.Min(neck, 5) - inset;
                    yield return At((-1, low), (from, low), (from, tip), (to - 1, tip), (to, tip + 1), (to, high - 1), (to - 1, high), (-1, high));
                    break;
                }
                default:
                {
                    // Two halves with a gap between them
                    double half = (Math.Min(Room, 9) - .3) / 2, at = Gap + .2, inner = half - Leg;
                    var upper = new Outline { (-1, inner), (at + 4.5, inner), (at + 4.5, inner + .4), (at + 1.6, half + Barb - inset), (at + .5, half + Barb - inset), (at, half - inset), (-1, half - inset) };
                    yield return At(upper.ToArray());
                    yield return At(upper.Select(q => (q.X, -q.Y)).Reverse().ToArray());
                    break;
                }
            }
            row++;
        }
    }

    /// <summary>A peg that goes through the hole and turns up behind the board, as a part of a ring.</summary>
    Outline Curl(double y, double inset)
    {
        const int pieces = 14;
        double wide = Turn + Thick / 2 - inset, narrow = Turn - Thick / 2 + inset, end = 75 * Math.PI / 180 - inset / Turn;
        (double, double) On(double r, double a) => (Pivot.X + r * Math.Sin(a), y + Pivot.Y - r * Math.Cos(a));
        IEnumerable<(double, double)> Arc(double r, double to) { double from = -Math.Asin(Gap / 2 / r); return Enumerable.Range(0, pieces + 1).Select(k => On(r, from + (to - from) * k / pieces)); }
        var result = new Outline { (-1, y + Pivot.Y - Math.Sqrt(wide * wide - Gap * Gap / 4)) };
        // The tip is rounded a little, to find the hole.
        result.AddRange(Arc(wide, end - 1 / wide));
        result.AddRange(Arc(narrow, end - 1 / narrow).Reverse());
        result.Insert(pieces + 2, On(wide - 1, end));
        result.Insert(pieces + 3, On(narrow + 1, end));
        result.Add((-1, y + Pivot.Y - Math.Sqrt(narrow * narrow - Gap * Gap / 4)));
        return result;
    }

    /// <summary>Adds the pegs.</summary>
    /// <param name="place">Gets distance into the board, height and way along the board, which are right-handed axes.</param>
    /// <param name="from">The side that is on the printer.</param>
    public void AddTo(TriangleMesh mesh, Func<double, double, double, V3> place, double from)
    {
        var layers = new[] { (Sections(Cut).ToList(), 0.0), (Sections(0).ToList(), Cut), (Sections(0).ToList(), Width - Cut), (Sections(Cut).ToList(), Width) };
        for (int i = 0; i < layers[0].Item1.Count; i++) Solids.Stacked(mesh, layers.Select(l => (l.Item1[i], from + l.Item2)).ToList(), place);
    }
}
