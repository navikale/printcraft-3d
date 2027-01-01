namespace PrintCraft3D.Geometry;

/// <summary>What keeps a hinged lid closed, at the side opposite its hinge.</summary>
public enum LidLatchKind { None, Snap, SpringArm, Lever, Magnets }

public sealed record LidLatchDesign
{
    public LidLatchKind Kind { get; init; }
    public int Count { get; init; } = 1;
    public double Width { get; init; } = 24;
    public double MagnetDiameter { get; init; } = 6;
    public double MagnetThickness { get; init; } = 2;

    public static LidLatchDesign Limited(LidLatchDesign? d)
    {
        d ??= new();
        static double Clamp(double v, double low, double high, double usual) => double.IsFinite(v) ? Math.Clamp(v, low, high) : usual;
        return d with { Kind = Enum.IsDefined(d.Kind) ? d.Kind : default, Count = Math.Clamp(d.Count, 1, 2), Width = Clamp(d.Width, 16, 80, 24), MagnetDiameter = Clamp(d.MagnetDiameter, 3, 10, 6), MagnetThickness = Clamp(d.MagnetThickness, 1, 4, 2) };
    }
}

/// <summary>
/// Latches between a flat lid and a straight wall. As for hinges, places are given as distance out from the outside of the wall,
/// and height above the underside of the lid. Everything prints without support, with the lid upside down.
/// </summary>
public sealed record LidLatch
{
    const double Gap = .3, Grip = 1.4, ArmThickness = 1.4, CatchDown = 11.5, Hook = -CatchDown - Gap, ArmEnd = 16.5;
    const double LeverThickness = 2.4, LeverReach = 1.6, LeverGrip = 1.2, LeverLength = 19, Barrel = 2.6, AxleHole = 1, Lug = 3, Side = 1.2, Cover = .8, Apart = .2, RidgeDown = 1.4;

    readonly LidLatchDesign design;
    readonly double lid, into, over, play;
    /// <summary>The seam is in the middle of a wall that goes on above and below it, as in boxes with a deep lid. The rims stand out as far as the overhang, and nothing may be put into them.</summary>
    public bool IsBetweenHalves { get; init; }
    readonly int way;
    /// <summary>How far a curved wall falls back from the plane of its middle, at a distance along it. Null for a flat wall.</summary>
    public Func<double, double>? Recede { get; init; }
    /// <summary>The place that follows a curved wall, for snap ridges. Null for a flat wall.</summary>
    public Func<double, double, double, V3>? Bent { get; init; }
    Func<double, double, double, V3> Along(Func<double, double, double, V3> place) => Bent ?? place;

    LidLatch(LidLatchDesign design, double lid, double into, double over, int way, double play) => (this.design, this.lid, this.into, this.over, this.way, this.play) = (design, lid, into, over, way, play);

    /// <summary>A latch on the outside of a wall. Only snap ridges are inside.</summary>
    /// <param name="wall">Twice the depth to which parts reach into the wall.</param>
    /// <param name="overhang">How far the lid or a lip stands out from the wall.</param>
    /// <param name="inside">Thickness of the wall at the rim.</param>
    /// <param name="play">Gap between the inside of the wall and the step below the lid.</param>
    public static LidLatch Outside(LidLatchDesign design, double lid, double wall, double overhang, double inside, double play) =>
        design.Kind == LidLatchKind.Snap ? Inset(design, lid, wall, inside, play) : new(design, lid, wall / 2, overhang, 1, play);

    /// <summary>A latch that stays within the outline, for bins with close neighbors.</summary>
    /// <param name="inside">How far the wall and its lip reach into the bin.</param>
    public static LidLatch Inset(LidLatchDesign design, double lid, double wall, double inside, double play) => new(design, lid, wall / 2, inside, -1, play);

    public LidLatchKind Kind => design.Kind;
    double Pocket => design.MagnetDiameter / 2 + .1;
    double PocketDepth => design.MagnetThickness + .2;
    /// <summary>Where the magnets are, and where what holds them ends.</summary>
    public double PocketOut => over + Gap + Side + Pocket;
    double BlockOut => PocketOut + Pocket + Side;
    /// <summary>How far the lid hangs down around a magnet.</summary>
    double Hang => way < 0 ? PocketDepth : Math.Max(0, PocketDepth + Cover - lid);

    double ArmInside => over + Grip + Gap;
    double LeverInside => over + LeverReach + Gap;
    double LugReach => LeverInside + LeverThickness + 1.8;
    double LeverHook => lid + .2;
    double Axle => LeverHook - LeverLength;

    /// <summary>True if it stands out from the wall.</summary>
    public bool IsOutside => way > 0 && Kind is not (LidLatchKind.None or LidLatchKind.Snap);
    /// <summary>How far it stands out from the wall.</summary>
    public double Reach => !IsOutside ? 0 : Kind switch { LidLatchKind.SpringArm => ArmInside + ArmThickness + 1.5, LidLatchKind.Lever => LeverInside + LeverThickness + 2, _ => BlockOut };
    /// <summary>How far it reaches up from the seam between two halves.</summary>
    public double Above => Kind switch { LidLatchKind.SpringArm => lid + ArmInside + ArmThickness + into, LidLatchKind.Magnets => lid + BlockOut + into, LidLatchKind.Snap => 5 + play, _ => lid } + (Kind is LidLatchKind.SpringArm or LidLatchKind.Magnets ? Back : 0);

    /// <summary>Half the room along the wall.</summary>
    public double Half => design.Kind == LidLatchKind.Magnets ? Pocket + 2 : design.Width / 2;
    /// <summary>How far the latch reaches down below the lid.</summary>
    public double Below => design.Kind switch
    {
        LidLatchKind.SpringArm => Math.Max(ArmEnd + 1, CatchDown + over + into), LidLatchKind.Lever => LugReach + 3 - Axle + into,
        LidLatchKind.Magnets => Hang + Apart + PocketDepth + 1 + BlockOut, _ => RidgeDown + 1.6
    } + Back;
    double Back => Kind == LidLatchKind.Snap ? 0 : Recede?.Invoke(Half) ?? 0;
    /// <summary>How far it reaches into a bin from the outside of the wall.</summary>
    public double Into => way > 0 ? 0 : Kind == LidLatchKind.Magnets ? BlockOut : 0;

    /// <summary>The middles of the latches along a wall. None if it is too short.</summary>
    public double[] Places(double length)
    {
        if (length < 2 * Half + 1) return Array.Empty<double>();
        double middle = Math.Min(length / 2 - Half, Math.Max(length * .3, Half + 3));
        return design.Count < 2 || middle < Half + 2 ? new[] { 0.0 } : new[] { -middle, middle };
    }

    static Func<double, double, double, V3> FromAbove(Func<double, double, double, V3> place) => (u, d, z) => place(d, z, u);
    Outline Section(params (double D, double Z)[] points) => points.Select(q => (way * q.D, q.Z)).ToList();
    Outline Seen(double from, double to, double near, double far) => new() { (from, way * near), (to, way * near), (to, way * far), (from, way * far) };
    Outline PocketAt(double u) => Outlines.Ellipse(new(u - Pocket, way * PocketOut - Pocket, 2 * Pocket, 2 * Pocket), 32);

    public void AddToWall(TriangleMesh mesh, Func<double, double, double, V3> place, double u)
    {
        double from = u - Half, to = u + Half;
        switch (design.Kind)
        {
            case LidLatchKind.Snap:
                // A ridge with slopes of 45°, below which that of the lid snaps.
                AddRidge(-over + .3, -over - play + .05, -RidgeDown, from, to);
                return;
            case LidLatchKind.SpringArm:
                double grip = over + Grip, low = Grip - CatchDown;
                CurvedWall.Prism(mesh, new() { (-into, low - grip - into), (grip, low), (grip, -9.5), (over, -6.5), (-into, -6.5) }, CurvedWall.Rooted(place, Recede, low: low - grip - into), from + .3, to - .3, Recede is not null);
                return;
            case LidLatchKind.Lever:
                double start = Axle + 9, root = Axle - 3 - LugReach, nub = LeverInside + LeverThickness + .25;
                foreach (int side in new[] { -1, 1 })
                {
                    double outer = u + side * Half, inner = outer - side * Lug;
                    Solids.Prism(mesh, new() { (-into, root - into), (LugReach, root + LugReach), (LugReach, start), (-into, start) }, new[] { Circle(AxleHole) }, CurvedWall.Rooted(place, Recede, low: root - into), Math.Min(outer, inner), Math.Max(outer, inner));
                    // The closed lever snaps in behind these.
                    double tip = inner - side * .5;
                    Solids.Prism(mesh, Outlines.Rectangle(new(nub, Axle + 5, .8, 3.5)), null, place, Math.Min(outer - side, tip), Math.Max(outer - side, tip));
                }
                return;
            case LidLatchKind.Magnets:
                double top = -Hang - Apart, floor = top - PocketDepth;
                // The inner edge of a rim may slope down.
                Solids.Prism(mesh, Seen(from, to, IsBetweenHalves ? over - .4 : way > 0 ? -.15 : into, BlockOut), new[] { PocketAt(u) }, FromAbove(CurvedWall.Rooted(place, Recede)), floor - Gap, top);
                var carrier = IsBetweenHalves ? Section((Root, floor - 1 - BlockOut + Root), (BlockOut, floor - 1), (BlockOut, floor), (over - .4, floor), (over - .4, Math.Min(floor - 1, -4)), (Root, Math.Min(floor - 1, -4)))
                    : Section((Root, floor - 1 - BlockOut + Root), (BlockOut, floor - 1), (BlockOut, floor), (Root, floor));
                CurvedWall.Prism(mesh, carrier, CurvedWall.Rooted(place, Recede, low: floor - 1 - BlockOut + Root), from, to, Recede is not null);
                return;
        }

        void AddRidge(double inner, double tip, double z, double a, double b) => Ridge(mesh, Along(place), inner, tip, z, a, b, Bent is not null);
    }

    /// <summary>Where parts begin in the wall. Those inside of a bin start below its lip.</summary>
    double Root => way > 0 ? -into : into;

    static void Ridge(TriangleMesh mesh, Func<double, double, double, V3> place, double root, double tip, double z, double from, double to, bool isCurved)
    {
        double high = Math.Abs(tip - root);
        CurvedWall.Prism(mesh, new() { (root, z - high), (tip, z), (root, z + high) }, place, from, to, isCurved);
    }

    public void AddToLid(TriangleMesh mesh, Func<double, double, double, V3> place, double u)
    {
        double from = u - Half, to = u + Half;
        if (IsBetweenHalves) AddBetween(mesh, place, from, to);
        switch (design.Kind)
        {
            case LidLatchKind.Snap:
                // It reaches behind the ridge of the wall, which bends a little.
                Ridge(mesh, Along(place), -over - play - .3, -over - .08, -RidgeDown - .5, from, to, Bent is not null);
                return;
            case LidLatchKind.SpringArm:
                double inside = ArmInside, outside = inside + ArmThickness;
                CurvedWall.Prism(mesh, new() { (-1, 0), (over + 1, 0), (inside, -.7), (inside, Hook + Grip + Gap), (over + Gap, Hook + Gap), (over + Gap, Hook), (inside, Hook - 2), (inside + 1.5, -ArmEnd), (outside + 1.5, -ArmEnd), (outside, Hook - 2), (outside, lid), (-1, lid) }, CurvedWall.Rooted(place, Recede), from + .5, to - .5, Recede is not null);
                return;
            case LidLatchKind.Lever:
                // An edge that the lever hooks over
                double edge = over + LeverReach, thin = Math.Min(lid * .5, 1.2);
                CurvedWall.Prism(mesh, new() { (-1, 0), (edge - thin, 0), (edge, thin), (edge, lid), (-1, lid) }, CurvedWall.Rooted(place, Recede), from + Lug + .5, to - Lug - .5, Recede is not null);
                return;
            case LidLatchKind.Magnets:
                double ceiling = PocketDepth - Hang, near = over + Gap;
                Solids.Prism(mesh, Seen(from, to, near, BlockOut), new[] { PocketAt(u) }, FromAbove(place), -Hang, ceiling + Gap);
                // Within a bin, the lid itself closes the pocket.
                if (way < 0) return;
                Solids.Prism(mesh, Seen(from, to, -1, BlockOut), null, FromAbove(CurvedWall.Rooted(place, Recede)), ceiling, lid);
                Solids.Prism(mesh, Seen(from, to, -1, near + Side / 2), null, FromAbove(CurvedWall.Rooted(place, Recede)), 0, ceiling + Gap);
                return;
        }
    }

    /// <summary>What carries the latch in a deep lid, which is printed standing on its top. Slopes of 45° need no support.</summary>
    void AddBetween(TriangleMesh mesh, Func<double, double, double, V3> place, double from, double to)
    {
        if (Kind == LidLatchKind.Snap)
        {
            // A tongue that goes down inside of the wall, for the ridge.
            const double thick = 1.6, down = 3.2, root = .4;
            double near = -over - play, far = near - thick;
            CurvedWall.Prism(mesh, new() { (far, -down), (near, -down), (near, .4), (root - over, .8 + play), (root - over, 1.5 + play + root + thick), (far, 1.5) }, Along(place), from, to, Bent is not null);
        }
        else if (Kind is LidLatchKind.SpringArm or LidLatchKind.Magnets)
        {
            double end = Kind == LidLatchKind.Magnets ? BlockOut : ArmInside + ArmThickness, aside = Kind == LidLatchKind.Magnets ? 0 : .5;
            CurvedWall.Prism(mesh, new() { (-into, lid - .3), (end, lid - .3), (end, lid), (-into, lid + end + into) }, CurvedWall.Rooted(place, Recede, high: lid + end + into), from + aside, to - aside, Recede is not null);
        }
    }

    /// <summary>The loose lever of a latch. Null for other kinds.</summary>
    /// <param name="place">Null for lying on its side, as it is printed.</param>
    public TriangleMesh? Lever(Func<double, double, double, V3>? place, double u)
    {
        if (design.Kind != LidLatchKind.Lever) return null;
        place ??= (d, z, along) => new(d, z, along);
        double half = Half - Lug - Gap, inside = LeverInside, outside = inside + LeverThickness, tip = over + LeverReach - LeverGrip, hook = LeverHook, end = Axle + 1.7;
        var mesh = new TriangleMesh();
        Solids.Prism(mesh, Circle(Barrel), new[] { Circle(AxleHole) }, place, u - half, u + half);
        // The tab at the end is pulled to open the latch. Its inside leads the edge of the lid in.
        Solids.Prism(mesh, new() { (outside, hook + 2), (outside + 2, hook + 4), (outside + 2, hook + 5), (outside + .5, hook + 5), (inside, hook + 2.4), (tip, hook + .8), (tip, hook), (inside, hook), (inside, end), (outside, end) }, null, place, u - half, u + half);
        return mesh;
    }

    /// <summary>The printed axle of a lever. Null for other kinds.</summary>
    /// <param name="place">Null for lying on its flat side, as it is printed.</param>
    public TriangleMesh? Pin(Func<double, double, double, V3>? place, double u) => design.Kind == LidLatchKind.Lever ? AxlePin.Create(place, LeverInside + LeverThickness / 2, Axle, u - Half, u + Half, true) : null;

    /// <summary>What to do with the parts of the latches, for guides. Null if nothing.</summary>
    public string? Guide(int count) => design.Kind switch
    {
        LidLatchKind.Lever => $"Put {(count == 1 ? "the latch lever" : "each latch lever")} between its lugs and push its printed pin through as the axle. {AxlePin.Instead(design.Width)}",
        LidLatchKind.Magnets => $"Glue {2 * count} magnets of {design.MagnetDiameter:0.##} × {design.MagnetThickness:0.##} mm into the pockets of the latch, so that those in the lid attract those below.",
        _ => null
    };

    Outline Circle(double radius) => Outlines.Ellipse(new(LeverInside + LeverThickness / 2 - radius, Axle - radius, 2 * radius, 2 * radius), 32);
}

public static class HingeSides
{
    public static HingeSide Opposite(this HingeSide side) => side switch { HingeSide.Back => HingeSide.Front, HingeSide.Front => HingeSide.Back, HingeSide.Left => HingeSide.Right, HingeSide.Right => HingeSide.Left, _ => HingeSide.None };
}
