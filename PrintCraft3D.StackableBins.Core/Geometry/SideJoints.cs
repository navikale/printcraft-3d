using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>Adds rails and grooves to the sides of finished bins and sleeves. Their pads are as deep as everything else there, such as latches.</summary>
static class BinJoints
{
    const double Half = SideRail.Half;

    public static void Add(StackProject project, List<StackPart> parts, List<BinSummary> bins, IReadOnlyList<FrameGeometry> frames, IReadOnlyList<BinLayout> layouts)
    {
        var frame = project.Frame;
        if (frame.SideJoint == SideJoint.None || bins.Count == 0) return;
        // The backs of all bins are flush, so the place counts from there.
        var rail = RailOf(parts, frame);
        double? back = Place(frames, layouts);
        for (int k = parts.Count - 1; k >= 0; k--)
        {
            var part = parts[k];
            if (part.Kind != PartKind.Bin) continue;
            var g = frames[part.Bin];
            double from = bins[part.Bin].Base + g.OutsideStart + .4, to = bins[part.Bin].Base + layouts[part.Bin].RimStart - .3, y = frames[0].Frame.Depth - (back ?? 0);
            if (back is null || to - from < rail.LeastLength())
            {
                Note(bins, part.Bin, back is null ? "There is no joint at the sides, because latches, openings or labels take up the room for it." : "There is no joint at the sides, because the bin is too low for it.");
                continue;
            }
            if (rail.IsFlat)
            {
                var layout = layouts[part.Bin];
                double depth = g.Frame.Depth, own = back.Value;
                (double, double) Along(Walls wall, double middle)
                {
                    double Reach(int way) => Enumerable.Range(1, 2000).Select(q => q * .5).TakeWhile(u => IsFree(g, layout, wall, middle - way * u, isOutside: true)).LastOrDefault() + Half;
                    return (-Reach(-1), Reach(1));
                }
                parts[k] = Flat(part, frame, rail, from, to, bins[part.Bin].Base + project.Bins[part.Bin].Height - .1, false, Along(Walls.Right, depth / 2 - own), Along(Walls.Left, own - depth / 2), (u, d, s) => new(frame.Width + d, y - u, s), (u, d, s) => new(-d, y + u, s), mesh => mesh);
                Check(project, bins, parts[k], part);
                continue;
            }
            parts[k] = Joined(part, frame, rail, from, to, false, (d, u, s) => new(frame.Width + d, y - u, s), (d, u, s) => new(-d, y + u, s), mesh => mesh, out var key, isClosed: part.Bin == 0);
            Check(project, bins, parts[k], part);
            if (key is not null) parts.Insert(k + 1, key);
        }
    }

    /// <summary>The place that is free at both sides of all bins, as the distance from the back. The closest one to the middle is best.</summary>
    static double? Place(IReadOnlyList<FrameGeometry> frames, IReadOnlyList<BinLayout> layouts)
    {
        double shallowest = frames.Min(g => g.Frame.Depth);
        return Enumerable.Range(0, 200).Select(k => shallowest / 2 + (k + 1) / 2 * (k % 2 == 0 ? 2 : -2)).Where(b => b > Half && b < shallowest - Half)
            .Where(b => Enumerable.Range(0, frames.Count).All(i => IsFree(frames[i], layouts[i], Walls.Right, frames[i].Frame.Depth / 2 - b) && IsFree(frames[i], layouts[i], Walls.Left, b - frames[i].Frame.Depth / 2)))
            .Select(b => (double?)b).FirstOrDefault();
    }

    /// <summary>What is in the way of a joint with neighbors. Null if there is room.</summary>
    public static string? Obstacle(StackProject project, SideJointKind kind)
    {
        if (project.Bins.Count == 0) return null;
        if (project.Kind == StackKind.Drawers)
        {
            if (project.Bins.FirstOrDefault(b => !FitsSleeve(project.Frame, b)) is { } low) return $"{low.Name} is too low for it, or its corners are too round.";
            double least = project.Drawers.Joint == StackJoint.SpringArm && project.Bins.Count > 1 ? SleeveJoint.LeastForLatches(SleeveJoint.SharedCorner(project), true) : 0;
            return project.Bins.Any(b => b.Height < least) ? $"The latches of the sleeves leave no room. All drawers need a height of {Math.Ceiling(least)} mm." : null;
        }
        var frames = SteppedStack.Frames(project).Select(f => new FrameGeometry(f)).ToList();
        var layouts = StackModelBuilder.Layouts(project, frames, out _, out _);
        if (Place(frames, layouts) is null) return "Latches, openings, labels or an open front take up the room for it at the sides.";
        var f = project.Frame;
        double overhang = Math.Max(f.LipWidth, f.Latches != LatchSides.LeftAndRight ? 0 : f.LatchKind switch { LatchKind.Snap => 0, LatchKind.Pin => FrameGeometry.EarReach, LatchKind.SwingLever => frames[0].LugReach, _ => frames[0].ArmGap + 4 });
        double length = new SideRail(f.SideLink with { Kind = kind }, overhang, f.Wall).LeastLength();
        return Enumerable.Range(0, frames.Count).FirstOrDefault(i => layouts[i].RimStart - .3 - frames[i].OutsideStart - .4 < length, -1) is >= 0 and var low2 ? $"{project.Bins[low2].Name} is too low for it." : null;
    }

    /// <summary>What does not go with magnets in a flat wall at the sides.</summary>
    public static string? FlatObstacle(StackProject p) => p.Kind == StackKind.FoldOut ? "The links of the trays are at the sides."
        : p.Kind == StackKind.Drawers ? p.Drawers.Joint == StackJoint.SpringArm && p.Bins.Count > 1 ? "The latches of the sleeves stand out at the sides." : null
        : p.Frame.Latches == LatchSides.LeftAndRight && p.Frame.LatchKind != LatchKind.Snap ? "Latches stand out at the left and right. Put them at the front and back, or choose hidden ridges."
        : p.Bins.FirstOrDefault(b => (b.Perforation.Walls & (Walls.Left | Walls.Right)) != 0) is { } bin ? $"It would close the holes in the side walls of {bin.Name}." : null;

    static bool FitsSleeve(StackFrame frame, BinDesign bin) => bin.Height - 2 * SleeveJoint.Corner(frame, bin) >= 2 * Half;

    /// <summary>Joints of sleeves run from the back to the front, as these are printed standing on their back.</summary>
    public static void AddToSleeves(StackProject project, List<StackPart> parts, List<BinSummary> bins)
    {
        var frame = project.Frame;
        if (frame.SideJoint == SideJoint.None || parts.Count == 0) return;
        var rail = RailOf(parts, frame, isSleeve: true);
        for (int k = parts.Count - 1; k >= 0; k--)
        {
            var part = parts[k];
            if (part.Kind != PartKind.Bin) continue;
            double height = project.Bins[part.Bin].Height, z = bins[part.Bin].Base + height / 2;
            if (!FitsSleeve(frame, project.Bins[part.Bin]))
            {
                Note(bins, part.Bin, "There is no joint at the sides, because the drawer is too low for it, or its corners are too round.");
                continue;
            }
            if (rail.IsFlat)
            {
                double flat = height / 2 - SleeveJoint.Corner(frame, project.Bins[part.Bin]);
                parts[k] = Flat(part, frame, rail, 0, frame.Depth - .5, frame.Depth, true, (-flat, flat), (-flat, flat), (u, d, s) => new(frame.Width + d, frame.Depth - s, z - u), (u, d, s) => new(-d, frame.Depth - s, z + u), mesh => StackModelBuilder.Transformed(mesh, v => new(v.X, v.Z, -v.Y)));
                Check(project, bins, parts[k], part);
                continue;
            }
            parts[k] = Joined(part, frame, rail, 0, frame.Depth - .5, true, (d, u, s) => new(frame.Width + d, frame.Depth - s, z - u), (d, u, s) => new(-d, frame.Depth - s, z + u), mesh => StackModelBuilder.Transformed(mesh, v => new(v.X, v.Z, -v.Y)), out var key);
            Check(project, bins, parts[k], part);
            if (key is not null) parts.Insert(k + 1, key);
        }
    }

    static SideRail RailOf(List<StackPart> parts, StackFrame frame, bool isSleeve = false) => new(frame.SideLink, Math.Max(0, parts.Max(p => p.Assembled.Vertices.Max(v => Math.Max(-v.X, v.X - frame.Width)))), isSleeve ? Math.Max(1.2, frame.Wall) : frame.Wall);

    /// <summary>A part with flat walls at its sides that have magnets in them.</summary>
    static StackPart Flat(StackPart part, StackFrame frame, SideRail rail, double from, double to, double top, bool isOnBed, (double, double) alongRight, (double, double) alongLeft, Func<double, double, double, V3> right, Func<double, double, double, V3> left, Func<TriangleMesh, TriangleMesh> asPrinted)
    {
        var (mesh, text) = (part.Assembled, part.TextStart);
        if (frame.SideJoint.HasRight()) mesh = rail.WithFlatSide(mesh, ref text, from, to, top, isOnBed, alongRight, right, -frame.Wall / 2);
        if (frame.SideJoint.HasLeft()) mesh = rail.WithFlatSide(mesh, ref text, from, to, top, isOnBed, alongLeft, left, -frame.Wall / 2);
        var printed = StackModelBuilder.OnPrintBed(asPrinted(mesh));
        return part with { Assembled = mesh, Printed = printed, TextStart = text, Size = StackModelBuilder.SizeOf(printed) };
    }

    static StackPart Joined(StackPart part, StackFrame frame, SideRail rail, double from, double to, bool isOnBed, Func<double, double, double, V3> right, Func<double, double, double, V3> left, Func<TriangleMesh, TriangleMesh> asPrinted, out StackPart? key, bool isClosed = true)
    {
        var mesh = new TriangleMesh();
        key = null;
        if (frame.SideJoint.HasRight())
        {
            V3 Right(double u, double d, double s) => right(d, u, s);
            double start = rail.AddTo(mesh, true, from, to, isOnBed, Right, _ => -frame.Wall / 2, isClosed);
            if (rail.HasKeys)
            {
                var (placed, lying) = (rail.Key(start, to, Right), rail.PrintedKey(start, to));
                key = new(PartKind.Key, $"{part.Name} side key", part.Bin, placed, lying, lying.Vertices.Count, StackModelBuilder.SizeOf(lying));
            }
        }
        if (frame.SideJoint.HasLeft()) rail.AddTo(mesh, false, from, to, isOnBed, (u, d, s) => left(d, u, s), _ => -frame.Wall / 2, isClosed);
        // Lettering stays last.
        int first = mesh.Vertices.Count;
        var bin = part.Assembled;
        mesh.SolidStarts.Add(first);
        mesh.SolidStarts.AddRange(bin.SolidStarts.Select(s => s + first));
        mesh.Vertices.AddRange(bin.Vertices);
        mesh.Faces.AddRange(bin.Faces.Select(q => (q.A + first, q.B + first, q.C + first)));
        var printed = StackModelBuilder.OnPrintBed(asPrinted(mesh));
        return part with { Assembled = mesh, Printed = printed, TextStart = part.TextStart + first, Size = StackModelBuilder.SizeOf(printed) };
    }

    static void Note(List<BinSummary> bins, int bin, string note) => bins[bin] = bins[bin] with { Notes = bins[bin].Notes.Append(note).ToList() };

    static void Check(StackProject project, List<BinSummary> bins, StackPart joined, StackPart before)
    {
        bins[joined.Bin] = bins[joined.Bin] with { Material = bins[joined.Bin].Material + MeshMeasure.Volume(joined.Printed) - MeshMeasure.Volume(before.Printed) };
        if (!StackModelBuilder.Fits(joined.Size, project.Printer) && StackModelBuilder.Fits(before.Size, project.Printer))
            Note(bins, joined.Bin, $"Too large for the printer: {joined.Name}, {joined.Size.X:0} × {joined.Size.Y:0} × {joined.Size.Z:0} mm.");
    }

    static bool IsFree(FrameGeometry g, BinLayout layout, Walls wall, double u, bool isOutside = false)
    {
        double from = u - Half - 1, to = u + Half + 1, latch = g.Frame.LatchWidth / 2;
        // Hidden ridges are on the inside of the rim and around the foot.
        bool hasLatches = !isOutside || g.Frame.LatchKind != LatchKind.Snap;
        bool Meets(double low, double high) => low < to && from < high;
        return Math.Abs(u) + Half <= g.StraightLength(wall) / 2 && (layout.Front is not { } front || front.Limit(wall, from, to) >= layout.RimStart)
            && !layout.Openings.Any(o => o.Wall == wall && Meets(o.Bounds.X, o.Bounds.Right)) && !(layout.Label is { } label && label.Wall == wall && Meets(label.Taken.X, label.Taken.Right))
            && !(hasLatches && (layout.Catches.Any(c => c.Wall == wall && Meets(c.Middle - latch, c.Middle + latch)) || layout.Arms.Any(a => a.Wall == wall && Meets(a.Middle - latch, a.Middle + latch))))
            && !(layout.HingeArea(wall) is { } hinge && Meets(hinge.X, hinge.Right));
    }
}
