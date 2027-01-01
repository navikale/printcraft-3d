using PrintCraft3D.Geometry;

namespace PrintCraft3D.Brackets.Geometry;

/// <summary>The section of a hook, as distance out from the plate and height.</summary>
static class HookShape
{
    /// <summary>A round hook has this radius inside.</summary>
    static double Radius(Bracket b) => b.Reach / 2;

    public static double HeightOf(Bracket b, bool isBraced) => Outline(b, isBraced).Max(q => q.Y);

    /// <summary>Its lowest point is at height 0.</summary>
    /// <param name="isBraced">Its underside rises at 45°, so that it prints standing.</param>
    public static Outline Outline(Bracket b, bool isBraced)
    {
        double wall = b.Wall, reach = b.Reach, bite = BracketLayout.Bite;
        var result = new Outline();
        IEnumerable<(double, double)> Arc(double x, double y, double r, double from, double to, int pieces) => Enumerable.Range(0, pieces + 1).Select(k => (from + (to - from) * k / pieces) * Math.PI / 180).Select(a => (x + r * Math.Cos(a), y + r * Math.Sin(a)));
        double inner = b.IsRound ? Radius(b) : 0, outer = inner + wall, middle = reach / 2, axis = b.IsRound ? outer : wall;
        double top = Math.Max(wall + b.Lip, axis + (b.IsRound ? 1 : 0)), tip = Math.Min(wall, Math.Max(top - axis, .5)) / 2;
        // The inside, from the plate to the lip
        result.Add((-bite, axis));
        if (b.IsRound) result.AddRange(Arc(middle, axis, inner, 180, 360, 32)); else result.AddRange(new[] { (0, wall), (reach, wall) });
        result.AddRange(new[] { (reach, top - tip), (reach + wall * .3, top), (reach + wall * .7, top), (reach + wall, top - tip) });
        if (b.IsRound)
        {
            result.AddRange(Arc(middle, axis, outer, 0, isBraced ? -45 : -90, isBraced ? 12 : 24));
            if (isBraced) { double q = outer * Math.Sqrt(.5); result.Add((-bite, axis - q - (middle + q + bite))); }
            else result.Add((-bite, 0));
        }
        else if (isBraced) result.AddRange(new[] { (reach + wall, 0.0), (-bite, -(reach + wall + bite)) });
        else result.AddRange(new[] { (reach + wall, wall * .4), (reach + wall * .6, 0.0), (-bite, 0.0) });
        double low = result.Min(q => q.Y);
        return Outlines.Clean(result.ConvertAll(q => (q.X, q.Y - low)));
    }
}

/// <summary>A clip for a DIN rail of 35 mm, as distance back from the plate and height. A leaf in front of the rail bends down when it snaps on.</summary>
public static class DinClip
{
    /// <summary>What the leaf and the slit take up of the plate, and the least height of the plate.</summary>
    public const double Low = 5, High = 39;
    const double Edge = -1.2, Rail = 35, Play = .3, Thin = 2.2, Slit = 1.8;

    /// <summary>Height of the middle of the rail.</summary>
    public const double Middle = Edge + Rail / 2;

    public static void AddTo(TriangleMesh mesh, BracketLayout layout)
    {
        double half = layout.Width / 2, plate = layout.Plate, top = Edge + Rail + Play, front = -plate - 12, leaf = -Slit;
        // The fixed hook goes behind the upper edge of the rail.
        Add(new() { (-BracketLayout.Bite, top), (1.3, top), (1.3, top - 1.9), (2, top - 1.9), (3.8, top - .4), (3.8, top + 1), (2, top + 3), (-BracketLayout.Bite, top + 3) });
        // Out from the plate, around, and back below it to a barb behind the lower edge
        Add(new()
        {
            (-plate + BracketLayout.Bite, 0), (-plate + BracketLayout.Bite, 3.6), (front, 3.6), (front - 2.6, 1), (front - 2.6, leaf - Thin + .8), (front - 1.8, leaf - Thin), (2.6, leaf - Thin), (3.6, leaf - Thin + 1),
            (3.6, Edge - .6), (1.9, Edge + 1.2), (1.3, Edge + 1.2), (1.3, leaf), (front, leaf), (front, 0)
        });
        void Add(Outline outline) => Solids.LeftToRight(mesh, Outlines.Clean(outline), null, -half, half);
    }
}

/// <summary>Jaws that go over the edge of a table or a shelf. A bolt in a nut presses from below.</summary>
static class EdgeJaws
{
    const double Upper = 7, Travel = 8;
    static double Lower(Bracket b) => Parts.Nut(b.ClampBolt).Height + 5;
    /// <summary>Height that is needed in addition to the thickness of the edge.</summary>
    public static double Extra(Bracket b) => Upper + Travel + Lower(b);

    public static void AddTo(TriangleMesh mesh, BracketLayout layout)
    {
        var b = layout.Bracket;
        double half = layout.Width / 2, bite = BracketLayout.Bite, top = layout.Height, low = top - b.Edge - Extra(b), deep = b.ClampDepth, thick = Lower(b);
        // The upper jaw is thicker at the plate, where the load is.
        Solids.LeftToRight(mesh, new() { (-bite, top - Upper), (deep, top - Upper), (deep, top - 2), (deep - 2, top), (-bite, top) }, null, -half, half);
        double at = deep * .6;
        var (flats, height) = Parts.Nut(b.ClampBolt);
        var plan = Outlines.Rectangle(new(-half, -bite, 2 * half, deep + bite));
        var nut = Enumerable.Range(0, 6).Select(k => k * Math.PI / 3).Select(a => ((flats + .3) / Math.Sqrt(3) * Math.Cos(a), at + (flats + .3) / Math.Sqrt(3) * Math.Sin(a))).ToList();
        Solids.Upright(mesh, plan, new[] { Shapes.Circle(0, at, b.ClampBolt / 2 + .25) }, low, low + thick - height);
        Solids.Upright(mesh, plan, new[] { nut }, low + thick - height - .1, low + thick);
        Solids.LeftToRight(mesh, new() { (-bite, low + thick - .1), (4, low + thick - .1), (-bite, low + thick + 4 + bite) }, null, -half, half);
    }

    /// <summary>Half the width that the nut needs.</summary>
    public static double Least(Bracket b) => Parts.Nut(b.ClampBolt).Flats * 1.16 + 6;

    /// <summary>A knob that is pressed onto the head of the bolt, as it is printed.</summary>
    public static TriangleMesh Knob(Bracket b)
    {
        var (flats, height) = Parts.Nut(b.ClampBolt);
        double r = flats * 1.25, tall = height + 3;
        var edge = Enumerable.Range(0, 96).Select(k => k * Math.PI / 48).Select(a => (r * (1 + .07 * Math.Cos(8 * a)) * Math.Cos(a), r * (1 + .07 * Math.Cos(8 * a)) * Math.Sin(a))).ToList();
        var hex = Enumerable.Range(0, 6).Select(k => k * Math.PI / 3).Select(a => ((flats + .2) / Math.Sqrt(3) * Math.Cos(a), (flats + .2) / Math.Sqrt(3) * Math.Sin(a))).ToList();
        var mesh = new TriangleMesh();
        // The bolt goes through, and its head is held in the hexagon.
        Solids.Upright(mesh, edge, new[] { Shapes.Circle(0, 0, b.ClampBolt / 2 + .2) }, 0, 3);
        Solids.Upright(mesh, edge, new[] { hex }, 2.9, tall);
        return mesh;
    }

    /// <summary>Where the knob is below the lower jaw.</summary>
    public static V3 KnobAt(BracketLayout layout) => new(0, layout.Bracket.ClampDepth * .6, layout.Height - layout.Bracket.Edge - Extra(layout.Bracket) - 14);
}
