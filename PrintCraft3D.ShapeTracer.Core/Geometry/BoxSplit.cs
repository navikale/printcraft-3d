using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Features;

namespace PrintCraft3D.ShapeTracer.Geometry;

/// <summary>A cut through one piece of the block, in the plane of the cutouts.</summary>
/// <param name="Cut">Which of the cuts made it.</param>
/// <param name="Piece">What it cuts in two.</param>
/// <param name="Crossed">How much of it goes through cutouts.</param>
/// <param name="LowWall">What is left between the cut and the closest cutout at its left or in front of it. Infinite without one, and 0 if the cut goes through one.</param>
public sealed record CutLine(int Cut, bool IsUpright, double At, Rect2 Piece, double Crossed, double LowWall, double HighWall, IReadOnlyList<int> Through)
{
    public double From => IsUpright ? Piece.Y : Piece.X;
    public double To => IsUpright ? Piece.Bottom : Piece.Right;
}

/// <param name="Area">In the plane of the cutouts.</param>
/// <param name="Mesh">Where it is in the block.</param>
/// <param name="Things">The cutouts that are in it, at least in part.</param>
public sealed record BoxPiece(string Name, Rect2 Area, TriangleMesh Mesh, IReadOnlyList<int> Things);

/// <summary>Decides where a block is cut for the printer: between the cutouts, with a wall at both sides, and through them only where nothing else helps.</summary>
public sealed class BoxSplit
{
    const double Step = .5, LeastPiece = 20, LeastOwn = 10;
    const int MostPieces = 48;

    /// <param name="Deep">The deepest place in it.</param>
    sealed record Hole(int Index, int Unit, double Deep, Rect2 Bounds, IReadOnlyList<Outline> Loops);

    readonly TraceProject project;
    readonly Rect2 area;
    readonly double height;
    readonly List<Hole> holes;
    readonly double bedWidth, bedDepth;
    readonly PlacedCaption? caption;

    public BoxSplit(TraceProject project, IReadOnlyList<TracedPart> parts, Rect2 area, double height, PlacedCaption? caption)
    {
        (this.project, this.area, this.height, this.caption) = (project, area, height, caption);
        holes = parts.Where(p => p.Placed is not null).SelectMany(p =>
        {
            var loops = TraceModelBuilder.Opening(p.Placed!).Openings.Select(o => o.Lower).ToList();
            if (loops.Count == 0) return Enumerable.Empty<Hole>();
            return new[] { new Hole(p.Index, Together.Unit(project, p.Index)[0], Math.Min(height, p.Placed!.Grabs.Select(g => g.Depth).Append(p.Placed.Depth).Max()), Polygons.Bounds(loops.SelectMany(o => o).ToList()), loops) };
        }).ToList();
        Joint = project.Split.IsGlued ? null : new(project.Split.Link);
        (bedWidth, bedDepth) = (project.Printer.Width - (Joint?.Out ?? 0), project.Printer.Depth - (Joint?.Out ?? 0));
        Make();
    }

    public SeamJoint? Joint { get; }
    public IReadOnlyList<BoxCut> Cuts { get; private set; } = Array.Empty<BoxCut>();
    public IReadOnlyList<CutLine> Lines { get; private set; } = Array.Empty<CutLine>();
    public IReadOnlyList<Rect2> Areas { get; private set; } = Array.Empty<Rect2>();
    /// <summary>Cutouts that should be on pieces of their own, but no straight cut goes between them.</summary>
    public IReadOnlyList<IReadOnlyList<int>> Stuck { get; private set; } = Array.Empty<IReadOnlyList<int>>();
    /// <summary>Own cuts that do not cut anything, by their numbers.</summary>
    public IReadOnlyList<int> Idle { get; private set; } = Array.Empty<int>();

    /// <summary>The wall between a cut and a cutout, which is the same as to the outside of the block.</summary>
    public double Wall => Bin.Wall(project.Block);
    public bool IsThin(CutLine line) => line.Crossed <= 0 && Math.Min(line.LowWall, line.HighWall) < Wall - .02;
    public bool FitsBed(Rect2 piece) => Pieces(piece) == 1;

    void Make()
    {
        var pieces = new List<Rect2> { area };
        if (area.Width <= 0 || project.Split.Mode == SplitMode.OnePiece)
        {
            Areas = pieces;
            return;
        }
        var (cuts, lines, stuck) = (new List<BoxCut>(), new List<CutLine>(), new List<IReadOnlyList<int>>());
        if (project.Split.Mode == SplitMode.Own)
        {
            var idle = new List<int>();
            foreach (var cut in project.Split.Cuts)
            {
                var cutPieces = pieces.Where(p => IsCut(p, cut)).ToList();
                if (cutPieces.Count == 0) idle.Add(cuts.Count);
                foreach (var piece in cutPieces) Divide(piece, cut.IsUpright, cut.At, cuts.Count);
                cuts.Add(cut);
            }
            Idle = idle;
        }
        else
        {
            var open = new Queue<Rect2>(pieces);
            while (open.Count > 0 && pieces.Count < MostPieces)
            {
                var piece = open.Dequeue();
                var line = project.Split.Mode == SplitMode.EachTool ? Between(piece, stuck) : null;
                if (line is null && !FitsBed(piece)) line = Fitting(piece);
                if (line is null) continue;
                cuts.Add(new(line.IsUpright, Math.Round(line.At, 2), Math.Round((line.From + line.To) / 2, 2)));
                foreach (var part in Divide(piece, line.IsUpright, Math.Round(line.At, 2), cuts.Count - 1)) open.Enqueue(part);
            }
        }
        (Cuts, Lines, Stuck) = (cuts, lines, stuck);
        // In rows, from the upper left corner.
        Areas = pieces.OrderByDescending(p => Math.Round(p.Bottom, 1)).ThenBy(p => p.X).ToList();

        Rect2[] Divide(Rect2 piece, bool isUpright, double at, int cut)
        {
            lines.Add(Measured(piece, isUpright, at, cut));
            var parts = isUpright ? new[] { new Rect2(piece.X, piece.Y, at - piece.X, piece.Height), new Rect2(at, piece.Y, piece.Right - at, piece.Height) }
                : new[] { new Rect2(piece.X, piece.Y, piece.Width, at - piece.Y), new Rect2(piece.X, at, piece.Width, piece.Bottom - at) };
            pieces.Remove(piece);
            pieces.AddRange(parts);
            return parts;
        }
    }

    static bool IsCut(Rect2 p, BoxCut c)
    {
        var (low, high, from, to) = c.IsUpright ? (p.X, p.Right, p.Y, p.Bottom) : (p.Y, p.Bottom, p.X, p.Right);
        return c.At > low + LeastOwn && c.At < high - LeastOwn && (c.Beside is not { } b || b > from && b < to);
    }

    /// <summary>The fewest pieces that the printer needs for this one.</summary>
    int Pieces(Rect2 p)
    {
        const double same = .01;
        int Count(double width, double depth) => (int)Math.Ceiling((p.Width - same) / width) * (int)Math.Ceiling((p.Height - same) / depth);
        // One that is not cut has no rails that stick out.
        if (p.Width >= area.Width - same && p.Height >= area.Height - same && Math.Max(1, Math.Min(Fit(project.Printer.Width, project.Printer.Depth), Fit(project.Printer.Depth, project.Printer.Width))) == 1) return 1;
        return Math.Max(1, Math.Min(Count(bedWidth, bedDepth), Count(bedDepth, bedWidth)));
        int Fit(double width, double depth) => p.Width <= width + same && p.Height <= depth + same ? 1 : 2;
    }

    // ---- Where to cut

    /// <summary>What a cut at some place goes through, and the walls it leaves.</summary>
    public CutLine Measured(Rect2 piece, bool isUpright, double at, int cut = -1)
    {
        var (from, to) = isUpright ? (piece.Y, piece.Bottom) : (piece.X, piece.Right);
        double crossed = 0, low = double.PositiveInfinity, high = double.PositiveInfinity;
        var through = new List<int>();
        foreach (var hole in holes)
        {
            var (first, last) = isUpright ? (hole.Bounds.Y, hole.Bounds.Bottom) : (hole.Bounds.X, hole.Bounds.Right);
            if (last <= from || first >= to) continue;
            double own = 0;
            foreach (var loop in hole.Loops)
            {
                var meets = new List<double>();
                for (int i = 0; i < loop.Count; i++)
                {
                    var (p, q) = (Of(loop[i]), Of(loop[(i + 1) % loop.Count]));
                    if (p.Off > at != q.Off > at) meets.Add(p.Along + (q.Along - p.Along) * (at - p.Off) / (q.Off - p.Off));
                    // Places of the edge that are beside the cut, also where it leaves the piece.
                    if (p.Along >= from && p.Along <= to) Near(p.Off);
                    foreach (double end in new[] { from, to }) if (p.Along > end != q.Along > end) Near(p.Off + (q.Off - p.Off) * (end - p.Along) / (q.Along - p.Along));
                }
                meets.Sort();
                for (int i = 0; i + 1 < meets.Count; i += 2) own += Math.Max(0, Math.Min(to, meets[i + 1]) - Math.Max(from, meets[i]));
            }
            if (own < .05) continue;
            crossed += own;
            through.Add(hole.Index);
        }
        return new(cut, isUpright, at, piece, crossed, crossed > 0 ? 0 : low, crossed > 0 ? 0 : high, through);

        (double Off, double Along) Of((double X, double Y) q) => isUpright ? (q.X, q.Y) : (q.Y, q.X);
        void Near(double off)
        {
            if (off <= at) low = Math.Min(low, at - off);
            else high = Math.Min(high, off - at);
        }
    }

    /// <summary>All cuts through a piece that are worth a look. Those between cutouts are also tried in the middle of the wall.</summary>
    List<CutLine> Tried(Rect2 piece)
    {
        var places = new List<(bool IsUpright, double At)>();
        foreach (bool isUpright in new[] { true, false })
        {
            var (low, high) = isUpright ? (piece.X, piece.Right) : (piece.Y, piece.Bottom);
            double edge = Math.Min(LeastPiece, (high - low) / 3);
            for (double at = low + edge; at <= high - edge; at += Step) places.Add((isUpright, at));
            // Exactly as large as the printer can do.
            foreach (double bed in new[] { bedWidth, bedDepth }) foreach (double at in new[] { low + bed, high - bed }) if (at > low + edge && at < high - edge) places.Add((isUpright, at));
            // Walls can be thinner than a step.
            var offs = holes.SelectMany(h => isUpright ? new[] { h.Bounds.X, h.Bounds.Right } : new[] { h.Bounds.Y, h.Bounds.Bottom }).Order().ToList();
            for (int i = 0; i + 1 < offs.Count; i++) if (offs[i + 1] - offs[i] is > .05 and < 4 * Step && (offs[i] + offs[i + 1]) / 2 is var at && at > low + LeastOwn && at < high - LeastOwn) places.Add((isUpright, at));
        }
        var lines = places.AsParallel().AsOrdered().Select(p => Measured(piece, p.IsUpright, p.At)).ToList();
        var middle = lines.Where(l => l.Crossed <= 0 && l.LowWall + l.HighWall < 8 * Wall).Select(l => (l.IsUpright, At: Math.Round(l.At + (l.HighWall - l.LowWall) / 2, 2))).Distinct().ToList();
        lines.AddRange(middle.AsParallel().AsOrdered().Select(p => Measured(piece, p.IsUpright, p.At)).ToList());
        return lines;
    }

    /// <summary>The best cut that makes a piece smaller for the printer.</summary>
    CutLine? Fitting(Rect2 piece)
    {
        double before = Pieces(piece);
        return Tried(piece).MinBy(l =>
        {
            var (a, b) = l.IsUpright ? (l.At - l.Piece.X, l.Piece.Right - l.At) : (l.At - l.Piece.Y, l.Piece.Bottom - l.At);
            Rect2 Side(double size) => l.IsUpright ? new(0, 0, size, piece.Height) : new(0, 0, piece.Width, size);
            double wall = l.Crossed > 0 ? 1.5 + l.Crossed / 100 : Math.Max(0, Wall - Math.Min(l.LowWall, l.HighWall)) / Wall * .9;
            // High joints need more than the usual wall.
            if (l.Crossed <= 0 && Joint is { } joint) wall += .25 * Math.Max(0, 1 - Math.Min(l.LowWall, l.HighWall) / (joint.Depth + 1.5));
            // One more piece is better than a cut through a tool, and halves are better than strips.
            return Pieces(Side(a)) + Pieces(Side(b)) - before + wall + .3 * Math.Abs(a - b) / (a + b);
        });
    }

    /// <summary>The best cut between cutouts of a piece that has several.</summary>
    CutLine? Between(Rect2 piece, List<IReadOnlyList<int>> stuck)
    {
        const double least = .4;
        var within = holes.Where(h => h.Bounds.Right > piece.X + .1 && h.Bounds.X < piece.Right - .1 && h.Bounds.Bottom > piece.Y + .1 && h.Bounds.Y < piece.Bottom - .1).ToList();
        if (within.Select(h => h.Unit).Distinct().Count() < 2) return null;
        var best = Tried(piece).Where(l => l.Crossed <= 0 && double.IsFinite(l.LowWall) && double.IsFinite(l.HighWall) && Math.Min(l.LowWall, l.HighWall) >= least && IsApart(l))
            .OrderByDescending(l => Math.Round(Math.Min(Wall, Math.Min(l.LowWall, l.HighWall)), 2)).ThenBy(l => l.To - l.From).ThenBy(l => Math.Abs(l.LowWall - l.HighWall)).FirstOrDefault();
        if (best is null) stuck.Add(within.Select(h => h.Index).ToList());
        return best;

        // Merged cutouts stay on one piece.
        bool IsApart(CutLine l)
        {
            bool IsLow(Hole h) => l.IsUpright ? h.Bounds.X + h.Bounds.Width / 2 < l.At : h.Bounds.Y + h.Bounds.Height / 2 < l.At;
            return within.GroupBy(h => h.Unit).All(g => g.Select(IsLow).Distinct().Count() == 1);
        }
    }

    /// <summary>The best place for one more cut: through the largest piece, or the one with a place, between its cutouts if possible.</summary>
    public BoxCut? Another(bool isUpright)
    {
        foreach (var piece in Areas.OrderByDescending(p => isUpright ? p.Width : p.Height))
        {
            var (low, size) = isUpright ? (piece.X, piece.Width) : (piece.Y, piece.Height);
            if (size < 2 * LeastOwn + 2) continue;
            var line = Tried(piece).Where(l => l.IsUpright == isUpright && l.At > low + LeastOwn && l.At < low + size - LeastOwn).MinBy(l => (l.Crossed > 0 ? 1 + l.Crossed / 100 : Math.Max(0, Wall - Math.Min(l.LowWall, l.HighWall)) / Wall * .6) + Math.Abs(l.At - low - size / 2) / size);
            if (line is not null) return new(isUpright, Math.Round(line.At, 1), Math.Round((line.From + line.To) / 2, 2));
        }
        return null;
    }

    // ---- Pieces

    IReadOnlyList<Seam> Seams()
    {
        const double same = .01;
        var seams = new List<Seam>();
        double x = area.X + area.Width / 2, y = area.Y + area.Height / 2;
        for (int i = 0; i < Areas.Count; i++)
            for (int k = 0; k < Areas.Count; k++)
            {
                var (a, b) = (Areas[i], Areas[k]);
                double low = Math.Max(a.Y, b.Y), high = Math.Min(a.Bottom, b.Bottom), left = Math.Max(a.X, b.X), right = Math.Min(a.Right, b.Right);
                if (Math.Abs(a.Right - b.X) < same && high - low > same) seams.Add(new(true, b.X - x, low - y, high - y, i, k));
                if (Math.Abs(a.Bottom - b.Y) < same && right - left > same) seams.Add(new(false, b.Y - y, left - x, right - x, i, k));
            }
        return seams;
    }

    /// <summary>Cuts the finished block, which stands with its middle at the origin.</summary>
    public (IReadOnlyList<BoxPiece> Pieces, IReadOnlyList<(string Name, TriangleMesh Mesh)> Keys, IReadOnlyList<Rect2> Joints) Build(TriangleMesh mesh, List<string> notes, CancellationToken cancel)
    {
        double x = area.X + area.Width / 2, y = area.Y + area.Height / 2;
        var meshes = Areas.AsParallel().AsOrdered().Select(a => MeshCut.Within(mesh, new Rect2(a.X - x, a.Y - y, a.Width, a.Height).Slit(SeamJoint.Slit, a, area))).ToArray();
        cancel.ThrowIfCancellationRequested();
        var keys = new List<(string, TriangleMesh)>();
        var marks = new List<Rect2>();
        int bare = 0, silent = 0;
        if (Joint is not null)
        {
            var ground = new Heights(this);
            foreach (var seam in Seams())
            {
                var joint = Joint;
                var places = Places(seam, ground, joint);
                if (places.Count == 0 && project.Split.Link.Kind == SideJointKind.RailClick)
                {
                    // Shallow material has room for rails that only slide in.
                    joint = new(project.Split.Link with { Kind = SideJointKind.Rail });
                    places = Places(seam, ground, joint);
                    if (places.Count > 0) silent++;
                }
                if (places.Count == 0) bare++;
                foreach (var place in places)
                {
                    cancel.ThrowIfCancellationRequested();
                    (meshes[seam.Low], meshes[seam.High]) = joint.Join(meshes[seam.Low], meshes[seam.High], seam, place);
                    if (project.Split.Link.Kind == SideJointKind.Keys) keys.Add(($"Key {keys.Count + 1}", joint.Key(place)));
                    double d = joint.Depth - 1, l = joint.HalfLength - 1;
                    marks.Add(seam.IsUpright ? new(seam.At + x - d, place.Along + y - l, 2 * d, 2 * l) : new(place.Along + x - l, seam.At + y - d, 2 * l, 2 * d));
                }
            }
        }
        if (silent > 0) notes.Add($"The rails at {(silent == 1 ? "one side of a piece" : $"{silent} sides of pieces")} do not click, because the material there is too shallow.");
        if (bare > 0) notes.Add($"There is no room for a joint at {(bare == 1 ? "one side of a piece" : $"{bare} sides of pieces")}, so glue the pieces there. {(project.Split.Link.Kind == SideJointKind.Magnets ? "Rails and keys need less height than magnets, a" : "A")} floor of 3 mm or more has room for {(project.Split.Link.Kind == SideJointKind.Magnets ? "them" : "joints")} below the cutouts.");
        var pieces = Areas.Select((a, i) =>
        {
            var within = holes.Where(h => Math.Min(h.Bounds.Right, a.Right) - Math.Max(h.Bounds.X, a.X) > 2 && Math.Min(h.Bounds.Bottom, a.Bottom) - Math.Max(h.Bounds.Y, a.Y) > 2).Select(h => h.Index).Where(k => project.Items[k].Joins is null).ToList();
            string names = within.Count is > 0 and <= 2 ? " - " + string.Join(", ", within.Select(k => project.Items[k].Name)) : "";
            return new BoxPiece($"Piece {i + 1}{names}", a, meshes[i], within);
        }).ToList();
        return (pieces, keys, marks);
    }

    /// <summary>Spreads joints along a seam, and moves each to where the material is high enough for it.</summary>
    List<SeamPlace> Places(Seam seam, Heights ground, SeamJoint joint)
    {
        const double usual = 70;
        double length = seam.To - seam.From, half = joint.HalfLength, edge = half + 1.5;
        var found = new List<SeamPlace>();
        // Joints of a seam that crosses this one need their room too.
        double first = seam.From + edge + (IsEnd(seam.From) ? 0 : joint.Depth), last = seam.To - edge - (IsEnd(seam.To) ? 0 : joint.Depth);
        if (last < first) return found;
        var free = new List<SeamPlace>();
        for (double s = first; s <= last + 1e-6; s += 1) if (ground.Under(seam, s, joint) is var h && h >= joint.LeastHeight) free.Add(new(s, h));
        int count = project.Split.Joints > 0 ? project.Split.Joints : Math.Clamp((int)Math.Round(length / usual) + 1, 1, 8);
        for (int i = 0; i < count; i++)
        {
            double wanted = count == 1 ? (first + last) / 2 : first + (last - first) * i / (count - 1);
            var open = free.Where(p => found.All(o => Math.Abs(o.Along - p.Along) >= 2 * half + 1)).ToList();
            if (open.Count == 0) break;
            found.Add(open.MinBy(p => Math.Abs(p.Along - wanted) + (p.Height < 6 ? 20 : 0)));
        }
        return found;

        bool IsEnd(double at)
        {
            double limit = seam.IsUpright ? area.Height / 2 : area.Width / 2;
            return Math.Abs(Math.Abs(at) - limit) < .01;
        }
    }

    /// <summary>How high the material is everywhere, with some wall beside every cutout.</summary>
    sealed class Heights
    {
        const double Cell = 1, Beside = .8;
        readonly BoxSplit split;
        readonly int columns, rows;
        readonly float[] values;

        public Heights(BoxSplit split)
        {
            this.split = split;
            var area = split.area;
            (columns, rows) = ((int)Math.Ceiling(area.Width / Cell) + 1, (int)Math.Ceiling(area.Height / Cell) + 1);
            values = Enumerable.Repeat((float)split.height, columns * rows).ToArray();
            foreach (var hole in split.holes)
            {
                var field = DistanceField.Of(hole.Loops, 3);
                Lower(hole.Bounds.Inflate(2), q => field.Distance(q) < Beside + Cell * .5, split.height - hole.Deep);
            }
            if (split.project.Block.CaptionStyle == CaptionStyle.Cut && split.caption is { } caption) Lower(Polygons.Bounds(caption.Frame).Inflate(1), _ => true, split.height - Captions.Depth);
            // Round corners of the block have nothing below.
            var outline = Bin.Outline(split.project.Block, area);
            double r = split.project.Block.CornerRadius + 2;
            foreach (var corner in new[] { (area.X, area.Y), (area.Right - r, area.Y), (area.X, area.Bottom - r), (area.Right - r, area.Bottom - r) }) Lower(new(corner.Item1, corner.Item2, r, r), q => !Outlines.Contains(outline, q), 0);
        }

        void Lower(Rect2 where, Func<(double X, double Y), bool> isIn, double to)
        {
            var area = split.area;
            int left = Math.Max(0, (int)((where.X - area.X) / Cell)), right = Math.Min(columns - 1, (int)Math.Ceiling((where.Right - area.X) / Cell)), low = Math.Max(0, (int)((where.Y - area.Y) / Cell)), high = Math.Min(rows - 1, (int)Math.Ceiling((where.Bottom - area.Y) / Cell));
            for (int j = low; j <= high; j++)
                for (int i = left; i <= right; i++)
                    if (values[j * columns + i] > to && isIn((area.X + i * Cell, area.Y + j * Cell))) values[j * columns + i] = (float)to;
        }

        /// <summary>The least height where a joint would be.</summary>
        public double Under(Seam seam, double along, SeamJoint joint)
        {
            var area = split.area;
            double at = seam.At + (seam.IsUpright ? area.Width : area.Height) / 2, middle = along + (seam.IsUpright ? area.Height : area.Width) / 2, least = double.MaxValue;
            for (double d = at - joint.Depth; ; d = Math.Min(d + Cell, at + joint.Depth))
            {
                for (double s = middle - joint.HalfLength; ; s = Math.Min(s + Cell, middle + joint.HalfLength))
                {
                    var (i, j) = seam.IsUpright ? (d, s) : (s, d);
                    int column = (int)Math.Round(i / Cell), row = (int)Math.Round(j / Cell);
                    if (column < 0 || row < 0 || column >= columns || row >= rows) return 0;
                    least = Math.Min(least, values[row * columns + column]);
                    if (s >= middle + joint.HalfLength) break;
                }
                if (d >= at + joint.Depth) break;
            }
            return least;
        }
    }
}

public static class PieceEdges
{
    /// <summary>Takes something off at the sides where a piece was cut, but not at the outside of the block.</summary>
    public static Rect2 Slit(this Rect2 box, double by, Rect2 piece, Rect2 whole)
    {
        const double same = .01, beyond = 5;
        double Low(double at, double end) => Math.Abs(at - end) < same ? -beyond : by;
        double left = Low(piece.X, whole.X), front = Low(piece.Y, whole.Y), right = -Low(piece.Right, whole.Right), back = -Low(piece.Bottom, whole.Bottom);
        return new(box.X + left, box.Y + front, box.Width - left + right, box.Height - front + back);
    }

    /// <summary>Lays a mesh at the origin.</summary>
    public static (TriangleMesh Mesh, double Width, double Depth) Laid(TriangleMesh mesh, bool isTurned = false)
    {
        var result = new TriangleMesh();
        var points = mesh.Vertices.ConvertAll(v => isTurned ? new V3(-v.Y, v.X, v.Z) : v);
        double x = points.Min(v => v.X), y = points.Min(v => v.Y), z = points.Min(v => v.Z);
        result.Vertices.AddRange(points.Select(v => new V3(v.X - x, v.Y - y, v.Z - z)));
        result.Faces.AddRange(mesh.Faces);
        result.SolidStarts.AddRange(mesh.SolidStarts);
        return (result, points.Max(v => v.X) - x, points.Max(v => v.Y) - y);
    }
}
