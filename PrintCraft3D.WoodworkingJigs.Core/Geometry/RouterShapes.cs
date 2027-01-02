using PrintCraft3D.Geometry;

namespace PrintCraft3D.WoodworkingJigs.Geometry;

/// <summary>The edge of a template, worked out from what shall be cut, the bit and what guides it.</summary>
static class RouterShapes
{
    /// <summary>From the cut to the template.</summary>
    public static double Offset(Routing r) => (r.Guide - r.Bit) / 2;

    /// <summary>The smallest radius that a corner can get.</summary>
    public static double LeastRadius(Routing r, RouterUse use) => use switch
    {
        // A bit cannot cut a sharp corner on the inside, and a guide rolls around those on the outside.
        RouterUse.Opening => r.Bit / 2, RouterUse.Around => Offset(r), _ => Math.Max(r.Bit / 2, Offset(r))
    };

    /// <summary>The radius of the corners that are really cut.</summary>
    public static double Radius(Routing r) => r.Shape switch
    {
        RouterShape.Rectangle => Math.Min(Math.Max(r.Radius, LeastRadius(r, r.Use)), Math.Min(r.Width, r.Depth) / 2),
        RouterShape.Polygon => Math.Min(Math.Max(r.Radius, LeastRadius(r, r.Use)), r.Width / 2 * .95),
        RouterShape.Corner => Math.Max(r.Radius, Offset(r) + 1),
        RouterShape.Slot => Math.Min(r.Width, r.Depth) / 2, _ => r.Width / 2
    };

    /// <summary>The shape around the origin.</summary>
    /// <param name="grown">How much larger it is at every side than what is cut.</param>
    public static Outline Around(Routing r, double grown)
    {
        double w = r.Width / 2 + grown, d = r.Depth / 2 + grown, radius = Math.Max(0, Radius(r) + grown);
        switch (r.Shape)
        {
            case RouterShape.Circle: return Outlines.Ellipse(new(-w, -w, 2 * w, 2 * w), 144);
            case RouterShape.Polygon:
                // One side lies in front.
                double far = w / Math.Cos(Math.PI / r.Sides);
                var corners = Enumerable.Range(0, r.Sides).Select(k => -Math.PI / 2 + (k + .5) * 2 * Math.PI / r.Sides).Select(a => (far * Math.Cos(a), far * Math.Sin(a))).ToList();
                return Arcs(corners, radius);
            default: return Arcs(Outlines.Rectangle(new(-w, -d, 2 * w, 2 * d)), Math.Min(radius, Math.Min(w, d) - .005));
        }
    }

    /// <summary>Puts an exact arc at every corner of a polygon that turns to the left and bulges everywhere.</summary>
    public static Outline Arcs(Outline corners, double radius)
    {
        if (radius < .01) return corners;
        var result = new Outline();
        for (int i = 0; i < corners.Count; i++)
        {
            var (p, q, s) = (corners[(i + corners.Count - 1) % corners.Count], corners[i], corners[(i + 1) % corners.Count]);
            double a = Math.Atan2(q.Y - p.Y, q.X - p.X), b = Math.Atan2(s.Y - q.Y, s.X - q.X), turn = b - a;
            while (turn <= 0) turn += 2 * Math.PI;
            double back = radius * Math.Tan(turn / 2);
            // The middle of the arc is to the left of the edge.
            var (x, y) = (q.X - back * Math.Cos(a) - radius * Math.Sin(a), q.Y - back * Math.Sin(a) + radius * Math.Cos(a));
            int steps = Math.Max(3, (int)Math.Ceiling(turn / (Math.PI / 48)));
            for (int k = 0; k <= steps; k++) { double at = a - Math.PI / 2 + turn * k / steps; result.Add((x + radius * Math.Cos(at), y + radius * Math.Sin(at))); }
        }
        return Outlines.Clean(result);
    }
}
