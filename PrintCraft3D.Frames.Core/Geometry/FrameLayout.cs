using PrintCraft3D.Geometry;

namespace PrintCraft3D.Frames.Geometry;

/// <summary>A pocket in the back of the frame, seen in its place from the front.</summary>
public sealed record PlacedPocket(Outline Edge, double From, double To);
/// <summary>A place on the way around the frame that takes up some of it on both sides.</summary>
public sealed record PlacedSpan(double Way, double Half);

/// <summary>
/// Decides where everything on a frame goes. Z runs from the back of the frame to its front. The back layer, up to <see cref="BackTop"/>, stands
/// around what is in the frame and has pockets; the front is swept around it with the profile. What finds no place is left out, and <see cref="Notes"/> says why.
/// </summary>
public sealed class FrameLayout
{
    public const double Seam = .05, KeyLength = 8, SideKeyWide = 4, Ledge = 14, LedgeHeight = 5, ScrewInset = 4.2, ButtonHalf = 4.5;
    const double Around = 1.2, Letters = .8;

    readonly List<string> notes = new();
    readonly List<PlacedSpan> taken = new();
    readonly List<Outline> obstacles = new();

    /// <param name="sideKeys">Height of the keys to the neighbors above the lower edge. Null without any.</param>
    public FrameLayout(FrameDesign design, Printer? printer = null, double? sideKeys = null)
    {
        F = design;
        double grow = GrowthOf(design);
        var shape = Polygons.RemoveDuplicateVertices(Outlines.Offset(FrameShapes.Content(design), -grow, check: false));
        Edge = FrameOutline.StartingBelow(FrameShapes.RoundCorners(shape, design.CornerRadius));
        Rebate = RebateOf(design);
        BackTop = design.IsTrim ? Math.Max(.6, design.Depth - Fall - 1.2) : Rebate;
        BandInset = design.Content == FrameContent.Canvas ? grow + Math.Min(Ledge, Math.Min(design.Width, design.Height) / 4) : design.IsTrim ? design.Face : design.Face - design.Lip - design.Clearance;
        KeyDepth = Math.Min(4, BackTop - .8);
        KeyWide = Math.Min(4.5, BandInset / 2 - 1.4);

        if (design.Mount == MountKind.Stand) StandHalf = Math.Min(Math.Min(100, Bounds.Width * .23), Enumerable.Range(1, 100).TakeWhile(x => Rise(x) < 25).DefaultIfEmpty(5).Max());
        PlaceLabel();
        PlaceNail();
        if (sideKeys is { } height) PlaceSideKeys(height);
        PlaceSeams(printer ?? new());
        PlaceCable();
        PlaceKeyholes();
        PlaceMagnets();
        PlaceHold();
        if (design.Content == FrameContent.Canvas) PlaceLedgeScrews();

        Edge = Edge.With(Seams.SelectMany(s => new[] { s - Seam, s + Seam }).Concat(Gaps.SelectMany(g => new[] { g.Way - g.Half, g.Way + g.Half })).Concat(SideKeys.SelectMany(s => new[] { s - SideKeyWide / 2, s + SideKeyWide / 2 })));
    }

    public FrameDesign F { get; }
    public FrameOutline Edge { get; private set; }
    public Rect2 Bounds => Edge.Bounds;
    public IReadOnlyList<string> Notes => notes;
    /// <summary>Depth of the space for the content, from the back to the lip.</summary>
    public double Rebate { get; }
    /// <summary>Height of the layer with the pockets.</summary>
    public double BackTop { get; }
    /// <summary>Width of that layer.</summary>
    public double BandInset { get; }
    public double KeyDepth { get; }
    /// <summary>Half the width of the ends of a key between two pieces.</summary>
    public double KeyWide { get; }
    public bool HasKeys => KeyDepth >= 1.4 && KeyWide >= 1.8;
    double Fall => F.Profile == FaceProfile.Flat ? 0 : F.ProfileDepth;

    public List<PlacedPocket> Pockets { get; } = new();
    /// <summary>Where the frame is divided into pieces.</summary>
    public List<double> Seams { get; private set; } = new();
    public List<PlacedSpan> Gaps { get; } = new();
    public List<double> SideKeys { get; } = new();
    public List<PlacedSpan> Ridges { get; } = new();
    public List<double> Buttons { get; } = new();
    /// <summary>The text on the lower side, or null.</summary>
    public Rect2? Label { get; private set; }
    /// <summary>Half the width of the stand. Zero without one.</summary>
    public double StandHalf { get; }

    // ---- From the back to the front

    /// <summary>How much larger the frame is than its content, on every side.</summary>
    public static double GrowthOf(FrameDesign f) => f.Content == FrameContent.Canvas ? f.Face + f.CanvasGap : f.IsTrim ? f.Face : f.Face - f.Lip;

    /// <summary>How far the ridges stand out that hold the back.</summary>
    public static double RidgeOf(FrameDesign f) => f.Clearance + .45;

    static double HoldOf(FrameDesign f) => (f.Hold == BackHold.Snap ? 2 * RidgeOf(f) + .5 : 0) + (f.Hold == BackHold.Buttons ? 0 : f.Behind);
    static double BackOf(FrameDesign f) => f.HasFace || f.Back != BackKind.None ? f.BackThickness : 0;
    static double SheetOf(FrameDesign f) => f.Content switch { FrameContent.Picture => f.ContentThickness, FrameContent.Open => .3, _ => 0 };
    static double SpaceOf(FrameDesign f) => f.Space > 0 ? f.Space : f.HasFace && f.Glass > 0 ? Letters + .2 : 0;
    public static bool HasMat(FrameDesign f) => f.Mat.IsUsed && f.Content == FrameContent.Picture;

    public static double RebateOf(FrameDesign f) => f.Content == FrameContent.Canvas ? LedgeHeight : f.IsTrim ? 0
        : HoldOf(f) + BackOf(f) + SheetOf(f) + SpaceOf(f) + (HasMat(f) ? f.Mat.Thickness : 0) + f.Glass + .3;

    /// <summary>What the front needs in front of the content, at its lowest place.</summary>
    public static double LeastFront(FrameDesign f) => f.IsTrim ? 1.8 : f.Content == FrameContent.Canvas ? 4 : f.IsFaceDown ? 1.6 : f.Lip + f.Clearance + 1;

    /// <summary>Where the parts behind the lip begin, from the back forwards.</summary>
    public (double Back, double Sheet, double Spacer, double Mat, double Glass) Levels
    {
        get
        {
            double glass = Rebate - F.Glass, mat = glass - (HasMat(F) ? F.Mat.Thickness : 0), spacer = mat - SpaceOf(F), sheet = spacer - SheetOf(F);
            return (sheet - BackOf(F), sheet, spacer, mat, glass);
        }
    }

    /// <summary>Height at which the lip begins above the opening. A slope under it lets it print without supports.</summary>
    public double LipBottom => F.IsFaceDown ? Rebate : Rebate + F.Face - BandInset;

    /// <summary>The front from the outer edge to the opening, as (inset, z).</summary>
    public Outline FaceLine()
    {
        double w = F.Face, top = F.Depth, fall = Fall;
        if (F.Profile == FaceProfile.Flat)
        {
            double b = Math.Min(F.Bevel, .6 * (top - (F.HasRebate ? LipBottom : BackTop)));
            return b < .05 ? new() { (0, top), (w, top) } : new() { (0, top - b), (b, top), (w - b, top), (w, top - b) };
        }
        IEnumerable<(double T, double H)> Curve(Func<double, double> h, double from = 0, double to = 1, int pieces = 24) => Enumerable.Range(0, pieces + 1).Select(k => from + (to - from) * k / pieces).Select(t => (t, h((t - from) / (to - from))));
        IEnumerable<(double T, double H)> line = F.Profile switch
        {
            FaceProfile.SlopeIn => new (double T, double H)[] { (0, 1), (.08, 1), (1, 0.0) },
            FaceProfile.SlopeOut => new (double T, double H)[] { (0, 0), (.92, 1), (1, 1.0) },
            FaceProfile.Round => Curve(t => Math.Sqrt(Math.Max(0, 1 - Math.Pow(2 * t - 1, 2)))),
            FaceProfile.Cove => Curve(t => 1 - Math.Sqrt(Math.Max(0, 1 - Math.Pow(1 - t, 2))), .15).Prepend((0, 1)),
            FaceProfile.Steps => new (double T, double H)[] { (0, 1), (.34, 1), (.34, .5), (.67, .5), (.67, 0), (1, 0.0) },
            // A bead, a wave down to a step, and a small bead at the opening.
            _ => Curve(t => .82 + .18 * Math.Sqrt(Math.Max(0, 1 - Math.Pow(2 * t - 1, 2))), 0, .2, 10).Concat(Curve(t => .74 - .22 * (1 - Math.Cos(Math.PI * t)), .2, .72, 16)).Append((.72, .12)).Concat(Curve(t => .12 + .16 * Math.Sqrt(Math.Max(0, 1 - Math.Pow(2 * t - 1, 2))), .8, .96, 8)).Append((1, .12)).Append((1, 0))
        };
        return line.Select(q => (q.T * w, top - fall * (1 - q.H))).ToList();
    }

    /// <summary>Height of the front at an inset. The higher one at a step.</summary>
    public static double FaceAt(Outline line, double inset)
    {
        double best = double.MinValue;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            var (a, b) = (line[i], line[i + 1]);
            if (inset < a.X - 1e-9 || inset > b.X + 1e-9) continue;
            best = Math.Max(best, b.X - a.X < 1e-9 ? Math.Max(a.Y, b.Y) : a.Y + (b.Y - a.Y) * Math.Clamp((inset - a.X) / (b.X - a.X), 0, 1));
        }
        return best == double.MinValue ? line[^1].Y : best;
    }

    // ---- Around the frame

    bool IsFree(double way, double half) => taken.All(t => Math.Abs(Math.IEEERemainder(way - t.Way, Edge.Length)) >= half + t.Half + 1);

    /// <summary>The nearest place that is free and fits.</summary>
    double? Search(double way, double half, Func<double, bool> fits, double farthest)
    {
        for (double by = 0; by <= farthest; by++)
            foreach (double at in by == 0 ? new[] { way } : new[] { way + by, way - by })
                if (IsFree(at, half) && fits(at)) return at;
        return null;
    }

    double Deepest => Math.Max(BandInset, F.Face);
    bool IsSquare(double way, double half) => Edge.IsSquare(way, half, Deepest);

    /// <summary>True if there is enough wall around a pocket in the back.</summary>
    bool Fits(Outline pocket) => Outlines.Surrounds(Edge.Inside(Around), pocket) && !Outlines.AreCloserThan(Edge.Inside(BandInset), pocket, Around) && obstacles.All(o => !Outlines.AreCloserThan(o, pocket, Around));

    void Add(Outline pocket, double from, double to)
    {
        Pockets.Add(new(pocket, from, Math.Min(to, BackTop + 1)));
        obstacles.Add(pocket);
    }

    /// <summary>Half the length of the level part of the lower side.</summary>
    double LevelBelow(double inset)
    {
        var ring = Edge.Ring(inset);
        double low = ring.Min(q => q.Y);
        return Math.Max(0, ring.Where(q => q.Y < low + .02).Max(q => q.X));
    }

    void PlaceLabel()
    {
        if (F.Label.Length == 0) return;
        if (LabelObstacle(F) is { } reason) { notes.Add($"The text was left out. {reason}"); return; }
        double half = Math.Min(LevelBelow(1), LevelBelow(F.Face - 1)) - 1, height = Math.Min(F.LabelHeight, F.Face - 3);
        Label = new(-half, Bounds.Y + (F.Face - height) / 2, 2 * half, height);
    }

    public static string? LabelObstacle(FrameDesign f)
    {
        if (f.Face < 7) return "The frame is too narrow for letters.";
        var plain = new FrameLayout(f with { Label = "", Mount = MountKind.None, Pieces = 1 });
        return Math.Min(plain.LevelBelow(1), plain.LevelBelow(f.Face - 1)) < 12 ? "The lower side is not straight, or too short." : null;
    }

    /// <summary>Keeps seams off the letters. Their real width depends on the font.</summary>
    double LabelHalf => Label is { } l ? Math.Min(l.Width / 2, Math.Max(12, F.Label.Length * l.Height * .45)) : 0;

    void PlaceNail()
    {
        if (F.Mount != MountKind.Nail) return;
        if (MountObstacle(F, MountKind.Nail) is { } reason) { notes.Add($"There is no pocket for a nail. {reason}"); return; }
        var (pocket, way) = NailPocket()!.Value;
        Add(pocket, 0, Math.Min(6, BackTop));
        taken.Add(new(way, 9));
    }

    (Outline, double)? NailPocket()
    {
        double height = Math.Min(6, BandInset - 2 * Around - .4), way = Edge.Nearest((0, Bounds.Bottom + 100));
        if (height < 3.5 || BackTop < 4) return null;
        var beside = Edge.Beside(way);
        var pocket = Polygons.RoundPolygon(Outlines.Rectangle(new(-7, BandInset / 2 - height / 2, 14, height)), height * .3, 4).ConvertAll(q => beside(q.X, q.Y));
        return Fits(pocket) ? (Outlines.Clean(pocket), way) : null;
    }

    void PlaceSideKeys(double height)
    {
        if (F.Shape != FrameShape.Rectangle) return;
        if (SideKeyObstacle(F) is { } reason) { notes.Add($"There is no joint to its neighbors. {reason}"); return; }
        double y = Bounds.Y + height;
        foreach (double x in new[] { Bounds.Right, Bounds.X })
        {
            double way = Edge.Nearest((x, y));
            SideKeys.Add(way);
            taken.Add(new(way, SideKeyWide + 1.5));
            var beside = Edge.Beside(way);
            obstacles.Add(new Outline { beside(-SideKeyWide, 0), beside(SideKeyWide, 0), beside(SideKeyWide, SideKeyLength), beside(-SideKeyWide, SideKeyLength) });
        }
    }
    /// <summary>How far a key to a neighbor reaches into the frame.</summary>
    public double SideKeyLength => Math.Min(7, BandInset - 1.6);
    public static string? SideKeyObstacle(FrameDesign f)
    {
        if (f.Shape != FrameShape.Rectangle) return "Only rectangular frames can stand side by side.";
        var plain = new FrameLayout(f with { Label = "", Mount = MountKind.None, Pieces = 1 });
        return plain.SideKeyLength < 3.5 ? "The frame is too narrow behind its lip for a key." : plain.KeyDepth < 1.4 ? "The frame is not deep enough for a key." : null;
    }

    // ---- Pieces

    void PlaceSeams(Printer printer)
    {
        if (LabelHalf > 0) taken.Add(new(0, LabelHalf));
        int[] counts = { 1, 2, 4, 6, 8, 10, 12 };
        var fallback = new List<double>();
        foreach (int count in F.Pieces > 0 ? new[] { F.Pieces } : counts)
        {
            if (count == 1)
            {
                if (F.Pieces == 1 || FitsBed(Bounds, printer)) break;
                continue;
            }
            if (Divided(count) is not { } seams) continue;
            fallback = seams;
            if (F.Pieces > 0 || PieceBounds(seams).All(b => FitsBed(b, printer))) break;
        }
        Seams = fallback;
        if (F.Pieces > 1 && Seams.Count == 0) notes.Add($"The frame cannot be divided into {F.Pieces} pieces. Take fewer.");
        taken.Clear();
        if (Label is not null) taken.Add(new(0, LabelHalf));
        foreach (double s in SideKeys) taken.Add(new(s, SideKeyWide + 1.5));
        foreach (double s in Seams)
        {
            taken.Add(new(s, HasKeys ? KeyLength + 1 : 1));
            var beside = Edge.Beside(s);
            double half = HasKeys ? KeyLength : .5;
            obstacles.Add(new Outline { beside(-half, 0), beside(half, 0), beside(half, BandInset), beside(-half, BandInset) });
        }
        if (Seams.Count > 0 && !HasKeys) notes.Add("The pieces are only glued: there is no room for keys between them. A wider or deeper frame has it.");
    }

    static bool FitsBed(Rect2 b, Printer p) => b.Width <= p.Width && b.Height <= p.Depth || b.Width <= p.Depth && b.Height <= p.Width;

    List<double>? Divided(int count)
    {
        var known = taken.ToList();
        double half = HasKeys ? KeyLength + 1 : 2;
        List<double>? Placed(IEnumerable<double> wanted)
        {
            var result = new List<double>();
            taken.Clear();
            taken.AddRange(known);
            foreach (double way in wanted)
            {
                if (Search(way, half, IsSeam, Edge.Length / count / 3) is not { } at) { result = null; break; }
                result.Add(at - Edge.Length * Math.Floor(at / Edge.Length));
                taken.Add(new(at, half));
            }
            taken.Clear();
            taken.AddRange(known);
            return result?.OrderBy(s => s).ToList();
        }
        if (F.Shape != FrameShape.Rectangle) return Placed(Enumerable.Range(0, count).Select(j => (F.Shape == FrameShape.Polygon && count % F.Sides == 0 ? j : j + .5) * Edge.Length / count));
        // Seams on facing sides are across from each other. The best way to share them out has the smallest pieces.
        return Enumerable.Range(0, count / 2 + 1).Select(level =>
        {
            double Share(int i, int n, double from, double size) => from + size * (i + 1) / (n + 1);
            int upright = count / 2 - level;
            return Placed(Enumerable.Range(0, level).SelectMany(i => new[] { Edge.Nearest((Share(i, level, Bounds.X, Bounds.Width), Bounds.Y)), Edge.Nearest((Share(i, level, Bounds.X, Bounds.Width), Bounds.Bottom)) })
                .Concat(Enumerable.Range(0, upright).SelectMany(i => new[] { Edge.Nearest((Bounds.X, Share(i, upright, Bounds.Y, Bounds.Height))), Edge.Nearest((Bounds.Right, Share(i, upright, Bounds.Y, Bounds.Height))) })));
        }).Where(s => s is not null).MinBy(s => PieceBounds(s!).Max(b => Math.Max(b.Width, b.Height)));
    }

    /// <summary>True if the frame can be cut at a place, with enough wall around the key there.</summary>
    bool IsSeam(double way)
    {
        if (!IsSquare(way, .3)) return false;
        if (!HasKeys) return true;
        var beside = Edge.Beside(way);
        double middle = BandInset / 2;
        return new[] { -KeyLength, KeyLength }.SelectMany(a => new[] { beside(a, middle - KeyWide), beside(a, middle + KeyWide) }).All(q => Outlines.Contains(Edge.Inside(.8), q) && !Outlines.Contains(Edge.Inside(BandInset - .8), q));
    }

    IEnumerable<Rect2> PieceBounds(List<double> seams)
    {
        var cut = Edge.With(seams);
        for (int i = 0; i < seams.Count; i++)
        {
            int from = cut.IndexOf(seams[i]), to = cut.IndexOf(seams[(i + 1) % seams.Count]), n = cut.Points.Count;
            var points = new Outline();
            for (int k = from; ; k = (k + 1) % n)
            {
                points.Add(cut.Points[k]);
                points.Add(cut.Ring(F.Face)[k]);
                if (k == to) break;
            }
            yield return Polygons.Bounds(points);
        }
    }

    // ---- In the back

    void PlaceCable()
    {
        if (F.Cable == CableSide.None) return;
        if (F.IsTrim || F.Content == FrameContent.Canvas) { notes.Add("The way out for a cable was left out: there is no closed space behind the front."); return; }
        var b = Bounds;
        double way = Edge.Nearest(F.Cable switch { CableSide.Bottom => (0, b.Y - 1), CableSide.Top => (0, b.Bottom + 1), CableSide.Left => (b.X - 1, 0), _ => (b.Right + 1, 0) }), half = F.CableWidth / 2;
        // A stand would cover it.
        if (StandHalf > 0) taken.Add(new(0, Edge.Nearest((StandHalf, Bounds.Y + Rise(StandHalf))) + 1));
        var place = Search(way, half + 1, at => IsSquare(at, half) && obstacles.All(o => !Outlines.AreCloserThan(o, Slot(at), Around)), Edge.Length / 4);
        if (StandHalf > 0) taken.RemoveAt(taken.Count - 1);
        if (place is not { } found) { notes.Add("There is no room for the way out of a cable at this side."); return; }
        Gaps.Add(new(found, half));
        taken.Add(new(found, half + 1));
        obstacles.Add(Slot(found));

        Outline Slot(double at)
        {
            var q = Edge.Beside(at);
            return new() { q(-half, 0), q(half, 0), q(half, BandInset), q(-half, BandInset) };
        }
    }

    static Outline Circle(double x, double y, double r) => Outlines.Ellipse(new(x - r, y - r, 2 * r, 2 * r), 32);

    void PlaceKeyholes()
    {
        if (F.Mount != MountKind.Keyholes) return;
        if (MountObstacle(F, MountKind.Keyholes) is { } reason) { notes.Add($"There are no keyholes to hang it up. {reason}"); return; }
        if (KeyholePlace() is not var (x, y)) { notes.Add("There are no keyholes to hang it up: seams or a cable are in their place."); return; }
        foreach (double side in new[] { -1, 1 })
        {
            var (opening, hollow) = Keyhole(side * x, y);
            Pockets.Add(new(opening, 0, 2));
            Pockets.Add(new(hollow, 2, Math.Min(5.4, BackTop)));
            obstacles.Add(hollow);
        }
    }

    static (Outline Opening, Outline Hollow) Keyhole(double x, double y) => KeyholeShape.Outlines(x, y);

    /// <summary>The highest place on both sides where a keyhole fits.</summary>
    (double X, double Y)? KeyholePlace()
    {
        var (outer, inner, b) = (Edge.Points, Edge.Inside(BandInset), Bounds);
        double? Right(Outline o, double y) => Enumerable.Range(0, o.Count).Select(i => (A: o[i], B: o[(i + 1) % o.Count])).Where(e => e.A.Y > y != e.B.Y > y).Select(e => (double?)(e.A.X + (e.B.X - e.A.X) * (y - e.A.Y) / (e.B.Y - e.A.Y))).Max();
        for (double y = b.Bottom - 16; y > b.Y + b.Height * .5; y -= 2)
            if (Right(outer, y + 4) is { } far && Right(inner, y + 4) is { } near && Fits(Keyhole((far + near) / 2, y).Hollow) && Fits(Keyhole(-(far + near) / 2, y).Hollow)) return ((far + near) / 2, y);
        return null;
    }

    /// <summary>Why a frame cannot be put up in a way. Null if it can.</summary>
    public static string? MountObstacle(FrameDesign f, MountKind kind)
    {
        if (kind is MountKind.None or MountKind.Stand) return null;
        var plain = new FrameLayout(f with { Mount = MountKind.None, Pieces = 1, Cable = CableSide.None, Hold = BackHold.Glue, Label = "", Behind = HoldOf(f) });
        string deeper = $"It is {plain.BackTop:0.#} mm deep behind its lip, and";
        const string wider = "Behind its lip, the frame is too narrow for it, or too curved.";
        return kind switch
        {
            MountKind.Keyholes => plain.BackTop < 5 ? $"{deeper} needs 5 mm. Make the back thicker, or leave room behind it." : plain.KeyholePlace() is null ? wider : null,
            MountKind.Nail => plain.BackTop < 4 ? $"{deeper} needs 4 mm. Make the back thicker, or leave room behind it." : plain.NailPocket() is null ? wider : null,
            _ => plain.BackTop < f.MagnetThickness + .2 ? $"{deeper} the magnets are thicker than that." : plain.BandInset < f.MagnetDiameter + .3 + 2 * Around + .1 ? "Behind its lip, the frame is too narrow for these magnets." : null
        };
    }

    void PlaceMagnets()
    {
        if (F.Mount != MountKind.Magnets) return;
        if (MountObstacle(F, MountKind.Magnets) is { } reason) { notes.Add($"There are no pockets for magnets. {reason}"); return; }
        double r = F.MagnetDiameter / 2 + .1, pitch = Edge.Length / F.Magnets;
        for (int j = 0; j < F.Magnets; j++)
        {
            Outline Pocket(double at) => Beside(at, BandInset / 2, r);
            if (Search((j + .5) * pitch, r + 1, at => Fits(Pocket(at)), pitch * .4) is not { } found) continue;
            Add(Pocket(found), 0, F.MagnetThickness + .2);
            MagnetCount++;
        }
        if (MagnetCount < F.Magnets) notes.Add($"There is room for {MagnetCount} of {F.Magnets} magnets.");
    }
    public int MagnetCount { get; private set; }

    Outline Beside(double way, double inset, double radius)
    {
        var (x, y) = Edge.Beside(way)(0, inset);
        return Circle(x, y, radius);
    }

    /// <summary>Places on the upright sides, or all around other shapes.</summary>
    IEnumerable<double> Holders(double longest)
    {
        var b = Bounds;
        if (F.Shape != FrameShape.Rectangle)
        {
            int count = Math.Max(4, (int)Math.Ceiling(Edge.Length / longest));
            return Enumerable.Range(0, count).Select(j => (j + .5) * Edge.Length / count);
        }
        IEnumerable<double> On(double length, Func<double, (double, double)> at)
        {
            int count = Math.Max(1, (int)Math.Ceiling(length / longest));
            return Enumerable.Range(0, count).Select(i => Edge.Nearest(at(length * ((i + .5) / count - .5))));
        }
        return On(b.Height, y => (b.Right, y)).Concat(On(b.Height, y => (b.X, y))).Concat(On(b.Width, x => (x, b.Y))).Concat(On(b.Width, x => (x, b.Bottom)));
    }

    /// <summary>What is in the way of a kind of holding the back.</summary>
    public static string? HoldObstacle(FrameDesign f, BackHold hold) => hold != BackHold.Buttons ? null
        : f.Behind > 0 && f.HasRebate ? "Turning buttons lie on the back of the frame, so there can be no room behind the back. Set it to 0 first."
        : f.Face - f.Lip - f.Clearance < ScrewInset + 2.6 ? "Behind its lip, the frame is too narrow for the screws. Make it wider." : null;

    void PlaceHold()
    {
        if (!F.HasRebate) return;
        if (F.Hold == BackHold.Snap)
        {
            foreach (double way in Holders(130))
                if (Search(way, 6, at => IsSquare(at, 6), 40) is { } found) Ridges.Add(new(found, 6));
            if (Ridges.Count < 2) notes.Add("There is hardly any room for the ridges that hold the back. Glue it in.");
        }
        if (F.Hold != BackHold.Buttons) return;
        if (HoldObstacle(F, BackHold.Buttons) is { } reason) { notes.Add($"There are no turning buttons. {reason}"); return; }
        var b = Bounds;
        // Not below, where a stand can be.
        var wanted = F.Shape == FrameShape.Rectangle ? (b.Height < 80 ? new[] { 0.0 } : new[] { -.27, .27 }).SelectMany(y => new[] { Edge.Nearest((b.X, y * b.Height)), Edge.Nearest((b.Right, y * b.Height)) }) : Holders(1e4);
        foreach (double way in wanted)
            if (Search(way, ButtonHalf, at => IsSquare(at, ButtonHalf) && Fits(Beside(at, BandInset - ScrewInset, 1.25)), 40) is { } found)
            {
                Buttons.Add(found);
                taken.Add(new(found, ButtonHalf));
                Add(Beside(found, BandInset - ScrewInset, 1.25), 0, Math.Min(8, BackTop));
            }
        if (Buttons.Count < 2) notes.Add("There is hardly any room for turning buttons. Glue the back in.");
    }

    void PlaceLedgeScrews()
    {
        double inset = (F.Face + F.CanvasGap + BandInset) / 2;
        foreach (double way in Holders(200))
            if (Search(way, 3, at => IsSquare(at, 3) && Fits(Beside(at, inset, 2)), 40) is { } found)
            {
                Add(Beside(found, inset, 2), 0, BackTop + 1);
                LedgeScrews++;
            }
    }
    /// <summary>Screws that go through the ledge into the bars of a canvas.</summary>
    public int LedgeScrews { get; private set; }

    // ---- Standing up

    /// <summary>How much higher the lower edge is beside the middle.</summary>
    public double Rise(double x)
    {
        double low = double.MaxValue;
        var o = Edge.Points;
        for (int i = 0; i < o.Count; i++)
        {
            var (a, b) = (o[i], o[(i + 1) % o.Count]);
            if (a.X > x == b.X > x) continue;
            low = Math.Min(low, a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X));
        }
        return low - Bounds.Y;
    }

    public const double StandFloor = 5;
    double Angle => F.Mount == MountKind.Stand ? F.Lean * Math.PI / 180 : 0;

    /// <summary>Where a place of the frame is when it stands, with its front towards negative Y.</summary>
    public V3 Standing(V3 v)
    {
        var (sin, cos) = Math.SinCos(Angle);
        double y = -v.Z, z = v.Y - Bounds.Y;
        return new(v.X, y * cos + z * sin, z * cos - y * sin + (F.Mount == MountKind.Stand ? StandFloor : 0));
    }
}
