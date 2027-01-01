using PrintCraft3D.Geometry;

namespace PrintCraft3D.Brackets.Geometry;

public enum PartKind { Body, Cap, Hook, Knob }

/// <param name="Owner">Index of the bracket it belongs to.</param>
/// <param name="Copy">0 for the first of several equal brackets.</param>
/// <param name="Assembled">Where the part is in use. The wall is at Y = 0.</param>
/// <param name="Printed">Lying as it is printed best, on Z = 0 with its lower left corner at the origin. Equal parts share this mesh.</param>
/// <param name="Size">Size of the printed part.</param>
public sealed record BracketPart(PartKind Kind, string Name, int Owner, int Copy, TriangleMesh Assembled, TriangleMesh Printed, V3 Size);

/// <param name="Plate">Width, height and thickness of the plate. Zero for brackets without one.</param>
/// <param name="Outside">Size of all of it in use.</param>
/// <param name="Way">How it is printed.</param>
/// <param name="Material">Volume of all printed parts with all copies, in cubic millimeters.</param>
/// <param name="Notes">What was left out or needs care.</param>
public sealed record BracketSummary(string Name, V3 Plate, V3 Outside, Way Way, double Material, IReadOnlyList<string> Notes);

public sealed record BracketModel(BracketProject Project, IReadOnlyList<BracketPart> Parts, IReadOnlyList<BracketSummary> Brackets)
{
    /// <summary>What to buy, such as "4 countersunk screws of 4 mm".</summary>
    public IReadOnlyList<string> Hardware { get; init; } = Array.Empty<string>();
}

public sealed class BracketModelBuilder
{
    const double Between = 25;

    public BracketModel Build(BracketProject project, CancellationToken cancel = default)
    {
        var made = new (List<BracketPart> Parts, BracketSummary Summary, List<(string One, string Many, int Count)> Hardware)[project.Brackets.Count];
        Parallel.For(0, made.Length, new ParallelOptions { CancellationToken = cancel }, i => made[i] = Build(project, i));
        // Side by side on the wall
        var parts = new List<BracketPart>();
        double x = 0;
        foreach (var one in made)
        {
            var own = one.Parts.SelectMany(p => p.Assembled.Vertices).ToList();
            double left = own.Min(v => v.X), right = own.Max(v => v.X), dx = x - left;
            var moved = new Dictionary<TriangleMesh, TriangleMesh>();
            foreach (var part in one.Parts)
            {
                if (!moved.TryGetValue(part.Assembled, out var placed)) moved[part.Assembled] = placed = Moved(part.Assembled, dx, 0, 0);
                parts.Add(part with { Assembled = placed });
            }
            x += right - left + Between;
        }
        var hardware = made.SelectMany(m => m.Hardware).Where(h => h.Count > 0).GroupBy(h => h.One).Select(g => $"{g.Sum(h => h.Count)} {(g.Sum(h => h.Count) == 1 ? g.Key : g.First().Many)}").ToList();
        return new(project, parts, made.Select(m => m.Summary).ToList()) { Hardware = hardware };
    }

    static (List<BracketPart>, BracketSummary, List<(string, string, int)>) Build(BracketProject project, int index)
    {
        var raw = project.Brackets[index];
        var layout = new BracketLayout(raw);
        var b = layout.Bracket;
        var mesher = new HolderMesher(layout);
        var parts = new List<BracketPart>();
        var notes = new List<string>();
        var hardware = new List<(string One, string Many, int Count)>();

        void Add(PartKind kind, string name, TriangleMesh mesh, TriangleMesh printed)
        {
            printed = OnPrintBed(printed);
            for (int copy = 0; copy < b.Copies; copy++) parts.Add(new(kind, name.Length == 0 ? b.Name : $"{b.Name} {name}", index, copy, mesh, printed, SizeOf(printed)));
        }
        void Buy(string one, string many, int count) => hardware.Add((one, many, count * b.Copies));
        void BuyScrews(double size, int count, string use = "") => Buy($"{(b.Head == ScrewHead.Countersunk ? "countersunk " : "")}screw of {size:0.#} mm{use}", $"{(b.Head == ScrewHead.Countersunk ? "countersunk " : "")}screws of {size:0.#} mm{use}", count);
        void Lack(int found, int wanted, string what) { if (found < wanted) notes.Add($"There is only room for {found} of {wanted} {what}. A larger size makes room for more."); }

        var body = mesher.Body();
        Add(PartKind.Body, "", body, Turned(body, layout.Way));
        if (mesher.Cap() is { } cap)
        {
            Add(PartKind.Cap, "cap", cap, Turned(cap, layout.Way));
            Buy($"{(b.HasInserts ? "machine " : "")}screw M{b.Bolt:0.#} × {mesher.BoltLength:0} mm", $"{(b.HasInserts ? "machine " : "")}screws M{b.Bolt:0.#} × {mesher.BoltLength:0} mm", mesher.Bolts);
            if (b.HasInserts) Buy($"threaded insert M{b.Bolt:0.#}", $"threaded inserts M{b.Bolt:0.#}", mesher.Bolts);
            notes.Add($"Close the clamp with {mesher.Bolts} screws M{b.Bolt:0.#}{(b.HasInserts ? " in threaded inserts" : ", which cut their thread into the plastic")}. Up to {mesher.BoltLength:0} mm long, they stay clear of the plate.");
        }

        // ---- What holds it
        if (layout.Obstacle is { } obstacle) notes.Add($"{(b.Fixing == Fixing.Wall ? b.Hooks.Kind == HookKind.None ? "There is no flat back for glue." : b.Hooks.Missing : $"There is no {NameOf(b.Fixing)}.")} {obstacle}{(b.HasPlate ? " It has screw holes instead." : "")}");
        if (b.HasPlate)
        {
            if (layout.Fixing is Fixing.Screws or Fixing.SlotRail)
            {
                Lack(layout.Holes.Count, layout.Fixing == Fixing.SlotRail && b.IsProfileLevel && !layout.HasLeg ? layout.Holes.Count : b.Screws, "screws in the plate");
                BuyScrews(b.Screw, layout.Holes.Count);
                if (layout.Fixing == Fixing.SlotRail)
                {
                    Buy("nut for the slot", "nuts for the slot", layout.Holes.Count);
                    if (b.Screw > Parts.Of(b.Profile)) notes.Add($"Screws of {b.Screw:0.#} mm do not go into a slot of {Parts.Of(b.Profile):0} mm.");
                    else notes.Add("The ridge at the back goes into the slot of the profile and keeps it straight.");
                }
                if (layout.Fixing == Fixing.Screws && b.ScrewsAt != ScrewPlace.Auto && BracketLayout.ScrewObstacle(b, layout.Way, b.ScrewsAt) is { } moved) notes.Add($"The screws are in another place. {moved}");
            }
            if (layout.Fixing == Fixing.Ties)
            {
                Lack(layout.Holes.Count, b.Screws, "cable ties");
                Buy($"cable tie or hose clamp of up to {b.TieWidth:0.#} mm for the pole", $"cable ties or hose clamps of up to {b.TieWidth:0.#} mm for the pole", layout.Holes.Count);
            }
            if (layout.Fixing == Fixing.DinRail) notes.Add("Hang the upper hook over a DIN rail of 35 mm and press the lower end on until it clicks. Pull the leaf below down to take it off. PETG lasts longer than PLA here.");
            if (layout.Fixing == Fixing.EdgeClamp)
            {
                var knob = EdgeJaws.Knob(b);
                var at = EdgeJaws.KnobAt(layout);
                Add(PartKind.Knob, "clamp knob", Moved(knob, at.X, at.Y, at.Z), knob);
                double length = Math.Ceiling((Parts.Nut(b.ClampBolt).Height + 5 + 8 + 6) / 5) * 5;
                Buy($"hexagon bolt M{b.ClampBolt:0.#} × {length:0} mm", $"hexagon bolts M{b.ClampBolt:0.#} × {length:0} mm", 1);
                Buy($"nut M{b.ClampBolt:0.#}", $"nuts M{b.ClampBolt:0.#}", 1);
                notes.Add($"Press the nut into the lower jaw from above, put the bolt through the knob and turn it in from below. It clamps an edge of {Math.Max(0, b.Edge - 4):0} to {b.Edge + 4:0} mm.");
            }
            if (layout.Wall is { } wall)
            {
                foreach (double u in wall.Places) if (wall.Shape.Loose(wall.Place, u) is { } hook) Add(PartKind.Hook, "hook", hook, wall.Shape.Loose(null, 0)!);
                bool isFlush = layout.Way == Way.OnSide && layout.Hooks.Kind == HookKind.Fixed;
                notes.Add(isFlush ? $"The hook is as wide as the plate, so it is printed lying on its side without supports. It goes over an edge of up to {layout.Hooks.Gap:0.##} mm." : wall.Shape.Guide(wall.Places.Length));
                if (!isFlush && wall.Shape.Lack(wall.Places.Length) is { } lack) notes.Add(lack);
                if (layout.Hooks is { Kind: HookKind.Pegboard, Pegs: PegStyle.Bolts } && wall.Shape.Pegs is { } pegs)
                {
                    Buy($"countersunk bolt M{pegs.BoltSize:0.#} for the pegboard", $"countersunk bolts M{pegs.BoltSize:0.#} for the pegboard", wall.Places.Length * pegs.Rows);
                    Buy($"nut M{pegs.BoltSize:0.#} with a washer", $"nuts M{pegs.BoltSize:0.#} with washers", wall.Places.Length * pegs.Rows);
                }
                if (layout.Hooks.Kind == HookKind.Magnets) Buy($"magnet of {layout.Hooks.MagnetDiameter:0.#} × {layout.Hooks.MagnetThickness:0.#} mm", $"magnets of {layout.Hooks.MagnetDiameter:0.#} × {layout.Hooks.MagnetThickness:0.#} mm", wall.Places.Length);
                if (layout.Hooks.Kind == HookKind.Keyholes) Buy($"screw of {layout.Hooks.Screw:0.#} mm for the wall", $"screws of {layout.Hooks.Screw:0.#} mm for the wall", wall.Places.Length);
                if (layout.Hooks.IsPlate) Buy($"countersunk screw of {layout.Hooks.Screw:0.#} mm", $"countersunk screws of {layout.Hooks.Screw:0.#} mm", layout.Hooks.Kind == HookKind.PlateSides ? 2 * wall.Shape.ScrewsPerSide : wall.Shape.Screws);
            }
            if (layout.Fixing == Fixing.Wall && layout.Hooks.Kind == HookKind.None) notes.Add($"Its back is flat, for glue or strong adhesive tape. {layout.Width * layout.Height / 100:0} cm² stick to the wall.");
        }

        // ---- What it holds
        switch (b.Kind)
        {
            case HolderKind.Angle:
                if (BracketLayout.RibObstacle(raw, raw.Rib) is { } rib) notes.Add($"The ribs are in another place. {rib}");
                if (b.Leg == LegUse.Screws) { Lack(mesher.LegHoles.Count, b.LegScrews, "screws in the second leg"); BuyScrews(b.Screw, mesher.LegHoles.Count); }
                if (b.Leg == LegUse.Motor) Buy($"machine screw M{Parts.Of(b.Motor).Screw:0} for the motor", $"machine screws M{Parts.Of(b.Motor).Screw:0} for the motors", 4);
                if (b.Leg == LegUse.Bearing) { var (name, _, outside, width) = Parts.Of(b.Bearing); Buy($"ball bearing {name} of {outside:0} × {width:0} mm", $"ball bearings {name} of {outside:0} × {width:0} mm", 1); notes.Add("Press the bearing in from the inside of the angle. Less clearance holds it tighter."); }
                if (b.Leg == LegUse.Magnet) { Buy($"magnet of {b.MagnetDiameter:0.#} × {b.MagnetThickness:0.#} mm", $"magnets of {b.MagnetDiameter:0.#} × {b.MagnetThickness:0.#} mm", 1); notes.Add("Glue the magnet into the second leg. It catches a steel plate or the head of a screw on a door."); }
                if (HolderMesher.LegReach(layout) > b.Reach + .01) notes.Add($"The second leg is {HolderMesher.LegReach(layout):0.#} mm long instead of {b.Reach:0.#} mm, to make room for what it holds.");
                break;
            case HolderKind.Offset: Lack(mesher.OffsetHoles.Count, b.LegScrews, "screws in the front plate"); BuyScrews(b.Screw, mesher.OffsetHoles.Count); break;
            case HolderKind.Flat: BuyScrews(b.Screw, mesher.FlatHoles.Count); Lack(mesher.FlatHoles.Count, b.Screws * (b.Shape switch { FlatShape.Tee => 3, FlatShape.Cross => 4, _ => 2 }), "screws"); break;
            case HolderKind.Corner: BuyScrews(b.Screw, 3 * mesher.CornerHoles.Count); Lack(mesher.CornerHoles.Count, b.Screws, "screws in each side"); break;
            case HolderKind.Saddle: BuyScrews(b.Screw, b.IsOneSided ? 1 : 2); break;
            case HolderKind.CleatStrip: BuyScrews(b.Screw, mesher.CleatHoles.Count); Lack(mesher.CleatHoles.Count, b.Screws, "screws"); notes.Add($"Screw it on level, with the high edge away from the wall. It goes with every mounting \"French cleat\" of {Math.Max(b.Gap, 0):0.#} mm."); break;
            case HolderKind.Channel:
                if (b.LegScrews > 0) { Buy($"screw of {b.Screw:0.#} mm for the sides", $"screws of {b.Screw:0.#} mm for the sides", 2 * mesher.SideScrews); Lack(mesher.SideScrews, b.LegScrews, "screws at each side"); }
                break;
            case HolderKind.Clip: notes.Add($"The mouth is {b.Diameter * Math.Sin(HolderMesher.MouthOf(b)):0.#} mm wide, so what has a diameter of {b.Diameter:0.#} mm snaps in. PETG bends further than PLA."); break;
            case HolderKind.TieBase: Buy($"cable tie of up to {b.TieWidth:0.#} mm", $"cable ties of up to {b.TieWidth:0.#} mm", b.Count); break;
            case HolderKind.Board: Buy($"screw M{b.Bolt:0.#} for the board", $"screws M{b.Bolt:0.#} for the board", 4); if (b.HasInserts) Buy($"threaded insert M{b.Bolt:0.#}", $"threaded inserts M{b.Bolt:0.#}", 4); break;
            case HolderKind.MagnetBar: Buy($"magnet of {b.MagnetDiameter:0.#} × {b.MagnetThickness:0.#} mm", $"magnets of {b.MagnetDiameter:0.#} × {b.MagnetThickness:0.#} mm", b.Count); notes.Add("Glue the magnets into the pockets at the front."); break;
            case HolderKind.ShelfPin: notes.Add($"Push the pin into a hole of {b.Diameter:0.#} mm with its flat side up."); break;
            case HolderKind.Hook when layout.Way == Way.Standing: notes.Add("With this mounting it is printed standing. A slope below the hook replaces supports."); break;
        }
        if (b.HasPlate && layout.Width > b.Width + .05) notes.Add($"The plate is {layout.Width:0.#} mm wide instead of {b.Width:0.#} mm, to make room for all of it.");
        if (b.HasPlate && layout.Height > b.Height + .05) notes.Add($"The plate is {layout.Height:0.#} mm high instead of {b.Height:0.#} mm, to make room for all of it.");
        foreach (var part in parts.Where(p => !Fits(p.Size, project.Printer)).DistinctBy(p => p.Name)) notes.Add($"Too large for the printer: {part.Name}, {part.Size.X:0} × {part.Size.Y:0} × {part.Size.Z:0} mm.");

        var all = body.Vertices;
        V3 whole = new(all.Max(v => v.X) - all.Min(v => v.X), all.Max(v => v.Y) - all.Min(v => v.Y), all.Max(v => v.Z) - all.Min(v => v.Z));
        return (parts, new(b.Name, b.HasPlate ? new(layout.Width, layout.Height, layout.Plate) : default, whole, layout.Way, parts.Sum(p => Volume(p.Printed)), notes), hardware);
    }

    static string NameOf(Fixing fixing) => fixing switch { Fixing.DinRail => "clip for a DIN rail", Fixing.SlotRail => "ridge for a slot", Fixing.EdgeClamp => "edge clamp", Fixing.Ties => "slot for ties", _ => "screw hole" };

    /// <summary>Turns a mesh from its place in use to that on the printer.</summary>
    public static TriangleMesh Turned(TriangleMesh mesh, Way way) => way switch
    {
        Way.OnBack => Transformed(mesh, v => new(v.X, v.Z, -v.Y)), Way.OnSide => Transformed(mesh, v => new(v.Y, v.Z, v.X)), Way.UpsideDown => Transformed(mesh, v => new(v.X, -v.Y, -v.Z)), _ => mesh
    };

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
