using PrintCraft3D.Geometry;

namespace PrintCraft3D.TiltBins.Geometry;

public enum PartKind { Cabinet, Bin, Handle, Peg, Pin, Lock, Cam, LabelInsert, Letters, Hook, Key }

/// <param name="TextStart">First vertex of the lettering.</param>
public sealed record PartMesh(TriangleMesh Mesh, int TextStart);

/// <param name="Owner">Index of the unit it belongs to.</param>
/// <param name="Assembled">Where the part is when the bin is closed.</param>
/// <param name="Opened">Where it is when the bin is open.</param>
/// <param name="Printed">Lying as it is printed best, on Z = 0 with its lower left corner at the origin. Equal parts share this mesh.</param>
/// <param name="TextStart">First vertex of the lettering, in all meshes.</param>
/// <param name="Size">Size of the printed part.</param>
public sealed record TiltPart(PartKind Kind, string Name, int Owner, TriangleMesh Assembled, TriangleMesh Opened, TriangleMesh Printed, int TextStart, V3 Size);

/// <param name="Inside">Width, depth and height of the bin inside.</param>
/// <param name="Angle">How far it opens, in degrees.</param>
/// <param name="Capacity">In cubic millimeters.</param>
/// <param name="Material">Volume of all printed parts, in cubic millimeters.</param>
/// <param name="Notes">What was left out or needs care.</param>
public sealed record UnitSummary(string Name, V3 Outside, V3 Inside, double Angle, double Capacity, double Material, IReadOnlyList<string> Notes);

public sealed record TiltModel(TiltProject Project, IReadOnlyList<TiltPart> Parts, IReadOnlyList<UnitSummary> Units)
{
    /// <summary>How many magnets of a size are needed, such as "32 × 6 × 2 mm".</summary>
    public IReadOnlyList<string> Magnets { get; init; } = Array.Empty<string>();
}

public sealed class TiltModelBuilder
{
    readonly ITextOutlines text;
    public TiltModelBuilder(ITextOutlines text) => this.text = text;

    /// <summary>The place of the middle of the front of a unit.</summary>
    public static V3 PlaceOf(TiltProject project, int index)
    {
        var spot = Arrangement.Of(project)[index];
        return new(spot.Left + project.Units[index].Width / 2, 0, spot.Base);
    }

    public TiltModel Build(TiltProject project, CancellationToken cancel = default)
    {
        var made = new (List<TiltPart> Parts, UnitSummary Summary)[project.Units.Count];
        Parallel.For(0, made.Length, new ParallelOptions { CancellationToken = cancel }, i => made[i] = Build(project, i));
        var parts = made.SelectMany(m => m.Parts).ToList();
        var magnets = new List<(double Diameter, double Thickness, int Count)>();
        for (int i = 0; i < project.Units.Count; i++)
        {
            var unit = project.Units[i];
            var layout = new TiltLayout(project, unit);
            var joints = new JointMesher(project, i);
            magnets.Add((project.Joints.StackLink.MagnetDiameter, project.Joints.StackLink.MagnetThickness, joints.MagnetsInPlates));
            magnets.Add((project.Joints.SideLink.MagnetDiameter, project.Joints.SideLink.MagnetThickness, joints.MagnetsInSides));
            if (layout.Latch == TiltLatch.Magnets) magnets.Add((unit.MagnetDiameter, unit.MagnetThickness, 2 * layout.MagnetsAt.Length));
            if (layout.Hooks is { } hooks && unit.Hooks.Kind == HookKind.Magnets) magnets.Add((unit.Hooks.MagnetDiameter, unit.Hooks.MagnetThickness, hooks.Places.Length));
        }
        return new(project, parts, made.Select(m => m.Summary).ToList()) { Magnets = magnets.Where(m => m.Count > 0).GroupBy(m => (m.Diameter, m.Thickness)).OrderBy(q => q.Key).Select(q => $"{q.Sum(m => m.Count)} of {q.Key.Diameter:0.#} × {q.Key.Thickness:0.#} mm").ToList() };
    }

    (List<TiltPart>, UnitSummary) Build(TiltProject project, int index)
    {
        var unit = project.Units[index];
        var hookObstacle = Conflicts.Hooks(project, index);
        var layout = new TiltLayout(project, hookObstacle is null ? unit : unit with { Hooks = new() });
        var joints = new JointMesher(project, index);
        var mesher = new PartMesher(layout, joints, text);
        var parts = new List<TiltPart>();
        var notes = new List<string>();
        var at = PlaceOf(project, index);

        void Add(PartKind kind, string name, TriangleMesh mesh, TriangleMesh printed, bool isTilting = true, int? textStart = null, Func<V3, V3>? unlock = null)
        {
            printed = OnPrintBed(printed);
            var opened = isTilting ? Transformed(mesh, v => layout.Turned(unlock is null ? v : unlock(v), layout.Angle)) : mesh;
            parts.Add(new(kind, $"{unit.Name} {name}", index, Moved(mesh, at.X, at.Y, at.Z), Moved(opened, at.X, at.Y, at.Z), printed, textStart ?? mesh.Vertices.Count, SizeOf(printed)));
        }
        static V3 OnBack(V3 v) => new(v.X, v.Z, -v.Y);
        static V3 Outwards(V3 v) => new(v.X, -v.Z, v.Y);

        var (cabinet, sideKeys) = joints.WithSides(mesher.Cabinet());
        // On its back, nothing has to be bridged. With a mounting there, it stands.
        bool stands = layout.Hooks is not null;
        Add(PartKind.Cabinet, "cabinet", cabinet, stands ? cabinet : Transformed(cabinet, OnBack), false);
        foreach (var key in joints.StackKeys()) Add(PartKind.Key, "stack key", key, Transformed(key, OnBack), false);
        foreach (var (placed, printed) in sideKeys) Add(PartKind.Key, "side key", placed, printed, false);
        var bin = mesher.Bin();
        Add(PartKind.Bin, "bin", bin.Mesh, bin.Mesh, textStart: bin.TextStart);
        if (mesher.Handle() is { } handle) Add(PartKind.Handle, "handle", handle, Transformed(handle, OnBack));
        if (mesher.Knob() is { } knob) Add(PartKind.Handle, "knob", knob, Knobs.Standing(knob));
        if (!unit.HasGrip && Knobs.Guide(unit.Knob) is { } advice) notes.Add(advice);
        if (mesher.HandlePegs() is { } pegs)
        {
            foreach (var peg in pegs.Placed) Add(PartKind.Peg, "handle peg", peg, pegs.Printed);
            notes.Add("Glue the handle onto the front with its two pegs.");
        }
        if (mesher.Pins() is { } pins)
        {
            foreach (var pin in pins.Placed) Add(PartKind.Pin, "axle pin", pin, pins.Printed, false);
            notes.Add("Slide the bin in and press the two axle pins in from the sides, before a neighbor covers them. Countersunk M3 × 8 screws fit too.");
        }
        else notes.Add("Slide the bin in with its studs in the slots, until it drops into place. To take it out, close it, lift it a little and pull.");
        if (mesher.Lock() is { } turnLock)
        {
            Add(PartKind.Lock, "lock knob", turnLock.Knob, Transformed(turnLock.Knob, Outwards), unlock: mesher.Unlocked);
            Add(PartKind.Cam, "lock cam", turnLock.Cam, Transformed(turnLock.Cam, OnBack), unlock: mesher.Unlocked);
            notes.Add("Push the knob of the lock through the front and glue the cam onto its square end, with both pointing the same way.");
        }
        if (mesher.LabelPlate() is { } plate) Add(PartKind.LabelInsert, "label", plate.Placed.Mesh, plate.Printed, textStart: plate.Placed.TextStart);
        if (mesher.LooseLetters() is { } letters) Add(PartKind.Letters, "letters", letters.Placed, letters.Printed);
        if (layout.Hooks is { } hooks)
        {
            foreach (double x in hooks.Places) if (hooks.Shape.Loose(hooks.Place, x) is { } hook) Add(PartKind.Hook, "hook", hook, hooks.Shape.Loose(null, 0)!, false);
            notes.Add(hooks.Shape.Guide(hooks.Places.Length));
            if (hooks.Shape.Lack(hooks.Places.Length) is { } lack) notes.Add(lack);
            notes.Add($"The cabinet is printed standing because of its mounting. Its ceiling is a bridge of {layout.Width - 2 * unit.Wall:0} mm.");
        }
        else if (unit.Hooks.Kind != HookKind.None) notes.Add($"{unit.Hooks.Missing} {hookObstacle}");

        if (layout.LatchObstacle is { } missing) notes.Add($"There is no latch. {missing}");
        else if (unit.Latch == TiltLatch.Magnets) notes.Add("Glue the magnets into the back of the bin and of the cabinet so that they attract each other.");
        if (layout.Angle < unit.Angle - .5) notes.Add($"The bin opens by {layout.Angle:0}° instead of {unit.Angle:0}°, because it would fall out further on. Less depth or height changes that.");
        if (!layout.IsStopped) notes.Add("Nothing stops the bin when it opens. Change the height or the depth.");
        if (layout.Unused > 5) notes.Add($"{layout.Unused:0} mm behind the bin stay empty, because it is so much deeper than high. More height or less depth uses that space.");
        if (unit.LabelStyle != LabelStyle.None && layout.LabelPlace is null) notes.Add("There is no room for the label. Make it smaller or the unit higher.");
        if (Arrangement.Supported(project, index) is < .85 and var share) notes.Add($"Only {share * 100:0} % of its underside have another unit below.");
        if (unit.IsOnTop && CabinetJoints.StackObstacle(project, project.Joints.Stacked) is { } loose) notes.Add($"There is no joint with the unit below. {loose}");
        var lacking = CabinetJoints.Sides(project).Missing.Where(m => m.Left == index).ToList();
        if (lacking.Count > 0) notes.Add($"There is no joint at the sides. {CabinetJoints.Lacking(project, lacking[0])}");
        foreach (var part in parts.Where(p => !Fits(p.Size, project.Printer)).DistinctBy(p => p.Name)) notes.Add($"Too large for the printer: {part.Name}, {part.Size.X:0} × {part.Size.Y:0} × {part.Size.Z:0} mm.");

        double front = layout.FrontAt + unit.BinWall, back = layout.AxisY + layout.BinDepth - layout.BinBack, low = layout.AxisZ - TiltLayout.Round + unit.BinWall, width = 2 * (layout.HalfBin - unit.BinWall);
        double free = Outlines.Clip(layout.Side(), new(front, low, back - front, 1000)) is { Count: > 0 } space ? Polygons.Area(space[0]) - layout.Scoop * layout.Scoop * (1 - Math.PI / 4) : 0;
        return (parts, new(unit.Name, new(layout.Width, layout.Depth, unit.Height), new(width, back - front, layout.AxisZ + layout.FrontTop - low), layout.Angle, free * (width - (unit.Compartments - 1) * unit.BinWall), parts.Sum(p => Volume(p.Printed)), notes));
    }

    static bool Fits(V3 size, Printer p) => size.Z <= p.Height && (size.X <= p.Width && size.Y <= p.Depth || size.X <= p.Depth && size.Y <= p.Width);
    static V3 SizeOf(TriangleMesh mesh) => new(mesh.Vertices.Max(v => v.X), mesh.Vertices.Max(v => v.Y), mesh.Vertices.Max(v => v.Z));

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
