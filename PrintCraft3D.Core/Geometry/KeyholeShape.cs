namespace PrintCraft3D.Geometry;

/// <summary>A keyhole at a back, which hangs something on the head of a screw.</summary>
public static class KeyholeShape
{
    /// <summary>Radius of the opening for the head of a screw.</summary>
    public static double Head(double screw) => screw * 1.15;
    /// <summary>How far the slot goes up.</summary>
    public static double Up(double screw) => screw * 2;

    /// <summary>A round hole for the head of a screw with a slot above it, and the hollow behind that.</summary>
    /// <param name="y">Height of the middle of the round hole.</param>
    public static (Outline Opening, Outline Hollow) Outlines(double x, double y, double screw = 4)
    {
        double head = Head(screw), neck = screw / 2 + .3, up = Up(screw), meet = Math.Asin(neck / head);
        IEnumerable<(double, double)> Arc(double middle, double r, double from, double to) => Enumerable.Range(0, 25).Select(k => from + (to - from) * k / 24).Select(a => (x + r * Math.Cos(a), middle + r * Math.Sin(a)));
        var opening = Arc(y, head, Math.PI / 2 + meet, 2.5 * Math.PI - meet).Concat(Arc(y + up, neck, 0, Math.PI)).ToList();
        var hollow = Arc(y, head, Math.PI, 2 * Math.PI).Concat(Arc(y + up, head, 0, Math.PI)).ToList();
        return (opening, hollow);
    }
}
