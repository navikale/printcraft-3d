namespace PrintCraft3D.Geometry;

/// <param name="TextStart">First vertex of the captions, which are always last.</param>
/// <param name="Cells">Number of holes, slots and compartments.</param>
public sealed record InsertMesh(TriangleMesh Mesh, int TextStart, int Cells)
{
    /// <summary>The sections and the walls between compartments, which can be moved.</summary>
    public IReadOnlyList<InsideItem> Inside { get; init; } = Array.Empty<InsideItem>();
}

/// <summary>Arranges the sections of an insert within any outline, and builds the block with them.</summary>
public sealed partial class InsertBlock
{
    const double Edge = 1, Floor = 2, Caption = 5.8, SlotAcross = .6, SlotAlong = .5, LeastCompartment = 6;

    /// <param name="Outline">Of a traced shape, the space it takes.</param>
    /// <param name="Depth">0 for the whole height, or for the depths of a traced shape.</param>
    /// <param name="Shape">Null for all but traced shapes.</param>
    /// <param name="Move">From the place of the traced shape to where it goes.</param>
    sealed record Cell(Outline Outline, double Depth, int Section, InsetShape? Shape = null, (double X, double Y) Move = default);

    readonly InsertDesign design;
    readonly Outline outline, within, nearly;
    readonly double web;

    InsertBlock(InsertDesign design, Outline outline)
    {
        this.design = design;
        this.outline = Outlines.Clean(outline, 1e-3);
        if (Polygons.SignedArea(this.outline) < 0) this.outline.Reverse();
        within = Outlines.Offset(this.outline, Edge);
        // Traced shapes may touch the edge of what is free.
        nearly = Outlines.Offset(this.outline, Edge * .9);
        web = design.Web;
    }

    /// <summary>Builds the block, where it stands in its container. Null if there is no room for a single cell.</summary>
    /// <param name="outline">The outside of the block, seen from above.</param>
    /// <param name="soft">Size of the bevel around the underside. Only for outlines that are seen whole from their middle.</param>
    /// <param name="around">The outline made smaller on every side, for the bevel.</param>
    /// <param name="cut">Letters to cut into the upper side, in a place without cells.</param>
    public static InsertMesh? Build(InsertDesign design, Outline outline, double low, double top, ITextOutlines text, List<string> notes, double soft = 0, Func<double, Outline>? around = null, IReadOnlyList<Outline>? cut = null, double cutDepth = 0, double leastFloor = Floor)
    {
        double floor = low + Math.Max(leastFloor, soft + .3);
        if (top < floor + 3)
        {
            notes.Add("There is no insert, because it would be too low.");
            return null;
        }
        var block = new InsertBlock(design, outline);
        var arranged = block.within.Count < 3 ? new(new(), new(), new()) : block.Arranged();
        var (cells, captions, _) = arranged;
        block.Report(cells, notes);
        if (cells.Count == 0) return null;
        foreach (var (s, i) in design.Sections.Select((s, i) => (s, i)).Where(q => q.s.Kind == InsertCell.Traced && cells.Any(c => c.Section == q.i)))
        {
            double deepest = s.Depth > 0 ? s.Depth : s.Shape!.Pockets.Max(p => p.Depth);
            if (deepest > top - floor + .5) notes.Add($"The pockets of \"{s.Shape!.Name}\" are only {top - floor:0.#} mm deep instead of {deepest:0.#} mm, because the insert is too low.");
        }

        var mesh = new TriangleMesh();
        if (soft > 0 && around is not null) Solids.Loft(mesh, new[] { (soft, low), (0.0, low + soft), (0.0, floor) }.Select(p => Turned(around(p.Item1)).ConvertAll(q => new V3(q.X, q.Y, p.Item2))).ToList());
        else Solids.Upright(mesh, block.outline, null, low, floor);
        AddUpper(mesh, block.outline, cells, floor, top, cut is { Count: > 0 } ? Lettering.Grouped(cut.ToList()) : new(), cutDepth);
        int textStart = mesh.Vertices.Count;
        foreach (var (caption, area, _) in captions)
            foreach (var (letter, holes) in Lettering.Grouped(Lettering.Fitted(text.Outline(caption), area))) Solids.Upright(mesh, letter, holes, top - .3, top + .4);
        return new(mesh, textStart, cells.Count) { Inside = block.Items(arranged, floor, top) };

        static Outline Turned(Outline o) => Polygons.SignedArea(o) > 0 ? o : Enumerable.Reverse(o).ToList();
    }

    // ---- What has room

    /// <summary>The sections that have no room for all of their cells in a block with an outline.</summary>
    public static IReadOnlyList<int> Lacking(InsertDesign design, Outline outline)
    {
        var block = new InsertBlock(design, outline);
        var cells = block.within.Count < 3 ? new() : block.Arranged().Cells;
        return Enumerable.Range(0, design.Sections.Count).Where(i => cells.Count(c => c.Section == i) < Math.Max(1, design.Sections[i].Kind == InsertCell.Compartments ? 0 : design.Sections[i].Count)).ToList();
    }

    /// <summary>A size that no block with these sections can be smaller than, or that an inset was made for.</summary>
    public static Rect2 Least(InsertDesign design)
    {
        var block = new InsertBlock(design, Outlines.Rectangle(new(0, 0, 10, 10)));
        double Tall(InsertSection s) => Head(s) + s.Kind switch { InsertCell.Holes => s.Diameter, InsertCell.Slots => s.Thickness + SlotAlong, InsertCell.Traced => Size(s).Height, _ => LeastCompartment };
        var columns = block.Columns();
        double width = columns.Sum(c => c.Max(i => Math.Max(design.Sections[i].Width, block.LeastWidth(design.Sections[i])))) + (columns.Count - 1) * block.web + 2 * Edge;
        double height = columns.Max(c => c.Sum(i => Tall(design.Sections[i])) + (c.Count - 1) * block.web) + 2 * Edge;
        if (design.Sections is [{ Shape.Block: { } made, Turn: var turn }] && turn % 90 == 0)
        {
            bool isAcross = turn % 180 != 0;
            (width, height) = (Math.Max(width, isAcross ? made.Height : made.Width), Math.Max(height, isAcross ? made.Width : made.Height));
        }
        return new(0, 0, width, height);
    }

    /// <summary>The room that all other sections leave to one.</summary>
    public static Rect2 Free(InsertDesign design, Outline outline, int section)
    {
        var block = new InsertBlock(design, outline);
        if (block.within.Count < 3) return default;
        var (area, columns) = (Polygons.Bounds(block.within), block.Columns());
        double width = area.Width, height = area.Height - Head(design.Sections[section]);
        foreach (var column in columns)
        {
            if (!column.Contains(section)) width -= column.Max(i => Math.Max(design.Sections[i].Width, block.LeastWidth(design.Sections[i]))) + block.web;
            else foreach (int i in column.Where(i => i != section)) height -= block.LeastHeight(design.Sections[i], area.Width, area.Height) + block.web;
        }
        return new(0, 0, Math.Max(0, width), Math.Max(0, height));
    }

    /// <summary>The sections that stand below each other, from the left to the right.</summary>
    List<List<int>> Columns()
    {
        var columns = new List<List<int>>();
        for (int i = 0; i < design.Sections.Count; i++)
            if (columns.Count > 0 && design.Sections[i].IsBelow) columns[^1].Add(i);
            else columns.Add(new() { i });
        return columns;
    }

    /// <summary>The part above the floor, with all cells.</summary>
    static void AddUpper(TriangleMesh mesh, Outline outline, List<Cell> cells, double floor, double top, List<(Outline Outline, List<Outline> Holes)> letters, double cutDepth)
    {
        var straight = cells.Where(c => c.Shape is null).Select(c => c.Outline).Concat(letters.Select(l => l.Outline)).ToList();
        var plain = cells.Where(c => c.Shape is null).ToList();
        var traced = cells.Where(c => c.Shape is not null).Select(c => (Cell: c, Shape: c.Shape!)).ToList();
        if (traced.Count == 0) Solids.Upright(mesh, outline, straight, floor - .2, top);
        else
        {
            var openings = traced.SelectMany(t => t.Shape.Openings.Select(o => (Moved(o.Lower, t.Cell), Moved(o.Upper, t.Cell))));
            Solids.Bevelled(mesh, outline, straight, openings, floor - .2, top, Math.Min(traced.Max(t => t.Shape.Bevel), (top - floor) / 2));
        }
        if (letters.Count > 0)
        {
            Solids.Upright(mesh, Outlines.Rectangle(Polygons.Bounds(letters.SelectMany(l => l.Outline).ToList()).Inflate(.4)), null, floor - .4, top - cutDepth);
            foreach (var island in letters.SelectMany(l => l.Holes)) Solids.Upright(mesh, island, null, top - cutDepth - .2, top);
        }
        // Shallow cells get a higher floor.
        foreach (var cell in plain.Where(c => c.Depth > 0 && top - c.Depth > floor + .4))
            if (Outlines.Offset(cell.Outline, -.3) is { Count: >= 3 } larger) Solids.Upright(mesh, larger, null, floor - .4, top - cell.Depth);
        foreach (var same in traced.GroupBy(t => (t.Shape, t.Cell.Depth)))
        {
            var fillings = same.Key.Shape.Fillings(top - floor, same.Key.Depth);
            foreach (var (cell, shape) in same)
            {
                foreach (var (peg, holes) in shape.Pegs) Solids.Upright(mesh, Moved(peg, cell), holes.Select(h => Moved(h, cell)), floor - .2, top);
                foreach (var filling in fillings)
                    foreach (var (area, holes) in filling.Areas) Solids.Upright(mesh, Moved(area, cell), holes.Select(h => Moved(h, cell)), top - filling.To - .2, top - filling.From);
            }
        }

        static Outline Moved(Outline o, Cell cell) => Outlines.Translate(o, cell.Move.X, cell.Move.Y);
    }

    void Report(List<Cell> cells, List<string> notes)
    {
        foreach (var (s, i) in design.Sections.Select((s, i) => (s, i)))
        {
            int count = cells.Count(c => c.Section == i);
            string what = s.Kind switch { InsertCell.Holes => $"holes of {s.Diameter:0.#} mm", InsertCell.Slots => $"slots of {s.Diameter:0.#} × {s.Thickness:0.#} mm", InsertCell.Traced => $"shape \"{s.Shape?.Name}\", which needs {Size(s).Width:0.#} × {Size(s).Height:0.#} mm,", _ => "compartments" };
            int wanted = s.Kind == InsertCell.Compartments ? s.Columns * s.Rows : s.Count;
            if (count == 0) notes.Add($"There is no room for the {what} in section {i + 1} of the insert.");
            else if (count < wanted) notes.Add($"There is only room for {count} of {wanted} {what} in section {i + 1} of the insert.");
        }
    }

    // ---- Arrangement

    /// <summary>The smallest value for which a condition holds that also holds for all larger ones. Null if there is none.</summary>
    static double? Smallest(double from, double to, Func<double, bool> holds)
    {
        if (to < from || !holds(to)) return null;
        if (holds(from)) return from;
        while (to - from > .05)
        {
            double middle = (from + to) / 2;
            if (holds(middle)) to = middle; else from = middle;
        }
        return to;
    }

    static double Head(InsertSection s) => s.Text.Length > 0 ? Caption : 0;
    double LeastWidth(InsertSection s) => s.Kind switch { InsertCell.Holes => s.Diameter, InsertCell.Slots => s.Diameter + SlotAcross, InsertCell.Traced => Size(s).Width, _ => s.Columns * LeastCompartment + (s.Columns - 1) * web };
    static Rect2 Size(InsertSection s) => s.Shape is null ? default : InsetShape.Of(s.Shape, s.Turn).Bounds;

    /// <summary>The height a section needs in a column. Infinite if it does not fit.</summary>
    double LeastHeight(InsertSection s, double width, double most)
    {
        if (width < LeastWidth(s) - 1e-6) return double.PositiveInfinity;
        double one = Head(s) + s.Kind switch { InsertCell.Holes => s.Diameter, InsertCell.Slots => s.Thickness + SlotAlong, InsertCell.Traced => Size(s).Height, _ => s.Rows * LeastCompartment + (s.Rows - 1) * web };
        return s.IsOpen ? one : Smallest(one, most, h => Cells(s, 0, new(0, 0, width, h), isFree: true).Count >= s.Count) ?? double.PositiveInfinity;
    }

    /// <summary>
    /// Gives every column the width that its sections need. What is left goes to sections that take all they get, and
    /// first to those that lose cells at round corners.
    /// </summary>
    Arrangement Automatic()
    {
        var area = Polygons.Bounds(within);
        var columns = Columns();
        double Fixed(List<int> column) => column.Max(i => design.Sections[i].Width);
        double Webs(List<int> column) => (column.Count - 1) * web;
        // A column that has no room for all of its cells takes what is free, but none if not even one fits.
        var isShort = new bool[columns.Count];
        var widths = columns.Select((column, k) =>
        {
            if (Fixed(column) > 0) return Math.Min(Fixed(column), area.Width);
            double least = column.Max(i => LeastWidth(design.Sections[i]));
            if (least > area.Width + 1e-6) return 0;
            double? enough = Smallest(least, area.Width, w => column.Sum(i => LeastHeight(design.Sections[i], w, area.Height)) + Webs(column) <= area.Height + 1e-6);
            isShort[k] = enough is null;
            return enough ?? least;
        }).ToArray();
        var isOpen = columns.Select((c, k) => isShort[k] || widths[k] > 0 && Fixed(c) <= 0 && c.Any(i => design.Sections[i].IsOpen)).ToArray();
        double free = Math.Max(0, area.Width - widths.Sum() - (widths.Count(w => w > 0) - 1) * web), step = Math.Max(.5, free / 40);
        int open = isOpen.Count(q => q);

        for (; ; )
        {
            var cells = new List<Cell>();
            var captions = new List<(string, Rect2, int)>();
            var areas = new Dictionary<int, Rect2>();
            double x = area.X + (open > 0 ? 0 : free / 2);
            for (int k = 0; k < columns.Count; k++)
            {
                double width = Math.Min(widths[k] + (isOpen[k] ? free / open : 0), area.Right - x);
                if (widths[k] <= 0) continue;
                if (width > 0) Fill(columns[k], new(x, area.Y, width, area.Height), cells, captions, areas);
                x += width + web;
            }
            var narrow = Enumerable.Range(0, columns.Count).Where(k => !isOpen[k] && widths[k] > 0 && Fixed(columns[k]) <= 0 && columns[k].Any(i => cells.Count(c => c.Section == i) < design.Sections[i].Count)).ToList();
            if (narrow.Count == 0 || free < step * narrow.Count) return new(cells, captions, areas);
            foreach (int k in narrow) widths[k] += step;
            free -= step * narrow.Count;
        }
    }

    /// <summary>Puts the sections of a column below each other.</summary>
    void Fill(List<int> column, Rect2 area, List<Cell> cells, List<(string, Rect2, int)> captions, Dictionary<int, Rect2> areas)
    {
        var heights = column.Select(i => LeastHeight(design.Sections[i], area.Width, area.Height)).Select(h => double.IsFinite(h) ? h : area.Height).ToArray();
        double left = area.Height - heights.Sum() - (column.Count - 1) * web;
        var takers = Enumerable.Range(0, column.Count).Where(k => design.Sections[column[k]].IsOpen).ToList();
        if (takers.Count == 0) takers = Enumerable.Range(0, column.Count).ToList();
        if (left > 0) foreach (int k in takers) heights[k] += left / takers.Count;
        double back = area.Bottom;
        for (int k = 0; k < column.Count; k++)
        {
            var section = design.Sections[column[k]];
            double height = Math.Min(heights[k], back - area.Y);
            if (height <= Head(section)) return;
            var place = new Rect2(area.X, back - height, area.Width, height);
            var found = Cells(section, column[k], place, isFree: false);
            cells.AddRange(found);
            areas[column[k]] = place;
            if (section.Text.Length > 0 && found.Count > 0 && CaptionPlace(found, place) is { } caption) captions.Add((section.Text, caption, column[k]));
            back -= height + web;
        }
    }

    /// <summary>A free strip behind the cells of a section, which gets shorter at round corners.</summary>
    Rect2? CaptionPlace(List<Cell> cells, Rect2 place)
    {
        var bounds = cells.Select(c => Polygons.Bounds(c.Outline)).ToList();
        double y = bounds.Max(b => b.Bottom) + .8, middle = (bounds.Min(b => b.X) + bounds.Max(b => b.Right)) / 2;
        for (double width = 2 * Math.Min(middle - place.X, place.Right - middle); width > 4; width *= .85)
        {
            var area = new Rect2(middle - width / 2, y, width, Caption - 1.6);
            if (Outlines.Rectangle(area).All(q => Outlines.Contains(within, q))) return area;
        }
        return null;
    }

    double Room(double x, double y)
    {
        if (!Outlines.Contains(outline, (x, y))) return -1;
        double least = double.MaxValue;
        for (int i = 0; i < outline.Count; i++) least = Math.Min(least, Outlines.DistanceToSegment((x, y), outline[i], outline[(i + 1) % outline.Count]));
        return least;
    }

    /// <param name="isFree">True to leave the outline of the block out of account.</param>
    List<Cell> Cells(InsertSection s, int index, Rect2 place, bool isFree)
    {
        var area = place with { Height = place.Height - Head(s) };
        if (area.Height <= 0) return new();
        if (s.Kind == InsertCell.Compartments)
        {
            double width = (area.Width - (s.Columns - 1) * web) / s.Columns, height = (area.Height - (s.Rows - 1) * web) / s.Rows;
            if (width < 3 || height < 3) return new();
            var result = new List<Cell>();
            for (int row = s.Rows - 1; row >= 0; row--)
                for (int column = 0; column < s.Columns; column++)
                {
                    var (left, right) = Between(s.ColumnsAt, s.Columns, column, area.X, area.Width);
                    var (front, back) = Between(s.RowsAt, s.Rows, row, area.Y, area.Height);
                    var cell = new Rect2(left, front, right - left, back - front);
                    // At the edge of the block, a compartment follows its outline.
                    var part = isFree ? Outlines.Rectangle(cell) : Outlines.Clip(within, cell).FirstOrDefault();
                    if (part is not null && Outlines.Offset(part, 1.2).Count >= 3) result.Add(new(part, s.Depth, index));
                }
            return result;
        }

        bool isHole = s.Kind == InsertCell.Holes;
        var shape = s.Kind == InsertCell.Traced && s.Shape is not null ? InsetShape.Of(s.Shape, s.Turn) : null;
        double across = shape?.Bounds.Width ?? (isHole ? s.Diameter : s.Diameter + SlotAcross), along = shape?.Bounds.Height ?? (isHole ? s.Diameter : s.Thickness + SlotAlong);
        (double X, double Y) Move((double X, double Y) q) => (q.X - shape!.Middle.X, q.Y - shape.Middle.Y);
        bool HasRoom((double X, double Y) q) => isFree || (shape is not null ? shape.Reach.All(o => Outlines.Surrounds(nearly, Outlines.Translate(o, Move(q).X, Move(q).Y))) : isHole ? Room(q.X, q.Y) >= s.Diameter / 2 + Edge - 1e-6
            : new[] { -1, 0, 1 }.SelectMany(i => new[] { -1, 0, 1 }.Select(j => (q.X + i * across / 2, q.Y + j * along / 2))).All(p => Room(p.Item1, p.Item2) >= Edge - 1e-6));
        var best = new List<(double X, double Y)>();
        // An inset that was arranged in a block of its own keeps its place to the middle.
        if (!isFree && shape?.Placing is { } placing && design.Sections.Count == 1 && s.Count == 1 && s.Place is null)
        {
            var whole = Polygons.Bounds(within);
            (double X, double Y) q = (whole.X + whole.Width / 2 - placing.X + shape.Middle.X, whole.Y + whole.Height / 2 - placing.Y + shape.Middle.Y);
            if (q.Y + along / 2 <= area.Bottom + .1 && HasRoom(q)) return new() { new Cell(Outlines.Rectangle(new(q.X - across / 2, q.Y - along / 2, across, along)), s.Depth, index, shape, Move(q)) };
        }
        foreach (bool isAcross in isHole ? new[] { true, false } : new[] { true })
            foreach (bool isStaggered in isHole ? new[] { false, true } : new[] { false })
            {
                var found = Grid(area, across, along, isAcross, isStaggered).Where(HasRoom).ToList();
                if (found.Count > best.Count) best = found;
            }
        if (s.Count > 0 && best.Count > s.Count)
        {
            best = best.Take(s.Count).ToList();
            double dx = area.X + area.Width / 2 - (best.Min(q => q.X) + best.Max(q => q.X)) / 2, dy = area.Y + area.Height / 2 - (best.Min(q => q.Y) + best.Max(q => q.Y)) / 2;
            var moved = best.ConvertAll(q => (q.X + dx, q.Y + dy));
            if (moved.All(HasRoom)) best = moved;
        }
        if (shape is not null) return best.ConvertAll(q => new Cell(Outlines.Rectangle(new(q.X - across / 2, q.Y - along / 2, across, along)), s.Depth, index, shape, Move(q)));
        double depth = s.Depth > 0 || isHole ? s.Depth : s.Diameter * .7;
        return best.ConvertAll(q => new Cell(isHole ? Outlines.Ellipse(new(q.X - s.Diameter / 2, q.Y - s.Diameter / 2, s.Diameter, s.Diameter), 48) : Outlines.Rectangle(new(q.X - across / 2, q.Y - along / 2, across, along)), depth, index));
    }

    /// <summary>The middles of as many equal cells as an area has room for, from the back to the front.</summary>
    /// <param name="isAcross">True for rows from left to right.</param>
    /// <param name="isStaggered">True to set every other row off by half a cell.</param>
    List<(double X, double Y)> Grid(Rect2 area, double across, double along, bool isAcross, bool isStaggered)
    {
        var (length, depth) = isAcross ? (area.Width - across, area.Height - along) : (area.Height - along, area.Width - across);
        double pitch = (isAcross ? across : along) + web, step = ((isAcross ? along : across) + web) * (isStaggered ? Math.Sqrt(3) / 2 : 1);
        var result = new List<(double X, double Y)>();
        if (length < -1e-6 || depth < -1e-6) return result;
        int rows = (int)(depth / step + 1e-6) + 1, count = (int)(length / pitch + 1e-6) + 1;
        bool isWide = isStaggered && rows > 1 && (count - 1) * pitch + pitch / 2 <= length + 1e-6;
        double used = (count - 1) * pitch + (isWide ? pitch / 2 : 0), x = area.X + area.Width / 2, y = area.Y + area.Height / 2;
        for (int j = 0; j < rows; j++)
        {
            bool isOdd = isStaggered && j % 2 == 1;
            for (int i = 0; i < count - (isOdd && !isWide ? 1 : 0); i++)
            {
                double u = -used / 2 + i * pitch + (isOdd ? pitch / 2 : 0), v = ((rows - 1) / 2.0 - j) * step;
                result.Add(isAcross ? (x + u, y + v) : (x - v, y - u));
            }
        }
        return result;
    }
}
