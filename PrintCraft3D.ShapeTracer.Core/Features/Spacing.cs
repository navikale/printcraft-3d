using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Features;

/// <summary>The wall between a cutout and the closest other one.</summary>
/// <param name="Width">Negative where both overlap.</param>
/// <param name="From">At the cutout that is moved.</param>
/// <param name="To">At the other one.</param>
public readonly record struct Wall(double Width, (double X, double Y) From, (double X, double Y) To);

/// <summary>Keeps cutouts of any form at a distance to each other, also round and slanted ones, which have no edges that <see cref="Snapping"/> could use.</summary>
public sealed class Spacing
{
    readonly List<(Outline Outline, Rect2 Bounds)> others;
    readonly double gap;

    public Spacing(IEnumerable<Outline> others, double gap) => (this.others, this.gap) = (others.Where(o => o.Count >= 3).Select(o => (o, Polygons.Bounds(o))).ToList(), gap);

    /// <summary>The thinnest wall around a cutout. Null if nothing is within a distance.</summary>
    public Wall? Thinnest(IReadOnlyList<Outline> own, double within)
    {
        Wall? best = null;
        double least = within;
        foreach (var outline in own.Where(o => o.Count >= 3))
        {
            var bounds = Polygons.Bounds(outline);
            foreach (var (other, area) in others)
            {
                double x = Math.Max(area.X - bounds.Right, bounds.X - area.Right), y = Math.Max(area.Y - bounds.Bottom, bounds.Y - area.Bottom);
                if (Math.Max(x, y) > least) continue;
                // The closest places of two outlines that do not cross are at a corner of one of them.
                foreach (var q in outline) Check(q, other, isOwn: true);
                foreach (var q in other) Check(q, outline, isOwn: false);
            }
        }
        return best;

        void Check((double X, double Y) q, Outline line, bool isOwn)
        {
            var on = Shapes.OutlineEdits.Nearest(line, q).At;
            double distance = Outlines.Length(on, q);
            if (Outlines.Contains(line, q)) distance = -distance;
            if (distance >= least) return;
            (least, best) = (distance, isOwn ? new(distance, q, on) : new(distance, on, q));
        }
    }

    /// <summary>How far to move a cutout so that it is just at the distance to the closest others. Null if it is not near enough to that.</summary>
    /// <param name="reach">The most to move it.</param>
    /// <param name="canX">False to leave it where it is from left to right.</param>
    public (double X, double Y)? Settled(IReadOnlyList<Outline> own, double reach, bool canX = true, bool canY = true)
    {
        double x = 0, y = 0;
        for (int i = 0; i < 12; i++)
        {
            var moved = own.Select(o => Outlines.Translate(o, x, y)).ToList();
            if (Thinnest(moved, gap + reach) is not { } wall) return null;
            double off = gap - wall.Width;
            if (Math.Abs(off) < .005) return (x, y);
            double dx = wall.From.X - wall.To.X, dy = wall.From.Y - wall.To.Y, length = Math.Sqrt(dx * dx + dy * dy);
            if (length < 1e-6) return null;
            // Out of the other one, if it is within.
            (dx, dy) = wall.Width < 0 ? (-dx / length, -dy / length) : (dx / length, dy / length);
            if (!canX) dx = 0;
            if (!canY) dy = 0;
            double can = dx * dx + dy * dy;
            // Across the only way that is free, nothing would change.
            if (can < .1) return null;
            (x, y) = (x + dx * off / can, y + dy * off / can);
            if (Math.Sqrt(x * x + y * y) > reach) return null;
        }
        return null;
    }
}
