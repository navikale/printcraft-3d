using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>
/// What holds the sleeves of drawers on each other. Sleeves are printed standing on their back, so everything runs from there to the front. The front
/// of a sleeve is at Y = 0, its left lower corner at the origin.
/// </summary>
sealed class SleeveJoint
{
    const double Overlap = .3, High = 1.8, Half = 3, Slope = 1.2, FrontWall = 2;
    /// <summary>A bump drops into a dent close to the front, at the end of the way.</summary>
    const double ClickAt = 6, ClickHold = .3, Dent = .55, DentHalf = 1.7;
    const double Catch = 2, Grip = 1.2, Tab = 5, Root = 5, LeastBelow = 13;

    readonly StackFrame f;
    readonly DrawerStyle style;
    readonly BinDesign bin;
    readonly double wall, corner, shared;

    public SleeveJoint(StackFrame frame, DrawerStyle style, BinDesign bin, double shared)
    {
        (f, this.style, this.bin, this.shared) = (frame, style, bin, shared);
        (wall, corner) = (Math.Max(1.2, f.Wall), Corner(f, bin));
    }

    double Play => style.Link.Play;
    /// <summary>Depth of a groove.</summary>
    double Deep => High + Play;
    double Depth => f.Depth;

    public static double Corner(StackFrame f, BinDesign bin) => Math.Min(f.CornerRadius, bin.Height * .35);
    public static double SharedCorner(StackProject p) => p.Bins.Select(b => Corner(p.Frame, b)).Append(0).Max();

    /// <summary>Thickness of the bottom and the top of a sleeve.</summary>
    public static (double Bottom, double Top) Thickness(DrawerStyle style, double wall)
    {
        double groove = wall + High + style.Link.Play, pocket = Math.Max(wall, style.Link.MagnetThickness + .9);
        return style.Joint switch { StackJoint.Magnets => (pocket, pocket), StackJoint.Keys => (groove, groove), _ => (groove, wall) };
    }

    // ---- What has room

    /// <summary>The height that sleeves need for latches at their sides.</summary>
    /// <param name="hasNeighbors">They also leave the middle of the sides to the joints with neighbors.</param>
    public static double LeastForLatches(double shared, bool hasNeighbors)
    {
        double above = shared + .5 + Catch + 1.2 + Tab + .5, below = Math.Max(shared + 1, LeastBelow) + Root;
        return hasNeighbors ? 2 * (Math.Max(above, below) + SideRail.Half + 1) : above + below;
    }

    static double PocketRadius(DrawerStyle style) => (style.Link.MagnetDiameter + style.Link.Play) / 2;
    /// <summary>Half the width of the flat piece at the top and the bottom.</summary>
    static double Flat(StackFrame f, BinDesign bin) => f.Width / 2 - Corner(f, bin);
    public static bool FitsMagnets(StackFrame f, DrawerStyle style, BinDesign bin) => Flat(f, bin) >= 2 * PocketRadius(style) + 4 && f.Depth >= 4 * PocketRadius(style) + 30;

    // ---- The sleeve

    public static Outline Rounded(Rect2 r, double radius)
    {
        const int steps = 12;
        var result = new Outline();
        foreach (var (x, y, start) in new[] { (r.Right - radius, r.Bottom - radius, 0), (r.X + radius, r.Bottom - radius, 1), (r.X + radius, r.Y + radius, 2), (r.Right - radius, r.Y + radius, 3) })
            for (int k = 0; k <= steps; k++)
            {
                double a = (start + (double)k / steps) * Math.PI / 2;
                result.Add((x + radius * Math.Cos(a), y + radius * Math.Sin(a)));
            }
        return result;
    }

    double[] Rails => new[] { -1, 1 }.Select(side => f.Width / 2 + side * Math.Max(0, Flat(f, bin)) * .6).ToArray();

    /// <summary>A groove as seen from the front, from its left to its right end. The place of the surface is 0, and its depth goes up.</summary>
    IEnumerable<(double X, double Z)> Groove(double x, bool isDeep)
    {
        double half = Half + Play;
        if (style.Joint is StackJoint.Loose or StackJoint.SpringArm) return new[] { (x - half - Slope, 0.0), (x - half, Deep), (x + half, Deep), (x + half + Slope, 0) };
        double wide = half + Slope;
        return isDeep ? new[] { (x - half, 0.0), (x - wide, Deep), (x - wide, Deep + Dent), (x + wide, Deep + Dent), (x + wide, Deep), (x + half, 0) } : new[] { (x - half, 0.0), (x - wide, Deep), (x + wide, Deep), (x + half, 0) };
    }

    /// <summary>The outside of the sleeve, with what is cut into its underside and its top.</summary>
    Outline Outside(IEnumerable<(double X, double Z)>? below, IEnumerable<(double X, double Z)>? above)
    {
        var around = Rounded(new(0, 0, f.Width, bin.Height), corner);
        // The underside runs from the left to the right between the third and the fourth corner, and the top back between the first and the second.
        int bottom = around.FindLastIndex(q => q.X < f.Width / 2 && q.Y < 1e-6);
        if (below is not null) around.InsertRange(bottom + 1, below);
        int top = around.FindIndex(q => q.X < f.Width / 2 && q.Y > bin.Height - 1e-6);
        if (above is not null) around.InsertRange(top, above.Reverse().Select(q => (q.X, bin.Height - q.Z)));
        return around;
    }

    public TriangleMesh Sleeve(Outline inside, bool hasBelow, bool hasAbove)
    {
        var mesh = new TriangleMesh();
        double back = Depth - wall;
        var joint = style.Joint;
        void Shell(Outline outside, double from, double to) => Solids.FrontToBack(mesh, outside, new[] { inside }, from, to);
        Outline Cut(bool isDeep) => Outside(hasBelow ? Rails.SelectMany(x => Groove(x, isDeep)) : null, hasAbove && joint == StackJoint.Keys ? Rails.SelectMany(x => Groove(x, isDeep)) : null);
        var whole = Outside(null, null);
        // Where less is cut away, a piece ends exactly, and what is beside it reaches a little into it.
        switch (joint)
        {
            case StackJoint.Loose or StackJoint.SpringArm:
                Shell(whole, 0, FrontWall);
                Shell(Cut(false), FrontWall - Overlap, back + Overlap);
                break;
            case StackJoint.RailClick or StackJoint.Keys:
                Shell(Cut(false), 0, ClickAt - DentHalf);
                Shell(Cut(true), ClickAt - DentHalf - Overlap, ClickAt + DentHalf + Overlap);
                Shell(Cut(false), ClickAt + DentHalf, joint == StackJoint.Keys ? KeyEnd + Overlap : back + Overlap);
                if (joint == StackJoint.Keys) Shell(whole, KeyEnd, back + Overlap);
                break;
            case StackJoint.Magnets when FitsMagnets(f, style, bin) && (hasBelow || hasAbove):
                AddPockets(mesh, inside, hasBelow, hasAbove);
                break;
            default:
                Shell(joint == StackJoint.Magnets ? whole : Cut(false), 0, back + Overlap);
                break;
        }
        // The back closes the grooves. A sleeve stops when it meets the ends of the rails.
        Solids.FrontToBack(mesh, whole, null, back, Depth);
        if (hasAbove && joint is StackJoint.Rail or StackJoint.RailClick or StackJoint.Loose or StackJoint.SpringArm) foreach (double x in Rails) AddRail(mesh, x);
        if (joint == StackJoint.SpringArm) AddLatches(mesh, hasBelow, hasAbove);
        return mesh;
    }

    void AddRail(TriangleMesh mesh, double x)
    {
        double top = bin.Height, tip = top + High;
        if (style.Joint is StackJoint.Loose or StackJoint.SpringArm)
        {
            Solids.FrontToBack(mesh, new() { (x - Half - Slope, top - Overlap), (x + Half + Slope, top - Overlap), (x + Half + Slope, top), (x + Half, tip), (x - Half, tip), (x - Half - Slope, top) }, null, FrontWall + Play, Depth - wall - Play);
            return;
        }
        Solids.FrontToBack(mesh, new() { (x - Half, top - Overlap), (x + Half, top - Overlap), (x + Half, top), (x + Half + Slope, tip), (x - Half - Slope, tip), (x - Half, top) }, null, 0, Depth - wall - Play);
        if (style.Joint == StackJoint.RailClick) AddBump(mesh, x, tip, 1);
    }

    /// <summary>A bump on a rail or a key.</summary>
    /// <param name="way">1 if it points up, -1 for down.</param>
    void AddBump(TriangleMesh mesh, double x, double z, int way)
    {
        double high = way * (Play + ClickHold);
        Solids.LeftToRight(mesh, new() { (ClickAt - 1.9, z - way * .5), (ClickAt - 1.9, z), (ClickAt - .4, z + high), (ClickAt + .4, z + high), (ClickAt + 1.9, z), (ClickAt + 1.9, z - way * .5) }, null, x - Half, x + Half);
    }

    // ---- Keys

    /// <summary>Where the grooves of keys end. Longer keys would not stand safely while printing.</summary>
    double KeyEnd => Math.Min(50, Depth - wall - 4);

    /// <summary>Two keys that are pushed in from the front, between this sleeve and the next one.</summary>
    public IEnumerable<TriangleMesh> Keys()
    {
        foreach (double x in Rails)
        {
            var mesh = new TriangleMesh();
            double z = bin.Height, wide = Half + Slope;
            Solids.FrontToBack(mesh, new() { (x - wide, z - High), (x + wide, z - High), (x + Half, z), (x + wide, z + High), (x - wide, z + High), (x - Half, z) }, null, .2, KeyEnd - Play);
            AddBump(mesh, x, z + High, 1);
            AddBump(mesh, x, z - High, -1);
            yield return mesh;
        }
    }

    // ---- Magnets

    /// <summary>How many magnets go into each of two sleeves that stand on each other.</summary>
    public const int MagnetsPerSide = 4;

    /// <summary>The shell gets a flat recess, and a plate with round holes fills it.</summary>
    void AddPockets(TriangleMesh mesh, Outline inside, bool hasBelow, bool hasAbove)
    {
        double r = PocketRadius(style), deep = style.Link.MagnetThickness + .1, flat = Flat(f, bin) - .5, middle = f.Width / 2, back = Depth - wall;
        var recess = new[] { (middle - flat, 0.0), (middle - flat, deep), (middle + flat, deep), (middle + flat, 0) };
        Solids.FrontToBack(mesh, Outside(hasBelow ? recess : null, hasAbove ? recess : null), new[] { inside }, 0, back + Overlap);
        var plate = Outlines.Rectangle(new(middle - flat - Overlap, 0, 2 * (flat + Overlap), back + Overlap));
        double aside = flat - r - 1.5;
        var holes = new[] { -aside, aside }.SelectMany(x => new[] { r + 6, back - r - 6 }.Select(y => Outlines.Ellipse(new(middle + x - r, y - r, 2 * r, 2 * r), 40))).ToList();
        if (hasBelow) Solids.Upright(mesh, plate, holes, 0, deep + .1);
        if (hasAbove) Solids.Upright(mesh, plate, holes, bin.Height - deep - .1, bin.Height);
    }

    // ---- Latches

    /// <summary>
    /// Spring arms at both sides hook over catches of the next sleeve. They are at the back, on the print bed. That is also where a sleeve would lift
    /// when its open drawer is heavy.
    /// </summary>
    void AddLatches(TriangleMesh mesh, bool hasBelow, bool hasAbove)
    {
        double from = Depth - Math.Min(f.LatchWidth, Depth * .6), low = shared + .5, top = low + Catch + 1, height = bin.Height;
        if (height < LeastForLatches(shared, false)) return;
        void Add(Outline section, double start)
        {
            Solids.FrontToBack(mesh, section.ConvertAll(q => (f.Width + q.X, q.Y)), null, start, Depth);
            Solids.FrontToBack(mesh, section.ConvertAll(q => (-q.X, q.Y)), null, start, Depth);
        }
        if (hasBelow) Add(new() { (-wall / 2, low), (0, low), (Catch, low + Catch), (Catch, top), (-wall / 2, top) }, from + .5);
        if (!hasAbove) return;
        double start = height - Math.Max(shared + 1, LeastBelow), hook = height + top + .2, inner = Catch + .3, outer = inner + Math.Clamp((hook - start) / 9, 1.2, 2), tip = Catch - Grip;
        Add(new()
        {
            (-wall / 2, start - Root), (outer, start - Root), (outer, hook + 2), (outer + 2, hook + 4), (outer + 2, hook + Tab), (outer + .5, hook + Tab), (inner, hook + 2.4), (tip, hook + .8), (tip, hook), (inner, hook), (inner, start), (-wall / 2, start)
        }, from);
    }
}
