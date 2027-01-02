using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Geometry;

public enum PartKind { Canister, Floor, BaseRing, Insert, Seal, Lid, InnerBin, Foot, LabelInsert, Letters, Key, Latch, Pin, Hook }

/// <summary>A part to print.</summary>
/// <param name="Owner">Index of the canister it belongs to.</param>
/// <param name="Assembled">Where the part belongs.</param>
/// <param name="Printed">Lying as it is printed, on Z = 0 with its lower left corner at the origin.</param>
/// <param name="TextStart">First vertex of the lettering, in both meshes.</param>
/// <param name="Lift">How far the part moves up in an exploded view.</param>
public sealed record CanisterPart(PartKind Kind, string Name, int Owner, TriangleMesh Assembled, TriangleMesh Printed, int TextStart, V3 Size, double Lift)
{
    /// <summary>A lid that turns in its place when it is open. Null for other parts.</summary>
    public TriangleMesh? Opened { get; init; }
}

/// <param name="Capacity">Volume up to the shoulder, in cubic millimeters.</param>
/// <param name="Material">Volume of the printed parts, in cubic millimeters.</param>
public sealed record CanisterSummary(string Name, double Capacity, double Material, double Opening, IReadOnlyList<string> Notes);

public sealed record CanisterModel(CanisterProject Project, IReadOnlyList<CanisterPart> Parts, IReadOnlyList<CanisterSummary> Canisters, double Height)
{
    /// <summary>What can be moved inside of the canisters.</summary>
    public IReadOnlyList<InsideItem> Inside { get; init; } = Array.Empty<InsideItem>();
}

/// <summary>Builds everything there is to print and show for a project. Safe to use from any thread.</summary>
public sealed class CanisterModelBuilder
{
    const string NoHolder = "There is no room for the holder of the label. Make the label smaller, or the front higher.";
    /// <summary>How far lids are shown open, in degrees.</summary>
    static double OpenBy(CanisterDesign c, RimLid lid, bool isMounted) => isMounted && c.Hooks.IsAgainstWall && lid.Hinge == HingeSide.Back ? 90 : 110;
    static PartKind KindOf(CanisterDesign d) => d.LabelStyle == LabelStyle.Insert ? PartKind.LabelInsert : PartKind.Letters;
    static string NameOf(CanisterDesign d) => $"{d.Name} {(d.LabelStyle == LabelStyle.Insert ? "label" : "letters")}";
    readonly ITextOutlines text;
    public CanisterModelBuilder(ITextOutlines text) => this.text = text;

    public CanisterModel Build(CanisterProject project, CancellationToken cancel = default)
    {
        const double gap = 25, small = 12;
        var frame = project.Frame;
        var plain = new PartMesher(frame, text) { Overhang = Sides.Overhang(project), ClickFrom = Sides.ClickFrom(project) };
        var parts = new List<CanisterPart>();
        var summaries = new List<CanisterSummary>();
        var inside = new List<InsideItem>();
        double x = 0, z = 0, phase = 0, lift = 0, tallest = 0, apart = Spacing(project);
        for (int i = 0; i < project.Canisters.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var (design, lid) = (project.Canisters[i], project.LidOf(i));
            var hooks = design.Hooks.Kind != HookKind.None && Conflicts.Hooks(project, i) is null ? OpenLayout.FindHooks(HingedLids.Of(project, i)?.Frame ?? frame, HingedLids.Of(project, i)?.Design ?? design, LidOut(project, i)) : ((WallHook Shape, double[] Places, Func<double, double, double, V3> Place)?)null;
            var mesher = new PartMesher(frame, text) { Overhang = plain.Overhang, ClickFrom = plain.ClickFrom, Hooks = hooks, Flip = FlipOf(project, i) };
            if (frame.IsOpen)
            {
                BuildOpen(project, i, mesher, i * apart, parts, summaries, inside);
                tallest = Math.Max(tallest, parts.Where(p => p.Owner == i && p.Kind != PartKind.Lid).Max(p => p.Assembled.Vertices.Max(v => v.Z)));
                continue;
            }
            if (!frame.Stacks) (x, z, phase, lift) = (i * apart, 0, 0, 0);
            var rim = HingedLids.Of(project, i);
            var layout = new CanisterLayout(frame, design, hasSocket: frame.Stacks && i > 0, phase, rim);
            var own = new List<CanisterPart>();
            var notes = HookNotes(project, i, hooks);
            void Add(PartKind kind, string name, PartMesh part, double at, double lifted, Func<V3, V3>? asPrinted = null, TriangleMesh? printed = null)
            {
                var lying = Transformed(printed ?? part.Mesh, asPrinted ?? (v => v));
                var (left, front, bottom) = (lying.Vertices.Min(v => v.X), lying.Vertices.Min(v => v.Y), lying.Vertices.Min(v => v.Z));
                lying = Moved(lying, -left, -front, -bottom);
                double shift = x;
                own.Add(new(kind, name, i, Moved(part.Mesh, shift, 0, at), lying, part.TextStart, new(lying.Vertices.Max(v => v.X), lying.Vertices.Max(v => v.Y), lying.Vertices.Max(v => v.Z)), lifted));
            }

            if (frame.HasBaseRing)
            {
                Add(PartKind.BaseRing, $"{design.Name} base ring", mesher.BaseRing(layout.Body, frame.BaseRingHeight), z, lift);
                lift += small;
            }
            var canister = mesher.Canister(layout);
            Add(PartKind.Canister, design.Name, canister, z, lift);
            if (canister.Label is { } plate) Add(KindOf(design), NameOf(design), plate.Inserted, z, lift + plate.Up, printed: plate.Printed);
            else if (design.LabelStyle == LabelStyle.Insert) notes.Add(NoHolder);
            if (canister.Key is { } key) Add(PartKind.Key, $"{design.Name} side key", key.Placed, z, lift, printed: key.Printed);
            if (hooks is { } hanging)
                foreach (double u in hanging.Places)
                    if (hanging.Shape.Loose(hanging.Place, u) is { } hook) Add(PartKind.Hook, $"{design.Name} hook", new(hook, hook.Vertices.Count), z, lift, printed: hanging.Shape.Loose(null, 0));
            if (Patterns.IsHoles(design.Pattern.Kind) && canister.Holes == 0) notes.Add("There is no room for holes in the wall. Make them smaller, or the canister higher.");
            if (!canister.IsJoined) notes.Add("There is no joint at the sides. It needs straight, upright walls, and enough height.");
            // Parts that go in from above are shown over the rim.
            double above = lift + layout.RimTop - layout.LedgeTop + small;
            if (layout.HasDisc)
            {
                Add(PartKind.Floor, $"{design.Name} floor", mesher.Disc(layout), z, above);
                lift = above;
            }
            if (design.Insert.IsUsed || design.Compartments >= 2)
            {
                lift = Math.Max(lift, lift + (layout.HasDisc ? small : layout.RimTop - layout.FloorTop + small));
                if (!design.Insert.IsUsed)
                {
                    Add(PartKind.Insert, $"{design.Name} insert", mesher.Insert(layout), z, lift);
                    inside.AddRange(PartMesher.MovablePlates(layout).Select(q => q.Placed(x, 0, z).Of(i)));
                }
                else if (mesher.Block(layout, notes) is { } block)
                {
                    Add(PartKind.Insert, $"{design.Name} insert", block, z, lift);
                    inside.AddRange(block.Inside.Select(q => q.Placed(x, 0, z).Of(i)));
                }
            }
            if (design.Twist != 0 && Math.Abs(layout.Body.Twist * 180 / Math.PI - design.Twist) > 1) notes.Add($"The body twists only {layout.Body.Twist * 180 / Math.PI:0}°, because more would need support to print.");
            if (layout.HasSocket && !frame.HasSeparateFloor) notes.Add("The floor hangs over the socket, so print it with supports, or choose a separate floor.");
            if (design.HasLabel && !mesher.HasLetters(design)) notes.Add("The label has no letters that can be shown.");

            z += design.Height;
            phase = layout.Body.EndPhase;
            tallest = Math.Max(tallest, z + layout.RimTop - design.Height);
            lift += gap;
            if (mesher.Flip is { } flip)
            {
                double low = z - design.Height;
                AddFlip(flip, mesher.FlipLid(flip, rim!.Design.RimLid), (kind, name, mesh, printed) => Add(kind, $"{design.Name} {name}", new(mesh, mesh.Vertices.Count), low, lift, printed: printed), own, v => new(v.X - x, v.Y, v.Z - low), v => new(v.X + x, v.Y, v.Z + low));
                notes.Add(flip.Guide);
                if (lid.HasSeal) notes.Add("There is no seal, because the lid lies between the walls.");
            }
            else if (rim is not null)
            {
                double low = z - design.Height;
                Add(PartKind.Lid, frame.Stacks ? "Lid" : $"{design.Name} lid", mesher.RimLid(rim), low, lift, v => new(v.X, -v.Y, -v.Z));
                var turning = new V3(rim.HingeAt.X + x, rim.HingeAt.Y, rim.HingeAt.Z + low);
                own[^1] = own[^1] with { Opened = Transformed(own[^1].Assembled, v => rim.Hinge!.Opened(v, rim.Design.RimLid.Hinge, turning, OpenBy(design, rim.Design.RimLid, hooks is not null))) };
                foreach (double u in rim.LatchPlaces)
                    if (rim.Latch!.Lever(rim.LatchPlace, u) is { } lever) Add(PartKind.Latch, $"{design.Name} latch lever", new(lever, lever.Vertices.Count), low, lift, printed: rim.Latch.Lever(null, 0));
                tallest = Math.Max(tallest, z + rim.Design.RimLid.Height);
                foreach (double u in rim.HingePlaces) AddPin(rim.Hinge!.Pin(LidHinge.Place(rim.Design.RimLid.Hinge, rim.HingeAt), u), "hinge pin", rim.Hinge.Pin(null, 0));
                foreach (double u in rim.LatchPlaces) if (rim.Latch!.Pin(rim.LatchPlace, u) is { } axle) AddPin(axle, "latch pin", rim.Latch.Pin(null, 0)!);
                void AddPin(TriangleMesh pin, string name, TriangleMesh printed) => Add(PartKind.Pin, $"{design.Name} {name}", new(pin, pin.Vertices.Count), low, lift, printed: printed);
                notes.Add(rim.Hinge!.Guide(rim.HingePlaces.Length));
                if (rim.Latch?.Guide(rim.LatchPlaces.Length) is { } guide) notes.Add(guide);
                else if (rim.Latch is null && Conflicts.Latch(project, i, lid.Latch.Kind) is { } missing) notes.Add($"The lid has no latch. {missing}");
                if (lid.HasSeal) notes.Add("There is no seal, because a hinged lid lies on a level rim.");
            }
            else if (lid.IsUsed && (!frame.Stacks || i == project.Canisters.Count - 1))
            {
                if (lid.Flip.IsUsed) notes.Add($"The lid cannot flip. {Conflicts.Flip(project, i)}");
                if (lid.Hinge != HingeSide.None) notes.Add($"The lid has no hinge. {Conflicts.Hinge(project, i, lid.Hinge)}");
                double top = mesher.LidHeight(lid, layout.Joint);
                if (lid.HasSeal)
                {
                    Add(PartKind.Seal, $"{design.Name} seal", mesher.Seal(), z, lift);
                    lift += small;
                }
                if (lid.HasHoles && lid.Text.Length > 0) notes.Add("The lid has no holes, because its text is in their place.");
                // Printed upside down, so nothing hangs in the air.
                Add(PartKind.Lid, frame.Stacks ? "Lid" : $"{design.Name} lid", mesher.Lid(lid, phase), z, lift, v => new(v.X, -v.Y, top - v.Z));
                tallest = Math.Max(tallest, z + top);
            }
            foreach (var part in own.Where(p => !Fits(p.Size, project.Printer))) notes.Add($"Too large for the printer: {part.Name}, {part.Size.X:0} × {part.Size.Y:0} × {part.Size.Z:0} mm.");
            summaries.Add(new(design.Name, layout.Capacity(), own.Sum(p => Volume(p.Printed)), layout.Opening, notes));
            parts.AddRange(own);
        }
        return new(project, parts, summaries, tallest) { Inside = inside };
    }

    static FlipLid? FlipOf(CanisterProject project, int index)
    {
        bool isUsed = project.Frame.IsOpen ? project.Canisters[index].RimLid is { IsUsed: true, Flip.IsUsed: true } : HingedLids.HasOwnLid(project, index) && project.LidOf(index).Flip.IsUsed;
        if (!isUsed || Conflicts.Flip(project, index) is not null) return null;
        return project.Frame.IsOpen ? new OpenLayout(project.Frame, project.Canisters[index]).FindFlip() : HingedLids.Of(project, index)!.FindFlip();
    }

    /// <summary>How far the loose lid of a canister stands out from its body, or that of the stack it is in.</summary>
    internal static double LidOut(CanisterProject p, int index) => p.Frame.IsOpen || HingedLids.Of(p, index) is not null || !p.LidOf(index).IsUsed ? 0
        : Math.Max(0, p.LidOf(index).Overhang + Enumerable.Range(0, 180).Select(k => k * Math.PI / 90).Max(a => { var lid = PartMesher.LidFrame(p.Frame, p.LidOf(index)); return Body.Outline(lid, a, 0, lid.CornerRadius) - Body.Outline(p.Frame, a, 0, p.Frame.CornerRadius); }));

    static List<string> HookNotes(CanisterProject project, int index, (WallHook Shape, double[] Places, Func<double, double, double, V3> Place)? hooks)
    {
        var design = project.Canisters[index].Hooks;
        if (design.Kind == HookKind.None) return new();
        if (hooks is not { } found) return new() { $"{design.Missing} {Conflicts.Hooks(project, index)}" };
        var notes = new List<string> { found.Shape.Guide(found.Places.Length) };
        if (found.Shape.Lack(found.Places.Length) is { } lack) notes.Add(lack);
        return notes;
    }

    /// <summary>Adds a lid that flips, with its pins.</summary>
    /// <param name="back">Brings a place in the model back to the canister.</param>
    static void AddFlip(FlipLid flip, TriangleMesh panel, Action<PartKind, string, TriangleMesh, TriangleMesh> add, List<CanisterPart> own, Func<V3, V3> back, Func<V3, V3> to)
    {
        add(PartKind.Lid, "lid", panel, Transformed(panel, v => new(v.X, -v.Y, -v.Z)));
        own[^1] = own[^1] with { Opened = Transformed(own[^1].Assembled, v => to(flip.Opened(back(v), flip.Angle))) };
        foreach (var pin in flip.Pins()) add(PartKind.Pin, "lid pin", pin, flip.PrintedPin());
    }

    static void BuildOpen(CanisterProject project, int index, PartMesher mesher, double x, List<CanisterPart> parts, List<CanisterSummary> summaries, List<InsideItem> inside)
    {
        const double small = 12;
        var design = project.Canisters[index];
        var layout = new OpenLayout(project.Frame, design);
        var own = new List<CanisterPart>();
        var notes = HookNotes(project, index, mesher.Hooks);
        double lift = 0, rise = 0;
        void Add(PartKind kind, string name, PartMesh part, double across = 0, bool isTurned = false, double deep = 0, TriangleMesh? printed = null, double up = 0)
        {
            var lying = isTurned ? Transformed(part.Mesh, v => new(v.X, -v.Y, -v.Z)) : printed ?? part.Mesh;
            lying = Moved(lying, -lying.Vertices.Min(v => v.X), -lying.Vertices.Min(v => v.Y), -lying.Vertices.Min(v => v.Z));
            own.Add(new(kind, name, index, Moved(part.Mesh, x + across, deep, rise), lying, part.TextStart, new(lying.Vertices.Max(v => v.X), lying.Vertices.Max(v => v.Y), lying.Vertices.Max(v => v.Z)), lift + up));
        }

        var places = Feet.Places(project.Frame, design);
        if (Feet.IsPrinted(design.Feet))
        {
            var foot = Feet.Mesh(design.Feet);
            foreach (var (across, deep) in places) Add(PartKind.Foot, $"{design.Name} foot", foot, across, deep: deep);
            (rise, lift) = (design.Feet.Height, small);
        }
        void Hold(IEnumerable<InsideItem> items, double across = 0) => inside.AddRange(items.Select(q => q.Placed(x + across, 0, rise).Of(index)));
        Hold(PartMesher.Movable(layout, 0));
        var container = mesher.Open(layout);
        Add(PartKind.Canister, design.Name, container);
        if (container.Label is { } plate) Add(KindOf(design), NameOf(design), plate.Inserted, printed: plate.Printed, up: plate.Up);
        else if (design.LettersAreLoose && mesher.HasLetters(design)) notes.Add("The letters are printed with the container, because its front is not flat.");
        else if (design.LabelStyle == LabelStyle.Insert) notes.Add(NoHolder);
        if (container.Key is { } key) Add(PartKind.Key, $"{design.Name} side key", key.Placed, printed: key.Printed);
        if (project.Frame.HasBaseRing)
        {
            if (layout.RingHeight > 0) Add(PartKind.BaseRing, $"{design.Name} base ring", mesher.BaseRing(layout.Body, layout.RingHeight), up: -small);
            else notes.Add("There is no base ring. It needs walls that do not lean, enough height, and no feet.");
        }
        lift += design.Height + small;
        if (design.Dividers is { IsUsed: true, IsSeparate: true }) Add(PartKind.Insert, $"{design.Name} dividers", mesher.Dividers(layout));
        if (!container.IsJoined) notes.Add("There is no joint at the sides. It needs straight, upright walls, and enough height.");
        if (design.Insert.IsUsed)
        {
            if (mesher.Block(layout, notes) is { } block)
            {
                Add(PartKind.Insert, $"{design.Name} insert", block);
                Hold(block.Inside);
            }
        }
        else if (design.Compartments >= 2)
        {
            if (design.Lean > 0) notes.Add("There is no round insert, because it cannot be put into leaning walls.");
            else
            {
                Add(PartKind.Insert, $"{design.Name} insert", mesher.Insert(layout));
                Hold(PartMesher.MovablePlates(layout));
            }
        }
        if (layout.Inner() is { } inner)
        {
            lift += small;
            Add(PartKind.InnerBin, inner.Design.Name, mesher.Open(inner), inner.Middle);
            Hold(PartMesher.Movable(inner, 1), inner.Middle);
            lift += design.Height + small;
            if (inner.Design.Dividers is { IsUsed: true, IsSeparate: true }) Add(PartKind.Insert, $"{inner.Design.Name} dividers", mesher.Dividers(inner), inner.Middle);
            if (design.Inner is { HasLid: true, IsLevel: true })
            {
                Add(PartKind.Lid, $"{inner.Design.Name} lid", mesher.InnerLid(inner, design.Inner), inner.Middle, isTurned: true);
                if (inner.Turning is { } hinge)
                {
                    var at = new V3(hinge.At.X + x + inner.Middle, hinge.At.Y, hinge.At.Z + rise);
                    own[^1] = own[^1] with { Opened = Transformed(own[^1].Assembled, v => hinge.Shape.Opened(v, hinge.Side, at, 95)) };
                    foreach (double u in hinge.LatchPlaces)
                        if (hinge.Latch!.Lever(hinge.LatchPlace, u) is { } lever) Add(PartKind.Latch, $"{inner.Design.Name} latch lever", new(lever, lever.Vertices.Count), inner.Middle, printed: hinge.Latch.Lever(null, 0));
                    foreach (double u in hinge.Places) AddPin(hinge.Shape.Pin(hinge.Place, u), "hinge pin", hinge.Shape.Pin(null, 0));
                    foreach (double u in hinge.LatchPlaces) if (hinge.Latch!.Pin(hinge.LatchPlace, u) is { } axle) AddPin(axle, "latch pin", hinge.Latch.Pin(null, 0)!);
                    void AddPin(TriangleMesh pin, string name, TriangleMesh printed) => Add(PartKind.Pin, $"{inner.Design.Name} {name}", new(pin, pin.Vertices.Count), inner.Middle, printed: printed);
                    notes.Add($"Inner bin: {hinge.Shape.Guide(hinge.Places.Length)}");
                    if (hinge.Latch?.Guide(hinge.LatchPlaces.Length) is { } how) notes.Add(how);
                    else if (hinge.Latch is null && Conflicts.InnerLatch(project.Frame, design, design.Inner.Latch.Kind) is { } missing) notes.Add($"The lid of the inner bin has no latch. {missing}");
                }
                else if (design.Inner.Hinge != HingeSide.None) notes.Add($"The lid of the inner bin has no hinge. {Conflicts.InnerHinge(project.Frame, design, design.Inner.Hinge)}");
            }
        }
        if (mesher.Hooks is { } hooks)
            foreach (double u in hooks.Places)
                if (hooks.Shape.Loose(hooks.Place, u) is { } hook) Add(PartKind.Hook, $"{design.Name} hook", new(hook, hook.Vertices.Count), printed: hooks.Shape.Loose(null, 0), up: -lift);
        if (mesher.Flip is { } flip)
        {
            lift += small;
            AddFlip(flip, mesher.FlipLid(flip, design.RimLid), (kind, name, mesh, printed) => Add(kind, $"{design.Name} {name}", new(mesh, mesh.Vertices.Count), printed: printed), own, v => new(v.X - x, v.Y, v.Z - rise), v => new(v.X + x, v.Y, v.Z + rise));
            notes.Add(flip.Guide);
        }
        else if (design.RimLid is { IsUsed: true, Flip.IsUsed: true }) notes.Add($"There is no lid. {Conflicts.Flip(project.Frame, design)}");
        else if (layout.HasLid)
        {
            lift += small;
            Add(PartKind.Lid, $"{design.Name} lid", mesher.RimLid(layout), isTurned: true);
            if (layout.Hinge is { } turning)
            {
                var at = new V3(layout.HingeAt.X + x, layout.HingeAt.Y, layout.HingeAt.Z + rise);
                own[^1] = own[^1] with { Opened = Transformed(own[^1].Assembled, v => turning.Opened(v, design.RimLid.Hinge, at, OpenBy(design, design.RimLid, mesher.Hooks is not null))) };
            }
            void AddPin(TriangleMesh pin, string name, TriangleMesh printed) => Add(PartKind.Pin, $"{design.Name} {name}", new(pin, pin.Vertices.Count), printed: printed);
            if (layout.Hinge is { } pinned)
            {
                foreach (double u in layout.HingePlaces) AddPin(pinned.Pin(LidHinge.Place(design.RimLid.Hinge, layout.HingeAt), u), "hinge pin", pinned.Pin(null, 0));
                notes.Add(pinned.Guide(layout.HingePlaces.Length));
            }
            foreach (double u in layout.LatchPlaces) if (layout.Latch!.Pin(layout.LatchPlace, u) is { } axle) AddPin(axle, "latch pin", layout.Latch.Pin(null, 0)!);
            foreach (double u in layout.LatchPlaces)
                if (layout.Latch!.Lever(layout.LatchPlace, u) is { } lever) Add(PartKind.Latch, $"{design.Name} latch lever", new(lever, lever.Vertices.Count), printed: layout.Latch.Lever(null, 0));
            if (layout.Latch?.Guide(layout.LatchPlaces.Length) is { } guide) notes.Add(guide);
            else if (layout.Hinge is not null && layout.Latch is null && design.RimLid.Latch.Kind != LidLatchKind.None) notes.Add($"The lid has no latch. {Conflicts.Latch(project.Frame, design, design.RimLid.Latch.Kind)}");
            if (layout.Hinge is null && design.RimLid.Hinge != HingeSide.None) notes.Add($"The lid has no hinge. {Conflicts.Hinge(project.Frame, design, design.RimLid.Hinge)}");
        }
        else if (design.RimLid.IsUsed) notes.Add($"There is no lid. {Conflicts.RimLid(design)}");
        if (Patterns.IsHoles(design.Pattern.Kind) && container.Holes == 0) notes.Add("There is no room for holes in the wall. Make them smaller, or the front higher.");
        if (design.Twist != 0 && Math.Abs(layout.Body.Twist * 180 / Math.PI - design.Twist) > 1) notes.Add($"The body twists only {layout.Body.Twist * 180 / Math.PI:0}°, because more would need support to print.");
        if (design.HasLabel && !mesher.HasLetters(design)) notes.Add("The label has no letters that can be shown.");
        if (design.Inner.Side != InnerSide.None && layout.Inner() is null) notes.Add("There is no inner bin, because the corners are too round for it.");
        if (places.Count > 0 && design.Feet.Mount == FootMount.Screw) notes.Add($"The feet need {places.Count} countersunk screws, M4 × {Feet.ScrewLength(design.Feet, layout.Floor)} mm.");
        if (places.Count > 0 && design.Feet.Mount == FootMount.Bought) notes.Add($"The floor has {places.Count} holes for countersunk 4 mm screws. The feet are not printed.");
        if (PartMesher.CoversScrews(layout)) notes.Add("A divider stands over a screw for a foot. Use loose dividers, or move the feet.");
        if (design.TabLength > 0) notes.Add("The tab stands out from the back, so print it with supports, or lying on its back.");
        foreach (var part in own.Where(p => !Fits(p.Size, project.Printer))) notes.Add($"Too large for the printer: {part.Name}, {part.Size.X:0} × {part.Size.Y:0} × {part.Size.Z:0} mm.");
        summaries.Add(new(design.Name, layout.Capacity(), own.Sum(p => Volume(p.Printed)), 2 * layout.Reach(true, 1, 0, layout.LowestRim, false), notes));
        parts.AddRange(own);
    }

    /// <summary>Distance between the middles of separate jars.</summary>
    public static double Spacing(CanisterProject p) => Sides.Distance(p) ?? 2 * Lids(p).Select(l => Math.Max(Body.LargestRadius(p.Frame), Body.LargestRadius(PartMesher.LidFrame(p.Frame, l))) + l.Overhang).Max() + 15;
    internal static IEnumerable<LidDesign> Lids(CanisterProject p) => p.Canisters.Select((_, i) => p.LidOf(i)).DefaultIfEmpty(p.Lid).Distinct();

    static bool Fits(V3 size, Printer p) => size.Z <= p.Height && (size.X <= p.Width && size.Y <= p.Depth || size.X <= p.Depth && size.Y <= p.Width);

    public static double Volume(TriangleMesh mesh)
    {
        double sum = 0;
        foreach (var (a, b, c) in mesh.Faces)
        {
            var (p, n) = (mesh.Vertices[a], V3.Cross(mesh.Vertices[b], mesh.Vertices[c]));
            sum += p.X * n.X + p.Y * n.Y + p.Z * n.Z;
        }
        return sum / 6;
    }

    public static TriangleMesh Moved(TriangleMesh mesh, double dx, double dy, double dz) => Transformed(mesh, v => new(v.X + dx, v.Y + dy, v.Z + dz));

    static TriangleMesh Transformed(TriangleMesh mesh, Func<V3, V3> place)
    {
        var result = new TriangleMesh();
        result.Vertices.AddRange(mesh.Vertices.Select(place));
        result.Faces.AddRange(mesh.Faces);
        result.SolidStarts.AddRange(mesh.SolidStarts);
        return result;
    }
}
