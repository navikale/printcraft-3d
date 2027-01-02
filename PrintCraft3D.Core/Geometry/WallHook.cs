using System.Text.Json.Serialization;

namespace PrintCraft3D.Geometry;

/// <summary>How something is mounted at its back: with hooks over an edge, or on a wall. The plates for screws go on above the back, or to both sides of it.
/// Pegs go into the holes of a pegboard, and a cleat over a strip with a slanted edge. Both are loose hooks of another shape.</summary>
public enum HookKind { None, Loose, Fixed, Keyholes, Magnets, PlateAbove, PlateSides, Pegboard, Cleat }

/// <summary>What is at the back to hang a bin over an edge, such as that of a panel, a shelf or a larger box, or on a wall.</summary>
public sealed record HookDesign
{
    public HookKind Kind { get; init; }
    public int Count { get; init; } = 2;
    public double Width { get; init; } = 14;
    /// <summary>The free space in the hook: as much as the edge it goes over is thick. For pegs, the thickness of the board, and for a cleat, that of its strip.</summary>
    public double Gap { get; init; } = 20;
    /// <summary>How far the hook reaches down behind the edge.</summary>
    public double Drop { get; init; } = 25;
    public double Thickness { get; init; } = 4;
    /// <summary>Distance between the middles of the outer hooks. 0 for as far apart as they can be.</summary>
    public double Spread { get; init; }
    /// <summary>Of the screws in the wall, for keyholes and plates.</summary>
    public double Screw { get; init; } = 4;
    public double MagnetDiameter { get; init; } = 10;
    public double MagnetThickness { get; init; } = 3;

    // ---- For pegboards

    public PegBoard Board { get; init; }
    public PegStyle Pegs { get; init; }
    /// <summary>Rows of holes that each part with pegs goes into.</summary>
    public int Rows { get; init; } = 2;
    /// <summary>Degrees by which it leans forward, away from the board.</summary>
    public double Tilt { get; init; }
    /// <summary>The holes of a board that is not in the list.</summary>
    public double HoleWidth { get; init; } = 6;
    public double HoleHeight { get; init; } = 6;
    public double PitchAcross { get; init; } = 25;
    public double PitchUp { get; init; } = 25;
    public bool IsHoleRound { get; init; } = true;

    /// <summary>What is in the way of these measures themselves, wherever they are used. Null for nothing.</summary>
    [JsonIgnore] public string? Obstacle => Kind == HookKind.Pegboard ? new PegHanger(this, 0, 0).Obstacle : null;

    [JsonIgnore] public bool IsHook => IsLoose || Kind == HookKind.Fixed;
    /// <summary>Its hooks are parts of their own that slide into holders.</summary>
    [JsonIgnore] public bool IsLoose => Kind is HookKind.Loose or HookKind.Pegboard or HookKind.Cleat;
    /// <summary>There is a wall or a board behind it, also above its upper edge.</summary>
    [JsonIgnore] public bool IsAgainstWall => Kind is not (HookKind.None or HookKind.Loose or HookKind.Fixed);
    [JsonIgnore] public bool IsPlate => Kind is HookKind.PlateAbove or HookKind.PlateSides;
    /// <summary>What it is, for messages.</summary>
    [JsonIgnore] public string Name => Kind switch { HookKind.Keyholes => "keyholes", HookKind.Magnets => "magnets", HookKind.PlateAbove or HookKind.PlateSides => "a screw plate", HookKind.Pegboard => "pegs", HookKind.Cleat => "a cleat", _ => "hooks" };
    [JsonIgnore] public string Missing => IsPlate ? "There is no plate for screws." : Kind == HookKind.Cleat ? "There is no cleat." : $"There are no {Name}.";

    public static HookDesign Limited(HookDesign? d)
    {
        d ??= new();
        static double Clamp(double v, double low, double high, double usual) => double.IsFinite(v) ? Math.Clamp(v, low, high) : usual;
        return d with
        {
            Kind = Enum.IsDefined(d.Kind) ? d.Kind : default, Count = Math.Clamp(d.Count, 1, 4), Width = Clamp(d.Width, 10, 80, 14), Gap = Clamp(d.Gap, 1, 100, 20),
            Drop = Clamp(d.Drop, 5, 150, 25), Thickness = Clamp(d.Thickness, 2, 12, 4), Spread = !(d.Spread >= 1) ? 0 : Clamp(d.Spread, 1, 500, 0),
            Screw = Clamp(d.Screw, 2.5, 6, 4), MagnetDiameter = Clamp(d.MagnetDiameter, 3, 30, 10), MagnetThickness = Clamp(d.MagnetThickness, 1, 10, 3),
            Board = Enum.IsDefined(d.Board) ? d.Board : default, Pegs = Enum.IsDefined(d.Pegs) ? d.Pegs : default, Rows = Math.Clamp(d.Rows, 1, 4), Tilt = Clamp(d.Tilt, 0, 45, 0),
            HoleWidth = Clamp(d.HoleWidth, 4, 30, 6), HoleHeight = Clamp(d.HoleHeight, 4, 30, 6), PitchAcross = Clamp(d.PitchAcross, 10, 200, 25), PitchUp = Clamp(d.PitchUp, 10, 200, 25)
        };
    }
}

/// <summary>What is around a mounting at a back. Heights count from the top of the mounting.</summary>
/// <param name="Length">Length of the flat part of the back.</param>
/// <param name="Side">Distance from the middle to where anything ends at the left or the right.</param>
/// <param name="Up">How much further up the rim ends.</param>
/// <param name="Out">How far a rim or a lid stands out from the back.</param>
/// <param name="Down">How far down the back can carry something.</param>
public readonly record struct BackRoom(double Length, double Side, double Up, double Out, double Down)
{
    /// <summary>How far away the wall has to be at least, for a lid that opens in front of it.</summary>
    public double Clear { get; init; }
    /// <summary>What a lid that stands upright has as room before the wall, so that it leans back a little and stays open.</summary>
    public const double ToLean = 3;
}

/// <summary>
/// A hook and what holds it on a wall. As for hinges, places are given as distance out from the outside of the wall, height, and way along
/// the wall. Height 0 is the top of the hook. A loose hook has a tongue that slides into a holder from below, so the weight of the bin keeps it there.
/// It is printed lying on its side, which is strong and needs no supports.
/// </summary>
/// <param name="Wall">Thickness of the wall.</param>
public sealed record WallHook(HookDesign Design, double Wall)
{
    const double Deep = 3.2, Slope = .9, Play = .25, Side = 1.6, Cap = 2.4, Tongue = 16, Apart = .3;

    /// <summary>How far a curved wall falls back from the plane of its middle, at a distance along it. Null for a flat wall.</summary>
    public Func<double, double>? Recede { get; init; }
    /// <summary>For parts that are printed lying on their side, on which pegs or a cleat are in one piece with the wall. Then it is as wide as the design says.</summary>
    public bool IsInOne { get; init; }
    /// <summary>The section of a loose part that only one tool has, in place of a hook. It begins at <see cref="LooseFrom"/>, and its height 0 is the top of the holder.</summary>
    public IReadOnlyList<Outline>? Sections { get; init; }
    /// <summary>Distance out from the wall at which loose parts begin.</summary>
    public const double LooseFrom = Deep + Apart;
    bool IsLoose => Design.IsLoose && !IsInOne;
    double Into => Wall / 2;
    double Body => (IsBolted ? Math.Max(Design.Width, HeadOf(Pegs.BoltSize) + 4) : Design.Width) / 2;
    bool IsBolted => Design is { Kind: HookKind.Pegboard, Pegs: PegStyle.Bolts };
    /// <summary>Only mountings on a wall need it.</summary>
    public BackRoom Room { get; init; }
    /// <summary>Half the room that a hook needs along the wall.</summary>
    public double Half => Design.Kind switch
    {
        HookKind.Keyholes => KeyholeShape.Head(Design.Screw) + Rim,
        HookKind.Magnets => MagnetRadius + Rim,
        HookKind.PlateAbove or HookKind.PlateSides => Room.Length / 2,
        _ => Body + (IsLoose ? Play + Side : 0)
    };
    /// <summary>The same for all of it, also beside the wall.</summary>
    public double HalfOut => Design.Kind == HookKind.PlateSides ? Ears.End : Half;
    /// <summary>How far what is on the wall stands out, without the hook itself.</summary>
    public double Holder => IsLoose ? Deep : 0;
    /// <summary>Thickness of a loose part at its upper end. A rim or a lid that stands out has room before the wall.</summary>
    double Neck => Design.Kind is HookKind.Pegboard or HookKind.Cleat ? Math.Max(IsBolted ? Math.Max(Design.Thickness, SinkOf(Pegs.BoltSize) + .8) : Design.Thickness, Math.Max(Room.Out + .4, Room.Clear) - Deep - Apart) : Design.Thickness;
    /// <summary>How far the whole hook stands out.</summary>
    public double Reach => !Design.IsHook ? Depth : Design.Kind == HookKind.Pegboard ? PegReach : (IsLoose ? Deep + Apart + Neck : 0) + Design.Gap + (Design.Kind == HookKind.Cleat ? 0 : Design.Thickness);
    /// <summary>Distance of the wall or board at the height of the hook. Only for what is mounted against one.</summary>
    public double Face => !Design.IsHook ? Depth : (IsLoose ? Deep + Apart + Neck : 0) + (Design.Kind == HookKind.Cleat ? Design.Gap : 0);
    /// <summary>How far down it needs the wall.</summary>
    public double Below => !Design.IsHook ? High + Depth + Into + Most : IsLoose ? Cap + Tongue + Deep + Into + Most : Design.Thickness;
    double Most => Recede is null ? 0 : Math.Max(Recede(Half), Recede(-Half));

    /// <summary>The middles of the hooks along a wall. None if it is too short.</summary>
    /// <param name="blocked">What else is on the wall, as places from and to.</param>
    public double[] Places(double length, IEnumerable<(double From, double To)>? blocked = null)
    {
        if (Design.IsPlate) return Recede is null && length >= 14 && (Design.Kind == HookKind.PlateSides || Screws > 0) ? new[] { 0.0 } : Array.Empty<double>();
        double most = length / 2 - Half;
        if (most < 0) return Array.Empty<double>();
        double outer = Design.Spread > 0 ? Math.Min(Design.Spread / 2, most) : most;
        int count = Design.Count;
        while (count > 1 && 2 * outer / (count - 1) < 2 * Half + 1) count--;
        if (Design.Kind == HookKind.Pegboard)
        {
            // Only at distances that the holes of the board have.
            double pitch = Pegs.Holes.Across;
            while (count > 1 && 2 * outer / (count - 1) < Math.Ceiling((2 * Half + 1) / pitch) * pitch - 1e-9) count--;
            if (count > 1) outer = Math.Floor(2 * outer / (count - 1) / pitch + 1e-9) * pitch * (count - 1) / 2;
        }
        // On a curved wall, the outer hooks would stand askew to it.
        if (Recede is not null) count = 1;
        var all = count == 1 ? new[] { 0.0 } : Enumerable.Range(0, count).Select(k => outer * (2.0 * k / (count - 1) - 1)).ToArray();
        var taken = blocked?.ToList();
        return taken is null ? all : all.Where(u => taken.All(b => u + Half <= b.From || u - Half >= b.To)).ToArray();
    }

    /// <summary>Adds the holder of a loose hook, or the whole fixed one.</summary>
    public void AddToWall(TriangleMesh mesh, Func<double, double, double, V3> place, double u)
    {
        if (!Design.IsHook)
        {
            if (Design.IsPlate) AddPlate(mesh, place); else AddPad(mesh, place, u);
            foreach (var (middle, half, from, to) in Rests(u))
                CurvedWall.Prism(mesh, new() { (-Into, from + Most), (Depth, from + Most + Depth + Into), (Depth, to), (-Into, to) }, CurvedWall.Rooted(place, Recede, low: from + Most), middle - half, middle + half, Recede is not null);
            return;
        }
        if (IsInOne && Design.IsLoose)
        {
            if (Design.Kind == HookKind.Cleat) Solids.Prism(mesh, new() { (-Into, 0), (-Into, -CleatLip), (0, -CleatLip), (Design.Gap - 1, -CleatLip - Design.Gap + 1), (Design.Gap, -CleatLip - Design.Gap + 1), (Design.Gap, 0) }, null, place, u - Body, u + Body);
            if (Design.Kind == HookKind.Pegboard)
            {
                if (Design.Tilt > 0) Solids.Prism(mesh, Wedge(-Into), null, place, u - Body, u + Body);
                Pegs.AddTo(mesh, OnBoard(place), u - Body);
            }
            return;
        }
        if (!IsLoose)
        {
            CurvedWall.Prism(mesh, Outlines.Clean(Bow(-Into, 0, 0)), CurvedWall.Rooted(place, Recede), u - Body, u + Body, Recede is not null);
            return;
        }
        CurvedWall.Prism(mesh, new() { (-Into, -Cap), (Deep, -Cap), (Deep, 0), (-Into, 0) }, CurvedWall.Rooted(place, Recede), u - Half, u + Half, Recede is not null);
        double least = -Into - Most, start = -Cap - Tongue - Deep + least;
        foreach (int side in new[] { -1, 1 })
        {
            double Back(double along) => -Into - (Recede?.Invoke(along) ?? 0);
            double Slot(double d) => Body - Slope * d + Play;
            // Up to the reach at its height, each ring is a slice of the whole cheek. So it begins with a slope of 45°.
            List<V3> Ring(double reach, double z)
            {
                double inner = Slot(0), near = Back(u + side * inner), far = Back(u + side * Half), tip = Math.Max(reach, near), end = Math.Max(reach, far);
                var ring = new List<V3> { place(near, z, u + side * inner), place(far, z, u + side * Half), place(end, z, u + side * Half), place(tip, z, u + side * (tip > 0 ? Slot(tip) : inner)), place(Math.Min(tip, 0), z, u + side * inner) };
                if (side < 0) ring.Reverse();
                return ring;
            }
            Solids.Loft(mesh, new[] { Ring(least, start), Ring(0, start - least), Ring(Deep, start - least + Deep), Ring(Deep, -Cap + .3) });
        }
    }

    /// <summary>The loose hook, in its place or lying on its side as it is printed. Null for a fixed one.</summary>
    public TriangleMesh? Loose(Func<double, double, double, V3>? place, double u)
    {
        if (!IsLoose) return null;
        place ??= (d, z, along) => new(d, z, along);
        var mesh = new TriangleMesh();
        double low = -Cap - Tongue, from = Deep + Apart;
        if (Sections is not null) foreach (var section in Sections) Solids.Prism(mesh, section, null, place, u - Body, u + Body);
        else if (Design.Kind == HookKind.Pegboard)
        {
            if (IsBolted) AddBolted(mesh, place, u);
            else
            {
                Solids.Prism(mesh, Wedge(from), null, place, u - Body, u + Body);
                // The pegs are at the side that is on the printer.
                Pegs.AddTo(mesh, OnBoard(place), u - Body);
            }
        }
        else Solids.Prism(mesh, Outlines.Clean(Design.Kind == HookKind.Cleat ? Cleat(from, -low) : Bow(from, Design.Thickness, -low)), null, place, u - Body, u + Body);
        double HalfAt(double d) => Body - Slope * d;
        // Two pieces, one in the other: the tongue, and the body it stands on.
        Solids.Prism(mesh, new() { (u - HalfAt(Apart), Apart), (u + HalfAt(Apart), Apart), (u + HalfAt(from + .3), from + .3), (u - HalfAt(from + .3), from + .3) }, null, (along, d, z) => place(d, z, along), low, -Cap - .2);
        return mesh;
    }

    /// <summary>The section of a hook.</summary>
    /// <param name="from">Where it begins.</param>
    /// <param name="neck">Thickness of its upright part at the wall. 0 for none.</param>
    Outline Bow(double from, double neck, double down)
    {
        double thick = Design.Thickness, inside = Math.Max(from, 0) + neck + Design.Gap, outside = inside + thick, end = -thick - Design.Drop, soft = thick * .4;
        var result = new Outline { (from, 0) };
        if (neck > 0) result.AddRange(new[] { (from, -down), (from + neck, -down), (from + neck, -thick) });
        else result.Add((from, -thick));
        // The end leads the edge in.
        result.AddRange(new[] { (inside, -thick), (inside, end + soft), (inside + soft, end), (outside, end), (outside, -soft), (outside - soft, 0) });
        return result;
    }

    // ---- On a pegboard, or on a cleat

    const double CleatLip = 6;
    PegHanger? pegs;
    /// <summary>The pegs for a pegboard, and where they are.</summary>
    public PegHanger Pegs => pegs ??= new(Design, Room.Down, Cap + Tongue + HeadOf(new PegHanger(Design, 0, 0).BoltSize) / 2 + 2);

    double Lean => IsBolted ? 0 : Design.Tilt * Math.PI / 180;
    /// <summary>The front of the board at the lower end of the plate. The lower edge of what leans has room before the board.</summary>
    (double D, double Z) Foot => ((IsLoose ? Deep + Apart + Neck : 0) + Math.Max(0, Room.Down - Pegs.Length) * Math.Tan(Lean), -Pegs.Length);
    /// <summary>Brings a place at the board to the wall.</summary>
    (double D, double Z) FromBoard(double x, double y) => (Foot.D + x * Math.Cos(Lean) + (y + Pegs.Length) * Math.Sin(Lean), Foot.Z - x * Math.Sin(Lean) + (y + Pegs.Length) * Math.Cos(Lean));
    Func<double, double, double, V3> OnBoard(Func<double, double, double, V3> place) => (x, y, along) => { var (d, z) = FromBoard(x, y); return place(d, z, along); };
    double PegReach => IsBolted ? Foot.D + Design.Gap + 8 : Math.Max(FromBoard(0, 0).D, Pegs.Sections(0).SelectMany(s => s).Max(q => FromBoard(q.X, q.Y).D));

    /// <summary>What is between the wall and the board.</summary>
    Outline Wedge(double from)
    {
        var top = FromBoard(0, 0);
        var result = new Outline { (from, 0), (from, -Pegs.Length), Foot, top };
        // Without a slope, the upper end is flat.
        return Outlines.Clean(result);
    }

    /// <summary>A plate that bolts hold on the board, with the heads sunk in on the side of the bin, which is slid on afterwards.</summary>
    void AddBolted(TriangleMesh mesh, Func<double, double, double, V3> place, double u)
    {
        double from = Deep + Apart, size = Pegs.BoltSize;
        var plate = new TriangleMesh();
        Outline Circle(double y, double r) => Outlines.Ellipse(new(u - r, y - r, 2 * r, 2 * r), 48);
        Solids.Bevelled(plate, Outlines.Rectangle(new(u - Body, -Pegs.Length, 2 * Body, Pegs.Length)), Array.Empty<Outline>(), Pegs.Heights.Select(y => (Circle(y, HoleOf(size) / 2), Circle(y, HeadOf(size) / 2))), -Foot.D, -from, SinkOf(size));
        for (int i = 0; i < plate.Vertices.Count; i++) plate.Vertices[i] = place(-plate.Vertices[i].Z, plate.Vertices[i].Y, plate.Vertices[i].X);
        mesh.Append(plate);
    }

    /// <summary>The section of a cleat. Its lower edge falls away from the back at 45°, so it pulls itself to the wall.</summary>
    Outline Cleat(double from, double down)
    {
        double near = from + Neck, far = near + Design.Gap;
        return new() { (from, 0), (from, -down), (near, -down), (near, -CleatLip), (far - 1, -CleatLip - Design.Gap + 1), (far, -CleatLip - Design.Gap + 1), (far, 0) };
    }

    // ---- On a wall

    const double Rim = 2, Hollow = 3.4, Front = 2, RestHeight = 4;
    /// <summary>Diameter of the head of a countersunk screw, and of the hole for a screw.</summary>
    public static double HeadOf(double screw) => screw * 2.2;
    public static double HoleOf(double screw) => screw + .5;
    /// <summary>How deep the head of a countersunk screw is.</summary>
    public static double SinkOf(double screw) => (HeadOf(screw) - HoleOf(screw)) / 2;
    double Sink => SinkOf(Design.Screw);
    double MagnetRadius => Design.MagnetDiameter / 2 + .1;
    /// <summary>Where plates begin, so that they pass behind a rim or a lid.</summary>
    public double Start => Math.Max(Room.Out > 0 ? Room.Out + .4 : 0, Room.Clear - Own);
    double Plate => Math.Max(Design.Thickness, Sink + .8);
    /// <summary>How far a mounting for a wall stands out. All of it ends in one plane.</summary>
    double Depth => Start + Own;
    double Own => Design.Kind switch { HookKind.Keyholes => Hollow + Front, HookKind.Magnets => Design.MagnetThickness + 1, _ => Plate };
    /// <summary>Height of its upright part on the wall. A slope carries it.</summary>
    double High => Design.Kind switch { HookKind.Keyholes => 2 * (Rim + KeyholeShape.Head(Design.Screw)) + KeyholeShape.Up(Design.Screw), HookKind.Magnets => 2 * (Rim + MagnetRadius), HookKind.PlateAbove => 10, _ => Ears.Low };
    /// <summary>How many screws the plate above the back has.</summary>
    public int Screws => Math.Min(Design.Count, (int)((Room.Length - 2) / (HeadOf(Design.Screw) + 4)));
    /// <summary>Screws at each side of the back.</summary>
    public int ScrewsPerSide => (Design.Count + 1) / 2;
    /// <summary>The ears beside the back: where they end, their height there, and where their lower edges meet the back. Those rise at 45°, so they print without supports.</summary>
    (double End, double Height, double Low) Ears
    {
        get
        {
            double head = HeadOf(Design.Screw), end = Room.Side + 5.5 + head, height = 6 + head + (ScrewsPerSide - 1) * (head + 6);
            return (end, height, height + end - Room.Length / 2);
        }
    }

    /// <summary>Pads further down that stand out as far, so that nothing leans towards the wall. None without enough room.</summary>
    IEnumerable<(double U, double Half, double From, double To)> Rests(double u)
    {
        double from = -Room.Down, to = from + Most + Depth + Into + RestHeight;
        if (Design.IsHook || to > -Below - 2) return Array.Empty<(double, double, double, double)>();
        if (!Design.IsPlate) return new[] { (u, Half, from, to) };
        double at = Room.Length / 2 - 7;
        return at < 7 ? new[] { (0.0, 6.0, from, to) } : new[] { (-at, 6.0, from, to), (at, 6.0, from, to) };
    }

    /// <summary>The places on the wall that a mounting takes up, as a middle, half a width and heights.</summary>
    public IEnumerable<(double U, double Half, double From, double To)> Blocks(double u) => Rests(u).Prepend((u, Half, -Below, 0.0));

    /// <summary>What everything on the wall grows from: a slope, and a layer that reaches out to a distance.</summary>
    void AddRoot(TriangleMesh mesh, Func<double, double, double, V3> place, double from, double to, double layer) => CurvedWall.Prism(mesh, new() { (-Into, -High - Depth - Into), (Depth, -High), (Depth, -High + .3), (layer, -High + .3), (layer, 0), (-Into, 0) },
        CurvedWall.Rooted(place, Recede, low: -High - Depth - Into), from, to, Recede is not null);

    void AddPad(TriangleMesh mesh, Func<double, double, double, V3> place, double u)
    {
        var edge = Outlines.Rectangle(new(u - Half, -High, 2 * Half, High));
        void Layer(Outline hole, double from, double to) => Solids.Prism(mesh, edge, new[] { hole }, (x, z, h) => place(-h, z, x), -to, -from);
        AddRoot(mesh, place, u - Half, u + Half, Start + .1);
        if (Design.Kind == HookKind.Magnets)
        {
            Layer(Outlines.Ellipse(new(u - MagnetRadius, -High / 2 - MagnetRadius, 2 * MagnetRadius, 2 * MagnetRadius), 48), Depth - Design.MagnetThickness - .2, Depth);
            // The floor of the pocket
            Solids.Prism(mesh, edge, null, (x, z, h) => place(-h, z, x), -(Depth - Design.MagnetThickness - .15), -Start);
            return;
        }
        var (opening, hollow) = KeyholeShape.Outlines(u, -High + Rim + KeyholeShape.Head(Design.Screw), Design.Screw);
        Layer(hollow, Start, Start + Hollow + .1);
        Layer(opening, Start + Hollow, Depth);
    }

    void AddPlate(TriangleMesh mesh, Func<double, double, double, V3> place)
    {
        double wide = Room.Length / 2, head = HeadOf(Design.Screw), round = 4;
        AddRoot(mesh, place, -wide, wide, Start + .1);
        var outline = new Outline();
        var holes = new List<(double X, double Z)>();
        double end = wide, top = Room.Up + head + 10;
        if (Design.Kind == HookKind.PlateSides)
        {
            (end, top) = (Ears.End, 0);
            outline.AddRange(new[] { (-wide, -High), (wide, -High), (end, -Ears.Height) });
            for (int i = 0; i < ScrewsPerSide; i++)
                foreach (int side in new[] { -1, 1 }) holes.Add((side * (end - 3 - head / 2), -3 - head / 2 - i * (head + 6)));
        }
        else
        {
            outline.AddRange(new[] { (-wide, -High), (wide, -High) });
            double outer = wide - 2.5 - head / 2;
            for (int i = 0; i < Screws; i++) holes.Add((Screws == 1 ? 0 : outer * (2.0 * i / (Screws - 1) - 1), Room.Up + 5 + head / 2));
        }
        foreach (var (x, start) in new[] { (end - round, 0.0), (round - end, Math.PI / 2) })
            outline.AddRange(Enumerable.Range(0, 9).Select(k => start + k * Math.PI / 16).Select(a => (x + round * Math.Cos(a), top - round + round * Math.Sin(a))));
        if (Design.Kind == HookKind.PlateSides) outline.Add((-end, -Ears.Height));
        static Outline Circle((double X, double Z) at, double r) => Outlines.Ellipse(new(at.X - r, at.Z - r, 2 * r, 2 * r), 48);
        // Seen from the front, where the heads of the screws are sunk in.
        var plate = new TriangleMesh();
        Solids.Bevelled(plate, Outlines.Clean(outline), Array.Empty<Outline>(), holes.Select(h => (Circle(h, HoleOf(Design.Screw) / 2), Circle(h, head / 2))), -Depth, -Start, Sink);
        for (int i = 0; i < plate.Vertices.Count; i++) plate.Vertices[i] = place(-plate.Vertices[i].Z, plate.Vertices[i].Y, plate.Vertices[i].X);
        mesh.Append(plate);
    }

    /// <summary>Tells if there is less than was wanted. Null if all is there.</summary>
    /// <param name="found">How many places there are.</param>
    public string? Lack(int found)
    {
        var (count, one) = Design.Kind switch { HookKind.PlateSides => (Design.Count, ""), HookKind.PlateAbove => (Screws, "screw"), HookKind.Keyholes => (found, "keyhole"), HookKind.Magnets => (found, "magnet"), HookKind.Pegboard => (found, "part with pegs"), HookKind.Cleat => (found, "cleat hook"), _ => (found, "hook") };
        string? lack = count < Design.Count && !IsInOne ? $"There is only room for {count} {(count == 1 ? one : one.StartsWith("part") ? "parts with pegs" : one + "s")}." : null;
        if (Design.Kind != HookKind.Pegboard || Pegs.Rows == Design.Rows) return lack;
        return $"{(lack is null ? "" : lack + " ")}There is only room for {Pegs.Rows} row{(Pegs.Rows == 1 ? "" : "s")} of holes. {Design.Rows} rows need a back that is {Math.Ceiling(Pegs.Wanted - Room.Down)} mm higher.";
    }

    /// <summary>What to do with the hooks, for guides.</summary>
    public string Guide(int count) => Design.Kind switch
    {
        HookKind.Keyholes => $"It hangs on {count} screw{(count == 1 ? "" : "s")} of {Design.Screw:0.#} mm with heads of up to {2 * KeyholeShape.Head(Design.Screw) - .7:0.#} mm. Leave the heads 2.5 mm out from the wall{(count == 1 ? "" : $", {Apartness(count)}")}.",
        HookKind.Magnets => $"Glue {count} magnet{(count == 1 ? "" : "s")} of {Design.MagnetDiameter:0.#} × {Design.MagnetThickness:0.#} mm into the pocket{(count == 1 ? "" : "s")} at the back. {(count == 1 ? "It holds" : "They hold")} on to steel.",
        HookKind.PlateAbove => $"Fasten the plate above the back with {Screws} countersunk screw{(Screws == 1 ? "" : "s")} of {Design.Screw:0.#} mm.",
        HookKind.PlateSides => $"Fasten the plates beside the back with {2 * ScrewsPerSide} countersunk screws of {Design.Screw:0.#} mm, {ScrewsPerSide} at each side.",
        _ => HookGuide(count)
    };
    /// <summary>Distance between the screws for keyholes.</summary>
    string Apartness(int count) => Places(Room.Length) is { Length: > 1 } all && all.Length == count ? $"{all[1] - all[0]:0.#} mm apart" : "at the distance of the keyholes";

    string BoardName => Design.Board switch
    {
        PegBoard.Skadis => "an IKEA SKÅDIS board with slots of 5 × 15 mm",
        PegBoard.Square => "a steel tool wall with square holes of 10 mm every 38 mm",
        _ => $"a pegboard with {(Pegs.Holes.IsRound ? $"holes of {Pegs.Holes.Width:0.##} mm" : $"holes of {Pegs.Holes.Width:0.##} × {Pegs.Holes.Height:0.##} mm")} every {Pegs.Holes.Across:0.##} mm"
    };
    /// <summary>How the pegs get into the board.</summary>
    string PegGuide => Design.Pegs switch
    {
        PegStyle.Drop => "Push the pegs through the holes and let them drop until they grip behind the board",
        PegStyle.Snap => "Push the pegs straight in until they click behind the board. PETG bends further than PLA",
        PegStyle.Bolts => "",
        _ => "Hold the lower end away from the board, put the curled pegs into the upper holes and swing it down"
    } + (Design.Pegs == PegStyle.Bolts ? "" : ".");

    string HookGuide(int count) => IsInOne && Design.Kind == HookKind.Cleat ? $"The cleat is in one piece with the plate, which is printed lying on its side without supports. It hangs on a French cleat of {Design.Gap:0.##} mm with an edge of 45°."
        : IsInOne && Design.Kind == HookKind.Pegboard ? $"The pegs are in one piece with the plate, which is printed lying on its side without supports. It goes with {BoardName} that is {Design.Gap:0.##} mm thick. {PegGuide}"
        : Design.Kind == HookKind.Pegboard && IsBolted ? $"Print {(count == 1 ? "the holder" : $"the {count} holders")} for the board lying on the side. Fasten {(count == 1 ? "it" : "them")} on {BoardName} with {count * Pegs.Rows} countersunk bolt{(count * Pegs.Rows == 1 ? "" : "s")} M{Pegs.BoltSize:0.#} from the front, and nuts with washers behind. They are {Math.Ceiling((Foot.D - Deep - Apart + Design.Gap + 6) / 5) * 5:0} mm long. Then slide the bracket or bin down onto {(count == 1 ? "it" : "them")}."
        : Design.Kind == HookKind.Pegboard ? $"Print {(count == 1 ? "the part with the pegs" : $"the {count} parts with the pegs")} lying on the side. {(count == 1 ? "It goes" : "They go")} with {BoardName} that is {Design.Gap:0.##} mm thick. {PegGuide} Then slide the bracket or bin down onto {(count == 1 ? "it" : "them")}."
        : Design.Kind == HookKind.Cleat ? $"Print {(count == 1 ? "the cleat hook" : $"the {count} cleat hooks")} lying on the side, and push {(count == 1 ? "it" : "each")} into its holder at the back from below. It hangs on a French cleat of {Design.Gap:0.##} mm with an edge of 45°, sawn from wood or printed with the tool Brackets and Holders."
        : IsLoose ? $"Print {(count == 1 ? "the hook" : $"the {count} hooks")} lying on the side, and push {(count == 1 ? "it" : "each")} into its holder at the back from below. It goes over an edge of up to {Design.Gap:0.##} mm."
        : $"The hook{(count == 1 ? " stands" : "s stand")} out from the back, so print the part with supports, or choose loose hooks. They go over an edge of up to {Design.Gap:0.##} mm.";
}
