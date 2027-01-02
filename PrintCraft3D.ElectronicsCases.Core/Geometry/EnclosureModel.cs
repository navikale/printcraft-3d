using PrintCraft3D.Geometry;

namespace PrintCraft3D.ElectronicsCases.Geometry;

public enum PartKind { Base, Lid, Hook, Pin, Lever }

/// <param name="Owner">Index of the case it belongs to.</param>
/// <param name="Copy">0 for the first of several equal cases.</param>
/// <param name="Assembled">Where the part is in use, with the lid closed.</param>
/// <param name="Printed">Lying as it is printed best, on Z = 0 with its lower left corner at the origin. Equal parts share this mesh.</param>
/// <param name="Size">Size of the printed part.</param>
public sealed record EnclosurePart(PartKind Kind, string Name, int Owner, int Copy, TriangleMesh Assembled, TriangleMesh Printed, V3 Size)
{
    /// <summary>A lid that is turned open. Null for parts that do not move.</summary>
    public TriangleMesh? Opened { get; init; }
}

/// <param name="Inside">Room between the walls, and from the floor to the lid.</param>
/// <param name="Outside">Size of the case without what it is mounted with.</param>
/// <param name="Material">Volume of all printed parts with all copies, in cubic millimeters.</param>
/// <param name="Notes">What was left out or needs care.</param>
/// <param name="Board">The board in its place, only to look at.</param>
public sealed record EnclosureSummary(string Name, V3 Inside, V3 Outside, double Material, IReadOnlyList<string> Notes, TriangleMesh Board);

public sealed record EnclosureModel(EnclosureProject Project, IReadOnlyList<EnclosurePart> Parts, IReadOnlyList<EnclosureSummary> Enclosures)
{
    /// <summary>What to buy, such as "4 screws M2.5 × 6 mm for the board".</summary>
    public IReadOnlyList<string> Hardware { get; init; } = Array.Empty<string>();
}

public sealed class EnclosureModelBuilder
{
    const double Between = 25, OpenAngle = 100;
    readonly ITextOutlines text;
    public EnclosureModelBuilder(ITextOutlines text) => this.text = text;

    public EnclosureModel Build(EnclosureProject project, CancellationToken cancel = default)
    {
        var made = new (List<EnclosurePart> Parts, EnclosureSummary Summary, List<(string One, string Many, int Count)> Hardware)[project.Enclosures.Count];
        Parallel.For(0, made.Length, new ParallelOptions { CancellationToken = cancel }, i => made[i] = Build(project, i));
        // Side by side on a table
        var parts = new List<EnclosurePart>();
        var summaries = new List<EnclosureSummary>();
        double x = 0;
        foreach (var one in made)
        {
            var own = one.Parts.SelectMany(p => p.Assembled.Vertices).ToList();
            double left = own.Min(v => v.X), right = own.Max(v => v.X), dx = x - left;
            foreach (var group in one.Parts.GroupBy(p => p.Assembled))
            {
                var (placed, opened) = (Moved(group.Key, dx, 0, 0), group.First().Opened is { } open ? Moved(open, dx, 0, 0) : null);
                parts.AddRange(group.Select(p => p with { Assembled = placed, Opened = opened }));
            }
            summaries.Add(one.Summary with { Board = Moved(one.Summary.Board, dx, 0, 0) });
            x += right - left + Between;
        }
        var hardware = made.SelectMany(m => m.Hardware).Where(h => h.Count > 0).GroupBy(h => h.One).Select(g => $"{g.Sum(h => h.Count)} {(g.Sum(h => h.Count) == 1 ? g.Key : g.First().Many)}").ToList();
        return new(project, parts, summaries) { Hardware = hardware };
    }

    (List<EnclosurePart>, EnclosureSummary, List<(string, string, int)>) Build(EnclosureProject project, int index)
    {
        var e = project.Enclosures[index];
        var layout = new EnclosureLayout(e);
        var mesher = new EnclosureMesher(layout, text);
        var parts = new List<EnclosurePart>();
        var notes = new List<string>();
        var hardware = new List<(string One, string Many, int Count)>();

        void Add(PartKind kind, string name, TriangleMesh mesh, TriangleMesh printed, TriangleMesh? opened = null)
        {
            printed = OnPrintBed(printed);
            for (int copy = 0; copy < e.Copies; copy++) parts.Add(new(kind, $"{e.Name} {name}", index, copy, mesh, printed, SizeOf(printed)) { Opened = opened });
        }
        void Buy(string one, string many, int count) => hardware.Add((one, many, count * e.Copies));
        void Screws(double bolt, double length, string use, int count)
        {
            Buy($"screw M{bolt:0.#} × {length:0} mm {use}", $"screws M{bolt:0.#} × {length:0} mm {use}", count);
            if (e.HasInserts) Buy($"threaded insert M{bolt:0.#}", $"threaded inserts M{bolt:0.#}", count);
        }

        var body = mesher.Base();
        Add(PartKind.Base, "base", body, body);
        var lid = mesher.Lid();
        Add(PartKind.Lid, "lid", lid, Transformed(lid, v => new(v.X, -v.Y, -v.Z)), layout.Hinge is { } turning ? Transformed(lid, v => turning.Opened(v, e.Hinge, layout.Middle(e.Hinge, layout.Top), OpenAngle)) : null);

        // ---- The lid
        if (layout.Hinge is { } hinge)
        {
            var at = layout.At(e.Hinge, layout.Top);
            foreach (double u in layout.HingePlaces) Add(PartKind.Pin, "hinge pin", hinge.Pin(at, u), hinge.Pin(null, 0));
            notes.Add(hinge.Guide(layout.HingePlaces.Length));
        }
        else if (layout.HingeObstacle is { } unhinged) notes.Add($"The lid has no hinge. {unhinged}");
        if (layout.Latch is { } latch)
        {
            int count = layout.LatchSides.Sum(s => s.Places.Length);
            foreach (var (side, places) in layout.LatchSides)
                foreach (double u in places)
                {
                    var at = layout.At(side, layout.Top);
                    if (latch.Lever(at, u) is { } lever) Add(PartKind.Lever, "latch lever", lever, latch.Lever(null, 0)!);
                    if (latch.Pin(at, u) is { } pin) Add(PartKind.Pin, "latch pin", pin, latch.Pin(null, 0)!);
                }
            if (latch.Guide(count) is { } guide) notes.Add(guide);
            if (latch.Kind == LidLatchKind.Magnets) Buy($"magnet of {e.Latch.MagnetDiameter:0.#} × {e.Latch.MagnetThickness:0.#} mm", $"magnets of {e.Latch.MagnetDiameter:0.#} × {e.Latch.MagnetThickness:0.#} mm", 2 * count);
        }
        else if (layout.LatchObstacle is { } unlatched) notes.Add($"The lid has no latch. {unlatched}");
        if (layout.Bosses.Count > 0) Screws(e.LidBolt, Math.Floor((Math.Min(EnclosureLayout.BossDepth, layout.Top - 1) + e.LidThickness - 1) / 2) * 2, "for the lid", layout.Bosses.Count);
        if (layout.FanObstacle is { } small) notes.Add(small);
        if (layout.HasFan)
        {
            Buy($"fan of {e.Fan:0} mm", $"fans of {e.Fan:0} mm", 1);
            Buy($"screw for the fan of {e.Fan:0} mm", $"screws for the fan of {e.Fan:0} mm", 4);
            notes.Add("The fan goes below the lid. The room above the board has to be enough for the board and the fan, which is mostly 10 mm thick.");
        }
        if (layout.HasLidOpenings && (e.Lid.Text.Length > 0 || e.Lid.Top != LidTop.Plain || e.Lid.HasHoles || e.Lid.OpeningLength > 0)) notes.Add("The top of the lid has no text, pattern or holes of its own. Openings or a fan take their place.");

        // ---- The board
        if (e.Hold == BoardHold.Screws && e.Holes.Count > 0)
        {
            // It ends in the post, or in the floor.
            double length = Math.Max(4, Math.Floor(e.BoardThickness + e.Standoff));
            Screws(e.Bolt, length, "for the board", e.Holes.Count);
            if (e.Bolt > e.HoleDiameter) notes.Add($"Screws M{e.Bolt:0.#} do not go through the holes of the board, which have {e.HoleDiameter:0.##} mm.");
        }
        if (e.Hold == BoardHold.Pins && e.Holes.Count > 0) notes.Add("Push the board onto the pins. Press their ends flat with a soldering iron, and it stays there for good.");
        if (e.Hold == BoardHold.Clips) notes.Add("Press the board down between the clips until they close over its edges. PETG bends further than PLA.");
        if (e.Hold != BoardHold.Clips && e.Holes.Count == 0) notes.Add("There are no posts, because the board has no holes. Add holes, or use clips.");
        if (layout.Missing.Count > 0) notes.Add($"Left out, because {(layout.Missing.Count == 1 ? "it lies" : "they lie")} beside the flat part of the wall: {string.Join(", ", layout.Missing)}.");
        if (layout.Smaller.Count > 0) notes.Add($"Cut off at the end of the wall: {string.Join(", ", layout.Smaller)}. A smaller corner radius or more room makes space.");
        if (layout.Joined > 0) notes.Add("Openings that touch each other are one opening.");
        if (EnclosureLayout.Walls.SelectMany(layout.Openings).Any(o => o.Right - o.Left > 25)) notes.Add("The upper edge of an opening wider than 25 mm may sag as it is printed. Support it.");

        // ---- Air
        if (Patterns.IsHoles(e.Pattern.Kind) && mesher.WallVents == 0) notes.Add("There is no room for holes in the walls.");
        if (e.IsFloorVented && mesher.FloorVents == 0) notes.Add("There is no room for holes in the floor.");

        // ---- What holds it
        if (layout.MountObstacle is { } obstacle) notes.Add($"{(e.Fixing switch { Fixing.DinRail => "There is no clip for a DIN rail.", Fixing.Ears => "There are no ears for screws.", Fixing.FloorKeyholes => "There are no keyholes in the floor.", _ => e.Hooks.Missing })} {obstacle}");
        else if (e.Fixing == Fixing.Ears)
        {
            int count = 2 * layout.EarPlaces.Length;
            Buy($"countersunk screw of {e.Screw:0.#} mm", $"countersunk screws of {e.Screw:0.#} mm", count);
        }
        else if (e.Fixing == Fixing.FloorKeyholes)
        {
            var holes = layout.Keyholes;
            Buy($"screw of {e.Screw:0.#} mm for the wall", $"screws of {e.Screw:0.#} mm for the wall", 2);
            notes.Add($"The floor hangs on two screws of {e.Screw:0.#} mm, {holes[1].X - holes[0].X:0.#} mm apart. Leave the heads {e.Floor + .5:0.#} mm out from the wall.");
        }
        else if (layout.Hooks is { } hooks)
        {
            int count = hooks.Places.Length;
            bool isRail = e.Fixing == Fixing.DinRail;
            foreach (double u in hooks.Places) if (hooks.Shape.Loose(hooks.Place, u) is { } hook) Add(PartKind.Hook, isRail ? "rail clip" : "hook", hook, hooks.Shape.Loose(null, 0)!);
            if (isRail) notes.Add($"Print the clip lying on its side, and push it into its holder at the back from below. {DinClip.Guide}");
            else
            {
                notes.Add(hooks.Shape.Guide(count));
                if (hooks.Shape.Lack(count) is { } lack) notes.Add(lack);
                var d = e.Hooks;
                if (d is { Kind: HookKind.Pegboard, Pegs: PegStyle.Bolts } && hooks.Shape.Pegs is { } pegs)
                {
                    Buy($"countersunk bolt M{pegs.BoltSize:0.#} for the pegboard", $"countersunk bolts M{pegs.BoltSize:0.#} for the pegboard", count * pegs.Rows);
                    Buy($"nut M{pegs.BoltSize:0.#} with a washer", $"nuts M{pegs.BoltSize:0.#} with washers", count * pegs.Rows);
                }
                if (d.Kind == HookKind.Magnets) Buy($"magnet of {d.MagnetDiameter:0.#} × {d.MagnetThickness:0.#} mm", $"magnets of {d.MagnetDiameter:0.#} × {d.MagnetThickness:0.#} mm", count);
                if (d.Kind == HookKind.Keyholes) Buy($"screw of {d.Screw:0.#} mm for the wall", $"screws of {d.Screw:0.#} mm for the wall", count);
                if (d.IsPlate) Buy($"countersunk screw of {d.Screw:0.#} mm", $"countersunk screws of {d.Screw:0.#} mm", d.Kind == HookKind.PlateSides ? 2 * hooks.Shape.ScrewsPerSide : hooks.Shape.Screws);
            }
        }
        foreach (var part in parts.Where(p => !Fits(p.Size, project.Printer)).DistinctBy(p => p.Name)) notes.Add($"Too large for the printer: {part.Name}, {part.Size.X:0} × {part.Size.Y:0} × {part.Size.Z:0} mm.");

        return (parts, new(e.Name, new(layout.InnerWidth, layout.InnerDepth, layout.Top - e.Floor), new(layout.Width, layout.Depth, layout.Top + e.LidThickness), parts.Sum(p => Volume(p.Printed)), notes, mesher.Board()), hardware);
    }

    static bool Fits(V3 size, Printer p) => size.Z <= p.Height && (size.X <= p.Width && size.Y <= p.Depth || size.X <= p.Depth && size.Y <= p.Width);
    static V3 SizeOf(TriangleMesh mesh) => new(mesh.Vertices.Max(v => v.X), mesh.Vertices.Max(v => v.Y), mesh.Vertices.Max(v => v.Z));

    /// <summary>The volume of a mesh. Where solids reach into each other counts twice, which is little.</summary>
    public static double Volume(TriangleMesh mesh) => mesh.Faces.Sum(f =>
    {
        var (a, n) = (mesh.Vertices[f.A], V3.Cross(mesh.Vertices[f.B], mesh.Vertices[f.C]));
        return (a.X * n.X + a.Y * n.Y + a.Z * n.Z) / 6;
    });

    internal static TriangleMesh OnPrintBed(TriangleMesh mesh) => Moved(mesh, -mesh.Vertices.Min(v => v.X), -mesh.Vertices.Min(v => v.Y), -mesh.Vertices.Min(v => v.Z));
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
