namespace PrintCraft3D.Geometry;

/// <summary>Sections that were dragged to a place, and dragging them.</summary>
public sealed partial class InsertBlock
{
    const double Near = 1.5;

    /// <param name="Areas">The room that each section was given.</param>
    sealed record Arrangement(List<Cell> Cells, List<(string Text, Rect2 Place, int Section)> Captions, Dictionary<int, Rect2> Areas)
    {
        /// <summary>What a section covers, with its caption.</summary>
        public IEnumerable<Rect2> Boxes(int section) => Cells.Where(c => c.Section == section).Select(c => Polygons.Bounds(c.Outline)).Concat(Captions.Where(c => c.Section == section).Select(c => c.Place));
        public Rect2 Around(int section) => Union(Boxes(section));
    }

    static Rect2 Union(IEnumerable<Rect2> boxes) => boxes.Aggregate((a, b) => Rect2.Between((Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), (Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom))));

    /// <summary>The ends of a compartment between two walls.</summary>
    (double From, double To) Between(Shares? shares, int cells, int cell, double from, double length)
    {
        double Wall(int k) => from - web / 2 + Shares.At(shares, cells, k) * (length + web);
        return (cell == 0 ? from : Wall(cell) + web / 2, cell == cells - 1 ? from + length : Wall(cell + 1) - web / 2);
    }

    /// <summary>The sections in their places. They are arranged side by side again if that is the only way to have room for all.</summary>
    Arrangement Arranged()
    {
        if (!design.HasPlaces || Placed() is not { } placed) return Automatic();
        int missing = Missing(placed);
        return missing > 0 && Automatic() is var other && Missing(other) < missing ? other : placed;
    }

    int Missing(Arrangement a) => design.Sections.Select((s, i) => Math.Max(0, (s.Kind == InsertCell.Compartments ? s.Columns * s.Rows : Math.Max(1, s.Count)) - a.Cells.Count(c => c.Section == i))).Sum();

    /// <summary>Null if sections are in each other's way.</summary>
    Arrangement? Placed()
    {
        var area = Polygons.Bounds(within);
        var result = new Arrangement(new(), new(), new());
        var taken = new List<Rect2>();
        bool Add(int i, Rect2 place, List<Cell> found)
        {
            var s = design.Sections[i];
            var caption = s.Text.Length > 0 && found.Count > 0 ? CaptionPlace(found, place) : null;
            var boxes = found.Select(c => Polygons.Bounds(c.Outline)).ToList();
            if (caption is { } c) boxes.Add(c);
            if (boxes.Any(b => taken.Any(t => b.IsCloserThan(web, t, .02)))) return false;
            taken.AddRange(boxes);
            result.Cells.AddRange(found);
            if (caption is { } words) result.Captions.Add((s.Text, words, i));
            result.Areas[i] = place;
            return true;
        }
        foreach (var (s, i) in design.Sections.Select((s, i) => (s, i)))
        {
            if (s.Place is not { } p) continue;
            double head = Head(s), width = p.Width, height = p.Height, x, y;
            if (s.IsOpen)
            {
                double across = area.Width / p.InWidth, along = area.Height / p.InHeight;
                (width, height, x, y) = (width * across, (height - head) * along + head, p.X * across, p.Y * along);
            }
            // What keeps its size keeps its share of the space around it.
            else (x, y) = (Follow(p.X, width, p.InWidth, area.Width), Follow(p.Y, height, p.InHeight, area.Height));
            Rect2 Around(double w, double h) => new(area.X + area.Width / 2 + x - w / 2, area.Y + area.Height / 2 + y - h / 2, w, h);
            var place = Around(width, height);
            var found = Cells(s, i, place, isFree: false);
            // Cells that were made larger, or that became more
            for (int k = 0; k < 5 && s.Kind != InsertCell.Compartments && found.Count < Math.Max(1, s.Count); k++)
            {
                double wide = Math.Max(width, LeastWidth(s)) * (1 + .3 * k), high = Math.Max(height, LeastHeight(s, wide, area.Height));
                if (!double.IsFinite(high)) continue;
                var larger = Around(wide, high);
                if (Cells(s, i, larger, isFree: false) is var more && more.Count > found.Count) (place, found) = (larger, more);
            }
            if (!Add(i, place, found)) return null;
        }
        foreach (var (s, i) in design.Sections.Select((s, i) => (s, i)))
            if (s.Place is null && Spot(s, i, area, taken) is var (place, found)) Add(i, place, found);
        return result;

        static double Follow(double at, double size, double before, double now) => before - size < .5 ? 0 : at * Math.Max(0, now - size) / (before - size);
    }

    /// <summary>Free room for a section that was added to others that have a place.</summary>
    (Rect2, List<Cell>)? Spot(InsertSection s, int index, Rect2 area, List<Rect2> taken)
    {
        double least = LeastWidth(s);
        var sizes = s.IsOpen
            ? new[] { .6, .45, .3, .2 }.SelectMany(a => new[] { .6, .45, .3, .2 }.Select(b => (Width: Math.Max(least, area.Width * a), Height: Math.Max(LeastHeight(s, Math.Max(least, area.Width * a), area.Height), area.Height * b)))).OrderByDescending(q => q.Width * q.Height)
            : Enumerable.Range(0, 7).Select(k => least + (area.Width - least) * k / 6).Select(w => (Width: w, Height: LeastHeight(s, w, area.Height))).OrderBy(q => q.Width * q.Height);
        foreach (var (width, height) in sizes)
        {
            if (!double.IsFinite(height) || width > area.Width + 1e-6 || height > area.Height + 1e-6) continue;
            double right = Math.Max(0, area.Width - width), up = Math.Max(0, area.Height - height);
            int across = (int)Math.Ceiling(right / 3) + 1, along = (int)Math.Ceiling(up / 3) + 1;
            for (int i = 0; i < across; i++)
                for (int j = 0; j < along; j++)
                {
                    var place = new Rect2(area.X + (across > 1 ? right * i / (across - 1) : 0), area.Y + up - (along > 1 ? up * j / (along - 1) : 0), width, height);
                    if (!taken.Any(t => place.IsCloserThan(web, t, .02)) && Cells(s, index, place, isFree: false) is var found && found.Count >= (s.Kind == InsertCell.Compartments ? s.Columns * s.Rows : Math.Max(1, s.Count))) return (place, found);
                }
        }
        return null;
    }

    // ---- Dragging

    /// <summary>The design with all sections held where they are.</summary>
    InsertDesign Held(Arrangement now)
    {
        var area = Polygons.Bounds(within);
        return design with
        {
            Sections = design.Sections.Select((s, i) =>
            {
                if (!now.Areas.TryGetValue(i, out var given) || !now.Cells.Any(c => c.Section == i)) return s with { Place = null };
                var place = given;
                if (s.Kind != InsertCell.Compartments)
                {
                    var cells = Union(now.Cells.Where(c => c.Section == i).Select(c => Polygons.Bounds(c.Outline)));
                    // A caption keeps the width it was fitted to.
                    place = s.Text.Length > 0 ? new(given.X, cells.Y, given.Width, cells.Height + Head(s)) : cells;
                }
                return s with { Place = new(place.X + place.Width / 2 - area.X - area.Width / 2, place.Y + place.Height / 2 - area.Y - area.Height / 2, place.Width, place.Height, area.Width, area.Height) };
            }).ToArray()
        };
    }

    InsertDesign With(int section, InsertSection changed) => design with { Sections = design.Sections.Select((s, i) => i == section ? changed : s).ToArray() };

    /// <summary>Everything in the block that can be moved. Walls come before the cells that they are part of.</summary>
    List<InsideItem> Items(Arrangement now, double low, double top)
    {
        var result = new List<InsideItem>();
        foreach (var (s, i) in design.Sections.Select((s, i) => (s, i)))
        {
            if (s.Kind != InsertCell.Compartments || !now.Cells.Any(c => c.Section == i) || !now.Areas.TryGetValue(i, out var given)) continue;
            var area = given with { Height = given.Height - Head(s) };
            foreach (bool isAcross in new[] { false, true })
            {
                var (cells, shares) = isAcross ? (s.Rows, s.RowsAt) : (s.Columns, s.ColumnsAt);
                var (from, length) = isAcross ? (area.Y, area.Height) : (area.X, area.Width);
                for (int k = 1; k < cells; k++)
                {
                    int wall = k;
                    var (before, after) = (Between(shares, cells, k - 1, from, length), Between(shares, cells, k, from, length));
                    var item = InsideItem.Divider(new(0, InsidePart.Wall, i, isAcross, k), isAcross ? new(area.X, before.To, area.Width, web) : new(before.To, area.Y, web, area.Height), low, top,
                        Shares.At(shares, cells, k), length + web, before.To - before.From, after.To - after.From);
                    result.Add(item with
                    {
                        Follow = (x, y, step) =>
                        {
                            var to = item.Follow(x, y, step);
                            var places = Shares.Moved(shares, cells, wall, to.At);
                            return to with { Block = With(to.Id.Group, isAcross ? s with { RowsAt = places } : s with { ColumnsAt = places }) };
                        }
                    });
                }
            }
        }
        foreach (int i in now.Cells.Select(c => c.Section).Distinct().OrderBy(i => i))
        {
            var known = new Dictionary<int, InsideStep?>();
            result.Add(new(InsideId.Cells(0, i), now.Around(i), low, top, (x, y, step) => Drag(now, i, x, y, step, known)));
        }
        return result;
    }

    InsideStep Drag(Arrangement now, int section, double x, double y, double step, Dictionary<int, InsideStep?> known)
    {
        var (own, around, area) = (now.Boxes(section).ToList(), now.Around(section), Polygons.Bounds(within));
        var others = now.Areas.Keys.Where(i => i != section && now.Cells.Any(c => c.Section == i)).ToList();
        var taken = others.SelectMany(now.Boxes).ToList();
        var cells = now.Cells.Where(c => c.Section == section).ToList();
        var captions = now.Captions.Where(c => c.Section == section).Select(c => c.Place).ToList();
        bool IsFree(double dx, double dy) =>
            !own.Any(b => taken.Any(t => (b with { X = b.X + dx, Y = b.Y + dy }).IsCloserThan(web, t, .01))) && cells.All(c => FitsAt(c, dx, dy))
            && captions.All(c => Outlines.Rectangle(c with { X = c.X + dx, Y = c.Y + dy }).All(q => Outlines.Contains(within, q)));

        var (toX, toY) = (x, y);
        if (step > 0)
        {
            var lines = others.Select(now.Around).Append(area).ToList();
            toX = Aligned(x, around.X, around.Width, lines.Select(l => (l.X, l.Width)), step);
            toY = Aligned(y, around.Y, around.Height, lines.Select(l => (l.Y, l.Height)), step);
        }
        var (dx, dy) = Closest(toX, toY, IsFree);
        // Where something else is, the two change places.
        (double X, double Y) pointer = (around.X + around.Width / 2 + x, around.Y + around.Height / 2 + y);
        if (Math.Abs(toX - dx) + Math.Abs(toY - dy) > 5 && others.FirstOrDefault(i => now.Around(i).Contains(pointer), -1) is var other and >= 0)
        {
            if (!known.TryGetValue(other, out var swapped)) known[other] = swapped = Swapped(now, section, other);
            if (swapped is not null) return swapped;
        }
        var held = Held(now);
        if (dx == 0 && dy == 0) return new(0, 0, around, null, InsideId.Cells(0, section), Block: design);
        var place = held.Sections[section].Place!;
        var sections = held.Sections.ToArray();
        sections[section] = sections[section] with { Place = place with { X = place.X + dx, Y = place.Y + dy } };
        return new(dx, dy, around with { X = around.X + dx, Y = around.Y + dy }, null, InsideId.Cells(0, section), Block: held with { Sections = sections });
    }

    /// <summary>Lines up the ends or the middle with others that are near, or goes on in even steps.</summary>
    static double Aligned(double by, double from, double size, IEnumerable<(double From, double Size)> lines, double step)
    {
        var ways = lines.SelectMany(l => new[] { l.From - from, l.From + l.Size - from - size, l.From + l.Size / 2 - from - size / 2 }).Where(d => Math.Abs(d - by) < Near).ToList();
        return ways.Count > 0 ? ways.MinBy(d => Math.Abs(d - by)) : Math.Round(by / step) * step;
    }

    /// <summary>The free place closest to a wanted one: on the straight way there, and then along what is in the way.</summary>
    static (double X, double Y) Closest(double x, double y, Func<double, double, bool> isFree)
    {
        const int steps = 40;
        if (isFree(x, y)) return (x, y);
        double done = 0;
        for (int k = steps - 1; k > 0 && done == 0; k--) if (isFree(x * k / steps, y * k / steps)) done = (double)k / steps;
        var (dx, dy) = (x * done, y * done);
        for (int k = 1; k <= steps && isFree(x * done + x * (1 - done) * k / steps, dy); k++) dx = x * done + x * (1 - done) * k / steps;
        for (int k = 1; k <= steps && isFree(dx, y * done + y * (1 - done) * k / steps); k++) dy = y * done + y * (1 - done) * k / steps;
        return (dx, dy);
    }

    bool FitsAt(Cell c, double dx, double dy)
    {
        if (c.Shape is { } shape) return shape.Reach.All(o => Outlines.Surrounds(nearly, Outlines.Translate(o, c.Move.X + dx, c.Move.Y + dy)));
        var box = Polygons.Bounds(c.Outline);
        (double X, double Y) middle = (box.X + box.Width / 2 + dx, box.Y + box.Height / 2 + dy);
        return design.Sections[c.Section].Kind switch
        {
            InsertCell.Holes => Room(middle.X, middle.Y) >= box.Width / 2 + Edge - 1e-6,
            InsertCell.Slots => new[] { -.5, 0, .5 }.SelectMany(i => new[] { -.5, 0, .5 }.Select(j => Room(middle.X + i * box.Width, middle.Y + j * box.Height))).All(room => room >= Edge - 1e-6),
            _ => c.Outline.All(q => Outlines.Contains(nearly, (q.X + dx, q.Y + dy)))
        };
    }

    /// <summary>Two sections in each other's places. Null if one of them has no room there.</summary>
    InsideStep? Swapped(Arrangement now, int a, int b)
    {
        var sections = (design.HasPlaces ? Held(now) : design).Sections.ToArray();
        int index = a;
        if (design.HasPlaces)
        {
            if (sections[a].Place is not { } first || sections[b].Place is not { } second) return null;
            (sections[a], sections[b]) = (sections[a] with { Place = first with { X = second.X, Y = second.Y } }, sections[b] with { Place = second with { X = first.X, Y = first.Y } });
        }
        else (sections[a], sections[b], index) = (sections[b] with { IsBelow = sections[a].IsBelow }, sections[a] with { IsBelow = sections[b].IsBelow }, b);
        var block = new InsertBlock(design with { Sections = sections }, outline);
        if ((design.HasPlaces ? block.Placed() : block.Automatic()) is not { } changed || block.Missing(changed) > Missing(now)) return null;
        var (from, to) = (now.Around(a), changed.Around(index));
        return new(to.X - from.X, to.Y - from.Y, to, null, InsideId.Cells(0, index), Block: block.design);
    }
}
