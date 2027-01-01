using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Domain;

public enum PocketForm { Rectangle, Round, Slot, Hexagon, Triangle, Corner }

/// <summary>Pockets of simple forms. They are drawn anew for every size, so round corners and ends stay round.</summary>
public static class PocketForms
{
    public const double LeastSize = 4;

    /// <summary>The outline around the origin.</summary>
    /// <param name="radius">Of the corners of rectangles and L-shapes. 0 for the usual one.</param>
    public static Outline Outline(PocketForm form, double width, double length, double radius = 0)
    {
        var area = new Rect2(-width / 2, -length / 2, width, length);
        double thin = Math.Min(width, length), arm = thin * .35;
        // Rounding takes the tips away, so the form is stretched to its size after that.
        Outline Stretched(params (double X, double Y)[] points)
        {
            var round = Polygons.RoundPolygon(points.Select(q => (q.X * width / 2, q.Y * length / 2)).ToList(), Math.Min(2, thin / 8), 6);
            var size = Polygons.Bounds(round);
            return round.ConvertAll(q => ((q.X - size.X) / size.Width * width + area.X, (q.Y - size.Y) / size.Height * length + area.Y));
        }
        return form switch
        {
            PocketForm.Round => Outlines.Ellipse(area, 96),
            PocketForm.Slot => Polygons.RoundPolygon(Outlines.Rectangle(area), thin * .4999, 16),
            PocketForm.Hexagon => Stretched((1, -.5), (1, .5), (0, 1), (-1, .5), (-1, -.5), (0, -1)),
            PocketForm.Triangle => Stretched((-1, -1), (1, -1), (0, 1)),
            PocketForm.Corner => Polygons.RoundPolygon(new Outline { (area.X, area.Y), (area.Right, area.Y), (area.Right, area.Y + arm), (area.X + arm, area.Y + arm), (area.X + arm, area.Bottom), (area.X, area.Bottom) }, radius > 0 ? radius : Math.Min(2, arm / 3), radius > 0 ? 12 : 6),
            _ => Polygons.RoundPolygon(Outlines.Rectangle(area), radius > 0 ? Math.Min(radius, thin * .4999) : Math.Min(2, thin / 4), radius > 0 ? 12 : 6)
        };
    }

    /// <summary>The size of a thing as it was drawn or traced, before it is turned.</summary>
    public static Rect2 SizeOf(TracedItem item) => item.Edge.Count == 0 ? default : Polygons.Bounds(TracedInset.ToOutline(item.Edge));

    /// <summary>A pocket with another size. Its middle stays where it is.</summary>
    public static TracedItem Sized(TracedItem item, double width, double length)
    {
        var size = SizeOf(item);
        if (size.Width <= 0 || size.Height <= 0) return item;
        (width, length) = (Math.Max(LeastSize, width), Math.Max(LeastSize, length));
        (double X, double Y) Place((double X, double Y) q) => ((q.X - size.X - size.Width / 2) * width / size.Width, (q.Y - size.Y - size.Height / 2) * length / size.Height);
        IReadOnlyList<double> Stretched(IReadOnlyList<double> points) => TracedInset.ToPoints(TracedInset.ToOutline(points).ConvertAll(Place));
        return item with
        {
            Edge = item.Form is { } form ? TracedInset.ToPoints(Outline(form, width, length)) : Stretched(item.Edge),
            Holes = item.Holes.Select(Stretched).ToArray(), Kept = item.Kept.Select(a => a.Select(Stretched).ToArray()).ToArray(),
            Grabs = item.Grabs.Select(g => g with { X = Place((g.X, g.Y)).X, Y = Place((g.X, g.Y)).Y }).ToArray()
        };
    }

    /// <summary>A pocket of which one side or corner was dragged, while the opposite one stays where it is.</summary>
    /// <param name="across">Which side: -1 for the left, 1 for the right as seen along the turned pocket, 0 for neither.</param>
    /// <param name="along">The same for the lower and the upper side.</param>
    public static TracedItem Dragged(TracedItem item, int across, int along, double width, double length)
    {
        var size = SizeOf(item);
        var sized = Sized(item, width, length);
        var now = SizeOf(sized);
        double a = item.Turn * Math.PI / 180, x = across * (now.Width - size.Width) / 2, y = along * (now.Height - size.Height) / 2;
        return sized with { X = Math.Round(item.X + x * Math.Cos(a) - y * Math.Sin(a), 3), Y = Math.Round(item.Y + x * Math.Sin(a) + y * Math.Cos(a), 3) };
    }
}
