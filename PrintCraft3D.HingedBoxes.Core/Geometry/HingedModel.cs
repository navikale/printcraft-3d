using PrintCraft3D.Geometry;

namespace PrintCraft3D.HingedBoxes.Geometry;

public enum PartKind { Base, Lid, Latch, Gasket, Insert, Screw, LabelInsert, Letters, BaseRing, Key, Pin, Hook }

/// <param name="TextStart">First vertex of the lettering.</param>
public sealed record PartMesh(TriangleMesh Mesh, int TextStart)
{
    /// <summary>What can be moved in it.</summary>
    public IReadOnlyList<InsideItem> Inside { get; init; } = Array.Empty<InsideItem>();
}

/// <param name="Owner">Index of the box it belongs to.</param>
/// <param name="Assembled">Where the part is in the closed box.</param>
/// <param name="Opened">Where it is when the lid is open.</param>
/// <param name="Printed">Lying as it is printed best, on Z = 0 with its lower left corner at the origin. Equal parts share this mesh.</param>
/// <param name="TextStart">First vertex of the lettering, in all meshes.</param>
/// <param name="Size">Size of the printed part.</param>
public sealed record HingedPart(PartKind Kind, string Name, int Owner, TriangleMesh Assembled, TriangleMesh Opened, TriangleMesh Printed, int TextStart, V3 Size)
{
    /// <summary>Screws are bought.</summary>
    public bool IsPrinted => Kind != PartKind.Screw;
}

/// <param name="Capacity">In cubic millimeters, without an insert.</param>
/// <param name="Material">Volume of all printed parts, in cubic millimeters.</param>
/// <param name="Screws">What to buy, such as "2 × M3 × 30 mm".</param>
/// <param name="Notes">What was left out or needs care.</param>
public sealed record BoxSummary(string Name, V3 Outside, double Capacity, double Material, int Holes, IReadOnlyList<string> Screws, IReadOnlyList<string> Notes);

/// <param name="Height">Of the highest closed box.</param>
public sealed record HingedModel(HingedProject Project, IReadOnlyList<HingedPart> Parts, IReadOnlyList<BoxSummary> Boxes, double Height)
{
    /// <summary>What can be moved inside of the boxes.</summary>
    public IReadOnlyList<InsideItem> Inside { get; init; } = Array.Empty<InsideItem>();
}

public sealed class HingedModelBuilder
{
    public const double OpenAngle = 110, SwingAngle = 35;
    readonly ITextOutlines text;
    public HingedModelBuilder(ITextOutlines text) => this.text = text;

    /// <summary>Place of the middle of a box from left to right. The boxes stand side by side.</summary>
    public static double PlaceOf(HingedProject project, int index)
    {
        const double between = 25;
        if (project.SideJoint == SideJoint.Both && !project.Boxes.Any(b => b.HingeSide is HingeSide.Left or HingeSide.Right))
        {
            double Wall(int i) => project.Boxes[i].Width / 2 + project.Boxes[i].Wall;
            return Enumerable.Range(0, index).Sum(i => Wall(i) + Wall(i + 1) + RailOf(project).Distance);
        }
        return Enumerable.Range(0, index).Sum(i => new BoxLayout(project.Boxes[i]).Extent(HingeSide.Right) + new BoxLayout(project.Boxes[i + 1]).Extent(HingeSide.Left) + between);
    }

    internal static SideRail RailOf(HingedProject project) => new(project.SideLink, project.Boxes.Max(b => new BoxLayout(b).SideOverhang), project.Boxes.Min(b => b.Wall)) { ClickFrom = project.Boxes.Min(b => PartMesher.JointEnd(new(b))) };

    public HingedModel Build(HingedProject project, CancellationToken cancel = default)
    {
        var parts = new List<HingedPart>();
        var summaries = new List<BoxSummary>();
        var inside = new List<InsideItem>();
        for (int i = 0; i < project.Boxes.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var (own, summary) = Build(project, i, inside);
            parts.AddRange(own);
            summaries.Add(summary);
        }
        return new(project, parts, summaries, summaries.Max(s => s.Outside.Z)) { Inside = inside };
    }

    (List<HingedPart>, BoxSummary) Build(HingedProject project, int index, List<InsideItem> inside)
    {
        var box = project.Boxes[index];
        var layout = new BoxLayout(box);
        var mesher = new PartMesher(layout, text) { HasJoinedSides = project.SideJoint != SideJoint.None };
        var parts = new List<HingedPart>();
        var notes = new List<string>();
        var screws = new List<double>();
        double x = PlaceOf(project, index);
        TriangleMesh? printedLatch = null;

        void Add(PartKind kind, string name, PartMesh part, Func<V3, V3>? open = null, Func<V3, V3>? lay = null, TriangleMesh? printed = null)
        {
            printed ??= OnPrintBed(lay is null ? part.Mesh : Transformed(part.Mesh, lay));
            parts.Add(new(kind, name, index, Moved(part.Mesh, x, 0, 0), Moved(open is null ? part.Mesh : Transformed(part.Mesh, open), x, 0, 0), printed, part.TextStart, new(printed.Vertices.Max(v => v.X), printed.Vertices.Max(v => v.Y), printed.Vertices.Max(v => v.Z))));
        }
        void AddScrew(Place place, bool isHinge, double y, double z, Func<V3, V3>? open = null)
        {
            if (box.HasPrintedPins)
            {
                var pin = Transformed(mesher.Pin(place, isHinge, (y, z)), layout.Turn);
                Add(PartKind.Pin, $"{box.Name} {(isHinge ? "hinge" : "latch")} pin", new(pin, pin.Vertices.Count), open, printed: OnPrintBed(mesher.Pin(place, isHinge, null)));
                return;
            }
            var screw = Transformed(mesher.Screw(place, isHinge, y, z), layout.Turn);
            screws.Add(mesher.ScrewLength(place, isHinge));
            Add(PartKind.Screw, $"{box.Name} screw", new(screw, screw.Vertices.Count), open);
        }
        V3 Lifted(V3 v) => layout.Opened(v, layout.OpenAngle);
        V3 Swung(V3 v) => Lifted(layout.Swung(v, SwingAngle));

        if (mesher.BaseRing() is { } ring) Add(PartKind.BaseRing, $"{box.Name} base ring", new(ring, ring.Vertices.Count));
        else if (box.HasBaseRing) notes.Add("There is no room for a base ring below the hinges and latches. Make the base higher.");
        var body = mesher.Half(false, out int textStart);
        (TriangleMesh Placed, TriangleMesh Printed)? key = null;
        if (project.SideJoint != SideJoint.None && box.HingeSide is HingeSide.Left or HingeSide.Right) notes.Add($"There is no joint at the sides. {Conflicts.SideJoint(project)}");
        else if (project.SideJoint != SideJoint.None)
        {
            var joined = new TriangleMesh();
            if (!mesher.AddJoints(joined, project.SideJoint, RailOf(project), project.Boxes.Max(b => new BoxLayout(b).WallStart) + .4, out key)) notes.Add("There is no joint at the sides, because the base is too low or not deep enough for it.");
            else if (RailOf(project) is { IsFlat: true } rail) body = mesher.WithFlatSides(body, ref textStart, project.SideJoint, rail, project.Boxes.Max(b => new BoxLayout(b).WallStart) + .4);
            else
            {
                // Lettering stays last.
                int first = joined.Vertices.Count;
                joined.SolidStarts.Add(first);
                joined.SolidStarts.AddRange(body.SolidStarts.Select(s => s + first));
                joined.Vertices.AddRange(body.Vertices);
                joined.Faces.AddRange(body.Faces.Select(q => (q.A + first, q.B + first, q.C + first)));
                (body, textStart) = (joined, textStart + first);
            }
        }
        if (key is { } loose) Add(PartKind.Key, $"{box.Name} side key", new(loose.Placed, loose.Placed.Vertices.Count), printed: OnPrintBed(loose.Printed));
        Add(PartKind.Base, $"{box.Name} base", new(body, textStart));
        if (mesher.LabelPlate() is { } plate) Add(PartKind.LabelInsert, $"{box.Name} label", plate.Inserted, printed: OnPrintBed(plate.Printed));
        if (mesher.LooseLetters() is { } letters) Add(PartKind.Letters, $"{box.Name} letters", new(letters.Placed, letters.Placed.Vertices.Count), printed: OnPrintBed(letters.Printed));
        var lid = mesher.Half(true, out _);
        Add(PartKind.Lid, $"{box.Name} lid", new(lid, lid.Vertices.Count), Lifted, v => new(v.X, -v.Y, -v.Z));
        var block = mesher.Insert(notes);
        if (block is { } insert) Add(PartKind.Insert, $"{box.Name} insert", insert);
        inside.AddRange(mesher.Dividers().Concat(block?.Inside ?? Array.Empty<InsideItem>()).Select(q => q.Placed(x, 0, 0).Of(index)));
        if (box.HasGasket)
        {
            var gasket = mesher.Gasket();
            Add(PartKind.Gasket, $"{box.Name} gasket", new(gasket, gasket.Vertices.Count));
        }
        double pivot = layout.BaseTop + BoxLayout.Gap + layout.PivotDrop, hook = layout.BaseTop - layout.CatchDrop;
        if (Conflicts.Latch(box, box.LatchKind) is { } missing) notes.Add($"The lid has no latch. {missing}");
        if (layout.Latch?.Guide(layout.Latches.Count) is { } guide) notes.Add(guide);
        if (layout.LatchKind == LidLatchKind.Lever) foreach (var place in layout.Latches)
        {
            var latch = mesher.Latch(place);
            // Lying on its side, so that its layers do not split along the hook.
            printedLatch ??= OnPrintBed(Transformed(latch, v => new(v.Y, v.Z, v.X)));
            Add(PartKind.Latch, $"{box.Name} latch", new(Transformed(latch, layout.Turn), latch.Vertices.Count), Swung, printed: printedLatch);
            AddScrew(place, false, -layout.LatchY, pivot, Lifted);
            AddScrew(place, false, -layout.LatchY, hook);
        }
        foreach (var place in layout.Hinges) AddScrew(place, true, layout.HingeY, layout.HingeZ);

        if (box.HasPrintedPins) notes.Add("Push the printed pins in from the outside until their heads meet the knuckles. Print them lying, as they are, with four or more walls. Screws fit too.");
        if (layout.Hooks is { } hooks)
        {
            foreach (double u in hooks.Places)
                if (hooks.Shape.Loose(hooks.Place, u) is { } loop) Add(PartKind.Hook, $"{box.Name} hook", new(loop, loop.Vertices.Count), printed: OnPrintBed(hooks.Shape.Loose(null, 0)!));
            notes.Add(hooks.Shape.Guide(hooks.Places.Length));
            if (layout.IsRaised) notes.Add("The hinges are at the upper edge of the lid, so that it opens before the wall." + (box.HasGasket ? $" The lid has no ridge then, so the gasket is {BoxLayout.GasketHeight + BoxLayout.RidgeHeight:0.#} mm high. A bought cord has to be as thick." : ""));
            if (hooks.Shape.Lack(hooks.Places.Length) is { } lack) notes.Add(lack);
            if (box.Hooks.Kind == HookKind.PlateSides && project.SideJoint != SideJoint.None) notes.Add("The plates are at the sides, where neighbors are joined. Only a box without neighbors can be screwed on.");
        }
        else if (box.Hooks.Kind != HookKind.None) notes.Add($"{box.Hooks.Missing} {layout.HookObstacle}");
        if (!mesher.IsLabelShown) notes.Add("There is no room for the label beside the latches or hinges. Make it smaller, or use one of them.");
        foreach (var part in parts.Where(p => p.IsPrinted && !Fits(p.Size, project.Printer)).DistinctBy(p => p.Name)) notes.Add($"Too large for the printer: {part.Name}, {part.Size.X:0} × {part.Size.Y:0} × {part.Size.Z:0} mm.");
        double corners = (4 - Math.PI) * box.CornerRadius * box.CornerRadius;
        return (parts, new(box.Name, new(layout.OuterWidth, layout.OuterDepth, layout.Top), (box.Width * box.Depth - corners) * (box.BaseHeight + box.LidHeight), parts.Where(p => p.IsPrinted).Sum(p => Volume(p.Printed)),
            box.Insert.Kind == InsertKind.Holes ? mesher.Holes().Count : 0, screws.GroupBy(l => l).OrderBy(g => g.Key).Select(g => $"{g.Count()} × M{box.Screw:0.#} × {g.Key:0} mm").ToList(), notes));
    }

    static bool Fits(V3 size, Printer p) => size.Z <= p.Height && (size.X <= p.Width && size.Y <= p.Depth || size.X <= p.Depth && size.Y <= p.Width);

    /// <summary>The volume of a mesh. Where solids reach into each other counts twice, which is little.</summary>
    public static double Volume(TriangleMesh mesh) => mesh.Faces.Sum(f =>
    {
        var (a, n) = (mesh.Vertices[f.A], V3.Cross(mesh.Vertices[f.B], mesh.Vertices[f.C]));
        return (a.X * n.X + a.Y * n.Y + a.Z * n.Z) / 6;
    });

    static TriangleMesh OnPrintBed(TriangleMesh mesh) => Moved(mesh, -mesh.Vertices.Min(v => v.X), -mesh.Vertices.Min(v => v.Y), -mesh.Vertices.Min(v => v.Z));
    public static TriangleMesh Moved(TriangleMesh mesh, double dx, double dy, double dz) => Transformed(mesh, v => new(v.X + dx, v.Y + dy, v.Z + dz));

    public static TriangleMesh Transformed(TriangleMesh mesh, Func<V3, V3> place)
    {
        var result = new TriangleMesh();
        result.Vertices.AddRange(mesh.Vertices.Select(place));
        result.Faces.AddRange(mesh.Faces);
        result.SolidStarts.AddRange(mesh.SolidStarts);
        return result;
    }
}
