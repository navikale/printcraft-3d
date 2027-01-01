namespace PrintCraft3D.Geometry;

/// <summary>The top of a flat lid, with letters or a pattern cut into it, or with holes or an opening through it.</summary>
public sealed class LidPlate
{
    const double Depth = .6, Overlap = .3, Margin = 1.5, Frame = 4;
    const int MostCells = 1200;
    readonly LidFinish finish;
    readonly Outline area;
    readonly Rect2 bounds;
    readonly List<Outline> letters = new();
    readonly Outline? opening;

    /// <param name="area">The part of the top that is free, which must be convex.</param>
    /// <param name="vents">Holes to have if the finish has neither text nor an opening nor holes of its own.</param>
    public LidPlate(LidFinish finish, Outline area, ITextOutlines text, IReadOnlyList<Outline>? vents = null)
    {
        this.finish = finish;
        this.area = Turned(Outlines.Clean(area));
        bounds = Polygons.Bounds(this.area);
        if (finish.Text.Length > 0) letters = Lettering.Fitted(text.Outline(finish.Text), new(bounds.X + bounds.Width * .1, bounds.Y + bounds.Height * .3, bounds.Width * .8, bounds.Height * .4));
        if (letters.Count > 0) return;
        if (finish.OpeningLength > 0) opening = Opening();
        Through = opening is not null ? new[] { opening } : finish.HasHoles ? Holes() : vents ?? Array.Empty<Outline>();
    }

    /// <summary>What goes all the way through, also through what is below the plate.</summary>
    public IReadOnlyList<Outline> Through { get; } = Array.Empty<Outline>();

    (double X, double Y) Middle => (bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
    static Outline Turned(Outline o) => Polygons.SignedArea(o) > 0 ? o : Enumerable.Reverse(o).ToList();

    /// <param name="outline">Outline of the plate, which reaches beyond the free part.</param>
    /// <param name="place">Must keep the orientation: its three arguments are right-handed axes, of which the third goes up.</param>
    public void AddTo(TriangleMesh mesh, Outline outline, Func<double, double, double, V3> place, double from, double to)
    {
        double depth = Math.Min(Depth, (to - from) / 2);
        var layer = Layer(outline);
        if (layer.Count == 0)
        {
            Solids.Prism(mesh, outline, Through, place, from, to);
            return;
        }
        Solids.Prism(mesh, outline, Through, place, from, to - depth);
        foreach (var (piece, holes) in layer) Solids.Prism(mesh, piece, holes, place, to - depth - Math.Min(Overlap, (to - from - depth) / 2), to);
    }

    /// <summary>What is left of the uppermost layer. Nothing if it is not cut.</summary>
    List<(Outline, List<Outline>)> Layer(Outline outline)
    {
        var none = new List<(Outline, List<Outline>)>();
        if (letters.Count > 0)
        {
            var groups = Lettering.Grouped(letters);
            // What is within a letter, as in an "o", stays.
            return groups.SelectMany(l => l.Holes).Select(island => (island, new List<Outline>())).Prepend((outline, groups.ConvertAll(l => l.Outline))).ToList();
        }
        if (finish.Top == LidTop.Plain || Through.Count > 0 && opening is null) return none;
        if (finish.Top == LidTop.Rings) return Rings(outline);
        if (finish.Top == LidTop.Leather) return Leather(outline);
        var cuts = finish.Top switch { LidTop.Stripes => Stripes(), LidTop.Rays => Rays(), LidTop.Tripods => Tripods(), _ => Diamonds() };
        return cuts.Count == 0 ? none : new() { (outline, cuts.Concat(Through).ToList()) };
    }

    // ---- Patterns

    List<Outline> Stripes()
    {
        const double half = .9, pitch = 4.4;
        double d = Math.Sqrt(.5), reach = (bounds.Width + bounds.Height) * d / 2;
        var result = new List<Outline>();
        if (Inset(Margin + half) is not { } room) return result;
        for (int i = -(int)(reach / pitch); i <= reach / pitch; i++)
        {
            var at = (Middle.X + i * pitch * d, Middle.Y + i * pitch * d);
            foreach (var (from, to) in Free(room, at, (d, -d), half)) result.Add(Capsule(at, (d, -d), from, to, half));
        }
        return result;
    }

    List<Outline> Rays()
    {
        const int count = 24;
        const double half = 1, start = 14;
        var result = new List<Outline>();
        if (Inset(Margin + half) is not { } room) return result;
        for (int i = 0; i < count; i++)
        {
            double a = 2 * Math.PI * i / count;
            var way = (Math.Cos(a), Math.Sin(a));
            foreach (var (from, to) in Free(room, Middle, way, half))
                if (to - Math.Max(start, from) > 3) result.Add(Capsule(Middle, way, Math.Max(start, from), to, half));
        }
        return result;
    }

    List<Outline> Diamonds()
    {
        double pitch = Math.Max(5, Math.Sqrt(bounds.Width * bounds.Height * 2 / MostCells)), half = pitch * .38;
        var result = new List<Outline>();
        if (Inset(Margin) is not { } room) return result;
        var taken = Taken(half);
        foreach (var (x, y) in Places(pitch, pitch / 2))
        {
            var cell = new Outline { (x + half, y), (x, y + half), (x - half, y), (x, y - half) };
            if (cell.All(q => IsWithin(room, q)) && (taken is null || !IsWithin(taken, (x, y)))) result.Add(cell);
        }
        return result;
    }

    /// <summary>Shapes with three arms, of which the edges between them stay.</summary>
    List<Outline> Tripods()
    {
        double pitch = Math.Max(11, Math.Sqrt(bounds.Width * bounds.Height * 2 / MostCells) * 2), column = pitch * Patterns.TripodColumn;
        var result = new List<Outline>();
        if (Inset(Margin) is not { } room) return result;
        var (taken, shape) = (Taken(0), Patterns.Tripod(.5 / pitch));
        int columns = (int)(bounds.Width / 2 / column) + 1, rows = (int)(bounds.Height / 2 / pitch) + 1;
        for (int i = -columns; i <= columns; i++)
            for (int j = -rows; j <= rows; j++)
            {
                var (x, y) = (Middle.X + i * column, Middle.Y + (j + (i % 2 == 0 ? 0 : .5)) * pitch);
                var cell = shape.ConvertAll(q => (x + q.X * pitch, y + q.Y * pitch));
                if (cell.All(q => IsWithin(room, q)) && (taken is null || !cell.Any(q => IsWithin(taken, q)) && !taken.Any(q => Outlines.Length(q, (x, y)) < pitch * .67))) result.Add(cell);
            }
        return result;
    }

    /// <summary>Grooves along the outline, one within the other. What stays between them are pieces of their own.</summary>
    List<(Outline, List<Outline>)> Rings(Outline outline)
    {
        const double pitch = 5, groove = 1.9;
        var result = new List<(Outline, List<Outline>)>();
        var (piece, taken) = (outline, Taken(0));
        for (double at = Margin; Inset(at) is { } outer && Inset(at + groove) is { } inner; at += pitch)
        {
            var left = Polygons.Bounds(inner);
            if (Math.Min(left.Width, left.Height) < 2 || taken is not null && !taken.All(q => IsWithin(inner, q))) break;
            result.Add((piece, new() { outer }));
            piece = inner;
        }
        if (result.Count > 0) result.Add((piece, Through.ToList()));
        return result;
    }

    /// <summary>Uneven grains, which are pieces of their own with creases between them. A frame stays around them and around an opening.</summary>
    List<(Outline, List<Outline>)> Leather(Outline outline)
    {
        const double crease = .35;
        var result = new List<(Outline, List<Outline>)>();
        if (Inset(Margin) is not { } edge || Inset(Margin + 2 * crease) is not { } room) return result;
        double pitch = Math.Max(4, Math.Sqrt(bounds.Width * bounds.Height / MostCells));
        int columns = (int)(bounds.Width / 2 / pitch) + 2, rows = (int)(bounds.Height / 2 / pitch) + 2;
        for (int i = -columns; i <= columns; i++)
            for (int j = -rows; j <= rows; j++)
            {
                var (x, y) = Patterns.Grain(i, j);
                var grain = new Outline { (x - 2, y - 2), (x + 2, y - 2), (x + 2, y + 2), (x - 2, y + 2) };
                for (int k = 0; k < 25 && grain.Count >= 3; k++)
                {
                    if (k == 12) continue;
                    // What is nearer to this grain than to another one, without the crease
                    var other = Patterns.Grain(i + k % 5 - 2, j + k / 5 - 2);
                    double dx = other.X - x, dy = other.Y - y, length = Math.Sqrt(dx * dx + dy * dy);
                    grain = Cut(grain, dx / length, dy / length, (dx * (x + other.X) + dy * (y + other.Y)) / 2 / length - crease / pitch);
                }
                grain = grain.ConvertAll(q => (Middle.X + q.X * pitch, Middle.Y + q.Y * pitch));
                if (!grain.All(q => IsWithin(room, q)))
                    for (int k = 0; k < room.Count && grain.Count >= 3; k++)
                    {
                        var (a, b) = (room[k], room[(k + 1) % room.Count]);
                        double dx = b.X - a.X, dy = b.Y - a.Y, length = Math.Sqrt(dx * dx + dy * dy);
                        if (length > 1e-9) grain = Cut(grain, dy / length, -dx / length, (dy * a.X - dx * a.Y) / length);
                    }
                if (grain.Count < 3 || Math.Abs(Polygons.SignedArea(grain)) < 1) continue;
                grain = Outlines.Clean(Soft(Soft(grain)));
                if (grain.Count < 3 || opening is not null && (grain.Any(q => IsWithin(opening, q)) || opening.Any(q => IsWithin(grain, q)))) continue;
                result.Add((grain, new()));
            }
        if (result.Count == 0) return result;
        result.Insert(0, (outline, new() { edge }));
        if (opening is not null && Taken(0) is { } around) result.Add((around, new() { opening }));
        return result;

        // Cuts off the corners.
        static Outline Soft(Outline o) => Enumerable.Range(0, o.Count).SelectMany(i => { var (a, b) = (o[i], o[(i + 1) % o.Count]); return new[] { (a.X * .75 + b.X * .25, a.Y * .75 + b.Y * .25), (a.X * .25 + b.X * .75, a.Y * .25 + b.Y * .75) }; }).ToList();
        // What is left of a convex outline up to a distance in a direction.
        static Outline Cut(Outline o, double nx, double ny, double most)
        {
            var kept = new Outline();
            for (int i = 0; i < o.Count; i++)
            {
                var (a, b) = (o[i], o[(i + 1) % o.Count]);
                double da = a.X * nx + a.Y * ny - most, db = b.X * nx + b.Y * ny - most;
                if (da <= 0) kept.Add(a);
                if (da < 0 && db > 0 || da > 0 && db < 0) kept.Add((a.X + (b.X - a.X) * da / (da - db), a.Y + (b.Y - a.Y) * da / (da - db)));
            }
            return kept;
        }
    }

    // ---- Holes

    IReadOnlyList<Outline> Holes()
    {
        double size = finish.HoleSize, step = Math.Max(size * 1.7, Math.Sqrt(bounds.Width * bounds.Height / MostCells * 2 / Math.Sqrt(3)));
        size = step / 1.7;
        return Inset(Margin + size / 2) is { } room ? Places(step, step * Math.Sqrt(3) / 2).Where(q => IsWithin(room, q)).Select(q => Outlines.Ellipse(new(q.X - size / 2, q.Y - size / 2, size, size), 20)).ToList() : Array.Empty<Outline>();
    }

    Outline? Opening()
    {
        if (Inset(Frame) is not { } room) return null;
        double length = Math.Min(finish.OpeningLength, bounds.Width - 2 * Frame), width = Math.Min(finish.OpeningWidth, bounds.Height - 2 * Frame);
        // Around the opening, a frame of the lid is left.
        for (; Math.Min(length, width) > 4; length *= .96, width *= .96)
            if (Slot(length, width) is var slot && slot.All(q => IsWithin(room, q))) return slot;
        return null;
    }

    /// <summary>A rounded opening around the middle.</summary>
    Outline Slot(double length, double width)
    {
        double r = Math.Min(length, width) / 2, x = length / 2 - r, y = width / 2 - r;
        return Outlines.Clean(Enumerable.Range(0, 64).Select(i => 2 * Math.PI * (i + .5) / 64).Select(a => (Middle.X + Math.Sign(Math.Cos(a)) * x + r * Math.Cos(a), Middle.Y + Math.Sign(Math.Sin(a)) * y + r * Math.Sin(a))).ToList());
    }

    // ---- Helpers for convex outlines

    /// <summary>The opening with a margin around it, where no pattern goes.</summary>
    Outline? Taken(double more)
    {
        if (opening is null) return null;
        var b = Polygons.Bounds(opening);
        return Slot(b.Width + 2 * (Margin + more), b.Height + 2 * (Margin + more));
    }

    Outline? Inset(double by) => Outlines.Offset(area, by) is { Count: >= 3 } inset && Outlines.Clean(inset) is { Count: >= 3 } clean ? clean : null;

    static bool IsWithin(Outline convex, (double X, double Y) q)
    {
        for (int i = 0; i < convex.Count; i++)
        {
            var (a, b) = (convex[i], convex[(i + 1) % convex.Count]);
            if ((b.X - a.X) * (q.Y - a.Y) - (b.Y - a.Y) * (q.X - a.X) < -1e-9) return false;
        }
        return true;
    }

    /// <summary>The part of a line that lies within an outline, as distances from a point.</summary>
    static (double From, double To)? Chord(Outline convex, (double X, double Y) at, (double X, double Y) way)
    {
        double from = double.MinValue, to = double.MaxValue;
        for (int i = 0; i < convex.Count; i++)
        {
            var (a, b) = (convex[i], convex[(i + 1) % convex.Count]);
            double beside = (b.X - a.X) * (at.Y - a.Y) - (b.Y - a.Y) * (at.X - a.X), speed = (b.X - a.X) * way.Y - (b.Y - a.Y) * way.X;
            if (Math.Abs(speed) < 1e-12)
            {
                if (beside < 0) return null;
            }
            else if (speed > 0) from = Math.Max(from, -beside / speed);
            else to = Math.Min(to, -beside / speed);
        }
        return from < to ? (from, to) : null;
    }

    /// <summary>The pieces of a line that a groove can have, on both sides of the opening.</summary>
    List<(double From, double To)> Free(Outline room, (double X, double Y) at, (double X, double Y) way, double half)
    {
        var result = new List<(double From, double To)>();
        if (Chord(room, at, way) is not { } all) return result;
        if (Taken(half) is { } taken && Chord(taken, at, way) is { } gap) result.AddRange(new[] { (all.From, gap.From), (gap.To, all.To) });
        else result.Add(all);
        return result.Where(q => q.To - q.From > 3 * half).ToList();
    }

    static Outline Capsule((double X, double Y) at, (double X, double Y) way, double from, double to, double radius)
    {
        double turn = Math.Atan2(way.Y, way.X);
        return new[] { (to, -.5), (from, .5) }.SelectMany(end => Enumerable.Range(0, 7).Select(k => turn + (end.Item2 + k / 6.0) * Math.PI).Select(a => (at.X + way.X * end.Item1 + radius * Math.Cos(a), at.Y + way.Y * end.Item1 + radius * Math.Sin(a)))).ToList();
    }

    /// <summary>Places in rows, of which every other one is shifted.</summary>
    IEnumerable<(double X, double Y)> Places(double step, double row)
    {
        int rows = (int)(bounds.Height / 2 / row) + 1, columns = (int)(bounds.Width / 2 / step) + 1;
        for (int j = -rows; j <= rows; j++)
            for (int i = -columns; i <= columns; i++) yield return (Middle.X + (i + (j % 2 == 0 ? 0 : .5)) * step, Middle.Y + j * row);
    }
}
