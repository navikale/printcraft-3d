using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Geometry;

/// <summary>Letters in their place on the front of a wall, as (way around from the middle, height).</summary>
/// <param name="IsFlat">The letters stand in one plane instead of following the wall.</param>
/// <param name="Spot">Where the holder of a separate plate is, or the flat pad that carries the letters.</param>
public sealed record WallLabel(List<Outline> Outlines, Rect2 Bounds, bool IsFlat, PlateSpot? Spot = null)
{
    /// <summary>The letters are on a flat pad.</summary>
    public bool IsPad => Spot is not null && Outlines.Count > 0;
    public bool IsNear(double along, double z, double margin) =>
        along > Bounds.X - margin && along < Bounds.Right + margin && z > Bounds.Y - margin && z < Bounds.Bottom + margin;
}

/// <summary>Letters that are cut into a wall. Their sides are a little sloped, so a grid of points shows them without steps.</summary>
sealed class Engraving
{
    const double Slope = .35, Row = 2;

    readonly double depth;
    readonly List<((double X, double Y) A, (double X, double Y) B)>[] rows;

    public Engraving(IReadOnlyList<Outline> outlines, double depth)
    {
        this.depth = depth;
        Bounds = Polygons.Bounds(outlines.SelectMany(o => o).ToList());
        rows = Enumerable.Range(0, (int)(Bounds.Height / Row) + 1).Select(_ => new List<((double, double), (double, double))>()).ToArray();
        foreach (var o in outlines)
            for (int i = 0; i < o.Count; i++)
            {
                var (a, b) = (o[i], o[(i + 1) % o.Count]);
                for (int r = RowOf(Math.Min(a.Y, b.Y) - Slope); r <= RowOf(Math.Max(a.Y, b.Y) + Slope); r++) rows[r].Add((a, b));
            }
    }

    public Rect2 Bounds { get; }
    int RowOf(double z) => Math.Clamp((int)Math.Floor((z - Bounds.Y) / Row), 0, rows.Length - 1);

    /// <summary>The surface at a place: that of the wall, or the smooth floor of a letter.</summary>
    /// <param name="surface">Radius of the wall with its pattern.</param>
    /// <param name="lowest">Radius of the wall where its pattern is deepest.</param>
    public double Cut(double along, double z, double surface, double lowest) => At(along, z) is > 0 and var share ? surface + (Math.Min(surface, lowest - depth) - surface) * share : surface;

    /// <summary>How much a place belongs to a letter, from 0 to 1.</summary>
    double At(double along, double z)
    {
        if (along < Bounds.X - Slope || along > Bounds.Right + Slope || z < Bounds.Y - Slope || z > Bounds.Bottom + Slope) return 0;
        bool isInside = false;
        double nearest = Slope;
        foreach (var (a, b) in rows[RowOf(z)])
        {
            if (a.Y > z != b.Y > z && along < a.X + (z - a.Y) / (b.Y - a.Y) * (b.X - a.X)) isInside = !isInside;
            nearest = Math.Min(nearest, Outlines.DistanceToSegment((along, z), a, b));
        }
        return Math.Clamp(.5 + (isInside ? nearest : -nearest) / Slope, 0, 1);
    }
}

public sealed partial class PartMesher
{
    const double FinestStep = .35;

    /// <summary>True if the font has letters for the label.</summary>
    public bool HasLetters(CanisterDesign design) => text.Outline(design.LabelText).Any(o => o.Count >= 3);

    /// <summary>The place of the label of a canister. Null without a label.</summary>
    /// <param name="low">The lowest place for ordinary letters.</param>
    /// <param name="high">The highest place for ordinary letters.</param>
    /// <param name="top">Upper edge of the front, up to which block letters reach.</param>
    WallLabel? PlaceLabel(CanisterDesign design, Body body, double low, double high, double top)
    {
        if (!design.HasLabel) return null;
        if (design.LabelStyle == LabelStyle.Insert) return PlaceHolder(design, body, low, high, top);
        bool isBlock = design.LabelStyle == LabelStyle.Block;
        double flat = f.Shape switch { BodyShape.Polygon => (f.Size - 2 * f.CornerRadius) * Math.Tan(Math.PI / f.Sides), BodyShape.Rectangle => f.Length - 2 * f.CornerRadius, _ => Math.Min(f.Size * 1.05, body.Length * .45) };
        double width = Math.Max(8, isBlock && f.Shape == BodyShape.Rectangle ? f.Length : flat - 2);
        if (isBlock) (low, high) = (0, top);
        if (high - low < 2) return null;
        var area = isBlock ? new Rect2(-width / 2, low, width, high - low)
            : design.IsLabelUpright ? new Rect2(-Math.Min(width, design.LabelHeight) / 2, low, Math.Min(width, design.LabelHeight), high - low) : new Rect2(-width / 2, low, width, Math.Min(design.LabelHeight, high - low));
        var letters = text.Outline(design.Label, isHeavy: isBlock);
        if (design.IsLabelUpright && !isBlock) letters = letters.Select(o => o.ConvertAll(q => (-q.Y, q.X))).ToList();
        var placed = Lettering.Fitted(letters, area, isStretched: isBlock);
        if (placed.Count == 0) return null;
        var bounds = Polygons.Bounds(placed.SelectMany(o => o).ToList());
        if (!isBlock)
        {
            double free = (width - bounds.Width) / 2, across = Math.Clamp(design.LabelAcross, -Math.Max(0, free), Math.Max(0, free));
            double y = Math.Clamp((low + high - bounds.Height) / 2 + design.LabelUp, low, Math.Max(low, high - bounds.Height)), up = y - bounds.Y;
            placed = placed.Select(o => Outlines.Translate(o, across, up)).ToList();
            bounds = new(bounds.X + across, y, bounds.Width, bounds.Height);
            if (design.IsLabelStraight && PlacePad(design, body, placed, bounds, low, high) is { } pad) return pad;
        }
        return new(placed, bounds, isBlock);
    }

    /// <summary>Adds the label of a canister, which is the last of its solids.</summary>
    /// <param name="lean">Makes everything added so far lean. Holders and pads stand upright.</param>
    (int TextStart, LabelPlate? Plate) AddLabel(TriangleMesh mesh, Body body, CanisterDesign design, WallLabel? label, Action? lean = null)
    {
        int textStart = mesh.Vertices.Count;
        bool isEngraved = design.LabelStyle == LabelStyle.Engraved, isLoose = label is not null && design.LettersAreLoose && (label.IsPad || CanBeLoose(design));
        if (label?.Spot is not { } spot)
        {
            if (label is not null && !isEngraved && !isLoose) AddLetters(mesh, body, label, design.LabelDepth);
            lean?.Invoke();
            return (textStart, isLoose ? LooseLetters(body, design, label!) : null);
        }
        lean?.Invoke();
        AddBacking(mesh, spot);
        textStart = mesh.Vertices.Count;
        if (!label.IsPad)
        {
            LabelHolder.AddTo(mesh, spot.Plate, spot.At, spot.IsBent);
            return (mesh.Vertices.Count, LabelPlate(design, spot));
        }
        if (isLoose)
        {
            var (printed, placed) = Lettering.Loose(label.Outlines, design.LabelDepth, spot.At);
            return (textStart, new(new(placed, placed.Vertices.Count), printed, label.Bounds.Height + 8));
        }
        if (!isEngraved)
        {
            foreach (var (outline, holes) in Lettering.Grouped(label.Outlines)) Solids.Prism(mesh, outline, holes, spot.At, -.2, design.LabelDepth);
            return (textStart, null);
        }
        // Letters are openings in a layer on the pad, whose lower edge is sloped.
        var (pad, depth) = (spot.Around, design.LabelDepth);
        Solids.Prism(mesh, new() { (pad.Y, -.3), (pad.Y, 0), (pad.Y + depth, depth), (pad.Y + depth, -.3) }, null, (z, h, u) => spot.At(u, z, h), pad.X, pad.Right);
        foreach (var (outline, holes) in Lettering.Grouped(label.Outlines.Prepend(Outlines.Rectangle(new(pad.X, pad.Y + depth, pad.Width, pad.Height - depth))).ToList())) Solids.Prism(mesh, outline, holes, spot.At, -.3, depth);
        return (mesh.Vertices.Count, null);
    }

    /// <summary>Block letters are only flat on their back if the front is.</summary>
    static bool CanBeLoose(CanisterDesign d) => d.LettersAreLoose && (d.LabelStyle != LabelStyle.Block || d is { Form: BodyForm.Straight, Lean: 0 });

    /// <summary>The letters as a part of their own.</summary>
    static LabelPlate LooseLetters(Body body, CanisterDesign design, WallLabel label)
    {
        var (printed, placed) = Lettering.Loose(label.Outlines, design.LabelDepth, OnWall(body, label), Longest(label));
        return new(new(Leaned(placed, design), placed.Vertices.Count), printed, label.Bounds.Height + 8);
    }

    static double Longest(WallLabel label) => label.IsFlat ? 4 : 1.2;

    /// <summary>Adds letters that stand out from a wall.</summary>
    void AddLetters(TriangleMesh mesh, Body body, WallLabel label, double height)
    {
        double within = Math.Min(1, f.Wall / 2);
        var place = OnWall(body, label);
        foreach (var (outline, holes) in Lettering.Grouped(label.Outlines, Longest(label))) Solids.Prism(mesh, outline, holes, place, -within, height);
    }

    static Func<double, double, double, V3> OnWall(Body body, WallLabel label) => (u, z, h) =>
            {
                if (label.IsFlat) return new(u, -body.Radius(Body.Front, z) - h, z);
                // Square to the wall, so letters keep their width
                (double X, double Y) On(double way)
                {
                    double angle = body.AngleAt(way), r = body.Radius(angle, z);
                    return (r * Math.Cos(angle), r * Math.Sin(angle));
                }
                var (at, a, b) = (On(u), On(u - .1), On(u + .1));
                double x = b.X - a.X, y = b.Y - a.Y, length = Math.Sqrt(x * x + y * y);
                return new(at.X + h * y / length, at.Y - h * x / length, z);
            };

    /// <summary>Angles for the points of a ring, close to each other where letters are cut in.</summary>
    static double[] Finer(Body body, int points, Rect2 letters)
    {
        double from = letters.X - 1, to = letters.Right + 1, length = body.Length;
        var ways = Enumerable.Range(0, points).Select(i => length * i / points).Where(w => (w < from || w > to) && (w - length < from || w - length > to)).ToList();
        int steps = (int)Math.Ceiling((to - from) / FinestStep);
        ways.AddRange(Enumerable.Range(0, steps + 1).Select(i => from + (to - from) * i / steps).Select(w => w < 0 ? w + length : w));
        ways.Sort();
        return ways.Where((w, i) => i == 0 || w - ways[i - 1] > 1e-3).Where(w => w < length - 1e-3).Select(body.AngleAt).ToArray();
    }

    static void AddFiner(SortedSet<double> heights, Rect2 letters, double from, double to)
    {
        for (double z = Math.Max(from, letters.Y - .5); z < Math.Min(to, letters.Bottom + .5); z += FinestStep) heights.Add(z);
    }
}
