using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.MoveBins;

using Plan = Dictionary<Bin, (double X, double Y)>;

/// <summary>Finds where a moved bin can land and which bins have to give way, disturbing as few as possible.</summary>
public static class DropPlanner
{
    /// <summary>Overlaps up to this size move the bin aside instead of its neighbors.</summary>
    const double Aside = 10;

    public const double DefaultReach = 10;

    /// <summary>Positions closer than this count as unmoved.</summary>
    public const double Unmoved = .05;

    /// <param name="exact">Only accept the requested position itself.</param>
    /// <param name="snapReach">Distance at which edges line up with others, or 0 to stay exactly at the requested position if it is free.</param>
    /// <returns>The new position of every affected bin, or null if nothing fits.</returns>
    public static Plan? Find(OrganizerProject project, Bin moving, double x, double y, bool exact = false, double snapReach = DefaultReach)
    {
        var others = project.Bins.Where(b => b != moving).ToList();
        var spots = new Spots(project);
        Plan? best = null;
        int fewest = int.MaxValue;
        // The best targets come first, so a later one must disturb fewer bins to be better.
        foreach (var target in Targets(project, moving, others, x, y, exact, snapReach))
        {
            if (fewest == 0) break;
            bool InTheWay(Bin b) => Footprints.Conflicts(project, moving, target.X, target.Y, Footprints.Of(project, b));
            var colliding = others.Where(InTheWay).ToList();
            var helpers = others.Except(colliding).OrderBy(b => SquaredDistance(b.X, b.Y, moving.X, moving.Y)).ToList();
            // If the bins in the way cannot find room, let the closest bins move as well, one more at a time.
            for (int extra = 0; extra <= helpers.Count; extra++)
            {
                var movers = colliding.Concat(helpers.Take(extra)).ToList();
                if (movers.Count >= fewest) break;
                if (Arrange(project, spots, moving, target.X, target.Y, movers, others.Except(movers)) is not { } plan) continue;
                int moved = plan.Count(p => p.Key != moving && HasMoved(p.Key, p.Value));
                if (moved < fewest) (best, fewest) = (plan, moved);
                break;
            }
        }
        return best;
    }

    public static bool HasMoved(Bin bin, (double X, double Y) spot) => Math.Abs(spot.X - bin.X) >= Unmoved || Math.Abs(spot.Y - bin.Y) >= Unmoved;

    static double SquaredDistance(double x0, double y0, double x1, double y1) => (x0 - x1) * (x0 - x1) + (y0 - y1) * (y0 - y1);

    /// <summary>
    /// The requested position and the ones around it where edges line up, best first. Each direction counts on its own: lining
    /// up costs the distance to the pointer, and not lining up as much as the largest distance that is worth it.
    /// </summary>
    static List<(double X, double Y)> Targets(OrganizerProject project, Bin moving, List<Bin> others, double x, double y, bool exact, double reach)
    {
        var range = Footprints.RangeOf(project, moving);
        if (range.IsEmpty) return new();
        if (exact) return range.Contains(x, y, 1e-7) && Footprints.IsInBounds(project, moving, x, y) ? new() { (x, y) } : new();
        var obstacles = others.SelectMany(o => Footprints.Of(project, o)).ToList();
        (x, y) = (Math.Clamp(x, range.MinX, range.MaxX), Math.Clamp(y, range.MinY, range.MaxY));
        var (besideX, besideY) = Footprints.PositionsBeside(project, moving, obstacles);
        var (lineX, lineY) = reach > 0 ? Footprints.PositionsInLine(moving, obstacles) : (new(), new());
        var xs = Candidates(x, range.MinX, range.MaxX, besideX, lineX, reach);
        var ys = Candidates(y, range.MinY, range.MaxY, besideY, lineY, reach);
        var targets = (from tx in xs from ty in ys where Footprints.IsInBounds(project, moving, tx.At, ty.At) select (X: tx.At, Y: ty.At, Cost: tx.Cost * tx.Cost + ty.Cost * ty.Cost)).ToList();
        if (project.HasShapes)
        {
            double Cost(double from, double to) => Math.Abs(from - to) < 1e-6 ? reach : Math.Abs(from - to);
            var contacts = ContactFinder.Around(x, y, Aside, reach > 0, (tx, ty) => Footprints.IsFree(project, moving, tx, ty, obstacles));
            if (contacts.Count == 0 && ContactFinder.Nearest(x, y, Aside, (tx, ty) => Footprints.IsInBounds(project, moving, tx, ty, LayoutRules.ExactTolerance)) is { } inside) contacts.Add(inside);
            targets.AddRange(contacts.Select(c => (c.X, c.Y, Cost(x, c.X) * Cost(x, c.X) + Cost(y, c.Y) * Cost(y, c.Y))));
        }
        return targets.OrderBy(t => t.Cost).Select(t => (t.X, t.Y)).ToList();
    }

    static List<(double At, double Cost)> Candidates(double requested, double min, double max, IEnumerable<double> beside, IEnumerable<double> inLine, double reach)
    {
        double Distance(double at) => Math.Abs(at - requested);
        var found = beside.Append(min).Append(max).Where(v => Distance(v) <= Math.Max(Aside, reach)).Concat(inLine.Where(v => Distance(v) <= reach))
            .Where(v => v >= min - 1e-6 && v <= max + 1e-6).OrderBy(Distance);
        var result = new List<(double At, double Cost)>();
        // Bins in a row give the same coordinate with different rounding errors.
        foreach (double at in found)
            if (!result.Any(r => Math.Abs(r.At - at) < 1e-6)) result.Add((at, Distance(at)));
        if (!result.Any(r => r.At == requested)) result.Add((requested, reach));
        return result;
    }

    /// <summary>Puts each mover at the closest free position, starting with the ones nearest to the target.</summary>
    static Plan? Arrange(OrganizerProject project, Spots spots, Bin moving, double x, double y, List<Bin> movers, IEnumerable<Bin> still)
    {
        var plan = new Plan { [moving] = (x, y) };
        var placed = spots.At(moving, x, y).Concat(still.SelectMany(b => spots.At(b, b.X, b.Y))).ToList();
        foreach (var bin in movers.OrderBy(b => SquaredDistance(b.X, b.Y, x, y)))
        {
            if (ClosestFree(project, spots, bin, placed) is not { } spot) return null;
            plan[bin] = spot;
            placed.AddRange(spots.At(bin, spot.X, spot.Y));
        }
        return plan;
    }

    static (double X, double Y)? ClosestFree(OrganizerProject project, Spots spots, Bin bin, List<Piece> placed)
    {
        var range = Footprints.RangeOf(project, bin);
        var (besideX, besideY) = Footprints.PositionsBeside(project, bin, placed);
        var xs = Nearest(bin.X, range.MinX, range.MaxX, besideX);
        var ys = Nearest(bin.Y, range.MinY, range.MaxY, besideY);
        (double X, double Y)? best = null;
        double closest = double.PositiveInfinity;
        // Nearest coordinates first, so the rest can be skipped once they are farther away than the best position.
        foreach (double x in xs)
        {
            if (SquaredDistance(x, bin.Y, bin.X, bin.Y) >= closest) break;
            foreach (double y in ys)
            {
                double distance = SquaredDistance(x, y, bin.X, bin.Y);
                if (distance >= closest) break;
                if (!spots.IsFree(bin, x, y, placed)) continue;
                (best, closest) = ((x, y), distance);
                break;
            }
        }
        return best;
    }

    /// <summary>The coordinates a bin can have, nearest first. Bins in a row give the same one with different rounding errors, which counts once.</summary>
    static List<double> Nearest(double current, double min, double max, IEnumerable<double> beside)
    {
        var result = new List<double>();
        foreach (double at in beside.Append(min).Append(max).Where(v => v >= min - 1e-6 && v <= max + 1e-6).Order())
            if (result.Count == 0 || at - result[^1] > 1e-6) result.Add(at);
        result.RemoveAll(v => Math.Abs(v - current) <= 1e-6);
        return result.Append(current).OrderBy(v => Math.Abs(v - current)).ToList();
    }

    /// <summary>Remembers what was found out about positions: one search tries the same ones again and again.</summary>
    sealed class Spots
    {
        readonly OrganizerProject project;
        readonly Dictionary<(Bin, double, double), List<Piece>> pieces = new();
        readonly Dictionary<(Bin, double, double), bool> inBounds = new();
        readonly Dictionary<(Piece, Piece), bool> tooClose = new();

        public Spots(OrganizerProject project) => this.project = project;

        public List<Piece> At(Bin bin, double x, double y)
        {
            if (!pieces.TryGetValue((bin, x, y), out var found)) pieces[(bin, x, y)] = found = Footprints.At(project, bin, x, y);
            return found;
        }

        public bool IsFree(Bin bin, double x, double y, List<Piece> placed)
        {
            if (inBounds.TryGetValue((bin, x, y), out bool inside) && !inside) return false;
            var own = At(bin, x, y);
            if (placed.Any(o => own.Any(c => IsTooClose(c, o)))) return false;
            if (!inBounds.TryGetValue((bin, x, y), out inside)) inBounds[(bin, x, y)] = inside = Footprints.IsInBounds(project, bin, x, y);
            return inside;
        }

        bool IsTooClose(Piece a, Piece b)
        {
            if (!a.Area.IsCloserThan(project.LayoutGap, b.Area, LayoutRules.SpacingTolerance)) return false;
            if (a.Outline is null && b.Outline is null) return true;
            if (!tooClose.TryGetValue((a, b), out bool close)) tooClose[(a, b)] = close = a.IsCloserThan(project.LayoutGap, b, LayoutRules.SpacingTolerance);
            return close;
        }
    }
}
