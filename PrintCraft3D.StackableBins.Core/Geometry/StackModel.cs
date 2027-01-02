using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

public enum PartKind { Bin, Lid, HingedLid, Divider, LabelInsert, Latch, Drawer, Knob, Letters, Insert, Link, Seal, Key, BaseRing, Handle, Carriage, Pin, Hook }

/// <summary>A part to print.</summary>
/// <param name="Bin">Index of the bin it belongs to.</param>
/// <param name="Assembled">Where the part belongs in the stack.</param>
/// <param name="Printed">Lying as it is printed best, on Z = 0 with its lower left corner at the origin. Equal parts share this mesh.</param>
/// <param name="TextStart">First vertex of the lettering, in both meshes.</param>
/// <param name="Size">Size of the printed part.</param>
public sealed record StackPart(PartKind Kind, string Name, int Bin, TriangleMesh Assembled, TriangleMesh Printed, int TextStart, V3 Size)
{
    /// <summary>The part in its open position, if it can be opened.</summary>
    public TriangleMesh? Opened { get; init; }
}

/// <param name="Capacity">Volume that can be filled, up to the lowest opening, in cubic millimeters.</param>
/// <param name="Material">Volume of all printed parts of the bin, in cubic millimeters.</param>
public sealed record BinSummary(string Name, double Base, double Capacity, double Material, double InsideWidth, double InsideDepth, double InsideHeight, IReadOnlyList<string> Notes);

/// <summary>Everything there is to print and show for a project.</summary>
public sealed record StackModel(StackProject Project, IReadOnlyList<StackPart> Parts, IReadOnlyList<BinSummary> Bins, double Height)
{
    /// <summary>What can be moved inside of the bins, while they are closed.</summary>
    public IReadOnlyList<InsideItem> Inside { get; init; } = Array.Empty<InsideItem>();
}

/// <summary>Builds the model of a project. Safe to use from any thread.</summary>
public sealed class StackModelBuilder
{
    readonly ITextOutlines text;
    public StackModelBuilder(ITextOutlines text) => this.text = text;

    public StackModel Build(StackProject project, CancellationToken cancel = default)
    {
        if (project.FoldOut.IsUsed) return new FoldOutBox(project, text).Build(cancel);
        if (project.Drawers.IsUsed) return BuildDrawers(project, cancel);
        // Everything else sees a bin whose lid flips as an open one.
        var (wanted, flips) = (project, project.Bins.Select((b, i) => b.Lid.Style == LidStyle.Flip && Conflicts.Flip(project, i) is null).ToArray());
        project = project with { Bins = project.Bins.Select(Uncovered).ToArray() };
        var frames = SteppedStack.Frames(project).Select(f => new FrameGeometry(f)).ToList();
        var layouts = Layouts(project, frames, out var shortLid, out bool isTooShort);
        var parts = new List<StackPart>();
        var summaries = new List<BinSummary>();
        var inside = new List<InsideItem>();
        double z = 0, height = 0;
        for (int i = 0; i < project.Bins.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var bin = project.Bins[i];
            var (g, layout) = (frames[i], layouts[i]);
            var mesher = new PartMesher(g, text);
            // The backs of all bins are flush.
            double y = frames[0].Frame.Depth - g.Frame.Depth;
            var notes = layout.Notes.ToList();
            var own = new List<StackPart>();
            void Add(PartKind kind, string name, PartMesh assembled, TriangleMesh? printed, double at, double back = 0) => own.Add(Part(kind, name, i, assembled, printed, y + back, at));

            double bottom = z;
            bool hasLatches = layout.Arms.Count > 0;
            LidLatch? latching = null;
            bool isSnapped = false;
            double[] latchPlaces = Array.Empty<double>();
            var knuckles = new TriangleMesh();
            var flip = flips[i] ? FlipOf(g, wanted.Bins[i]) : null;
            if (flip is not null) layout.Reserved.AddRange(new[] { Walls.Left, Walls.Right }.Select(w => (w, w == Walls.Right ? new Rect2(flip.Taken.From - g.Frame.Depth / 2, flip.AxisHeight - 6, flip.Taken.To - flip.Taken.From, 12) : new Rect2(g.Frame.Depth / 2 - flip.Taken.To, flip.AxisHeight - 6, flip.Taken.To - flip.Taken.From, 12))));
            else if (wanted.Bins[i].Lid.Style == LidStyle.Flip) notes.Add($"There is no lid. {Conflicts.Flip(wanted, i)}");
            (WallHook Shape, double[] Places, Func<double, double, double, V3> Place)? hooks = null;
            if (bin.Hooks.Kind != HookKind.None)
            {
                if (Conflicts.Hooks(project, i) is { } reason) notes.Add($"{bin.Hooks.Missing} {reason}");
                else
                {
                    var hook = HookOf(project, i, g);
                    var middles = hook.Places(g.StraightLength(Walls.Back));
                    double from = HookTop(project, i, g);
                    hooks = (hook, middles, LidHinge.Place(HingeSide.Back, HingeAt(g, HingeSide.Back, from)));
                    layout.Reserved.AddRange(middles.SelectMany(hook.Blocks).Select(b => (Walls.Back, new Rect2(b.U - b.Half, from + b.From, 2 * b.Half, b.To - b.From))));
                    foreach (double u in middles) hook.AddToWall(knuckles, hooks.Value.Place, u);
                    notes.Add(hook.Guide(middles.Length));
                    if (hook.Lack(middles.Length) is { } lack) notes.Add(lack);
                }
            }
            // The lid of the top bin can turn on hinges.
            (LidHinge Shape, double[] Places)? hinge = null;
            if (bin.Lid is { Style: LidStyle.Flat, Hinge: not HingeSide.None } && i == project.Bins.Count - 1)
            {
                if (Conflicts.Hinge(project, i, bin.Lid.Hinge) is { } reason) notes.Add($"The lid has no hinge. {reason}");
                else
                {
                    hinge = (LidHinge.Outside(mesher.FlatLidEdge(bin.Lid, hasLatches), g.Frame.Wall, OverhangOf(g, layout, bin)), LidHinge.Places(g.StraightLength(WallOf(bin.Lid.Hinge))));
                    double rim = bin.Height + g.RimLand;
                    void Reserve(HingeSide side, double[] places, double half, double below) => layout.Reserved.AddRange(places.Select(u => (WallOf(side), new Rect2(u - half, rim - below, 2 * half, below))));
                    Reserve(bin.Lid.Hinge, hinge.Value.Places, LidHinge.Half, hinge.Value.Shape.Below);
                    var (kind, other) = (bin.Lid.Latch.Kind, bin.Lid.Hinge.Opposite());
                    if (Conflicts.Latch(project, i, kind) is { } missing) notes.Add($"The lid has no latch. {missing}");
                    else if (kind == LidLatchKind.Snap)
                    {
                        // Ridges in the rim, as those of snap latches between bins, which click into a groove of the lid.
                        isSnapped = true;
                        var snap = new PartMesher(SnapFrame(g, bin), text);
                        foreach (double u in SnapPlaces(g, bin, other)) knuckles.Append(snap.Arm(new(WallOf(other), u, 0, 0, 0), bin.Height));
                    }
                    else if (kind != LidLatchKind.None)
                    {
                        latching = LatchOf(g, layout, bin, kind);
                        latchPlaces = latching.Places(g.StraightLength(WallOf(other)));
                        Reserve(other, latchPlaces, latching.Half, latching.Below);
                        foreach (double u in latchPlaces) latching.AddToWall(knuckles, LidHinge.Place(other, HingeAt(g, other, rim)), u);
                        if (latching.Guide(latchPlaces.Length) is { } guide) notes.Add(guide);
                    }
                    foreach (double u in hinge.Value.Places) hinge.Value.Shape.AddToWall(knuckles, LidHinge.Place(bin.Lid.Hinge, HingeAt(g, bin.Lid.Hinge, bin.Height + g.RimLand)), u);
                    notes.Add(hinge.Value.Shape.Guide(hinge.Value.Places.Length));
                }
            }
            var made = mesher.Bin(layout);
            if (knuckles.Vertices.Count > 0)
            {
                int first = knuckles.Vertices.Count;
                // Lettering stays last.
                knuckles.Append(made.Mesh);
                made = new(knuckles, made.TextStart + first);
            }
            if (flip is not null)
            {
                int lettering = made.TextStart;
                made = new(flip.Prepared(made.Mesh, ref lettering), lettering);
            }
            Add(PartKind.Bin, bin.Name, made, null, z);
            void AddPin(TriangleMesh pin, string name, TriangleMesh printed, PartKind kind = PartKind.Pin) => Add(kind, $"{bin.Name} {name}", new(pin, pin.Vertices.Count), printed, z);
            if (hooks is { } hanging)
                foreach (double u in hanging.Places)
                    if (hanging.Shape.Loose(hanging.Place, u) is { } loose) AddPin(loose, "hook", hanging.Shape.Loose(null, 0)!, PartKind.Hook);
            if (hinge is { } pinned) foreach (double u in pinned.Places) AddPin(pinned.Shape.Pin(LidHinge.Place(bin.Lid.Hinge, HingeAt(g, bin.Lid.Hinge, bin.Height + g.RimLand)), u), "hinge pin", pinned.Shape.Pin(null, 0));
            foreach (double u in latchPlaces) if (latching!.Pin(LidHinge.Place(bin.Lid.Hinge.Opposite(), HingeAt(g, bin.Lid.Hinge.Opposite(), bin.Height + g.RimLand)), u) is { } axle) AddPin(axle, "lid latch pin", latching.Pin(null, 0)!);
            if (flip is not null)
            {
                var panel = flip.Panel(wanted.Bins[i].Lid.Finish, text);
                AddPin(panel, "lid", Transformed(panel, v => new(v.X, g.Frame.Depth - v.Y, bin.Height - v.Z)), PartKind.Lid);
                own[^1] = own[^1] with { Opened = Moved(Transformed(panel, v => flip.Opened(v, flip.Angle)), 0, y, z) };
                foreach (var pin in flip.Pins()) AddPin(pin, "lid pin", flip.PrintedPin());
                notes.Add(flip.Guide);
            }
            if (layout.Knob is { } pull && Knobs.Loose(pull.Kind, bin.Knob.Size, g.Frame.Width / 2, pull.Middle, g.Frame.Wall - .1, 5.5) is { } knob) Add(PartKind.Knob, $"{bin.Name} knob", new(knob, knob.Vertices.Count), Knobs.Standing(knob), z);
            foreach (double u in latchPlaces)
                if (latching!.Lever(LidHinge.Place(bin.Lid.Hinge.Opposite(), HingeAt(g, bin.Lid.Hinge.Opposite(), bin.Height + g.RimLand)), u) is { } lever)
                    Add(PartKind.Latch, $"{bin.Name} lid latch lever", new(lever, lever.Vertices.Count), latching.Lever(null, 0), z);
            height = z + bin.Height + (layout.Arms.Count > 0 ? g.ArmAboveRim : 0);
            foreach (var arm in layout.Arms)
                if (mesher.LatchPart(arm, bin.Height, asPrinted: false) is { } latch)
                {
                    Add(PartKind.Latch, $"{bin.Name} latch {(g.Frame.LatchKind == LatchKind.Pin ? "pin" : "lever")}", latch, mesher.LatchPart(arm, bin.Height, asPrinted: true)!.Mesh, z);
                    if (mesher.LeverPin(arm, bin.Height, false) is { } axle) AddPin(axle, "lever pin", mesher.LeverPin(arm, bin.Height, true)!);
                }
            void Hold(IEnumerable<InsideItem> items) => inside.AddRange(items.Select(q => q.Placed(0, y, bottom).Of(i)));
            Hold(BinInside.Partitions(layout, g.Frame));
            foreach (var run in new[] { Run.LeftToRight, Run.FrontToBack })
            {
                var slots = layout.Slots.Where(s => s.Run == run).ToList();
                int count = Math.Min(bin.Slots.Dividers, slots.Count);
                if (count == 0) continue;
                if (count < bin.Slots.Dividers) notes.Add($"Only {count} dividers {(run == Run.LeftToRight ? "from left to right" : "from front to back")} fit at once.");
                var printed = OnPrintBed(mesher.Divider(layout, slots[0], asPrinted: true).Mesh);
                var taken = Shares.Slots(bin.Slots.At(run), bin.Slots.Dividers, slots.Count);
                Hold(BinInside.Dividers(layout, g.Frame, run, slots, taken));
                for (int k = 0; k < count; k++)
                    own.Add(new(PartKind.Divider, $"{bin.Name} divider {(run == Run.LeftToRight ? "left-right" : "front-back")}", i,
                        Moved(mesher.Divider(layout, slots[taken[k]], asPrinted: false).Mesh, 0, y, z), printed, printed.Vertices.Count, SizeOf(printed)));
            }
            if (Insert(g, layout, notes) is { } insert)
            {
                Add(PartKind.Insert, $"{bin.Name} insert", new(insert.Mesh, insert.TextStart), null, z);
                Hold(insert.Inside);
            }
            if (layout.Label is { Style: LabelStyle.Insert } label) Add(PartKind.LabelInsert, $"{bin.Name} label", mesher.Insert(layout, label, asPrinted: false), mesher.Insert(layout, label, asPrinted: true).Mesh, z);
            if (mesher.LooseLetters(layout) is { } letters) Add(PartKind.Letters, $"{bin.Name} letters", letters.Placed, letters.Printed, z);
            if (layout.Front?.Lid is { } hinged)
                own.Add(Part(PartKind.HingedLid, $"{bin.Name} hinged lid", i, mesher.Hinged(layout, hinged, hinged.ClosedAngle), mesher.Hinged(layout, hinged, null).Mesh, y, z)
                    with { Opened = Moved(mesher.Hinged(layout, hinged, OpenAngle(g, layout, hinged, i + 1 < layouts.Count ? layouts[i + 1] : null, i + 1 < layouts.Count ? frames[i + 1] : null, i == layouts.Count - 1 ? shortLid : null)).Mesh, 0, y, z) });

            z += g.StackHeight(bin.Height);
            bool isTop = i == project.Bins.Count - 1, isLatched = layout.Arms.Count > 0;
            if (bin.Lid.Style == LidStyle.Flat && isTop)
            {
                double top = g.OutsideStart + mesher.FlatLidEdge(bin.Lid, isLatched);
                var cover = Cover(g, layout);
                if (cover is null && bin.Lid.CoversFront && layout.Front is { Lid: null }) notes.Add("The lid leaves the front open, because a cover would lean too far to print without support. Lower the front wall or let it stand out less.");
                if (isTooShort) notes.Add("The lid reaches over the front opening, because behind it there is no room for a lid of its own.");
                var covered = shortLid ?? g;
                bool hasOpenFront = layout.Front is not null, hasSeal = mesher.HasSeal(bin.Lid, hasOpenFront);
                var lid = new PartMesher(covered, text).FlatLid(bin.Lid, isLatched, bin.Perforation, cover, bin.Height, isShort: shortLid is not null, layout.ArmBack, hasSeal, isSnapped ? SnapFrame(covered, bin) : null);
                var at = HingeAt(covered, bin.Lid.Hinge, g.OutsideStart);
                if (hinge is { } turning) foreach (double u in turning.Places) turning.Shape.AddToLid(lid.Mesh, LidHinge.Place(bin.Lid.Hinge, at), u);
                foreach (double u in latchPlaces) latching!.AddToLid(lid.Mesh, LidHinge.Place(bin.Lid.Hinge.Opposite(), HingeAt(covered, bin.Lid.Hinge.Opposite(), g.OutsideStart)), u);
                // Printed upside down, so the visible side is smooth and nothing hangs in the air.
                Add(PartKind.Lid, $"{bin.Name} lid", lid, Transformed(lid.Mesh, v => new(v.X, covered.Frame.Depth - v.Y, top - v.Z)), z, g.Frame.Depth - covered.Frame.Depth);
                if (hinge is not null) own[^1] = own[^1] with { Opened = Moved(Transformed(lid.Mesh, v => hinge.Value.Shape.Opened(v, bin.Lid.Hinge, at, hooks is not null && bin.Hooks.IsAgainstWall && bin.Lid.Hinge == HingeSide.Back ? 90 : 100)), 0, y + g.Frame.Depth - covered.Frame.Depth, z) };
                if (hasSeal) Add(PartKind.Seal, $"{bin.Name} seal", mesher.Seal(), null, z);
                else if (bin.Lid.Finish.HasSeal) notes.Add(hasOpenFront ? "There is no seal, because the front is open." : "There is no seal, because snap latches take up the room for it.");
                if (mesher.LidOverhang(bin.Lid, isLatched) < bin.Lid.Finish.Overhang - .01) notes.Add($"The lid stands out only {mesher.LidOverhang(bin.Lid, isLatched):0.#} mm, because latches are beside it.");
                height = Math.Max(height, z + top);
            }
            else if (bin.Lid.Style != LidStyle.None)
            {
                if (bin.Lid.Style == LidStyle.Flat) notes.Add("The lid was made stackable, because another bin stands on it.");
                if (Conflicts.Hinge(project, i, bin.Lid.Hinge) is { } still) notes.Add($"The lid has no hinge. {still}");
                if (bin.Lid.CoversFront && layout.Front is { Lid: null }) notes.Add("The lid leaves the front open. Only a hinged lid, or a flat lid on the top bin, can close it.");
                var lid = mesher.StackableLid(bin.Lid, isLatched, bin.Perforation, layout.ArmBack);
                Add(PartKind.Lid, $"{bin.Name} lid", mesher.Bin(lid, withCatches: isLatched), null, z);
                height = Math.Max(height, z + lid.Bin.Height);
                z += g.StackHeight(lid.Bin.Height);
            }

            foreach (var part in own.DistinctBy(p => p.Name).Where(p => !Fits(p.Size, project.Printer)))
                notes.Add($"Too large for the printer: {part.Name}, {part.Size.X:0} × {part.Size.Y:0} × {part.Size.Z:0} mm.");
            double inset = project.Frame.Wall, insideTop = layout.UsableTop, fillTop = layout.Openings.Select(o => o.Bounds.Y).Append(insideTop).Append(layout.Front?.Height ?? insideTop).Min();
            summaries.Add(new(bin.Name, bottom, Capacity(g, fillTop), own.Select(p => p.Printed).GroupBy(m => m).Sum(m => m.Count() * MeshMeasure.Volume(m.Key)),
                g.Frame.Width - 2 * inset, g.Frame.Depth - 2 * inset, insideTop - project.Frame.Floor, notes));
            parts.AddRange(own);
        }
        if (project.Frame.HasBaseRing) parts.Insert(0, Part(PartKind.BaseRing, $"{project.Bins[0].Name} base ring", 0, BaseRing(frames[0]), null, 0, 0));
        BinJoints.Add(project, parts, summaries, frames, layouts);
        return new(wanted, parts, summaries, height) { Inside = inside };
    }

    static BinDesign Uncovered(BinDesign bin) => bin.Lid.Style == LidStyle.Flip ? bin with { HasLatchArms = false, Lid = bin.Lid with { Style = LidStyle.None } } : bin;

    /// <summary>The lid that flips, no matter what is in its way. It stays below the rim with its lip.</summary>
    internal static FlipLid FlipOf(FrameGeometry g, BinDesign bin)
    {
        double thickness = bin.Lid.Thickness, top = Math.Min(bin.Height - (g.Frame.Wall - g.RimLand) - .3, FlipLid.TopBelow(g.RimStart(bin.Height), thickness));
        return new(bin.Lid.Flip, g.Ring(g.Frame.Wall), 0, g.Frame.Width, top, thickness, g.WallStart);
    }

    /// <summary>Where everything on the walls of all bins is.</summary>
    /// <param name="shortLid">The frame of the lid, if it ends behind the front opening.</param>
    internal static List<BinLayout> Layouts(StackProject project, IReadOnlyList<FrameGeometry> frames, out FrameGeometry? shortLid, out bool isTooShort)
    {
        // A lid is as deep as its own bin. Without one, the next bin decides where latches go.
        // Catches go where the arms of the bin below are, so layouts are made from the bottom up.
        project = project with { Bins = project.Bins.Select(Uncovered).ToArray() };
        var layouts = new List<BinLayout>();
        (shortLid, isTooShort) = (null, false);
        for (int i = 0; i < frames.Count; i++)
        {
            var design = project.Bins[i];
            // A stackable lid passes nothing on: it has its own rim without arms.
            double back = i > 0 && project.Bins[i - 1].Lid.Style == LidStyle.None ? layouts[i - 1].ArmBack : 0;
            var layout = new BinLayout(frames[i], design, design.Lid.Style == LidStyle.None && i + 1 < frames.Count ? frames[i + 1] : null, back);
            if (i == frames.Count - 1 && ShortLid(frames[i], layout, out isTooShort) is { } shorter)
            {
                // Latches then go where the shorter lid has its own.
                shortLid = shorter;
                layout = new(frames[i], design, shorter, back);
            }
            if (i > 0 && project.Bins[i - 1].Lid.Style == LidStyle.None) layouts[i - 1].DropIdleArms(layout);
            layouts.Add(layout);
        }
        return layouts;
    }

    /// <summary>How far a lid or anything on the walls stands out.</summary>
    static double OverhangOf(FrameGeometry g, BinLayout layout, BinDesign bin) => new[] { g.Frame.LipWidth, new PartMesher(g, null!).LidOverhang(bin.Lid, layout.Arms.Count > 0), layout.Ribs.Count > 0 ? bin.Ribs.Depth : 0 }.Max();
    /// <summary>The hinge of a flat lid at the back of the top bin, above its mounting. Null for none.</summary>
    static LidHinge? HingeAbove(StackProject p, int index, FrameGeometry g)
    {
        var bin = p.Bins[index];
        if (index < p.Bins.Count - 1 || bin.Lid is not { Style: LidStyle.Flat, Hinge: HingeSide.Back } || Conflicts.Hinge(p, index, HingeSide.Back) is not null) return null;
        var mesher = new PartMesher(g, null!);
        double lid = Math.Max(mesher.LidOverhang(bin.Lid, true), mesher.LidOverhang(bin.Lid, false));
        return LidHinge.Outside(bin.Lid.Thickness, g.Frame.Wall, Math.Max(Math.Max(g.Frame.LipWidth, lid), bin.Ribs.PerWall > 0 ? bin.Ribs.Depth : 0));
    }
    /// <summary>The upper end of the mounting at the back, below the rim and the hinge of the lid.</summary>
    internal static double HookTop(StackProject p, int index, FrameGeometry g)
    {
        double height = p.Bins[index].Height, rim = g.RimStart(height) - .1;
        return HingeAbove(p, index, g) is { } hinge ? Math.Min(rim, height + g.RimLand - hinge.Below - .5) : rim;
    }
    /// <summary>The mounting at the back of a bin, with what is around it.</summary>
    internal static WallHook HookOf(StackProject p, int index, FrameGeometry g)
    {
        var bin = p.Bins[index];
        bool isTop = index == p.Bins.Count - 1, isHinged = isTop && bin.Lid is { Style: LidStyle.Flat, Hinge: HingeSide.Left or HingeSide.Right };
        double lid = isTop && bin.Lid.Style == LidStyle.Flat ? new PartMesher(g, null!).LidOverhang(bin.Lid, g.Frame.Latches != LatchSides.None) : 0, rim = Math.Max(Math.Max(g.Frame.LipWidth, lid), bin.Ribs.PerWall > 0 ? bin.Ribs.Depth : 0);
        double side = Math.Max(rim + (isHinged ? 12 : 0), g.Frame.Latches == LatchSides.LeftAndRight ? Math.Max(g.LugReach, g.CatchReach) : 0), top = HookTop(p, index, g);
        return new(bin.Hooks, g.Frame.Wall) { Room = new(g.StraightLength(Walls.Back), g.Frame.Width / 2 + side, bin.Height + g.RimLand - top, rim, top - g.WallStart - 1) { Clear = HingeAbove(p, index, g) is { } hinge ? hinge.Reach + BackRoom.ToLean : 0 } };
    }
    internal static LidLatch LatchOf(FrameGeometry g, BinLayout layout, BinDesign bin, LidLatchKind kind) =>
        LidLatch.Outside(bin.Lid.Latch with { Kind = kind }, new PartMesher(g, null!).FlatLidEdge(bin.Lid, layout.Arms.Count > 0), g.Frame.Wall, OverhangOf(g, layout, bin), g.Frame.Wall, .4);

    /// <summary>A frame with a groove in the foot, for the ridges that hold a hinged lid.</summary>
    static FrameGeometry SnapFrame(FrameGeometry g, BinDesign bin) => new(g.Frame with { LatchKind = LatchKind.Snap, Latches = LatchSides.LeftAndRight, LatchWidth = bin.Lid.Latch.Width });
    internal static double[] SnapPlaces(FrameGeometry g, BinDesign bin, HingeSide side) => LidLatch.Inset(bin.Lid.Latch with { Kind = LidLatchKind.Snap }, bin.Lid.Thickness, g.Frame.Wall, g.Frame.Wall, 0).Places(g.StraightLength(WallOf(side)));

    public static Walls WallOf(HingeSide side) => side switch { HingeSide.Front => Walls.Front, HingeSide.Left => Walls.Left, HingeSide.Right => Walls.Right, _ => Walls.Back };

    /// <summary>The middle of the outside of a wall.</summary>
    static V3 HingeAt(FrameGeometry g, HingeSide side, double z)
    {
        var (x, y) = g.At(WallOf(side), 0, 0);
        return new(x, y, z);
    }

    /// <summary>A ring that fills the step around the foot, which holds it from above.</summary>
    static PartMesh BaseRing(FrameGeometry g)
    {
        const double play = .15, soft = .4;
        var path = PerimeterPath.Closed(g);
        List<V3> Ring(double inset, double z) => path.ConvertAll(s => s(inset)).ConvertAll(q => new V3(q.X, q.Y, z));
        var mesh = new TriangleMesh();
        Solids.Tube(mesh, new[] { Ring(g.FootInset - play, 0), Ring(soft, 0), Ring(0, soft), Ring(0, g.OutsideStart - .3), Ring(g.FootInset - play, g.Frame.FootHeight + play - .3) });
        return new(mesh, mesh.Vertices.Count);
    }

    static Outline BlockOutline(FrameGeometry g) => g.Ring(g.Frame.Wall + g.FootInset + .3);

    /// <summary>The outline of a loose block in one of the bins. Null if it has no room.</summary>
    public Outline? BlockOutline(StackProject project, int bin)
    {
        if (project.Kind == StackKind.Bins) return BlockOutline(new FrameGeometry(SteppedStack.FrameOf(project, bin)));
        var area = project.Kind == StackKind.Drawers ? new DrawerUnit(project.Frame, project.Drawers, project.Bins[bin], text).BlockArea : new FoldOutBox(project, text).BlockArea(project.Bins[bin], bin > 0);
        return area is { Width: > 0, Height: > 0 } ? Outlines.Rectangle(area) : null;
    }

    /// <summary>The loose block in a bin. It is as wide as the foot, so it goes down to the floor.</summary>
    InsertMesh? Insert(FrameGeometry g, BinLayout layout, List<string> notes)
    {
        var bin = layout.Bin;
        if (!bin.Insert.IsUsed) return null;
        if (bin.Partitions.Count > 0 || layout.Slots.Count > 0 || layout.ScoopRadius > 0)
        {
            notes.Add("There is no insert, because fixed partitions, divider slots or the ramp are in its way.");
            return null;
        }
        // A hinged lid needs the room behind the front.
        double low = g.Frame.Floor + .1, top = Math.Min(layout.UsableTop, layout.Front is { Lid: not null } front ? front.Height - 5 : double.MaxValue);
        return InsertBlock.Build(bin.Insert, BlockOutline(g), low, bin.Insert.Height > 0 ? Math.Min(top, low + bin.Insert.Height) : top, text, notes);
    }

    /// <summary>Builds a sleeve, a drawer and its knob for every bin.</summary>
    StackModel BuildDrawers(StackProject project, CancellationToken cancel)
    {
        var parts = new List<StackPart>();
        var summaries = new List<BinSummary>();
        var inside = new List<InsideItem>();
        double z = 0, shared = SleeveJoint.SharedCorner(project);
        for (int i = 0; i < project.Bins.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var bin = project.Bins[i];
            var unit = new DrawerUnit(project.Frame, project.Drawers, bin, text);
            var own = new List<StackPart>();
            var sleeve = unit.Sleeve(hasBelow: i > 0, hasAbove: i + 1 < project.Bins.Count, shared);
            // Printed standing on its back, so nothing hangs in the air.
            own.Add(Part(PartKind.Bin, $"{bin.Name} sleeve", i, new(sleeve, sleeve.Vertices.Count), Transformed(sleeve, v => new(v.X, v.Z, -v.Y)), 0, z));
            if (project.Drawers.Joint == StackJoint.Keys && i + 1 < project.Bins.Count)
                foreach (var key in new SleeveJoint(project.Frame, project.Drawers, bin, shared).Keys()) own.Add(Part(PartKind.Key, $"{bin.Name} stack key", i, new(key, key.Vertices.Count), Transformed(key, v => new(v.X, v.Z, -v.Y)), 0, z));
            double open = -unit.Travel.Drawer;
            if (unit.CarriagePart() is { } carriage) own.Add(Part(PartKind.Carriage, $"{bin.Name} carriage", i, new(carriage, carriage.Vertices.Count), Transformed(carriage, v => new(v.X, v.Z, -v.Y)), 0, z) with { Opened = Moved(carriage, 0, -unit.Travel.Carriage, z) });
            var drawer = unit.Drawer();
            own.Add(Part(PartKind.Drawer, bin.Name, i, drawer, null, 0, z) with { Opened = Moved(drawer.Mesh, 0, open, z) });
            if (unit.Knob() is { } knob) own.Add(Part(PartKind.Knob, $"{bin.Name} knob", i, new(knob, knob.Vertices.Count), Knobs.Standing(knob), 0, z) with { Opened = Moved(knob, 0, open, z) });
            if (unit.LooseLetters() is { } letters) own.Add(Part(PartKind.Letters, $"{bin.Name} letters", i, letters.Placed, letters.Printed, 0, z) with { Opened = Moved(letters.Placed.Mesh, 0, open, z) });
            if (unit.LabelPlate() is { } plate) own.Add(Part(PartKind.LabelInsert, $"{bin.Name} label", i, plate.Inserted, plate.Printed, 0, z) with { Opened = Moved(plate.Inserted.Mesh, 0, open, z) });
            var inserted = new List<string>();
            var block = unit.Insert(inserted);
            inside.AddRange(unit.Partitions().Concat(block?.Inside ?? Array.Empty<InsideItem>()).Select(q => q.Placed(0, 0, z).Of(i) with { Slide = new(0, open, 0) }));
            if (block is { } insert) own.Add(Part(PartKind.Insert, $"{bin.Name} insert", i, new(insert.Mesh, insert.TextStart), null, 0, z) with { Opened = Moved(insert.Mesh, 0, open, z) });
            var notes = own.Where(p => !Fits(p.Size, project.Printer)).Select(p => $"Too large for the printer: {p.Name}, {p.Size.X:0} × {p.Size.Y:0} × {p.Size.Z:0} mm.").ToList();
            notes.AddRange(inserted);
            if (project.Bins.Count > 1 && Conflicts.Sleeves(project, project.Drawers.Joint) is { } reason) notes.Add($"There is no joint with the next drawer. {reason}");
            if (project.Drawers.Opening == DrawerOpening.Extended && DrawerUnit.NoCarriage(project.Frame, project.Drawers, bin) is { } missing) notes.Add($"The drawer pulls out freely: {missing}");
            if (!unit.IsLabelShown) notes.Add("There is no room for the label. Make it lower, or the drawer higher.");
            summaries.Add(new(bin.Name, z, unit.Capacity, own.Sum(p => MeshMeasure.Volume(p.Printed)), unit.InsideWidth, unit.InsideDepth, unit.InsideHeight, notes));
            parts.AddRange(own);
            z += bin.Height;
        }
        BinJoints.AddToSleeves(project, parts, summaries);
        return new(project, parts, summaries, z) { Inside = inside };
    }

    /// <summary>The front that a flat lid closes with a cover, if any.</summary>
    static FrontCut? Cover(FrameGeometry g, BinLayout layout) =>
        layout.Bin.Lid.CoversFront && layout.Front is { Lid: null } front && front.Extension <= layout.Bin.Height + g.RimLand - front.Height - PartMesher.CoverGap ? front : null;

    /// <summary>The frame of a flat lid that ends where an open or hinged front begins. Null if the lid is as deep as its bin.</summary>
    static FrameGeometry? ShortLid(FrameGeometry g, BinLayout layout, out bool isTooShort)
    {
        isTooShort = false;
        if (layout.Bin.Lid.Style != LidStyle.Flat || layout.Front is not { } front || Cover(g, layout) is not null) return null;
        double depth = g.Frame.Depth - front.Reach;
        isTooShort = depth < 2 * Math.Max(g.Frame.CornerRadius, g.FootInset + g.Frame.Wall) + 8;
        return isTooShort ? null : new(g.Frame with { Depth = depth });
    }

    /// <summary>
    /// How far a hinged lid opens, as the angle by which it is turned down. It is level under a part that covers it.
    /// In front of a bin that is set back, or without one, it goes on upwards.
    /// </summary>
    static double OpenAngle(FrameGeometry g, BinLayout layout, HingedLid lid, BinLayout? above, FrameGeometry? next, FrameGeometry? shortLid)
    {
        const double steepest = 95, clear = 1;
        if (layout.Bin.Lid.Style != LidStyle.None && shortLid is null) return 0;
        next ??= shortLid;
        double drop = g.StackHeight(layout.Bin.Height), step = next is null ? double.MaxValue : g.Frame.Depth - next.Frame.Depth, ledge = 0;
        if (above is not null && next is not null)
            ledge = new[] { next.Frame.LipWidth, above.Label is { Wall: Walls.Front } label ? label.Style == LabelStyle.Insert ? above.HolderReach(Walls.Front) + 1 : 1 : 0, above.Ribs.Any(r => r.Wall == Walls.Front) ? above.Bin.Ribs.Depth : 0, above.Catches.Any(c => c.Wall == Walls.Front) ? next.CatchReach : 0 }.Max();
        bool IsFree(double angle)
        {
            for (int k = 0; k <= 60; k++)
            {
                double along = lid.Length * k / 60;
                var (y, z) = lid.At(along, HingedLid.KnuckleRadius, angle);
                if (z > drop - .3 && y > step - ledge - clear - (above?.Front?.Lean(z - drop) ?? 0)) return false;
            }
            return true;
        }
        int degrees = 0;
        while (degrees < steepest && IsFree(-(degrees + 1) * Math.PI / 180)) degrees++;
        return -degrees * Math.PI / 180;
    }

    static double Capacity(FrameGeometry g, double top)
    {
        const int slices = 200;
        double bottom = g.Frame.Floor, step = (top - bottom) / slices;
        return step <= 0 ? 0 : Enumerable.Range(0, slices).Sum(i => g.AreaWithin(g.InnerInset(bottom + (i + .5) * step))) * step;
    }

    internal static bool Fits(V3 size, Printer p) => size.Z <= p.Height && (size.X <= p.Width && size.Y <= p.Depth || size.X <= p.Depth && size.Y <= p.Width);

    static StackPart Part(PartKind kind, string name, int bin, PartMesh assembled, TriangleMesh? printed, double y, double z)
    {
        var lying = OnPrintBed(printed ?? assembled.Mesh);
        return new(kind, name, bin, Moved(assembled.Mesh, 0, y, z), lying, assembled.TextStart, SizeOf(lying));
    }

    internal static TriangleMesh OnPrintBed(TriangleMesh mesh) => Moved(mesh, -mesh.Vertices.Min(v => v.X), -mesh.Vertices.Min(v => v.Y), -mesh.Vertices.Min(v => v.Z));

    /// <summary>The size of a mesh that starts at the origin.</summary>
    internal static V3 SizeOf(TriangleMesh mesh) => new(mesh.Vertices.Max(v => v.X), mesh.Vertices.Max(v => v.Y), mesh.Vertices.Max(v => v.Z));

    public static TriangleMesh Moved(TriangleMesh mesh, double dx, double dy, double dz) => Transformed(mesh, v => new(v.X + dx, v.Y + dy, v.Z + dz));

    internal static TriangleMesh Transformed(TriangleMesh mesh, Func<V3, V3> place)
    {
        var result = new TriangleMesh();
        result.Vertices.AddRange(mesh.Vertices.Select(place));
        result.Faces.AddRange(mesh.Faces);
        result.SolidStarts.AddRange(mesh.SolidStarts);
        return result;
    }
}
