using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Features;
using PrintCraft3D.ShapeTracer.Imaging;
using PrintCraft3D.ShapeTracer.Shapes;

namespace PrintCraft3D.ShapeTracer.Geometry;

/// <summary>A thing with its pocket.</summary>
/// <param name="Index">In the list of the project.</param>
/// <param name="OnSheet">In its place in the photo.</param>
/// <param name="Placed">In its place in the inset. Null if it is left out, or not cut but filled.</param>
public sealed record TracedPart(int Index, TracedItem Item, FittedShape Shape, TracedPocket OnSheet, TracedPocket? Placed)
{
    /// <summary>Around the material that stays, in its place in the inset. Empty for a cutout.</summary>
    public IReadOnlyList<Outline> Filled { get; init; } = Array.Empty<Outline>();
}

/// <param name="Area">The block, in the plane of the pockets.</param>
/// <param name="Mesh">Null without a pocket. It stands on the ground with its middle at the origin.</param>
/// <param name="TextStart">First vertex of the raised letters.</param>
/// <param name="TestPiece">A thin sheet with the openings, to try the things on.</param>
public sealed record TraceModel(TraceProject Project, IReadOnlyList<TracedPart> Parts, TracedInset? Inset, Rect2 Area, double Height, TriangleMesh? Mesh, int TextStart, TriangleMesh? TestPiece, IReadOnlyList<string> Notes)
{
    /// <summary>The size that the paper seems to have, if another one was chosen.</summary>
    public PaperSize? LikelyPaper { get; init; }
    public PlacedCaption? Caption { get; init; }
    /// <summary>Where the block is cut. Null without a block.</summary>
    public BoxSplit? Split { get; init; }
    /// <summary>The block as it is printed. Empty if it is in one piece.</summary>
    public IReadOnlyList<BoxPiece> Pieces { get; init; } = Array.Empty<BoxPiece>();
    /// <summary>Loose parts that hold the pieces together.</summary>
    public IReadOnlyList<(string Name, TriangleMesh Mesh)> Keys { get; init; } = Array.Empty<(string, TriangleMesh)>();
    /// <summary>Where joints are, in the plane of the cutouts.</summary>
    public IReadOnlyList<Rect2> Joints { get; init; } = Array.Empty<Rect2>();
}

public sealed class TraceModelBuilder
{
    const double UsualLeastFloor = 2, TestHeight = 1.6;

    readonly ITextOutlines text;
    readonly TraceStudio studio;
    public TraceModelBuilder(ITextOutlines text, TraceStudio studio) => (this.text, this.studio) = (text, studio);

    /// <summary>The shape of a thing on the sheet, and its pocket there.</summary>
    public static TracedPart Part(TraceProject project, int index, CameraPose? camera)
    {
        var item = project.Items[index];
        var shape = ShapeFitter.Fit(item, camera);
        var pocket = new TracedPocket { Name = item.Name, Points = TracedInset.ToPoints(item.IsFilled ? shape.Outline : Rounded(project.Block, item, shape)), Holes = shape.Holes.Select(TracedInset.ToPoints).ToArray(), Depth = item.PocketDepth, Clearance = item.Room, Kept = item.Kept, Grabs = item.Grabs.Select(g => Moved(g, ShapeFitter.Corrected((g.X, g.Y), item, camera))).ToArray() };
        var placed = item.IsUsed ? pocket.Placed(-shape.Middle.X, -shape.Middle.Y, 0).Placed(item.X, item.Y, item.Turn, item.IsMirrored) : null;
        return item.IsFilled ? new(index, item, shape, pocket, null) { Filled = placed is null ? Array.Empty<Outline>() : Around(placed) } : new(index, item, shape, pocket, placed);
    }

    /// <summary>The edge of an area with its clearance, and of the holes in it. Finger grabs are only for cutouts.</summary>
    static IReadOnlyList<Outline> Around(TracedPocket pocket)
    {
        if (pocket.Clearance <= 0) return pocket.Loops.ToList();
        var shape = Opening(pocket with { Grabs = Array.Empty<FingerGrab>() });
        return shape.Openings.Select(o => o.Lower).Concat(shape.Pegs.Select(p => p.Outline)).ToList();
    }

    /// <summary>The outline with the corner radius that all cutouts have. Its sharp corners are kept in the shape, so they can still be edited.</summary>
    static Outline Rounded(TraceBlock block, TracedItem item, FittedShape shape)
    {
        const double smooth = 20;
        double radius = block.PocketRadius;
        if (radius <= 0 || shape.Outline.Count < 3) return shape.Outline;
        if (item is { IsDrawn: true, Form: PocketForm.Rectangle or PocketForm.Corner, Edge.Count: > 0 } && PocketForms.SizeOf(item) is var size)
            return Outlines.Translate(PocketForms.Outline(item.Form.Value, size.Width, size.Height, Math.Max(.05, radius - item.Clearance)), shape.Middle.X, shape.Middle.Y);
        var outline = Outlines.Simplify(shape.Outline, .01);
        if (Polygons.SignedArea(outline) < 0) outline.Reverse();
        // The clearance makes outer corners rounder and inner ones sharper.
        double turn = Math.Sin(smooth * Math.PI / 180);
        outline = Polygons.RoundPolygon(outline, radius - item.Clearance, 12, roundConcave: false, smoothTurn: turn);
        outline.Reverse();
        outline = Polygons.RoundPolygon(outline, radius + item.Clearance, 12, roundConcave: false, smoothTurn: turn);
        outline.Reverse();
        return Outlines.IsSimple(outline) ? outline : shape.Outline;
    }

    /// <summary>The outside of the block, in the plane of the pockets.</summary>
    public static Rect2 Area(TraceProject project, IReadOnlyList<TracedPart> parts) => InsetOf(project, parts) is { } inset ? Bin.Area(project.Block, InsetShape.Of(inset).Bounds) : default;

    /// <summary>The depth of the deepest pocket or finger grab. 0 without any.</summary>
    public static double Deepest(TraceProject project) => project.Items.Where(i => i is { IsUsed: true, IsFilled: false }).SelectMany(i => i.Grabs.Select(g => g.Depth).Append(i.PocketDepth)).DefaultIfEmpty().Max();

    /// <summary>The height of the block.</summary>
    public static double HeightOf(TraceProject project) => project.Block.Height > 0 ? project.Block.Height : Deepest(project) + project.Block.Floor;

    /// <summary>Where the caption of a block goes.</summary>
    public PlacedCaption? Caption(TraceBlock block, Rect2 area) => Captions.Place(block, area, text);

    /// <summary>All things with their pockets, which are cut back where they yield to others, and end where the bin ends.</summary>
    public static IReadOnlyList<TracedPart> Parts(TraceProject project, CameraPose? camera)
    {
        var parts = Settled(project, camera);
        if (Bin.Usable(project.Block) is { } usable) parts = parts.Select(p => p.Placed is { } placed ? p with { Placed = placed.Within(usable) } : p).ToList();
        return project.Block.PocketRadius <= 0 ? parts : parts.AsParallel().AsOrdered().Select(p => p.Placed is { } placed && placed.Kept.Count > p.Item.Kept.Count ? p with { Placed = CutRounded(placed, Sharp(p.Item, placed), project.Block.PocketRadius) } : p).ToList();
    }

    /// <summary>A rectangle whose corners are not round yet, since a cut can go through them. Others stay as they are.</summary>
    static TracedPocket Sharp(TracedItem item, TracedPocket placed)
    {
        if (item is not { IsDrawn: true, Form: PocketForm.Rectangle }) return placed;
        var size = PocketForms.SizeOf(item);
        return placed with { Points = (placed with { Points = TracedInset.ToPoints(Outlines.Rectangle(new(-size.Width / 2, -size.Height / 2, size.Width, size.Height))), Holes = Array.Empty<IReadOnlyList<double>>(), Kept = Array.Empty<IReadOnlyList<IReadOnlyList<double>>>(), Grabs = Array.Empty<FingerGrab>() }).Placed(item.X, item.Y, item.Turn).Points };
    }

    /// <summary>Gives the usual radius to corners that came from cutting a pocket back, by keeping some material in them.</summary>
    /// <param name="sharp">The same with corners that are not round yet.</param>
    static TracedPocket CutRounded(TracedPocket pocket, TracedPocket sharp, double radius)
    {
        // Corners of a cut can have a short slanted piece.
        const double blunt = 2, beyond = 1;
        var kept = new List<IReadOnlyList<IReadOnlyList<double>>>();
        foreach (var opening in Opening(sharp with { Grabs = Array.Empty<FingerGrab>() }).Openings)
        {
            var outline = Outlines.Simplify(opening.Lower, .03);
            if (Polygons.SignedArea(outline) < 0) outline.Reverse();
            var edges = OutlineEdits.EdgesOf(outline);
            for (int i = 0; i < edges.Count; i++)
            {
                var (one, next) = (edges[i], edges[(i + 1) % edges.Count]);
                if (Outlines.Length(one.To, next.From) > blunt) continue;
                var (a, b) = (one.Along, next.Along);
                double sin = a.X * b.Y - a.Y * b.X, cos = a.X * b.X + a.Y * b.Y;
                if (sin < .35) continue;
                double on = ((next.From.X - one.From.X) * b.Y - (next.From.Y - one.From.Y) * b.X) / sin, half = Math.Tan(Math.Atan2(sin, cos) / 2);
                (double X, double Y) corner = (one.From.X + a.X * on, one.From.Y + a.Y * on);
                double r = Math.Min(radius, Math.Min(on, Outlines.Length(corner, next.To)) * .49 / half), way = r * half;
                (double X, double Y) from = (corner.X - a.X * way, corner.Y - a.Y * way), to = (corner.X + b.X * way, corner.Y + b.Y * way), middle = (from.X - a.Y * r, from.Y + a.X * r);
                double first = Math.Atan2(from.Y - middle.Y, from.X - middle.X), turn = Math.Atan2(sin, cos);
                var wedge = Enumerable.Range(0, 13).Select(k => (middle.X + r * Math.Cos(first + turn * k / 12), middle.Y + r * Math.Sin(first + turn * k / 12))).ToList();
                // It goes on into the material around the pocket, so nothing thin stays between them.
                wedge.Add((to.X + b.Y * beyond, to.Y - b.X * beyond));
                wedge.Add((corner.X + (a.X - b.X) / sin * beyond, corner.Y + (a.Y - b.Y) / sin * beyond));
                wedge.Add((from.X + a.Y * beyond, from.Y - a.X * beyond));
                kept.Add(new[] { (IReadOnlyList<double>)TracedInset.ToPoints(wedge) });
            }
        }
        return kept.Count == 0 ? pocket : pocket with { Kept = pocket.Kept.Concat(kept).ToArray() };
    }

    /// <summary>The same without regard to the bin.</summary>
    public static IReadOnlyList<TracedPart> Settled(TraceProject project, CameraPose? camera)
    {
        var whole = Whole(project, camera);
        var filled = whole.Where(p => p.Filled.Count > 0).Select(p => (Space: Polygons.Bounds(p.Filled[0]), Area: (IReadOnlyList<IReadOnlyList<double>>)p.Filled.Select(TracedInset.ToPoints).ToArray())).ToList();
        return whole.Select(part =>
        {
            if (part.Placed is not { } placed || part.Item.YieldsTo.Count == 0 && filled.Count == 0) return part;
            var walls = whole.Where(o => o.Placed is not null && part.Item.YieldsTo.Contains(o.Item.Id) && !part.Item.IsJoinedWith(o.Item)).Select(o => (IReadOnlyList<IReadOnlyList<double>>)Opening(o.Placed!).Around(project.Block.Wall).Select(TracedInset.ToPoints).ToArray()).Where(a => a.Count > 0);
            if (filled.Count > 0 && Opening(placed).Bounds is var space) walls = walls.Concat(filled.Where(f => f.Space.IntersectsWith(space)).Select(f => f.Area));
            var kept = walls.ToList();
            return kept.Count == 0 ? part : part with { Placed = placed with { Kept = placed.Kept.Concat(kept).ToArray() } };
        }).ToList();
    }

    /// <summary>The same without regard to each other.</summary>
    public static IReadOnlyList<TracedPart> Whole(TraceProject project, CameraPose? camera) => Enumerable.Range(0, project.Items.Count).AsParallel().AsOrdered().Select(i => Part(project, i, camera)).ToList();

    /// <summary>What a pocket opens by itself, with its finger grabs.</summary>
    public static InsetShape Opening(TracedPocket pocket) => InsetShape.Of(new() { Bevel = 0, Pockets = new[] { pocket } });

    /// <summary>Whether two pockets open the same place, by more than what comes from rounding.</summary>
    public static bool Overlap(TracedPocket a, TracedPocket b) => Opening(a).Shared(Opening(b)) > 1;

    public static FingerGrab Moved(FingerGrab grab, (double X, double Y) to) => grab with { X = Math.Round(to.X, 3), Y = Math.Round(to.Y, 3) };

    public CameraPose? Camera(TraceProject project, TracePhoto? photo) => photo is null ? null : studio.View(photo, project.Trace).Camera;

    /// <summary>Just the pockets, without a block.</summary>
    public TracedInset? Inset(TraceProject project, TracePhoto? photo)
    {
        var camera = Camera(project, photo);
        return InsetOf(project, Parts(project, camera));
    }

    static TracedInset? InsetOf(TraceProject project, IEnumerable<TracedPart> parts)
    {
        // A pocket of which nothing is left takes no room.
        var inset = TracedInset.Limited(new() { Name = project.Name, Bevel = project.Block.Bevel, Pockets = parts.Where(p => p.Placed is not null && (p.Placed.Kept.Count == 0 || Opening(p.Placed).Openings.Count > 0)).Select(p => p.Placed!).ToArray() });
        return inset is null || !Bin.IsSet(project.Block) ? inset : inset with { Block = Bin.Area(project.Block, InsetShape.Of(inset).Bounds) };
    }

    static void ReportSplit(TraceProject project, BoxSplit split, double height, List<string> notes)
    {
        string Names(IEnumerable<int> things) => string.Join(", ", things.Where(i => project.Items[i].Joins is null).Select(i => project.Items[i].Name).Distinct());
        int large = split.Areas.Count(a => !split.FitsBed(a)), thin = split.Lines.Count(split.IsThin);
        string bed = $"the printer of {project.Printer.Width:0.#} × {project.Printer.Depth:0.#} mm";
        if (large > 0) notes.Add(split.Areas.Count == 1 ? $"The block is too large for {bed}. Cut it under Box, Pieces." : $"{(large == 1 ? "A piece is" : $"{large} pieces are")} too large for {bed}. Add a cut under Box, Pieces.");
        if (height > project.Printer.Height) notes.Add($"The block is higher than the {project.Printer.Height:0.#} mm of the printer.");
        if (thin > 0) notes.Add($"{(thin == 1 ? "A cut leaves" : $"{thin} cuts leave")} less than {split.Wall:0.##} mm of wall beside a cutout. Move {(thin == 1 ? "it" : "them")}, or pick Make room for the walls under Box, Pieces.");
        if (split.Lines.SelectMany(l => l.Through).Distinct().ToList() is { Count: > 0 } through) notes.Add($"A cut goes through {Names(through)}.");
        foreach (var stuck in split.Stuck) notes.Add($"{Names(stuck)} stay on one piece, because no straight cut goes between them. Move them apart, or merge them.");
        if (split.Idle.Count > 0) notes.Add(split.Idle.Count == 1 ? "A cut has nothing to cut, because it is outside of the block or too close to an edge." : $"{split.Idle.Count} cuts have nothing to cut, because they are outside of the block or too close to an edge.");
    }

    public TraceModel Build(TraceProject project, TracePhoto? photo, CancellationToken cancel = default)
    {
        var notes = new List<string>();
        CameraPose? camera = null;
        PaperSize? paper = null;
        if (photo is not null)
        {
            var view = studio.View(photo, project.Trace);
            (camera, paper) = (view.Camera, view.LikelyPaper);
            if (view.View is null) notes.Add("The corners of the paper are not in order. Drag each to its corner in the photo.");
            if (view.LikelyPaper is { } likely) notes.Add($"The paper has the proportions of {likely} rather than of {project.Trace.Paper.Size}, so all sizes are wrong.");
            if (project.Items.Any(i => !i.IsDrawn) && camera is null) notes.Add("The photo does not tell how far away the camera was, so thick things come out a little too large. Enter the height of the camera under Photo.");
            var cut = view.View is null ? 0 : studio.Things(photo, project.Trace).Count(t => t.IsCut);
            if (cut > 0) notes.Add(cut == 1 ? "Something reaches the edge of the paper, and may be cut off there." : $"{cut} things reach the edge of the paper, and may be cut off there.");
        }
        cancel.ThrowIfCancellationRequested();
        var parts = Parts(project, camera);
        cancel.ThrowIfCancellationRequested();
        var placed = parts.Where(p => p.Placed is not null).ToList();
        for (int i = 0; i < placed.Count; i++)
            for (int k = i + 1; k < placed.Count; k++)
                if (!placed[i].Item.IsSettledWith(placed[k].Item) && Outlines.AreCloserThan(placed[i].Placed!.Outline, placed[k].Placed!.Outline, placed[i].Item.Clearance + placed[k].Item.Clearance + 1)) notes.Add($"There is no wall between {placed[i].Item.Name} and {placed[k].Item.Name}. Move them apart under Layout, or decide under Tool what happens where they overlap.");
        bool hasFilled = parts.Any(p => p.Filled.Count > 0);
        foreach (var part in placed.Where(p => p.Item.YieldsTo.Count > 0 || hasFilled)) if (Opening(part.Placed!).Openings.Count == 0) notes.Add($"Nothing is left of {part.Item.Name}, because it is cut back for others or filled. Move it under Layout.");
        foreach (var part in parts.Where(p => p.Filled.Count > 0)) if (!FilledAreas.IsOver(part, placed)) notes.Add($"{part.Item.Name} is a filled area, but lies over no cutout, so it changes nothing. Move it over one under Layout.");
        if (Bin.Usable(project.Block) is { } usable && Settled(project, camera).Where(p => p.Placed is not null && !p.Item.IsTrimmed && Bin.IsBeyond(p.Placed, usable)).Select(p => p.Item.Name).ToList() is { Count: > 0 } beyond)
            notes.Add($"{string.Join(", ", beyond)} {(beyond.Count == 1 ? "is" : "are")} cut off where the bin ends. Move {(beyond.Count == 1 ? "it" : "them")} under Layout, or make the bin larger under Box.");
        if (InsetOf(project, parts) is not { } inset) return new(project, parts, null, default, 0, null, 0, null, notes) { LikelyPaper = paper };

        var (block, shape) = (project.Block, InsetShape.Of(inset));
        var area = Bin.Area(block, shape.Bounds);
        inset = inset with { Block = area };
        double deepest = inset.Pockets.Max(p => p.Grabs.Select(g => g.Depth).Append(p.Depth).Max()), height = block.Height > 0 ? block.Height : deepest + block.Floor;
        var outline = Bin.Outline(block, new(-area.Width / 2, -area.Height / 2, area.Width, area.Height));
        cancel.ThrowIfCancellationRequested();
        var design = InsertDesign.Limited(new() { IsUsed = true, Sections = new[] { InsertSection.Of(inset) } });
        var move = (X: -area.X - area.Width / 2, Y: -area.Y - area.Height / 2);
        var caption = Caption(block, area);
        if (caption is null && block.Text.Length > 0) notes.Add("There is no room for the caption.");
        var letters = (caption?.Letters ?? Array.Empty<Outline>()).Select(o => Outlines.Translate(o, move.X, move.Y)).ToList();
        bool isCut = block.CaptionStyle == CaptionStyle.Cut;
        var mesh = InsertBlock.Build(design, outline, 0, height, text, notes, cut: isCut ? letters : null, cutDepth: Captions.Depth, leastFloor: Math.Min(UsualLeastFloor, block.Floor));
        if (mesh is not null && !isCut)
            foreach (var (letter, holes) in Lettering.Grouped(letters)) Solids.Upright(mesh.Mesh, letter, holes, height - .3, height + .4);
        TriangleMesh? test = null;
        if (mesh is not null)
        {
            test = new();
            Solids.Upright(test, outline, shape.Openings.Select(o => Outlines.Translate(o.Lower, move.X, move.Y)), 0, TestHeight);
        }
        cancel.ThrowIfCancellationRequested();
        var split = new BoxSplit(project, parts, area, height, caption);
        var made = mesh is not null && split.Areas.Count > 1 ? split.Build(mesh.Mesh, notes, cancel) : (Array.Empty<BoxPiece>(), Array.Empty<(string, TriangleMesh)>(), Array.Empty<Rect2>());
        ReportSplit(project, split, height, notes);
        return new(project, parts, inset, area, height, mesh?.Mesh, mesh?.TextStart ?? 0, test, notes) { LikelyPaper = paper, Caption = caption, Split = split, Pieces = made.Pieces, Keys = made.Keys, Joints = made.Joints };
    }
}
