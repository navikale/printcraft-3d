using PrintCraft3D.Geometry;

namespace PrintCraft3D.WoodworkingJigs.Geometry;

/// <summary>Divides outlines with holes, seen from above, so that no mesh has to be cut.</summary>
static class Pieces
{
    /// <summary>A place at a cut that is left free for a joint.</summary>
    public readonly record struct Bay(double Y, double Half, double Deep);

    /// <summary>What lies between two cuts.</summary>
    /// <param name="rings">Outlines turn to the left, and holes to the right.</param>
    /// <param name="low">The cut at the left, or null at the end.</param>
    public static List<Outline> Between(List<Outline> rings, double? low, double? high, IReadOnlyList<Bay> lowBays, IReadOnlyList<Bay> highBays)
    {
        if (low is { } a) rings = Keep(rings, a, 1, lowBays);
        if (high is { } b) rings = Keep(rings, b, -1, highBays);
        return rings;
    }

    /// <summary>Every outline with the holes in it, both as they are turned.</summary>
    public static IEnumerable<(Outline Outline, List<Outline> Holes)> Grouped(List<Outline> rings)
    {
        var outlines = rings.Where(r => Polygons.SignedArea(r) > 0).ToList();
        var holes = rings.Where(r => Polygons.SignedArea(r) < 0).ToList();
        return outlines.Select(o => (o, outlines.Count == 1 ? holes : holes.Where(h => Outlines.Contains(o, h[0])).ToList()));
    }

    /// <param name="side">1 for what is right of the cut, -1 for what is left of it.</param>
    static List<Outline> Keep(List<Outline> rings, double at, int side, IReadOnlyList<Bay> bays)
    {
        // The cut goes through no corner.
        while (rings.Any(r => r.Any(q => Math.Abs(q.X - at) < 1e-5))) at += side * 3.1e-5;
        bool IsKept((double X, double Y) q) => (q.X - at) * side > 0;
        var result = new List<Outline>();
        // What is kept of a ring that is cut, from where it comes in to where it goes out.
        var runs = new List<Outline>();
        foreach (var ring in rings)
        {
            if (ring.All(IsKept)) result.Add(ring);
            int start = Enumerable.Range(0, ring.Count).FirstOrDefault(i => !IsKept(ring[i]) && IsKept(ring[(i + 1) % ring.Count]), -1);
            if (start < 0) continue;
            Outline? run = null;
            for (int i = 0; i < ring.Count; i++)
            {
                var (p, q) = (ring[(start + i) % ring.Count], ring[(start + i + 1) % ring.Count]);
                if (IsKept(p) != IsKept(q))
                {
                    (double X, double Y) cross = (at, p.Y + (q.Y - p.Y) * (at - p.X) / (q.X - p.X));
                    if (run is null) run = new() { cross };
                    else
                    {
                        run.Add(cross);
                        runs.Add(run);
                        run = null;
                    }
                }
                if (IsKept(q)) run!.Add(q);
            }
        }

        // Along the cut, material begins and ends by turns.
        var ends = runs.SelectMany((r, i) => new[] { (r[0].Y, Run: i, IsIn: true), (r[^1].Y, Run: i, IsIn: false) }).OrderBy(e => e.Y).ThenBy(e => e.IsIn == side > 0).ToList();
        var following = new Dictionary<int, int>();
        for (int i = 0; i + 1 < ends.Count; i += 2)
        {
            var (from, to) = ends[i].IsIn ? (ends[i + 1], ends[i]) : (ends[i], ends[i + 1]);
            following[from.Run] = to.Run;
        }
        while (following.Count > 0)
        {
            var ring = new Outline();
            for (int run = following.Keys.First(); following.Remove(run, out int then); run = then)
            {
                ring.AddRange(runs[run]);
                double from = runs[run][^1].Y, to = runs[then][0].Y;
                int way = Math.Sign(to - from);
                foreach (var bay in bays.Where(b => (b.Y - from) * way > 0 && (to - b.Y) * way > 0).OrderBy(b => b.Y * way))
                    ring.AddRange(new[] { (at, bay.Y - way * bay.Half), (at + side * bay.Deep, bay.Y - way * bay.Half), (at + side * bay.Deep, bay.Y + way * bay.Half), (at, bay.Y + way * bay.Half) });
            }
            if (ring.Count >= 3 && Math.Abs(Polygons.SignedArea(ring)) > 1e-6) result.Add(ring);
        }
        return result;
    }
}
