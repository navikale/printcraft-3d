using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>Where the shelf of a label is.</summary>
/// <param name="Origin">The middle of the shelf at the inside of the wall.</param>
/// <param name="Along">Direction along the wall, with the inside of the bin at its left.</param>
/// <param name="Plate">Place of the text, as (along the wall, into the bin).</param>
/// <param name="Depth">How far the shelf reaches into the bin.</param>
/// <param name="Deck">Height of its upper side.</param>
public sealed record LabelShelf((double X, double Y) Origin, (double X, double Y) Along, Rect2 Plate, double Depth, double Deck)
{
    /// <summary>How far a curved wall reaches into the bin, at places along it. Null for a straight wall.</summary>
    public IReadOnlyList<(double Along, double Into)>? Curve { get; init; }
    /// <summary>The label follows the curve of the wall.</summary>
    public bool IsBent { get; init; }

    /// <summary>How far the wall itself reaches in.</summary>
    public double WallAt(double t)
    {
        if (Curve is not { } curve) return 0;
        int i = 1;
        while (i < curve.Count - 1 && curve[i].Along < t) i++;
        var (a, b) = (curve[i - 1], curve[i]);
        return a.Into + (b.Into - a.Into) * Math.Clamp((t - a.Along) / (b.Along - a.Along), 0, 1);
    }

    /// <summary>A place from the origin: along the wall, into the bin, and the height.</summary>
    public V3 At(double t, double n, double z) => Flat(t, IsBent ? n + WallAt(t) : n, z);
    V3 Flat(double t, double n, double z) => new(Origin.X + t * Along.X - n * Along.Y, Origin.Y + t * Along.Y + n * Along.X, z);
    /// <summary>True if the text is turned around, so it is read from the front or from the right.</summary>
    public bool IsTurned => Along.X < -.02 || Along.X < .02 && Along.Y < 0;
    /// <summary>The middle of the text.</summary>
    /// <summary>The opposite of <see cref="At"/> without its bend, turned so that the text is upright.</summary>
    public V3 Lying(V3 v)
    {
        double x = v.X - Origin.X, y = v.Y - Origin.Y, side = IsTurned ? -1 : 1;
        return new(side * (x * Along.X + y * Along.Y), side * (y * Along.X - x * Along.Y), v.Z);
    }
    /// <summary>The outline of a piece of the shelf from above.</summary>
    public Outline Outline(double from, double to, double near, double far)
    {
        int pieces = Curve is null ? 1 : 16;
        var ways = Enumerable.Range(0, pieces + 1).Select(k => from + (to - from) * k / pieces).ToList();
        return ways.Select(t => At(t, near, 0)).Concat(Enumerable.Reverse(ways).Select(t => At(t, far, 0))).Select(v => (v.X, v.Y)).ToList();
    }
    /// <summary>The middle of the text.</summary>
    public V3 Middle => At(0, Plate.Y + Plate.Height / 2, Deck);
}

/// <summary>Adds shelves for labels to bins. A slope of 45° carries them, so they print without support. Nothing stands above the rim.</summary>
public sealed class LabelShelves
{
    public const double LeastWidth = 12, LeastDepth = 6;
    const double Thickness = 1.6, TextHeight = .6, Play = .25, Slant = .9, Side = 1.6, Edge = 1.2, Free = 6, Keep = 1;

    readonly ITextOutlines text;
    public LabelShelves(ITextOutlines text) => this.text = text;

    static string TextOf(Bin b) => b.Label!.Text.Length > 0 ? b.Label.Text : b.Name;

    /// <summary>The widest free place at the chosen wall. Null without a label, or if there is no room for it.</summary>
    public static LabelShelf? Find(Bin b, OrganizerProject p)
    {
        if (b.Label is not { } label) return null;
        bool isInsert = label.Style == LabelStyle.Insert;
        var inside = Outlines.Clean(BinOutlines.InnerOutline(b, p));
        if (inside.Count < 3) return null;
        if (Polygons.SignedArea(inside) < 0) inside.Reverse();
        double height = b.IsComposite ? Math.Min(b.Height, b.Cells.Max(c => c.Height)) : b.Height, deck = height - TextHeight - (isInsert ? Thickness + .1 : 0);
        // An inside lip covers the first part of the shelf.
        double from = b.HasLip && b.Lip == LipContour.Inside && b.LipWalls.HasFlag(label.Wall) ? b.EffectiveLipWidth(p) + .5 : 1;
        double deep = Math.Min(label.Height, deck - Edge - p.Floor - 3 - from), beside = isInsert ? Play + Side : .5;
        var strips = PartitionSolids.Strips(b, p, b.WallThickness(p));

        for (; ; deep *= .85)
        {
            if (deep < LeastDepth) return Curved();
            LabelShelf? best = null;
            foreach (var (a, along, length) in Walls(inside, label.Wall))
            {
                double depth = from + deep + .3;
                foreach (var (low, high) in FreePlaces(a, along, length, depth))
                {
                    double width = Math.Min(label.Width, high - low - 2 * beside), half = width / 2 + beside, middle = (low + high) / 2;
                    if (width < LeastWidth || width <= (best?.Plate.Width ?? 0) + 1e-6) continue;
                    var shelf = new LabelShelf((a.X + middle * along.X, a.Y + middle * along.Y), along, new(-width / 2, from, width, deep), depth, deck);
                    // Some room for a hand has to stay open.
                    var area = new[] { (-half, .1), (half, .1), (half, depth + Free), (-half, depth + Free) }.Select(q => shelf.At(q.Item1, q.Item2, 0)).Select(v => (v.X, v.Y)).ToList();
                    if (Outlines.IsInside(area, inside, .02)) best = shelf;
                }
            }
            if (best is not null) return best;
        }

        // A curved wall has no straight piece that is long enough.
        LabelShelf? Curved()
        {
            var along = Direction(label.Wall);
            var curve = CurveOf(inside, along, out var lowest);
            if (curve.Count < 2) return null;
            double deepest = Math.Min(label.Height, deck - Edge - p.Floor - 3 - from), start = curve[0].Along, length = curve[^1].Along - start;
            var begin = (lowest.X + start * along.X, lowest.Y + start * along.Y);
            for (double width = Math.Min(label.Width, length - 2 * beside); width >= LeastWidth; width *= .92)
                for (double size = deepest; size >= LeastDepth; size *= .85)
                    foreach (var (low, high) in FreePlaces(begin, along, length, from + size + curve.Max(q => q.Into)).OrderByDescending(s => s.To - s.From))
                    {
                        double half = width / 2 + beside, middle = start + Math.Clamp(-start, low + half, Math.Max(low + half, high - half));
                        if (high - low < 2 * half) continue;
                        double into = curve.Where(q => Math.Abs(q.Along - middle) <= half).Select(q => q.Into).DefaultIfEmpty(0).Min();
                        var shelf = new LabelShelf((lowest.X + middle * along.X - into * along.Y, lowest.Y + middle * along.Y + into * along.X), along, new(-width / 2, from, width, size), from + size + .3, deck) { Curve = curve.ConvertAll(q => (q.Along - middle, q.Into - into)), IsBent = !label.IsStraight };
                        if (label.IsStraight)
                        {
                            // It begins where the wall reaches in the furthest.
                            double wall = Math.Max(shelf.WallAt(-half), shelf.WallAt(half));
                            shelf = shelf with { Plate = shelf.Plate with { Y = from + wall }, Depth = shelf.Depth + wall };
                            if (deck - Edge - shelf.Depth < p.Floor + 2) continue;
                        }
                        double nearest = label.IsStraight ? shelf.Plate.Y - from + .1 : .1;
                        if (Outlines.IsInside(shelf.Outline(-half, half, nearest, shelf.Depth + Free), inside, .05)) return shelf;
                    }
            return null;
        }

        // Partitions that are high enough to meet the shelf divide the wall.
        List<(double From, double To)> FreePlaces((double X, double Y) a, (double X, double Y) along, double length, double depth)
        {
            var places = new List<(double From, double To)> { (.2, length - .2) };
            foreach (var (area, top) in strips.Where(s => s.Top > deck - Edge - depth - .5))
            {
                var local = Outlines.Rectangle(area).ConvertAll(q => ((q.X - a.X) * along.X + (q.Y - a.Y) * along.Y, (q.Y - a.Y) * along.X - (q.X - a.X) * along.Y));
                foreach (var piece in Outlines.Clip(local, new(-Keep, -Keep, length + 2 * Keep, depth + 2 * Keep)))
                {
                    var bounds = Polygons.Bounds(piece);
                    places = places.SelectMany(s => new[] { (s.From, Math.Min(s.To, bounds.X - Keep)), (Math.Max(s.From, bounds.Right + Keep), s.To) }).Where(s => s.Item2 > s.Item1).ToList();
                }
            }
            return places;
        }
    }

    static (double X, double Y) Direction(LipWalls wall) => wall switch { LipWalls.Back => (-1, 0), LipWalls.Left => (0, -1), LipWalls.Right => (0, 1), _ => (1, 0) };

    /// <summary>The curved piece of the inside that belongs to a wall, up to where it is steeper than 45°: along the wall and into the bin, from its outermost place.</summary>
    static List<(double Along, double Into)> CurveOf(Outline inside, (double X, double Y) along, out (double X, double Y) lowest)
    {
        (double T, double N) Local((double X, double Y) q) => (q.X * along.X + q.Y * along.Y, q.Y * along.X - q.X * along.Y);
        var local = inside.ConvertAll(Local);
        int first = Enumerable.Range(0, local.Count).MinBy(i => local[i].N), count = local.Count;
        List<(double T, double N)> Walk(int step)
        {
            var result = new List<(double T, double N)>();
            for (int i = first, k = 0; k < count; k++, i = (i + step + count) % count)
            {
                var (a, b) = (local[i], local[(i + step + count) % count]);
                double way = (b.T - a.T) * step;
                if (way <= 1e-9 || Math.Abs(b.N - a.N) > way * 1.001) break;
                result.Add(b);
            }
            return result;
        }
        var start = local[first];
        var all = Enumerable.Reverse(Walk(-1)).Append(start).Concat(Walk(1)).ToList();
        // A flat place at the bottom begins at one of its ends.
        var flat = all.Where(q => q.N < start.N + 1e-6).ToList();
        double middle = (flat[0].T + flat[^1].T) / 2;
        lowest = (middle * along.X - start.N * along.Y, middle * along.Y + start.N * along.X);
        return all.ConvertAll(q => (q.T - middle, q.N - start.N));
    }

    /// <summary>The straight pieces of the inside that belong to a wall, with their beginning and direction.</summary>
    static IEnumerable<((double X, double Y) From, (double X, double Y) Along, double Length)> Walls(Outline inside, LipWalls wall)
    {
        var (dx, dy) = Direction(wall);
        for (int i = 0; i < inside.Count; i++)
        {
            var (a, b) = (inside[i], inside[(i + 1) % inside.Count]);
            double length = Outlines.Length(a, b);
            if (length < LeastWidth || (b.X - a.X) * dx + (b.Y - a.Y) * dy < length * .8) continue;
            yield return (a, ((b.X - a.X) / length, (b.Y - a.Y) / length), length);
        }
    }

    /// <summary>Adds the shelf, with the guides for a plate or the raised letters.</summary>
    public void AddTo(TriangleMesh mesh, Bin b, OrganizerProject p, bool withLetters = true)
    {
        if (Find(b, p) is not { } s) return;
        bool isInsert = b.Label!.Style == LabelStyle.Insert;
        double sink = Math.Min(.5, b.WallThickness(p) / 2), half = s.Plate.Width / 2 + (isInsert ? Play + Side : .5), low = s.Deck - Edge;
        int pieces = PiecesOf(s, 2 * half);
        // A straight shelf reaches back to the curved wall.
        double Back(double t) => s.IsBent ? -sink : s.WallAt(t) - sink;
        Solids.Sweep(mesh, new() { (0, 0), (1, 0), (1, 1), (0, 1) }, (far, up, t) => far > 0 ? s.At(t, s.Depth, up > 0 ? s.Deck : low) : s.At(t, Back(t), up > 0 ? s.Deck : low - s.Depth + Back(t)), -half, half, pieces);
        if (!isInsert)
        {
            if (withLetters && !b.Label.HasLooseLetters) AddLetters(mesh, b, s);
            return;
        }
        // Slanted guides hold the plate down. It slides in from the middle of the bin.
        double inner = s.Plate.Width / 2 + Play;
        foreach (int side in new[] { -1, 1 })
            Solids.Prism(mesh, new Outline { (s.Deck - .3, half), (s.Deck - .3, inner), (s.Deck, inner), (s.Deck + Thickness, inner - Slant), (s.Deck + Thickness, half) }.ConvertAll(q => (q.X, side * q.Y)), null, (z, t, n) => s.At(t, n, z), Math.Max(Back(-half), Back(half)), s.Depth);
        // The plate stops here.
        Solids.Sweep(mesh, new() { (0, s.Deck - .3), (1, s.Deck - .3), (1, s.Deck + Thickness), (0, s.Deck + Thickness) }, (far, z, t) => s.At(t, far > 0 ? s.Plate.Y - .1 : Back(t), z), -half + .1, half - .1, pieces);
    }

    static int PiecesOf(LabelShelf s, double width) => s.Curve is null ? 1 : Math.Max(1, (int)Math.Ceiling(width / LabelHolder.Piece));

    /// <summary>Raised letters on the shelf, in their place. Null for other labels.</summary>
    public TriangleMesh? Letters(Bin b, OrganizerProject p)
    {
        if (b.Label is not { Style: LabelStyle.RaisedText } || Find(b, p) is not { } shelf) return null;
        var mesh = new TriangleMesh();
        AddLetters(mesh, b, shelf);
        return mesh;
    }

    void AddLetters(TriangleMesh mesh, Bin b, LabelShelf s) => AddLetters(mesh, b, new(s.Plate.X, s.Plate.Y + .6, s.Plate.Width, s.Plate.Height - 1.2), s.IsTurned, s.At, s.Deck, b.Label!.HasLooseLetters ? 0 : .2, s.IsBent);

    void AddLetters(TriangleMesh mesh, Bin b, Rect2 area, bool isTurned, Func<double, double, double, V3> place, double from, double into = .2, bool isBent = false)
    {
        double x = 2 * area.X + area.Width, y = 2 * area.Y + area.Height;
        foreach (var (outline, holes) in Lettering.Grouped(Lettering.Fitted(text.Outline(TextOf(b)), area), isBent ? LabelHolder.Piece : double.MaxValue))
            Solids.Prism(mesh, outline, holes, isTurned ? (u, v, z) => place(x - u, y - v, z) : place, from - into, from + TextHeight);
    }

    /// <summary>A part of a curved label as it is printed: lying, with its lower left corner at the origin.</summary>
    static TriangleMesh OnBed(LabelShelf shelf, TriangleMesh placed)
    {
        var result = new TriangleMesh();
        var lying = placed.Vertices.Select(shelf.Lying).ToList();
        var (x, y, z) = (lying.Min(v => v.X), lying.Min(v => v.Y), lying.Min(v => v.Z));
        result.Vertices.AddRange(lying.Select(v => new V3(v.X - x, v.Y - y, v.Z - z)));
        result.Faces.AddRange(placed.Faces);
        result.SolidStarts.AddRange(placed.SolidStarts);
        return result;
    }

    /// <summary>What is printed beside the bin: the plate of an insert, or loose letters. In its place, and lying as it is printed.</summary>
    /// <param name="textStart">First vertex of the lettering, in both meshes.</param>
    public (TriangleMesh Inserted, TriangleMesh Printed)? Plate(Bin b, OrganizerProject p, out int textStart)
    {
        textStart = 0;
        if (b.Label is { Style: LabelStyle.RaisedText, HasLooseLetters: true } && Letters(b, p) is { Faces.Count: > 0 } placed)
        {
            var shelf = Find(b, p)!;
            if (shelf.IsBent) return (placed, OnBed(shelf, placed));
            var printed = new TriangleMesh();
            AddLetters(printed, b, new(0, .6, shelf.Plate.Width, shelf.Plate.Height - 1.2), false, (x, y, z) => new(x, y, z), 0, 0);
            var (left, front) = (printed.Vertices.Min(v => v.X), printed.Vertices.Min(v => v.Y));
            for (int i = 0; i < printed.Vertices.Count; i++) printed.Vertices[i] = printed.Vertices[i] with { X = printed.Vertices[i].X - left, Y = printed.Vertices[i].Y - front };
            return (placed, printed);
        }
        if (b.Label is not { Style: LabelStyle.Insert } || Find(b, p) is not { } s) return null;
        var (area, start) = (s.Plate, 0);
        TriangleMesh Built(bool isTurned, Func<double, double, double, V3> place)
        {
            var mesh = new TriangleMesh();
            double bottom = area.Width / 2, top = bottom - Slant;
            // Its sides are slanted.
            if (s.IsBent) Solids.Sweep(mesh, Outlines.Rectangle(new(area.Y, 0, area.Height, Thickness)), (n, z, t) => place(t * (bottom - Slant * z / Thickness), n, z), -1, 1, PiecesOf(s, area.Width));
            else Solids.Prism(mesh, new() { (0, -bottom), (0, bottom), (Thickness, top), (Thickness, -top) }, null, (z, t, n) => place(t, n, z), area.Y, area.Bottom);
            start = mesh.Vertices.Count;
            AddLetters(mesh, b, new(-top + 1, area.Y + 1, 2 * top - 2, area.Height - 2), isTurned, place, Thickness, isBent: s.IsBent);
            return mesh;
        }
        if (s.IsBent)
        {
            var inserted = Built(s.IsTurned, (t, n, z) => s.At(t, n, s.Deck + z));
            textStart = start;
            return (inserted, OnBed(s, inserted));
        }
        var result = (Built(s.IsTurned, (t, n, z) => s.At(t, n, s.Deck + z)), Built(false, (t, n, z) => new(t + area.Width / 2, n - area.Y, z)));
        textStart = start;
        return result;
    }
}
