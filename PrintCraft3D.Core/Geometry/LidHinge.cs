namespace PrintCraft3D.Geometry;

/// <summary>The side at which a lid turns.</summary>
public enum HingeSide { None, Back, Front, Left, Right }

/// <summary>
/// Hinges a flat lid to a straight wall. Knuckles of the lid turn between knuckles of the wall, on a printed pin. A piece of 1.75 mm filament fits as well.
/// Places are given as distance out from the outside of the wall, and height above the underside of the lid.
/// </summary>
public sealed record LidHinge
{
    /// <summary>Half the length of a hinge along the wall.</summary>
    public const double Half = LidHalf + Play + Knuckle;
    /// <summary>The thinnest lid that can carry a knuckle.</summary>
    public const double LeastLid = 1.6;
    /// <summary>Length of the filament for one hinge.</summary>
    public const double AxleLength = 2 * Half - 1;
    const double Radius = 2.6, Flat = Radius * .41421, Gap = .3, Play = .4, Knuckle = 5, LidHalf = 4, AxleHole = 1, ClipHole = .95, Slot = .75;

    readonly double lid, axis, wall;
    readonly bool isInset;
    /// <summary>How far a curved wall falls back from the plane of its middle, at a distance along it. Null for a flat wall.</summary>
    public Func<double, double>? Recede { get; init; }
    /// <summary>The lid is hollow, with a wall that goes on above the seam. It is printed standing on its top.</summary>
    public bool IsDeep { get; init; }
    /// <summary>The thickness to give for a deep lid. It puts the axle at the height of the seam.</summary>
    public const double DeepLid = Radius;
    /// <summary>How far the axle is above the seam, for a deep lid in front of a wall. There, only a lid that turns at its upper edge can open, so arms of the wall reach up to it. 0 for an axle at the seam.</summary>
    public double Raise { get; init; }
    /// <summary>How far the edge around the top of such a lid is rounded.</summary>
    public double Round { get; init; }
    bool IsRaised => Raise > 0;
    /// <summary>The most height of a lid with a raised axle, as a share of its depth. What reaches into the bin moves to the front first when the lid opens.</summary>
    public const double MostRaised = .7;
    /// <summary>What a lid with a raised axle needs as its height, without a rounded edge.</summary>
    public const double LeastRaised = 2 * Radius + 2;
    /// <summary>The height at which the axle is with its knuckles level with the top of a lid.</summary>
    public static double RaiseOf(double top) => top - Radius;
    /// <summary>How far what reaches down into the bin has to be away from the wall at its lower end, to come out as the lid turns.</summary>
    /// <param name="down">How far it reaches down.</param>
    /// <param name="depth">From the hinge to the other side.</param>
    public double Slant(double down, double depth) => IsRaised ? down * (Up + down) / depth : 0;

    LidHinge(double lid, double axis, double wall, bool isInset) => (this.lid, this.axis, this.wall, this.isInset) = (Math.Max(LeastLid, lid), axis, wall, isInset);

    /// <summary>A hinge on the outside of a wall.</summary>
    /// <param name="overhang">How far the lid or a lip stands out from the wall.</param>
    public static LidHinge Outside(double lid, double wall, double overhang) => new(lid, overhang + Gap + Radius, wall, false);

    /// <summary>A hinge that stays within the outline, for bins with close neighbors. The axle clicks into it from above, together with the lid.</summary>
    /// <param name="inside">How far the wall and its lip reach into the bin.</param>
    public static LidHinge Inset(double lid, double wall, double inside) => new(lid, -inside - Gap - Radius, wall, true);

    double Up => lid - Radius + Raise;
    /// <summary>Height at which the knuckles of the wall begin to stand on their slope.</summary>
    double Corner => Up - Raise - Flat;
    /// <summary>Place of the edge of the axle that is nearest to the wall.</summary>
    public double AxleEdge => axis + AxleHole;
    /// <summary>Where a lid with an inset hinge ends.</summary>
    public double LidEnd => axis - Radius - Gap;
    /// <summary>How far the hinge reaches down below the lid.</summary>
    public double Below => isInset ? -wall / 2 - axis + Radius + Flat - Up : axis + Radius - Corner + (Recede?.Invoke(Half) ?? 0);
    /// <summary>How far it reaches up from the seam on a deep lid.</summary>
    public double Above => IsRaised ? LeastRaised : High + (Recede?.Invoke(LidHalf) ?? 0) + wall / 2;
    double High => Up + Flat + axis + Radius;
    /// <summary>How far it stands out from the wall.</summary>
    public double Reach => isInset ? 0 : axis + Radius;

    /// <summary>The middles of the hinges along a wall. None if it is too short.</summary>
    public static double[] Places(double length) => length < 2 * Half ? Array.Empty<double>() : length < 4 * Half + 12 ? new[] { 0.0 } : new[] { Half - length / 2, length / 2 - Half };

    /// <summary>The way out from a wall, and the way along it.</summary>
    static ((double X, double Y) Out, (double X, double Y) Along) Ways(HingeSide side)
    {
        var (x, y) = side switch { HingeSide.Back => (0.0, 1.0), HingeSide.Front => (0.0, -1.0), HingeSide.Left => (-1.0, 0.0), _ => (1.0, 0.0) };
        return ((x, y), (y, -x));
    }

    /// <summary>Gets the place for a distance out from the wall, a height, and a distance along the wall.</summary>
    /// <param name="at">The middle of the outside of the wall, and the height of the underside of the lid.</param>
    public static Func<double, double, double, V3> Place(HingeSide side, V3 at)
    {
        var (o, a) = Ways(side);
        return (d, z, u) => new(at.X + d * o.X + u * a.X, at.Y + d * o.Y + u * a.Y, at.Z + z);
    }

    /// <summary>Turns a place of the lid by an angle in degrees.</summary>
    public V3 Opened(V3 v, HingeSide side, V3 at, double angle)
    {
        var (o, a) = Ways(side);
        double x = v.X - at.X, y = v.Y - at.Y, d = x * o.X + y * o.Y - axis, u = x * a.X + y * a.Y, z = v.Z - at.Z - Up, cos = Math.Cos(angle * Math.PI / 180), sin = Math.Sin(angle * Math.PI / 180);
        return Place(side, at)(axis + d * cos + z * sin, Up + z * cos - d * sin, u);
    }

    /// <summary>Adds the knuckle of the lid. Its upper side is level with the lid, which can be printed upside down.</summary>
    public void AddToLid(TriangleMesh mesh, Func<double, double, double, V3> place, double middle)
    {
        double left = axis - Radius, bottom = Up - Radius, root = (isInset ? LidEnd : 0) - 1;
        var outline = new Outline();
        if (IsRaised)
        {
            // Level with the top, on which the lid is printed. It begins behind the rounded edge.
            root = -Round - wall / 2 - 1;
            outline.AddRange(new[] { (root, bottom), (axis + Flat, bottom), (axis + Radius, Up - Flat), (axis + Radius, Up + Flat), (axis + Flat, Up + Radius), (root, Up + Radius) });
            Solids.Prism(mesh, outline, new[] { Axle(AxleHole) }, CurvedWall.Rooted(place, Recede), middle - LidHalf, middle + LidHalf);
            return;
        }
        if (bottom >= 0) outline.Add((root, bottom));
        else
        {
            outline.Add((root, 0));
            if (Up - Flat < 0) outline.AddRange(new[] { (left, 0.0), (left, Up - Flat) });
            else outline.Add((left + Up - Flat, 0));
            outline.Add((axis - Flat, bottom));
        }
        if (IsDeep)
        {
            // Upside down, a slope carries the knuckle.
            (outline[0], root) = ((-wall / 2, 0), -wall / 2);
            outline.AddRange(new[] { (axis + Flat, bottom), (axis + Radius, Up - Flat), (axis + Radius, Up + Flat), (0, High), (root, High) });
            place = CurvedWall.Rooted(place, Recede, high: High);
        }
        else
        {
            outline.AddRange(new[] { (axis + Flat, bottom), (axis + Radius, Up - Flat), (axis + Radius, Up + Flat), (axis + Flat, lid), (root, lid) });
            place = CurvedWall.Rooted(place, Recede);
        }
        Solids.Prism(mesh, Outlines.Clean(outline), new[] { Axle(AxleHole) }, place, middle - LidHalf, middle + LidHalf);
    }

    /// <summary>Where the knuckles of the wall are, beside that of the lid.</summary>
    static (double From, double To)[] Beside(double middle) => new[] { (middle - Half, middle - LidHalf - Play), (middle + LidHalf + Play, middle + Half) };

    /// <summary>Half the room that the knuckle of the lid needs along the wall.</summary>
    public const double LidRoom = LidHalf + Play;

    /// <summary>Adds the knuckles of the wall for one hinge. A slope carries them, so they print without support.</summary>
    public void AddToWall(TriangleMesh mesh, Func<double, double, double, V3> place, double middle)
    {
        foreach (var (from, to) in Beside(middle))
        {
            if (isInset) Solids.Prism(mesh, Strip(true), null, place, from, to);
            else
            {
                double low = Corner - axis - Radius, into = wall / 2;
                var rooted = CurvedWall.Rooted(place, Recede, low: low);
                Solids.Prism(mesh, new() { (-into, low), (0, low), (axis + Radius, Corner), (axis + Radius, Up + Flat), (axis + Flat, Up + Radius), (axis - Flat, Up + Radius), (axis - Radius, Up + Flat), (axis - Radius, -.5), (0, -.5), (-into, -.5 - into) }, new[] { Axle(AxleHole) }, rooted, from, to);
            }
        }
        // A plate between the arms stiffens them, below the knuckle of the lid.
        double high = Up - Radius - .6;
        if (!IsRaised || high < 1) return;
        double start = Corner - axis - Radius, back = wall / 2;
        Solids.Prism(mesh, new() { (-back, start), (0, start), (axis + Radius, Corner), (axis + Radius, high), (axis - Radius, high), (axis - Radius, -.5), (0, -.5), (-back, -.5 - back) }, null, CurvedWall.Rooted(place, Recede, low: start), middle - LidHalf - Play - .2, middle + LidHalf + Play + .2);
    }

    /// <summary>Fills what an inset hinge leaves open between the lid and the wall.</summary>
    /// <param name="middles">The places of the hinges.</param>
    public void AddStrip(TriangleMesh mesh, Func<double, double, double, V3> place, IReadOnlyList<double> middles, double from, double to)
    {
        foreach (double middle in middles.OrderBy(m => m))
        {
            Add(from, middle - Half + .2);
            from = middle + Half - .2;
        }
        Add(from, to);
        void Add(double start, double end) { if (end - start > .4) Solids.Prism(mesh, Strip(false), null, place, start, end); }
    }

    /// <summary>The section of an inset hinge.</summary>
    /// <param name="hasClip">With a slot that is a little narrower than the axle.</param>
    Outline Strip(bool hasClip)
    {
        double left = axis - Radius, right = -wall / 2;
        var outline = new Outline { (left, Up - Flat), (right, Up - Flat - right + left), (right, lid) };
        if (hasClip)
        {
            double end = Math.Acos(Slot / ClipHole);
            outline.Add((axis + Slot, lid));
            for (int k = 0; k <= 20; k++)
            {
                double a = end - (Math.PI + 2 * end) * k / 20;
                outline.Add((axis + ClipHole * Math.Cos(a), Up + ClipHole * Math.Sin(a)));
            }
            outline.Add((axis - Slot, lid));
        }
        outline.AddRange(new[] { (axis - Flat, lid), (left, Up + Flat) });
        return outline;
    }

    /// <summary>The printed axle of one hinge, in its place or lying as it is printed. The outside ones have a head and a thicker end, which holds in the last knuckle.</summary>
    /// <param name="place">Null for lying on its flat side.</param>
    public TriangleMesh Pin(Func<double, double, double, V3>? place, double middle) => AxlePin.Create(place, axis, Up, middle - AxleLength / 2, isInset ? middle + AxleLength / 2 : middle + Half, !isInset);

    /// <summary>What to do with the pins, for guides.</summary>
    /// <param name="count">How many hinges there are.</param>
    public string Guide(int count) => isInset ? $"Push {(count == 1 ? "the printed hinge pin through the knuckle" : $"the {count} printed hinge pins through the knuckles")} of the lid, and press {(count == 1 ? "it" : "them")} into the grooves from above, together with the lid. {AxlePin.Instead(AxleLength)}"
        : $"Push {(count == 1 ? "the printed pin" : $"one of the {count} printed pins")} through the knuckles of {(count == 1 ? "the" : "each")} hinge until its head meets them. {AxlePin.Instead(AxleLength)}";

    Outline Axle(double radius) => Outlines.Ellipse(new(axis - radius, Up - radius, 2 * radius, 2 * radius), 24);
}

/// <summary>Printed axles for the holes that a piece of 1.75 mm filament fits into. They lie on a flat side, so their layers run along them.</summary>
public static class AxlePin
{
    const double Radius = .87, Press = .99, PressLength = 3, Head = 1.9, HeadThickness = 1, Flat = .72;

    /// <param name="place">Gets a distance out from the wall, a height, and a distance along the wall. Null for lying as it is printed.</param>
    /// <param name="to">Where the head begins, or where a pin without one ends.</param>
    public static TriangleMesh Create(Func<double, double, double, V3>? place, double d, double z, double from, double to, bool hasHead)
    {
        place ??= (x, up, along) => new(x, -along, up);
        // Both the pin and its head end at the plane it lies on.
        Outline Section(double radius)
        {
            double low = Flat * Radius, end = Math.Asin(low / radius);
            return Enumerable.Range(0, 25).Select(k => -end + (Math.PI + 2 * end) * k / 24).Select(a => (d + radius * Math.Cos(a), z + radius * Math.Sin(a))).ToList();
        }
        var mesh = new TriangleMesh();
        Solids.Prism(mesh, Section(Radius), null, place, from, hasHead ? to + .5 : to);
        if (!hasHead) return mesh;
        Solids.Prism(mesh, Section(Press), null, place, to - PressLength, to + .5);
        Solids.Prism(mesh, Section(Head), null, place, to + .1, to + .1 + HeadThickness);
        return mesh;
    }

    /// <summary>A pin in place of a screw, which holds in the narrower hole of the last part it goes through.</summary>
    /// <param name="narrow">Length of its thinner end.</param>
    public static TriangleMesh Screwless(Func<double, double, double, V3>? place, double diameter, double from, double to, double narrow)
    {
        place ??= (x, up, along) => new(x, -along, up);
        double flat = diameter * .36;
        Outline Section(double radius)
        {
            double end = Math.Asin(Math.Min(1, flat / radius));
            return Enumerable.Range(0, 33).Select(k => -end + (Math.PI + 2 * end) * k / 32).Select(a => (radius * Math.Cos(a), radius * Math.Sin(a))).ToList();
        }
        var mesh = new TriangleMesh();
        Solids.Prism(mesh, Section(diameter / 2 - .18), null, place, from, to + .5);
        Solids.Prism(mesh, Section(diameter / 2 - .05), null, place, from + narrow, to + .5);
        Solids.Prism(mesh, Section(diameter * .9), null, place, to + .1, to + 1.6);
        return mesh;
    }

    public static string Instead(double length) => $"A {length:0} mm piece of 1.75 mm filament fits too.";
}

/// <summary>Fits what is made for a flat wall to a curved one: the parts stay straight, and their roots reach back to the wall.</summary>
public static class CurvedWall
{
    /// <summary>The place for a part whose points at or behind the plane of the wall are its roots.</summary>
    /// <param name="recede">How far the wall falls back at a distance along it. Null for a flat wall.</param>
    /// <param name="low">Roots from here down go on in a slope of 45°.</param>
    /// <param name="high">Roots from here up go on in such a slope.</param>
    public static Func<double, double, double, V3> Rooted(Func<double, double, double, V3> place, Func<double, double>? recede, double low = double.MinValue, double high = double.MaxValue) => recede is null ? place : (d, z, u) =>
    {
        if (d > 1e-9) return place(d, z, u);
        double back = recede(u);
        return place(d - back, z <= low + 1e-9 ? z - back : z >= high - 1e-9 ? z + back : z, u);
    };

    /// <summary>Extrudes an outline along a wall, in pieces if that is curved.</summary>
    public static void Prism(TriangleMesh mesh, Outline outline, Func<double, double, double, V3> place, double from, double to, bool isCurved)
    {
        if (isCurved) Solids.Sweep(mesh, outline, place, from, to, Math.Max(4, (int)Math.Ceiling(to - from)));
        else Solids.Prism(mesh, outline, null, place, from, to);
    }
}

/// <summary>Which settings of a lid take the place of others.</summary>
public static class LidConflicts
{
    /// <param name="isVented">The lid has the same holes as its bin.</param>
    public static string? Pattern(LidFinish f, bool isVented = false) => f.Text.Length > 0 ? "The text takes the place of a pattern." : f.OpeningLength == 0 && (f.HasHoles || isVented) ? "The holes take the place of a pattern." : null;
    public static string? Opening(LidFinish f) => f.Text.Length > 0 ? "The text takes the place of an opening." : null;
    public static string? Holes(LidFinish f) => f.Text.Length > 0 ? "The text takes the place of holes." : f.OpeningLength > 0 ? "The opening takes the place of holes." : null;
}
