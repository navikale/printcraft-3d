using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Geometry;
using PrintCraft3D.ShapeTracer.Imaging;

namespace PrintCraft3D.ShapeTracer.Features;

/// <summary>Finds places for the pockets in the inset.</summary>
public sealed class Arranger
{
    readonly TraceModelBuilder models;
    public Arranger(TraceModelBuilder models) => this.models = models;

    /// <summary>The space of a cutout with its finger grabs, around the middle of its first thing.</summary>
    static Rect2 Space(TraceProject project, IReadOnlyList<int> unit, CameraPose? camera)
    {
        var first = project.Items[unit[0]];
        var moved = project with { Items = project.Items.Select((t, i) => unit.Contains(i) ? t with { IsUsed = true, X = t.X - first.X, Y = t.Y - first.Y } : t).ToArray() };
        var parts = unit.Select(i => TraceModelBuilder.Part(moved, i, camera)).ToList();
        var pockets = parts.Where(p => p.Placed is not null).Select(p => p.Placed!).ToArray();
        // A filled area by itself gets a place like a cutout. Otherwise it takes none of its own.
        if (pockets.Length == 0) pockets = parts.Select(p => new TracedPocket { Points = TracedInset.ToPoints(p.Filled[0]), Clearance = 0 }).ToArray();
        return InsetShape.Of(new() { Bevel = project.Block.Bevel, Pockets = pockets }).Bounds;
    }

    /// <summary>Between the slopes of two cutouts with the usual wall. They must not meet.</summary>
    static double Between(TraceBlock block) => Math.Max(.2, block.Wall - 2 * block.Bevel);

    /// <summary>Puts the first thing of a cutout somewhere, and the others along with it.</summary>
    static void Move(TracedItem[] items, IReadOnlyList<int> unit, double x, double y)
    {
        double right = Math.Round(x, 2) - items[unit[0]].X, up = Math.Round(y, 2) - items[unit[0]].Y;
        foreach (int i in unit) items[i] = items[i] with { X = Math.Round(items[i].X + right, 3), Y = Math.Round(items[i].Y + up, 3) };
    }

    /// <summary>Puts all things upright side by side, in as many rows as give a compact block.</summary>
    public TraceProject Arranged(TraceProject project, TracePhoto? photo)
    {
        var camera = models.Camera(project, photo);
        var used = Enumerable.Range(0, project.Items.Count).Where(i => project.Items[i].IsUsed).ToList();
        if (used.Count == 0) return project;
        var items = project.Items.ToArray();
        var units = Together.Units(project, used);
        // Merged things stay as they are to each other.
        foreach (int i in units.Where(u => u.Count == 1).Select(u => u[0]))
        {
            double along = Fits.Rectangle(TraceModelBuilder.Part(project, i, camera).Shape.Outline).Along * 180 / Math.PI;
            if (items[i].IsMirrored) along = 180 - along;
            double turn = 90 - along;
            // The way that turns it least, so what is up in the photo stays up.
            while (turn > 90) turn -= 180;
            while (turn <= -90) turn += 180;
            items[i] = items[i] with { Turn = Math.Round(turn, 2) };
        }
        project = project with { Items = items };
        // What is too long to stand upright in the bin lies across it.
        if (Bin.Usable(project.Block) is { } inside)
        {
            var free = Polygons.Bounds(inside);
            foreach (int i in units.Where(u => u.Count == 1).Select(u => u[0]))
                if (Space(project, new[] { i }, camera) is var own && own.Height > free.Height && own.Width <= free.Height && own.Height <= free.Width) items[i] = items[i] with { Turn = items[i].Turn > 0 ? items[i].Turn - 90 : items[i].Turn + 90 };
            project = project with { Items = items.ToArray() };
        }
        var spaces = units.AsParallel().AsOrdered().Select(u => (Unit: u, Space: Space(project, u, camera))).OrderByDescending(s => s.Space.Height).ToList();
        double gap = Between(project.Block), widest = spaces.Max(s => s.Space.Width), all = spaces.Sum(s => s.Space.Width + gap), room = double.MaxValue, high = double.MaxValue, middle = 0;
        if (Bin.Usable(project.Block) is { } usable)
        {
            var free = Polygons.Bounds(usable);
            (room, high, middle) = (free.Width - .1, free.Height - .1, project.Block.Depth > 0 ? free.Y + free.Height / 2 : 0);
        }
        var ways = Enumerable.Range(0, 60).Select(k => widest + (all - widest) * k / 59).Append(room).Where(w => w <= Math.Max(room, widest) + 1e-6).Select(Rows).ToList();
        // In a bin with a set size, what fits goes before what is compact.
        var best = ways.OrderBy(r => r.Height <= high ? 0 : 1).ThenBy(r => r.Height <= high ? r.Cost : r.Height).First();
        foreach (var (unit, x, y) in best.Places) Move(items, unit, x - best.Width / 2, y + best.Height / 2 + middle);
        return project with { Items = items.ToArray() };

        (List<(IReadOnlyList<int> Unit, double X, double Y)> Places, double Width, double Height, double Cost) Rows(double most)
        {
            var places = new List<(IReadOnlyList<int>, double, double)>();
            // A row is as deep as its first thing. Shorter ones share a column if they fit below each other.
            double x = 0, top = 0, deep = 0, width = 0, column = 0, used = 0;
            foreach (var (unit, space) in spaces)
            {
                if (column > 0 && used + gap + space.Height <= deep && x + Math.Max(column, space.Width) <= most + 1e-6)
                {
                    places.Add((unit, x - space.X, top - used - gap - space.Bottom));
                    (column, used) = (Math.Max(column, space.Width), used + gap + space.Height);
                }
                else
                {
                    if (column > 0) x += column + gap;
                    if (x > 0 && x + space.Width > most + 1e-6) (x, top, deep) = (0, top - deep - gap, 0);
                    places.Add((unit, x - space.X, top - space.Bottom));
                    (column, used, deep) = (space.Width, space.Height, Math.Max(deep, space.Height));
                }
                width = Math.Max(width, x + column);
            }
            double height = deep - top, uneven = Math.Max(width, height) / Math.Min(width, height);
            return (places, width, height, width * height * (1 + .15 * Math.Max(0, uneven - 1.6)));
        }
    }

    /// <summary>Keeps the distances and directions that the things have in the photo.</summary>
    public TraceProject AsOnPaper(TraceProject project, TracePhoto? photo)
    {
        var camera = models.Camera(project, photo);
        var (width, height) = (project.Trace.Paper.Width, project.Trace.Paper.Height);
        foreach (var unit in Together.Units(project, Enumerable.Range(0, project.Items.Count)))
        {
            // What was drawn has no place on the paper, and goes with the thing it is merged with.
            int i = unit.Where(k => !project.Items[k].IsDrawn).OrderBy(k => project.Items[k].IsFilled).FirstOrDefault(-1);
            if (i < 0) continue;
            var middle = TraceModelBuilder.Part(project, i, camera).Shape.Middle;
            project = Together.Changed(project, i, project.Items[i] with { X = Math.Round(middle.X - width / 2, 2), Y = Math.Round(middle.Y - height / 2, 2), Turn = 0, IsMirrored = unit.Count > 1 && project.Items[i].IsMirrored });
        }
        return project;
    }

    /// <summary>Puts things where the bin has room for them, or to the right of all others.</summary>
    public TraceProject Beside(TraceProject project, TracePhoto? photo, IReadOnlyList<int> added)
    {
        var camera = models.Camera(project, photo);
        var items = project.Items.ToArray();
        var others = Enumerable.Range(0, items.Length).Where(i => items[i].IsUsed && !added.Contains(i)).Select(i => (Item: items[i], Space: Space(project, new[] { i }, camera))).ToList();
        if (project.Block is { Width: > 0, Depth: > 0 } block && Bin.Usable(block) is { } usable)
        {
            var taken = others.Select(o => Outside(o.Space.Inflate(-block.Bevel), o.Item.X, o.Item.Y)).ToList();
            var left = Together.Units(project, added).ToList();
            foreach (var unit in left.ToList())
            {
                var own = Space(project, unit, camera).Inflate(-block.Bevel);
                if (Free(own, usable, taken, block.Wall) is not { } place) continue;
                Move(items, unit, place.X, place.Y);
                taken.Add(Outside(own, place.X, place.Y));
                left.Remove(unit);
            }
            if (left.Count == 0) return project with { Items = items };
            added = left.SelectMany(u => u).ToList();
        }
        double x = others.Count == 0 ? 0 : others.Max(o => o.Item.X + o.Space.Right) + Between(project.Block), y = others.Count == 0 ? 0 : (others.Min(o => o.Item.Y + o.Space.Y) + others.Max(o => o.Item.Y + o.Space.Bottom)) / 2;
        foreach (var unit in Together.Units(project, added))
        {
            var space = Space(project, unit, camera);
            Move(items, unit, x - space.X, y - space.Y - space.Height / 2);
            x += space.Width + Between(project.Block);
        }
        return project with { Items = items };

        static Rect2 Outside(Rect2 space, double x, double y) => space with { X = space.X + x, Y = space.Y + y };
    }

    /// <summary>The first place from the back left corner that is free.</summary>
    static (double X, double Y)? Free(Rect2 space, Outline usable, List<Rect2> taken, double gap)
    {
        const double step = 1.5;
        var room = Polygons.Bounds(usable).Inflate(-.1);
        for (double y = room.Bottom - space.Height; y >= room.Y - 1e-6; y -= step)
            for (double x = room.X; x <= room.Right - space.Width + 1e-6; x += step)
            {
                var place = space with { X = x, Y = y };
                if (!taken.Any(t => place.IsCloserThan(gap, t, 1e-6)) && Outlines.Rectangle(place).All(q => Outlines.Contains(usable, q))) return (x - space.X, y - space.Y);
            }
        return null;
    }
}
