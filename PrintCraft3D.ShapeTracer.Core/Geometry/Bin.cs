using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Features;
using PrintCraft3D.ShapeTracer.Imaging;

namespace PrintCraft3D.ShapeTracer.Geometry;

/// <summary>
/// A block whose size was set. Its middle is the origin of the plane that the cutouts are in, so they keep their distance to its edges
/// wherever the block goes. A side of 0 follows the cutouts instead.
/// </summary>
public static class Bin
{
    const double Endless = 900;

    /// <summary>What the caption takes at an edge.</summary>
    public static double Strip(TraceBlock b, CaptionSide side) => b.Text.Length > 0 && b.CaptionSide == side ? b.CaptionSize + 1.6 : 0;
    static (double Left, double Right, double Front, double Back) Strips(TraceBlock b) => (Strip(b, CaptionSide.Left), Strip(b, CaptionSide.Right), Strip(b, CaptionSide.Front), Strip(b, CaptionSide.Back));
    /// <summary>The least wall between a cutout and the outside. The slope at the upper edge needs some of it.</summary>
    public static double Wall(TraceBlock b) => Math.Max(b.Wall, 1.15 + b.Bevel);
    /// <summary>What stays beside the slope of the outermost cutouts, if the block takes its size from them. Round corners of the block need more.</summary>
    public static double Margin(TraceBlock b) => Math.Max(Wall(b) - b.Bevel, (1.2 + b.CornerRadius * (Math.Sqrt(2) - 1)) / Math.Sqrt(2));
    public static bool IsSet(TraceBlock b) => b.Width > 0 || b.Depth > 0;

    /// <summary>The outside of the block around cutouts.</summary>
    /// <param name="cutouts">The space they take with the slope at their upper edge.</param>
    public static Rect2 Area(TraceBlock b, Rect2 cutouts)
    {
        var (left, right, front, back) = Strips(b);
        double width = b.Width > 0 ? b.Width : Math.Ceiling(cutouts.Width + 2 * Margin(b) + left + right - .01), depth = b.Depth > 0 ? b.Depth : Math.Ceiling(cutouts.Height + 2 * Margin(b) + front + back - .01);
        double x = b.Width > 0 ? 0 : cutouts.X + cutouts.Width / 2 + (right - left) / 2, y = b.Depth > 0 ? 0 : cutouts.Y + cutouts.Height / 2 + (back - front) / 2;
        return new(x - width / 2, y - depth / 2, width, depth);
    }

    public static Outline Outline(TraceBlock b, Rect2 area) => Polygons.RoundPolygon(Outlines.Rectangle(area), Math.Min(b.CornerRadius, Math.Min(area.Width, area.Height) * .45), 10);

    /// <summary>Where cutouts can be. Null if no side was set.</summary>
    public static Outline? Usable(TraceBlock b)
    {
        if (!IsSet(b)) return null;
        double wall = Wall(b);
        var (left, right, front, back) = Strips(b);
        var area = new Rect2(b.Width > 0 ? -b.Width / 2 : -Endless, b.Depth > 0 ? -b.Depth / 2 : -Endless, b.Width > 0 ? b.Width : 2 * Endless, b.Depth > 0 ? b.Depth : 2 * Endless);
        var room = area.Inflate(-wall);
        room = new(room.X + left, room.Y + front, room.Width - left - right, room.Height - front - back);
        if (room.Width < 1 || room.Height < 1) return null;
        if (b.Width <= 0 || b.Depth <= 0) return Outlines.Rectangle(room);
        return Outlines.Clip(Outlines.Offset(Outline(b, area), wall), room).FirstOrDefault() is { Count: >= 3 } usable ? usable : Outlines.Rectangle(room);
    }

    /// <summary>Where cutouts keep the usual wall to the outside, also if the block takes its size from them. Null if nothing is left.</summary>
    /// <param name="area">The outside, see <see cref="Area"/>.</param>
    public static Outline? Room(TraceBlock b, Rect2 area)
    {
        double wall = b is { Width: > 0, Depth: > 0 } ? Wall(b) : Margin(b) + b.Bevel;
        var (left, right, front, back) = Strips(b);
        var room = area.Inflate(-wall);
        room = new(room.X + left, room.Y + front, room.Width - left - right, room.Height - front - back);
        if (room.Width < 1 || room.Height < 1) return null;
        return Outlines.Clip(Outlines.Offset(Outline(b, area), wall, check: false), room).FirstOrDefault() is { Count: >= 3 } rounded ? rounded : Outlines.Rectangle(room);
    }

    /// <summary>The things whose cutouts reach beyond the bin.</summary>
    public static IReadOnlyList<int> Beyond(TraceProject project, CameraPose? camera)
    {
        if (Usable(project.Block) is not { } usable) return Array.Empty<int>();
        var parts = TraceModelBuilder.Settled(project, camera);
        return parts.AsParallel().AsOrdered().Where(p => p.Placed is not null && IsBeyond(p.Placed, usable)).Select(p => p.Index).ToList();
    }

    public static bool IsBeyond(TracedPocket pocket, Outline usable)
    {
        var within = pocket.Within(usable);
        return !ReferenceEquals(within, pocket) && TraceModelBuilder.Opening(pocket).Area - TraceModelBuilder.Opening(within).Area > 1;
    }

    static Rect2 Space(IEnumerable<TracedPart> parts)
    {
        var points = parts.Where(p => p.Placed is not null).SelectMany(p => TraceModelBuilder.Opening(p.Placed!).Openings.SelectMany(o => o.Lower)).ToList();
        return points.Count == 0 ? default : Polygons.Bounds(points);
    }

    internal static TraceProject Moved(TraceProject project, double x, double y, Func<int, bool>? which = null) => x == 0 && y == 0 ? project :
        project with
        {
            Items = project.Items.Select((t, i) => which?.Invoke(i) == false ? t : t with { X = Math.Round(t.X + x, 3), Y = Math.Round(t.Y + y, 3) }).ToArray(),
            // Cuts stay where they are between the cutouts.
            Split = which is not null ? project.Split : project.Split with { Cuts = project.Split.Cuts.Select(c => c with { At = c.At + (c.IsUpright ? x : y), Beside = c.Beside + (c.IsUpright ? y : x) }).ToArray() }
        };

    /// <summary>Gives the block an outside. The cutouts stay where they are seen.</summary>
    public static TraceProject Sized(TraceProject project, Rect2 area) =>
        Moved(project, -area.X - area.Width / 2, -area.Y - area.Height / 2) with { Block = project.Block with { Width = Math.Round(area.Width, 2), Depth = Math.Round(area.Height, 2) } };

    /// <summary>The same block with other settings. Where a side is set that followed the cutouts, they go to its middle.</summary>
    public static TraceProject Changed(TraceProject project, TraceBlock block, CameraPose? camera)
    {
        var (before, changed) = (project.Block, project with { Block = block });
        bool isAcross = before.Width <= 0 && block.Width > 0, isAlong = before.Depth <= 0 && block.Depth > 0;
        if (!isAcross && !isAlong) return changed;
        var space = Space(TraceModelBuilder.Settled(project, camera));
        var (left, right, front, back) = Strips(block);
        return Moved(changed, isAcross ? Math.Round(-space.X - space.Width / 2 + (left - right) / 2, 1) : 0, isAlong ? Math.Round(-space.Y - space.Height / 2 + (front - back) / 2, 1) : 0);
    }

    /// <summary>
    /// Pockets that were drawn beside an edge of the bin follow it when the bin is resized: they get larger or smaller, and keep their distance to it.
    /// Traced things and round pockets keep their size, since something real goes into them.
    /// </summary>
    /// <param name="old">The outside before, in the plane of the resized project.</param>
    public static TraceProject Followed(TraceProject project, Rect2 old, CameraPose? camera)
    {
        const double reach = 10;
        var block = project.Block;
        foreach (bool isAcross in new[] { true, false })
        {
            double half = (isAcross ? block.Width : block.Depth) / 2, low = isAcross ? old.X : old.Y, high = isAcross ? old.Right : old.Bottom;
            if (half <= 0 || Math.Abs(low + half) + Math.Abs(high - half) < .01) continue;
            var spaces = TraceModelBuilder.Whole(project, camera).Where(p => p.Placed is not null).ToDictionary(p => p.Index, p => TraceModelBuilder.Opening(p.Placed!).Bounds);
            (double From, double To) Along(Rect2 r) => isAcross ? (r.X, r.Right) : (r.Y, r.Bottom);
            (double From, double To) Beside(Rect2 r) => isAcross ? (r.Y, r.Bottom) : (r.X, r.Right);
            var items = project.Items.ToArray();
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                double turn = (item.Turn % 180 + 180) % 180;
                if (item is not { IsDrawn: true, IsUsed: true, IsTrimmed: false, Group: 0, Form: PocketForm.Rectangle } || Math.Abs(turn % 90) > .01 || !spaces.TryGetValue(i, out var own)) continue;
                var ((from, to), lane) = (Along(own), Beside(own));
                var others = spaces.Where(s => s.Key != i && Beside(s.Value) is var o && o.From < lane.To && o.To > lane.From).Select(s => Along(s.Value)).ToList();
                // An edge belongs to the pocket if nothing is between them.
                double lower = from - low is > -.01 and < reach && !others.Any(o => o.From < from) ? -half - low : 0, upper = high - to is > -.01 and < reach && !others.Any(o => o.To > to) ? half - high : 0;
                double size = to - from, sized = size + upper - lower;
                if ((lower, upper) == (0, 0) || sized < Math.Max(PocketForms.LeastSize, size / 2)) continue;
                var edge = PocketForms.SizeOf(item);
                bool isWidth = isAcross == (turn < 45 || turn > 135);
                var changed = PocketForms.Sized(item, edge.Width + (isWidth ? sized - size : 0), edge.Height + (isWidth ? 0 : sized - size));
                double by = (lower + upper) / 2;
                items[i] = changed with { X = Math.Round(item.X + (isAcross ? by : 0), 3), Y = Math.Round(item.Y + (isAcross ? 0 : by), 3) };
            }
            project = project with { Items = items };
        }
        return project;
    }

    /// <summary>The bin made large enough for all cutouts. Sides with room enough stay where they are.</summary>
    public static TraceProject? Enlarged(TraceProject project, CameraPose? camera)
    {
        var (block, space) = (project.Block, Space(TraceModelBuilder.Settled(project, camera)));
        double wall = Wall(block) + .1;
        var strip = Strips(block);
        double left = Math.Min(-block.Width / 2, space.X - wall - strip.Left), right = Math.Max(block.Width / 2, space.Right + wall + strip.Right), front = Math.Min(-block.Depth / 2, space.Y - wall - strip.Front), back = Math.Max(block.Depth / 2, space.Bottom + wall + strip.Back);
        // Whole millimeters, with what is added on the side that grows.
        static (double From, double To) Whole(double from, double to, double half)
        {
            double more = Math.Ceiling(to - from - 1e-6) - (to - from);
            return to > half + 1e-6 ? (from, to + more) : from < -half - 1e-6 ? (from - more, to) : (from, to);
        }
        ((left, right), (front, back)) = (Whole(left, right, block.Width / 2), Whole(front, back, block.Depth / 2));
        for (int more = 0; more <= 30; more++)
        {
            var changed = project with { Block = block with { Width = block.Width > 0 ? right - left + more : 0, Depth = block.Depth > 0 ? back - front + more : 0 } };
            changed = Moved(changed, block.Width > 0 ? -(left + right) / 2 : 0, block.Depth > 0 ? -(front + back) / 2 : 0);
            // Round corners can take away more.
            if (changed.Block.Width <= 1000 && changed.Block.Depth <= 1000 && Beyond(changed, camera).Count == 0) return changed;
        }
        return null;
    }

    /// <summary>Moves cutouts that reach beyond the bin back into it. Null if one is too large.</summary>
    public static TraceProject? MovedInside(TraceProject project, CameraPose? camera, IReadOnlyList<int> beyond)
    {
        if (Usable(project.Block) is not { } usable) return null;
        var parts = TraceModelBuilder.Settled(project, camera);
        foreach (var unit in beyond.Select(i => Together.Unit(project, i)).DistinctBy(u => u[0]))
        {
            var space = Space(unit.Select(i => parts[i]));
            TraceProject? placed = null;
            for (double less = .05; less < 12 && placed is null; less = less * 1.6 + .3)
            {
                var room = Polygons.Bounds(usable).Inflate(-less);
                if (space.Width > room.Width || space.Height > room.Height) break;
                var tried = Moved(project, Math.Clamp(space.X, room.X, room.Right - space.Width) - space.X, Math.Clamp(space.Y, room.Y, room.Bottom - space.Height) - space.Y, unit.Contains);
                if (!Beyond(tried, camera).Any(unit.Contains)) placed = tried;
            }
            if (placed is null) return null;
            project = placed;
        }
        return project;
    }
}
