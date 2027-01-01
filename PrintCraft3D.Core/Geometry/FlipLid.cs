namespace PrintCraft3D.Geometry;

/// <summary>A lid that lies between the walls and turns on two pins at its sides. A push on its front opens it, and its heavier back lets it fall shut.</summary>
public sealed record FlipDesign
{
    public const string UsualText = "PUSH";
    public bool IsUsed { get; init; }
    /// <summary>Place of the pins, as percent of the way from the back to the front.</summary>
    public double Axis { get; init; } = 56;
    public double Pin { get; init; } = 4;

    /// <summary>The look of a lid when it begins to flip, with a word where it is pushed, or when it no longer does.</summary>
    public static LidFinish Labelled(LidFinish f, bool flips) => flips ? f.Text.Length == 0 ? f with { Text = UsualText } : f : f.Text == UsualText ? f with { Text = "" } : f;

    public static FlipDesign Limited(FlipDesign? d)
    {
        d ??= new();
        return d with { Axis = double.IsFinite(d.Axis) ? Math.Clamp(d.Axis, 25, 75) : 56, Pin = double.IsFinite(d.Pin) ? Math.Clamp(d.Pin, 3, 8) : 4 };
    }
}

/// <summary>The measures of such a lid in one bin. Seen from above, its pins run from the left to the right.</summary>
public sealed class FlipLid
{
    const double Gap = .5, Socket = 10, HeadThickness = 1.6, Free = .25, Tight = .05, Around = 2.4, Overlap = .3, LedgeOut = 3, LeastOpen = 40;
    /// <summary>The thinnest panel.</summary>
    public const double Least = 1.6;

    readonly FlipDesign design;
    readonly double top, thickness, y, z, outLeft, outRight, inLeft, inRight, back, front, low, play;
    readonly bool hasHeads;

    /// <param name="inside">The free outline between the walls, which must be convex.</param>
    /// <param name="left">Place of the outside of the left wall.</param>
    /// <param name="right">Place of the outside of the right wall.</param>
    /// <param name="top">Height of the upper side of the lid.</param>
    /// <param name="low">Height from which on the inside is as wide as at the rim.</param>
    /// <param name="hasHeads">False if something stands close beside the walls. Pins end flush then.</param>
    public FlipLid(FlipDesign design, Outline inside, double left, double right, double top, double thickness, double low, bool hasHeads = true)
    {
        (this.design, this.top, this.thickness, this.low, this.hasHeads, outLeft, outRight) = (design, top, Math.Max(Least, thickness), low, hasHeads, left, right);
        Inside = Polygons.SignedArea(inside) > 0 ? inside : Enumerable.Reverse(inside).ToList();
        var bounds = Polygons.Bounds(Inside);
        (front, back) = (bounds.Y, bounds.Bottom);
        y = back - bounds.Height * design.Axis / 100;
        z = top - this.thickness - design.Pin / 2 - .1;
        (inLeft, inRight) = (AcrossAt(y) ?? (bounds.X, bounds.Right));
        play = FindPlay();
    }

    public Outline Inside { get; }
    double Radius => design.Pin / 2;
    double BlockHalf => Radius + Free + Around;
    double Play => play;
    double Boss => Radius + 1.8;

    Outline Panel(double gap) => Outlines.Offset(Inside, gap) is { Count: >= 3 } smaller ? Outlines.Clean(smaller) : Inside;

    /// <summary>
    /// The gap around the lid that keeps it clear of the walls while it turns. Its upper edge is further from the axis than the middle of the panel,
    /// and between round walls, a turn takes its edges to where there is less room.
    /// </summary>
    double FindPlay()
    {
        const double clear = .2, most = 6;
        double gap = Gap;
        for (; gap < most; gap += .1)
        {
            var places = Panel(gap).SelectMany(q => new[] { new V3(q.X, q.Y, top), new V3(q.X, q.Y, top - thickness) })
                .Concat(from x in new[] { inLeft + gap, inRight - gap } from side in new[] { -1, 1 } from up in new[] { z - Boss, z, top - thickness } select new V3(x, y + side * Boss, up)).ToList();
            if (Enumerable.Range(0, 9).All(k => places.All(v => IsClear(Opened(v, Angle * k / 8))))) break;
        }
        return gap;

        bool IsClear(V3 v)
        {
            for (int i = 0; i < Inside.Count; i++)
            {
                var (a, b) = (Inside[i], Inside[(i + 1) % Inside.Count]);
                double dx = b.X - a.X, dy = b.Y - a.Y, length = Math.Sqrt(dx * dx + dy * dy);
                if (length > 1e-6 && (dx * (v.Y - a.Y) - dy * (v.X - a.X)) / length < clear) return false;
            }
            return true;
        }
    }
    /// <summary>How far parts of the wall reach down from the upper side of the lid.</summary>
    public double Below => top - z + Math.Max(BlockHalf, thickness + LedgeOut + 2);
    /// <summary>How far heads stand out from the walls.</summary>
    public double Reach => hasHeads ? HeadThickness + .2 : 0;
    /// <summary>True if the front is heavier than the back, so that the lid does not close by itself.</summary>
    public bool FallsOpen => design.Axis < 52;
    /// <summary>Where the pins are, from front to back.</summary>
    public (double From, double To) Taken => (y - BlockHalf - 1, y + BlockHalf + 1);
    public double AxisHeight => z;

    /// <summary>How far the lid can turn, in degrees.</summary>
    public double Angle
    {
        get
        {
            double length = Math.Max(1, y - front), room = z - low - 1;
            return room <= 0 ? 0 : Math.Min(85, Math.Asin(Math.Min(1, room / length)) * 180 / Math.PI);
        }
    }

    /// <summary>Why there is no room for the lid. Null if there is.</summary>
    public string? Obstacle => inRight - inLeft < 2 * Socket + 12 || back - front < 25 ? "The opening is too small for a lid that flips."
        : Angle < LeastOpen ? $"It is too low for a lid that flips. Its height must grow by {Math.Ceiling((y - front) * Math.Sin(LeastOpen * Math.PI / 180) - (z - low - 1))} mm." : null;

    (double, double)? AcrossAt(double at)
    {
        var xs = new List<double>();
        for (int i = 0; i < Inside.Count; i++)
        {
            var (a, b) = (Inside[i], Inside[(i + 1) % Inside.Count]);
            if (a.Y <= at != b.Y <= at) xs.Add(a.X + (b.X - a.X) * (at - a.Y) / (b.Y - a.Y));
        }
        return xs.Count < 2 ? null : (xs.Min(), xs.Max());
    }

    static Outline Circle(double y, double z, double radius) => Outlines.Ellipse(new(y - radius, z - radius, 2 * radius, 2 * radius), 32);

    /// <summary>The walls with holes for the pins, and with a ledge at the back that the closed lid lies on.</summary>
    /// <param name="mesh">Closed solids, without anything else inside at the height of the lid.</param>
    public TriangleMesh Prepared(TriangleMesh mesh)
    {
        const double clear = 8;
        foreach (var (a, b, isLeft) in new[] { (outLeft, inLeft, true), (inRight, outRight, false) })
        {
            // A piece of the wall gives way to a plate with the hole.
            mesh = MeshCut.Without(mesh, new V3(isLeft ? a - clear : a - .5, y - BlockHalf + Overlap, z - BlockHalf + Overlap), new V3(isLeft ? b + .5 : b + clear, y + BlockHalf - Overlap, z + BlockHalf - Overlap));
            Solids.LeftToRight(mesh, Outlines.Rectangle(new(y - BlockHalf, z - BlockHalf, 2 * BlockHalf, 2 * BlockHalf)), new[] { Circle(y, z, Radius + Free) }, a, b);
        }
        double middle = (inLeft + inRight) / 2, half = Math.Min(10, (inRight - inLeft) * .15), high = top - thickness - .1;
        Solids.LeftToRight(mesh, new() { (back + .6, high), (back - LedgeOut, high), (back - LedgeOut, high - .8), (back + .6, high - 1.4 - LedgeOut) }, null, middle - half, middle + half);
        return mesh;
    }

    /// <summary>The same for a mesh whose lettering comes last.</summary>
    public TriangleMesh Prepared(TriangleMesh mesh, ref int textStart)
    {
        TriangleMesh Part(int from, int to)
        {
            var part = new TriangleMesh();
            part.Vertices.AddRange(mesh.Vertices.Skip(from).Take(to - from));
            part.Faces.AddRange(mesh.Faces.Where(f => f.A >= from && f.A < to).Select(f => (f.A - from, f.B - from, f.C - from)));
            part.SolidStarts.AddRange(mesh.SolidStarts.Where(s => s > from && s < to).Select(s => s - from));
            return part;
        }
        var (body, letters) = (Prepared(Part(0, textStart)), Part(textStart, mesh.Vertices.Count));
        textStart = body.Vertices.Count;
        body.Append(letters);
        return body;
    }

    /// <summary>The highest place for the upper side of a lid whose pins stay below a height, such as that of a lip.</summary>
    public static double TopBelow(double limit, double thickness) => limit + Math.Max(Least, thickness) + .1 - Free - Around;

    /// <summary>The closed lid in its place. Its upper side is flat, so it is printed upside down.</summary>
    public TriangleMesh Panel(LidFinish finish, ITextOutlines text)
    {
        var mesh = new TriangleMesh();
        var outline = Panel(Play);
        if (Polygons.SignedArea(outline) < 0) outline.Reverse();
        var bounds = Polygons.Bounds(outline);
        // Words are where the lid is pushed.
        var area = finish.Text.Length > 0 && Outlines.Clip(outline, new(bounds.X - 1, bounds.Y - 1, bounds.Width + 2, y - bounds.Y + 1)).FirstOrDefault() is { } half ? half : outline;
        new LidPlate(finish, area, text).AddTo(mesh, outline, (a, b, c) => new(a, b, c), top - thickness, top);
        double round = Boss, under = top - thickness + Math.Min(.4, thickness / 3);
        foreach (var (from, to) in new[] { (inLeft + Play, inLeft + Play + Socket + 2), (inRight - Play - Socket - 2, inRight - Play) })
        {
            var section = new Outline { (y + round, under), (y - round, under) };
            section.AddRange(Enumerable.Range(0, 17).Select(k => Math.PI + k * Math.PI / 16).Select(a => (y + round * Math.Cos(a), z + round * Math.Sin(a))));
            Solids.LeftToRight(mesh, Outlines.Clean(section), new[] { Circle(y, z, Radius + Tight) }, from, to);
        }
        return mesh;
    }

    /// <summary>Turns a place of the lid by an angle. Its front goes down.</summary>
    public V3 Opened(V3 v, double angle)
    {
        double cos = Math.Cos(angle * Math.PI / 180), sin = Math.Sin(angle * Math.PI / 180), dy = v.Y - y, dz = v.Z - z;
        return new(v.X, y + dy * cos - dz * sin, z + dz * cos + dy * sin);
    }

    /// <summary>The two pins in their places, from the left to the right.</summary>
    public IReadOnlyList<TriangleMesh> Pins() => new[] { Pin(true), Pin(false) };

    TriangleMesh Pin(bool isLeft)
    {
        double start = isLeft ? outLeft : outRight, wall = isLeft ? inLeft - outLeft : outRight - inRight;
        return Pin(wall, isLeft ? (a, b, c) => new(start + c, y + a, z + b) : (a, b, c) => new(start - c, y - a, z + b));
    }

    /// <summary>A pin as it is printed, standing on its head.</summary>
    public TriangleMesh PrintedPin() => Pin(Math.Max(inLeft - outLeft, outRight - inRight), (a, b, c) => new(a, b, c));

    TriangleMesh Pin(double wall, Func<double, double, double, V3> place)
    {
        double end = wall + Play + Socket - .5;
        var mesh = new TriangleMesh();
        var profile = hasHeads ? new List<(double, double)> { (Radius + 1.6, -HeadThickness - .2), (Radius + 2, -HeadThickness + .2), (Radius + 2, -.2), (Radius, -.2) } : new() { (Radius, .2) };
        profile.AddRange(new[] { (Radius, end - 1), (Radius - .8, end) });
        Solids.Lathe(mesh, profile, place);
        return mesh;
    }

    /// <summary>What to do with the parts, for guides.</summary>
    public string Guide => $"Lay the lid between the walls and push a printed pin through the hole at each side into it.{(hasHeads ? "" : " The pins end flush with the walls.")}{(FallsOpen ? " Its front is the heavier part, so it does not close by itself. Move the pins further to the front for that." : " A push on its front opens it, and it falls shut by itself.")}";
}
