using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>
/// The part between a sleeve and a drawer that opens all the way. It is a channel around the drawer. Its upper edges reach over the sides of the drawer,
/// so the drawer cannot tip out. A ridge in the sleeve runs in a groove below the carriage until it meets a catch in the middle. In the same way, a ridge
/// on the carriage stops the drawer. Catch and ridge are on tongues that give way when the parts are put together.
/// It is printed standing on its back end, like the sleeve.
/// </summary>
sealed class Carriage
{
    /// <summary>The groove for a ridge, and what is left above it.</summary>
    public const double Groove = 1.3, Skin = 1.6, GrooveHalf = 6.5;
    const double Side = 2, Bottom = Groove + Skin, Overlap = .3, Slit = .8, RidgeHigh = 1, Notch = 8, RidgeEnd = 12.5, SleeveStop = 5, OverSide = .8, LeastWall = 1.2;

    readonly Rect2 outside;
    readonly double radius, play, from, to, tongue, over, sleeveFloor;

    /// <param name="inside">The inside of the sleeve, as seen from the front.</param>
    /// <param name="corner">Radius of its corners.</param>
    /// <param name="from">Where the carriage begins, behind the front plate.</param>
    /// <param name="drawerBack">Where the drawer ends.</param>
    /// <param name="side">Thickness of the sides of the drawer.</param>
    public Carriage(Rect2 inside, double corner, double clearance, double from, double drawerBack, double side)
    {
        // Less play than the front has, since it makes an open drawer hang down.
        play = Math.Min(clearance, .35);
        (outside, radius, sleeveFloor) = (inside.Inflate(-play), Math.Max(.3, corner - play), inside.Y);
        (this.from, to, over) = (from, drawerBack + .4, play + side + OverSide);
        // The inside of the back wall comes to the front of the sleeve.
        Half = (drawerBack - side + 1) / 2;
        tongue = Math.Clamp(2 * Half * .21, 14, 20);
        Slope = Math.Max(.5, radius + Side * Math.Sqrt(2) - Side - Bottom);
        // The upper edges are thick enough where the corners are round.
        Ledge = Math.Min(outside.Bottom - 2, outside.Bottom - radius + Beside(Side - LeastWall));
        Room = new(outside.X + Side + play, outside.Y + Bottom + play, outside.Width - 2 * (Side + play), Ledge - play - (outside.Y + Bottom + play));
    }

    /// <summary>How far the carriage comes out of the sleeve, and the drawer out of the carriage.</summary>
    public double Half { get; }
    /// <summary>The outside of the drawer.</summary>
    public Rect2 Room { get; }
    /// <summary>Size of the slopes at its lower corners.</summary>
    public double Slope { get; }
    double Ledge { get; }
    double Middle => outside.X + outside.Width / 2;
    double CatchAt => from + SleeveStop + Half;

    /// <summary>Where the groove below the drawer begins, and where it ends at the ridge of the carriage.</summary>
    public (double From, double To) DrawerGroove => (from + Notch - 1, from + RidgeEnd + Half);

    /// <summary>Height of a rounded corner above its lower end, at a distance from the side.</summary>
    double Beside(double x) => x >= radius ? radius : Math.Sqrt(radius * radius - (radius - x) * (radius - x));

    /// <summary>What is missing for a carriage. Null if there is room.</summary>
    public static string? Obstacle(double half, double flat, double height) =>
        half < 35 ? "it is not deep enough for a carriage. It needs a depth of about 85 mm." : flat < 2 * GrooveHalf + 6 ? "it is too narrow for a carriage, or its corners are too round." : height < 10 ? "it is too low for a carriage." : null;

    static List<(double Y, double Z)> Ridge(double end, double floor, double high) => new() { (end - 4, floor - Overlap), (end, floor - Overlap), (end, floor), (end - .5, floor + high), (end - 1.5, floor + high), (end - 4, floor) };

    /// <summary>The ridge on the floor of the sleeve.</summary>
    public void AddStop(TriangleMesh sleeve) => Solids.LeftToRight(sleeve, Ridge(from + SleeveStop, sleeveFloor, play + RidgeHigh), null, Middle - 5, Middle + 5);

    public TriangleMesh Build()
    {
        var mesh = new TriangleMesh();
        double floor = outside.Y + Bottom, under = outside.Y + Groove;
        foreach (int way in new[] { -1, 1 })
        {
            // From the groove along the underside, up the side, over its upper edge, and back on the inside
            double X(double aside) => way < 0 ? outside.X + aside : outside.Right - aside;
            double end = Side + over;
            var half = new Outline { (Middle + way * GrooveHalf, outside.Y) };
            for (int k = 0; k <= 12; k++) half.Add((X(radius - radius * Math.Sin(k * Math.PI / 24)), outside.Y + radius - radius * Math.Cos(k * Math.PI / 24)));
            for (int k = 0; k <= 12; k++)
                if (radius - radius * Math.Cos(k * Math.PI / 24) is var aside && aside < end) half.Add((X(aside), outside.Bottom - radius + radius * Math.Sin(k * Math.PI / 24)));
            half.AddRange(new[] { (X(end), outside.Bottom - radius + Beside(end)), (X(end), Ledge), (X(Side), Ledge), (X(Side), floor + Slope), (X(Side + Slope), floor), (Middle + way * GrooveHalf, floor) });
            half = Outlines.Clean(half);
            if (Polygons.SignedArea(half) < 0) half.Reverse();
            Solids.FrontToBack(mesh, half, null, from, to);
        }
        void Plate(double a, double b, double aside) => Solids.FrontToBack(mesh, Outlines.Rectangle(new(Middle - aside, under, 2 * aside, Skin)), null, a, b);
        // The tongues end freely at their front, and grow out of what is behind them.
        double first = from + Notch, second = CatchAt;
        Plate(first + tongue, second - Slit, GrooveHalf + Overlap);
        Plate(second + tongue, to, GrooveHalf + Overlap);
        Plate(first, first + tongue + Overlap, GrooveHalf - Slit);
        Plate(second, second + tongue + Overlap, GrooveHalf - Slit);
        Solids.LeftToRight(mesh, Ridge(from + RidgeEnd, floor, play + RidgeHigh), null, Middle - 5, Middle + 5);
        Solids.LeftToRight(mesh, new() { (second, outside.Y), (second + 2, outside.Y), (second + 2 + Groove, under), (second + 2 + Groove, under + Overlap), (second, under + Overlap) }, null, Middle - 5, Middle + 5);
        return mesh;
    }
}
