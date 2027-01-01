using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>
/// A toolbox with a base and two trays above it. Parallel links at both ends keep the trays level while they swing out to
/// the front and to the back. They come to lie on the rim of the base again, next to its opening.
/// </summary>
sealed class FoldOutBox
{
    public const double LeastDepth = 130, LeastTray = 22;
    const double End = 3, Between = .5, LinkWidth = 10, LinkThickness = 4, LinkGap = .5, PivotUp = 8, PivotAside = 7, ScrewHole = 4.4, NutRoom = 6;
    const double GripFoot = 16, GripScrew = 5, TextHeight = .6, Overlap = .3;
    /// <summary>The least room from side to side for two handles or ears.</summary>
    const double LeastPair = 100;
    /// <summary>Thickness of a lid whose edge fits the hooks of levers.</summary>
    public const double LeverLid = 2.6;

    readonly StackProject project;
    readonly StackFrame f;
    readonly ITextOutlines text;
    readonly double wall, corner;

    public FoldOutBox(StackProject project, ITextOutlines text)
    {
        (this.project, f, this.text) = (project, project.Frame, text);
        wall = Math.Clamp(f.Wall, 1.2, End);
        // The outermost pivots need a flat piece of the ends. Panels also ask about stacks that are too small for a toolbox.
        corner = Math.Clamp(f.CornerRadius, 1, Math.Max(1, Math.Min(TrayDepth * .25, BasePivots[0] - ScrewHole / 2 - 1.8)));
    }

    /// <summary>The least height of a base, so its pivots are above its floor.</summary>
    public static double LeastBase(double depth) => Math.Max(30, depth / 4);

    double TrayDepth => (f.Depth - Between) / 2;
    /// <summary>How far a tray moves. It lies on the rim of the base in the end.</summary>
    double Way => TrayDepth - wall;
    /// <summary>Links lean by 45° in both positions.</summary>
    double LinkLength => Way / Math.Sqrt(2);
    FoldOutStyle Style => project.FoldOut;
    bool HasHandle => Style.HasHandle;
    double HandleThickness => Style.HandleThickness;
    double GripHeight => Style.SideHandleWidth;
    /// <summary>Half the length that a handle on a tray can have.</summary>
    static double HandleRoom(StackFrame f) => f.Width / 2 - Math.Clamp(f.CornerRadius, 1, Math.Max(1, (f.Depth - Between) / 8)) - 4;

    /// <summary>True if there is room for one handle or ear at each end of a tray.</summary>
    public static bool FitsPair(StackFrame f) => 2 * HandleRoom(f) >= LeastPair;
    /// <summary>True if side handles have room below the links.</summary>
    public static bool FitsSideHandles(StackProject p) => p.Bins.Count > 0 && new FoldOutBox(p, null!).FindGrip(p.Bins[0].Height) is not null;
    /// <summary>True if a tray has room for hinges or levers beside its label.</summary>
    public static bool FitsHinges(StackProject p, BinDesign bin) => new FoldOutBox(p, null!).HingePlaces(bin).Count > 0;

    /// <summary>The pivots at the front half of the box, as (y, z) from the outside and the bottom of the tray or base.</summary>
    double[] TrayPivots => new[] { TrayDepth - PivotAside - Apart, TrayDepth - PivotAside };
    static double Apart => (LinkWidth + 1) * Math.Sqrt(2);
    double[] BasePivots => TrayPivots.Select(y => y - Way / 2).ToArray();
    double BasePivotHeight(double height) => height + PivotUp - Way / 2;

    /// <summary>Turns something from the front to the back of the box.</summary>
    V3 Turned(V3 v) => new(f.Width - v.X, f.Depth - v.Y, v.Z);

    /// <summary>The place of a loose block in the base or a tray, seen from above.</summary>
    public Rect2 BlockArea(BinDesign bin, bool isTray)
    {
        const double play = .4;
        double inner = isTray && HasHandle ? HandleThickness : wall, behind = isTray && HasLid(bin) && InnerPlaces(bin).Count > 0 ? Math.Max(inner, RecessDepth + RecessWall) : inner;
        return new(End + NutRoom, wall + play, f.Width - 2 * (End + NutRoom), (isTray ? TrayDepth : f.Depth) - wall - behind - 2 * play);
    }

    public StackModel Build(CancellationToken cancel)
    {
        var parts = new List<StackPart>();
        var summaries = new List<BinSummary>();
        var inside = new List<InsideItem>();
        if (project.Bins.Count == 0) return new(project, parts, summaries, 0);
        var bottom = project.Bins[0];
        double tallest = project.Bins.Skip(1).Take(2).Select(b => b.Height).DefaultIfEmpty().Max();
        double rim = bottom.Height;
        var pivots = BasePivots.Select(y => (y, BasePivotHeight(rim))).ToList();
        var baseHoles = pivots.Concat(pivots.Select(q => (f.Depth - q.Item1, q.Item2))).ToList();
        var grip = project.FoldOut.HasSideHandles ? FindGrip(rim) : null;
        if (grip is { } g) baseHoles.AddRange(new[] { -1, 1 }.Select(k => (f.Depth / 2 + k * (g.Half - GripScrew), g.Low + GripHeight / 2)));
        Add(0, f.Depth, baseHoles, 0, 0);
        if (grip is { } place)
        {
            var handle = Grip(place.Half);
            foreach (int side in new[] { -1, 1 })
            {
                var placed = StackModelBuilder.Transformed(handle, v => new(side < 0 ? -v.Y : f.Width + v.Y, f.Depth / 2 - side * v.X, place.Low + v.Z));
                parts.Add(Part(PartKind.Handle, $"{bottom.Name} side handle", 0, new(placed, placed.Vertices.Count), handle));
            }
            summaries[0] = summaries[0] with { Material = summaries[0].Material + 2 * MeshMeasure.Volume(handle) };
        }
        else if (project.FoldOut.HasSideHandles) summaries[0] = summaries[0] with { Notes = summaries[0].Notes.Append("There are no side handles, because there is no room for them below the links. Make the base higher.").ToList() };
        bool hasTrays = project.Bins.Count > 1;
        for (int side = 0; side < 2 && hasTrays; side++) Add(Math.Min(side + 1, project.Bins.Count - 1), TrayDepth, TrayPivots.Select(y => (y, PivotUp)).ToList(), rim, side == 0 ? -1 : 1);
        if (hasTrays)
        {
            var link = Link();
            foreach (int side in new[] { -1, 1 })
                foreach (double y in BasePivots)
                    foreach (double x in new[] { -LinkGap - LinkThickness, f.Width + LinkGap })
                    {
                        TriangleMesh Placed(int lean) => StackModelBuilder.Transformed(link, v =>
                        {
                            // Printed along X. It rises from the base to the tray, and leans inwards when closed.
                            double across = lean * (v.X + v.Y) / Math.Sqrt(2), up = (v.X - v.Y) / Math.Sqrt(2);
                            var at = new V3(x + (lean > 0 ? LinkThickness - v.Z : v.Z), y + across, BasePivotHeight(rim) + up);
                            return side < 0 ? at : Turned(at);
                        });
                        parts.Add(Part(PartKind.Link, $"{bottom.Name} link", 0, new(Placed(1), link.Vertices.Count), link) with { Opened = Placed(-1) });
                    }
        }
        else summaries[0] = summaries[0] with { Notes = summaries[0].Notes.Append("Add a bin for the trays above the base.").ToList() };
        for (int i = summaries.Count; i < project.Bins.Count; i++) summaries.Add(new(project.Bins[i].Name, 0, 0, 0, 0, 0, 0, new[] { "This bin is not used: a toolbox has a base and two trays." }));
        return new(project, parts, summaries, parts.Max(p => p.Assembled.Vertices.Max(v => v.Z))) { Inside = inside };

        void Add(int index, double depth, List<(double Y, double Z)> holes, double z, int side)
        {
            cancel.ThrowIfCancellationRequested();
            var bin = project.Bins[index];
            var notes = new List<string>();
            var own = new List<StackPart>();
            // Both trays can have the design of one bin.
            string name = side > 0 && project.Bins.Count == 2 ? $"{bin.Name} back" : bin.Name;
            void Put(PartKind kind, string called, PartMesh mesh, TriangleMesh? printed = null, double lift = 0)
            {
                TriangleMesh Placed(double moved) => StackModelBuilder.Transformed(mesh.Mesh, v =>
                {
                    var at = new V3(v.X, v.Y - moved, v.Z + z + lift);
                    return side > 0 ? Turned(at) : at;
                });
                own.Add(Part(kind, called, index, new(Placed(0), mesh.TextStart), printed ?? mesh.Mesh) with { Opened = side == 0 ? null : Placed(Way) });
            }

            void Hold(IEnumerable<InsideItem> items) => inside.AddRange(items.Select(q => q.Placed(0, 0, z).Of(index) with { Slide = new(0, side == 0 ? 0 : -Way, 0) }).Select(q => side > 0 ? q.Turned(f.Width, f.Depth) : q));

            bool isTray = side != 0;
            double inner = isTray && HasHandle ? HandleThickness : wall;
            Put(PartKind.Bin, name, Box(bin, depth, holes, inner, isTray && HasHandle, isTray && HasLid(bin), tallest, notes, out var plate, out var letters));
            if (plate is { } label) Put(PartKind.LabelInsert, $"{name} label", new(LabelHolder.Inserted(label.Printed, OnFront), label.TextStart), label.Printed);
            if (letters is { } loose) Put(PartKind.Letters, $"{name} letters", new(loose.Placed, loose.Placed.Vertices.Count), loose.Printed);
            Hold(BinInside.Partitions(bin, f, new(End, wall, f.Width - 2 * End, depth - wall - inner), f.Floor, (p, _) => TopOf(bin, p)));
            if (bin.Insert.IsUsed)
            {
                if (bin.Partitions.Count > 0) notes.Add("There is no insert, because fixed partitions are in its way.");
                else
                {
                    double low = f.Floor + .1, top = bin.Height - .5 - (HasLid(bin) && isTray ? StepRoom : 0);
                    if (InsertBlock.Build(bin.Insert, Outlines.Rectangle(BlockArea(bin, isTray)), low, bin.Insert.Height > 0 ? Math.Min(top, low + bin.Insert.Height) : top, text, notes) is { } insert) Put(PartKind.Insert, $"{name} insert", new(insert.Mesh, insert.TextStart));
                }
            }
            if (HasLid(bin) && isTray)
            {
                var lid = Lid(bin, depth - (HasHandle ? inner + .4 : 0), inner);
                int at = own.Count;
                double high = lid.Vertices.Max(v => v.Z);
                Put(PartKind.Lid, $"{name} lid", new(lid, lid.Vertices.Count), StackModelBuilder.Transformed(lid, v => new(v.X, -v.Y, high - v.Z)), bin.Height);
                if (HingeOf(bin) is { } pinned)
                {
                    foreach (double u in HingePlaces(bin))
                    {
                        var pin = pinned.Pin(LidHinge.Place(HingeSide.Front, FrontMiddle(bin.Height)), u);
                        Put(PartKind.Pin, $"{name} hinge pin", new(pin, pin.Vertices.Count), pinned.Pin(null, 0));
                    }
                    notes.Add(pinned.Guide(HingePlaces(bin).Count));
                }
                if (HingeOf(bin) is { } hinge)
                    own[at] = own[at] with { Opened = StackModelBuilder.Transformed(lid, v => hinge.Opened(v, HingeSide.Front, FrontMiddle(0), 100)) is var turned ? StackModelBuilder.Transformed(turned, v => { var at = new V3(v.X, v.Y - Way, v.Z + z + bin.Height); return side > 0 ? Turned(at) : at; }) : null };
                else if (Style.LidHold == TrayLidHold.Levers)
                    foreach (var (mesher, arm, low) in Levers(bin))
                    {
                        Put(PartKind.Latch, $"{name} latch lever", mesher.LatchPart(arm, low, asPrinted: false)!, mesher.LatchPart(arm, low, asPrinted: true)!.Mesh);
                        var pin = mesher.LeverPin(arm, low, asPrinted: false)!;
                        Put(PartKind.Pin, $"{name} lever pin", new(pin, pin.Vertices.Count), mesher.LeverPin(arm, low, asPrinted: true)!);
                    }
            }
            foreach (var part in own.Where(p => !StackModelBuilder.Fits(p.Size, project.Printer))) notes.Add($"Too large for the printer: {part.Name}, {part.Size.X:0} × {part.Size.Y:0} × {part.Size.Z:0} mm.");
            double width = f.Width - 2 * End, deep = depth - wall - inner, material = own.Sum(p => MeshMeasure.Volume(p.Printed));
            if (index < summaries.Count) summaries[index] = summaries[index] with { Material = summaries[index].Material + material };
            else summaries.Add(new(bin.Name, z, width * deep * (bin.Height - f.Floor), material, width, deep, bin.Height - f.Floor, notes));
            parts.AddRange(own);
        }
    }

    double TopOf(BinDesign bin, Partition p) => p.Height > 0 ? Math.Min(bin.Height, f.Floor + p.Height) : bin.Height - (HasLid(bin) ? StepRoom : .5);
    static bool HasLid(BinDesign bin) => bin.Lid.Style != LidStyle.None;
    static V3 OnFront(double u, double z, double h) => new(u, -h, z);

    static StackPart Part(PartKind kind, string name, int bin, PartMesh assembled, TriangleMesh printed)
    {
        var lying = StackModelBuilder.OnPrintBed(printed);
        return new(kind, name, bin, assembled.Mesh, lying, assembled.TextStart, StackModelBuilder.SizeOf(lying));
    }

    /// <summary>An outline with round corners, from the right end of the front counterclockwise.</summary>
    static Outline Rounded(double x0, double y0, double x1, double y1, double radius)
    {
        var result = new Outline();
        foreach (var (x, y, start) in new[] { (x1 - radius, y0 + radius, -1), (x1 - radius, y1 - radius, 0), (x0 + radius, y1 - radius, 1), (x0 + radius, y0 + radius, 2) })
            for (int k = 0; k <= 10; k++)
            {
                double a = (start + k / 10.0) * Math.PI / 2;
                result.Add((x + radius * Math.Cos(a), y + radius * Math.Sin(a)));
            }
        return result;
    }

    static Outline Circle(double x, double y, double diameter) => Outlines.Ellipse(new(x - diameter / 2, y - diameter / 2, diameter, diameter), 32);

    /// <summary>A base or a tray with its outside at the front.</summary>
    /// <param name="inner">Thickness of the wall at the back, which carries the handle of a tray.</param>
    /// <param name="tallest">Height of the higher tray, above which both have their handle.</param>
    PartMesh Box(BinDesign bin, double depth, List<(double Y, double Z)> holes, double inner, bool hasHandle, bool isCovered, double tallest, List<string> notes, out (TriangleMesh Printed, int TextStart)? plate, out (TriangleMesh Printed, TriangleMesh Placed)? letters)
    {
        (plate, letters) = (null, null);
        var mesh = new TriangleMesh();
        double height = bin.Height, low = f.Floor - Overlap;
        Solids.Upright(mesh, Rounded(0, 0, f.Width, depth, corner), null, 0, f.Floor);
        // The front and the back go around the corners, where flat ends with the pivots join them.
        var recesses = isCovered ? InnerPlaces(bin) : new();
        foreach (bool isBack in new[] { false, true })
        {
            double thickness = isBack ? inner : wall, inside = Math.Max(.5, corner - thickness), end = Math.Max(corner, thickness + inside) + Overlap;
            var outer = Rounded(0, 0, f.Width, depth, corner).Skip(33).Concat(Rounded(0, 0, f.Width, depth, corner).Take(11)).ToList();
            var within = Rounded(End, thickness, f.Width - End, depth, inside);
            var plan = outer.Prepend((0, end)).Append((f.Width, end)).Append((f.Width - End, end)).Concat(Enumerable.Reverse(within.Skip(33).Concat(within.Take(11)))).Append((End, end)).ToList();
            plan = Outlines.Clean(isBack ? plan.ConvertAll(q => (f.Width - q.Item1, depth - q.Item2)) : plan);
            Solids.Upright(mesh, plan, null, low, isBack && recesses.Count > 0 ? height - RecessDown : height);
            if (isBack && recesses.Count > 0) AddRecesses(mesh, plan, recesses, depth, inner, height);
        }
        foreach (double x in new[] { 0, f.Width - End }) Solids.LeftToRight(mesh, Outlines.Rectangle(new(corner, low, depth - 2 * corner, height - low)), holes.Select(q => Circle(q.Y, q.Z, ScrewHole)), x, x + End);
        if (hasHandle) AddHandle(mesh, depth, height, tallest);
        if (isCovered && bin.Lid.Hinge != HingeSide.None)
        {
            var hinge = HingeOf(bin);
            if (hinge is null) notes.Add("The lid has no hinge, because there is no room beside the label. Make it narrower.");
            else foreach (double u in HingePlaces(bin)) hinge.AddToWall(mesh, LidHinge.Place(HingeSide.Front, FrontMiddle(height)), u);
        }
        if (isCovered && project.FoldOut.LidHold == TrayLidHold.Snap)
            foreach (var (at, inwards) in new[] { (wall, 1), (depth - inner, -1) }.Skip(HingeOf(bin) is null ? 0 : 1)) AddRidge(mesh, at - inwards * Overlap, at + inwards * RidgeOut, height - RidgeDown);
        if (isCovered && HasLatches)
        {
            if (HingeOf(bin) is null && LatchPlaces(bin).Count == 0) notes.Add("There is no room for latches beside the label. Make it narrower.");
            if (recesses.Count == 0) notes.Add(IsHighEnough(bin) ? "There is no room for latches beside the handle. Make it narrower, or let the lids snap on." : $"There are no latches at the inner side, because the tray is too low for them. They need a height of {Math.Ceiling(LeastLatched)} mm.");
            // Slopes on both sides print without support, and let the arms slide over.
            Outline Catch(double wall, int outwards) => new Outline { (-Overlap, height - 6.2), (0, height - 6.5), (CatchOut, height - 9.5), (CatchOut, height - CatchDown + CatchOut), (0, height - CatchDown), (-Overlap, height - CatchDown - Overlap) }.ConvertAll(q => (wall + outwards * q.X, q.Y));
            if (Style.LidHold == TrayLidHold.Latches && HingeOf(bin) is null) foreach (var (from, to) in LatchPlaces(bin)) Solids.LeftToRight(mesh, Catch(0, -1), null, from, to);
            foreach (var (from, to) in recesses) Solids.LeftToRight(mesh, Catch(depth - RecessDepth, 1), null, from + .3, to - .3);
            if (Style.LidHold == TrayLidHold.Levers && HingeOf(bin) is null)
                foreach (var (mesher, arm, at) in Levers(bin)) mesh.Append(mesher.Arm(arm, at));
        }
        foreach (var p in bin.Partitions)
        {
            double top = TopOf(bin, p), half = p.Thickness / 2;
            if (p.Run == Run.FrontToBack)
            {
                double x = End + p.Position / (f.Width - 2 * f.Wall) * (f.Width - 2 * End);
                Solids.Upright(mesh, Outlines.Rectangle(new(x - half, wall - Overlap, 2 * half, depth - wall - inner + 2 * Overlap)), null, low, top);
            }
            else
            {
                double y = wall + p.Position / (f.Depth - 2 * f.Wall) * (depth - wall - inner);
                Solids.Upright(mesh, Outlines.Rectangle(new(End - Overlap, y - half, f.Width - 2 * End + 2 * Overlap, 2 * half)), null, low, top);
            }
        }
        int textStart = mesh.Vertices.Count;
        if (bin.Label.Style != LabelStyle.None)
        {
            bool isInsert = bin.Label.Style == LabelStyle.Insert;
            double from = isInsert ? LabelHolder.Below + 1 : 3, width = Math.Min(bin.Label.Width, f.Width - 2 * corner - 2 - (isInsert ? 2 * LabelHolder.Beside : 0)), high = Math.Min(bin.Label.Height, height - 2 - from);
            if (width < LabelHolder.LeastWidth || high < LabelHolder.LeastHeight) notes.Add("There is no room for the label. Make it lower, or the bin higher.");
            else
            {
                var place = new Rect2(f.Width / 2 - width / 2, from + (height - 2 - from - high) / 2, width, high);
                var outlines = text.Outline(bin.Label.Text.Length > 0 ? bin.Label.Text : bin.Name);
                if (isInsert)
                {
                    LabelHolder.AddTo(mesh, place, OnFront);
                    plate = (LabelHolder.Plate(place, outlines, false, out int start), start);
                    textStart = mesh.Vertices.Count;
                }
                else if (bin.Label.HasLooseLetters)
                {
                    if (Lettering.Loose(Lettering.Fitted(outlines, place), TextHeight, OnFront) is { Printed.Faces.Count: > 0 } loose) letters = loose;
                }
                else foreach (var (outline, open) in Lettering.Grouped(Lettering.Fitted(outlines, place))) Solids.FrontToBack(mesh, outline, open, -TextHeight, .2);
            }
        }
        return new(mesh, textStart);
    }

    const double RidgeOut = .5, RidgeDown = 1.5, CatchOut = 1.4, CatchDown = 11.5;
    /// <summary>How far partitions and inserts stay below the rim of a tray, for the step of its lid.</summary>
    double StepRoom => Step + .8;
    double Step => project.FoldOut.LidHold == TrayLidHold.Snap ? 3.2 : 2.2;

    /// <summary>A ridge from left to right, with slopes of 45°.</summary>
    void AddRidge(TriangleMesh mesh, double root, double tip, double z)
    {
        double half = Math.Min(50, f.Width / 2 - corner - End - 2), high = Math.Abs(tip - root);
        Outline outline = new() { (root, z - high), (tip, z), (root, z + high) };
        if (Polygons.SignedArea(outline) < 0) outline.Reverse();
        Solids.LeftToRight(mesh, outline, null, f.Width / 2 - half, f.Width / 2 + half);
    }

    /// <summary>Where the latches of a lid are at the front, from left to right. They leave room for the label.</summary>
    List<(double From, double To)> LatchPlaces(BinDesign bin) => Beside(bin, Style.LidHold == TrayLidHold.Levers ? Math.Max(14, f.LatchWidth) : f.LatchWidth, Style.LidHold == TrayLidHold.Levers ? 14 : 6);

    /// <param name="wanted">Width of what is placed, which can be less where there is no room.</param>
    List<(double From, double To)> Beside(BinDesign bin, double wanted, double least)
    {
        double left = corner + 1, right = f.Width - corner - 1;
        if (bin.Label.Style == LabelStyle.None)
        {
            int count = f.LatchesPerSide;
            double width = Math.Min(wanted, (right - left) / count - 4);
            return width < least ? new() : Enumerable.Range(0, count).Select(i => left + (right - left) * (i + .5) / count).Select(x => (x - width / 2, x + width / 2)).ToList();
        }
        double beside = bin.Label.Style == LabelStyle.Insert ? LabelHolder.Beside : 0, label = Math.Min(bin.Label.Width, f.Width - 2 * corner - 2 - 2 * beside) / 2 + beside + 2;
        double free = f.Width / 2 - label - left, wide = Math.Min(wanted, free);
        if (wide < least) return new();
        double middle = left + free / 2;
        return new[] { middle, f.Width - middle }.Select(x => (x - wide / 2, x + wide / 2)).ToList();
    }

    // ---- Latches at the inner side of a tray. They are set into its wall, so nothing is in the way of the other tray.

    const double RecessDepth = 5.2, RecessWall = 1.6, RecessDown = 18;
    bool HasLatches => Style.LidHold is TrayLidHold.Latches or TrayLidHold.Levers;
    /// <summary>The least height of a tray with latches at its inner side.</summary>
    double LeastLatched => f.Floor + RecessDown + Math.Max(0, RecessDepth + RecessWall - (HasHandle ? HandleThickness : wall)) + 1;
    bool IsHighEnough(BinDesign bin) => bin.Height >= LeastLatched;

    /// <summary>Where the recesses are, from left to right. They are beside the handle.</summary>
    List<(double From, double To)> InnerPlaces(BinDesign bin)
    {
        const double least = 9;
        if (!HasLatches || !IsHighEnough(bin)) return new();
        double left = corner + 2 + RecessWall, middle = f.Width / 2;
        if (!HasHandle)
        {
            double space = (f.Width - 2 * left) / f.LatchesPerSide, width = Math.Min(f.LatchWidth + 1, space - 2 * RecessWall - 2);
            return width < least ? new() : Enumerable.Range(0, f.LatchesPerSide).Select(i => left + space * (i + .5)).Select(x => (x - width / 2, x + width / 2)).ToList();
        }
        var pieces = HandlePieces().ToList();
        double free = pieces.Min(p => p.Middle - p.Half) - 1 - RecessWall - left, wide = Math.Min(f.LatchWidth + 1, free);
        if (wide >= least)
        {
            double at = left + free / 2;
            return new[] { at, f.Width - at }.Select(x => (x - wide / 2, x + wide / 2)).ToList();
        }
        // Between two ears
        double between = pieces.Count < 2 ? 0 : pieces[1].Middle - pieces[1].Half - pieces[0].Middle - pieces[0].Half - 2 * RecessWall - 2;
        wide = Math.Min(f.LatchWidth + 1, between);
        return wide < least ? new() : new() { (middle - wide / 2, middle + wide / 2) };
    }

    /// <summary>The upper part of an inner wall, which goes around the recesses.</summary>
    /// <param name="plan">The wall without them.</param>
    void AddRecesses(TriangleMesh mesh, Outline plan, List<(double From, double To)> recesses, double depth, double inner, double height)
    {
        double low = height - RecessDown - Overlap, back = depth - RecessDepth, start = -10;
        void Piece(double from, double to)
        {
            foreach (var piece in Outlines.Clip(plan, new(from, -10, to - from, depth + 20))) Solids.Upright(mesh, piece, null, low, height);
        }
        foreach (var (from, to) in recesses)
        {
            Piece(start, from - RecessWall + Overlap);
            start = to + RecessWall - Overlap;
            Solids.Upright(mesh, new() { (from - RecessWall, depth), (from - RecessWall, back - RecessWall), (to + RecessWall, back - RecessWall), (to + RecessWall, depth), (to, depth), (to, back), (from, back), (from, depth) }, null, low, height);
            // A slope carries what stands further in than the wall below, and closes the recess at its lower end.
            double root = depth - inner + Overlap, tip = back - RecessWall, z = height - RecessDown;
            if (tip < root) Solids.LeftToRight(mesh, new() { (tip, z - .4), (root, z - .4 - (root - tip)), (root, z), (tip, z) }, null, from - RecessWall, to + RecessWall);
        }
        Piece(start, f.Width + 10);
    }

    // ---- Levers and hinges at the outer side of a tray

    /// <summary>The levers of a tray, with the parts of bins that they are made of, and the height these count from.</summary>
    IEnumerable<(PartMesher Mesher, PlacedArm Arm, double Height)> Levers(BinDesign bin)
    {
        foreach (var (from, to) in LatchPlaces(bin))
        {
            var g = new FrameGeometry(new() { Width = f.Width, Depth = TrayDepth, Wall = wall, CornerRadius = corner, LipWidth = 0, LatchKind = LatchKind.SwingLever, LatchWidth = to - from });
            // The lid lies on the rim, instead of standing in it.
            double height = bin.Height - g.RimLand, axle = g.AxleHeight(height), root = axle - 3 - g.LugReach;
            if (root >= 1) yield return (new(g, text), new(Walls.Front, (from + to - f.Width) / 2, FrameGeometry.LeverThickness, root, axle + 9), height);
        }
    }

    V3 FrontMiddle(double z) => new(f.Width / 2, 0, z);
    LidHinge? HingeOf(BinDesign bin) => HasLid(bin) && bin.Lid.Hinge != HingeSide.None && HingePlaces(bin).Count > 0 ? LidHinge.Outside(bin.Lid.Thickness, wall, bin.Lid.Finish.Overhang) : null;
    /// <summary>The middles of the hinges, as distances from the middle of the tray.</summary>
    List<double> HingePlaces(BinDesign bin) => bin.Label.Style == LabelStyle.None ? LidHinge.Places(f.Width - 2 * corner - 2).ToList()
        : Beside(bin, 2 * LidHinge.Half, 2 * LidHinge.Half - .01).ConvertAll(q => (q.From + q.To - f.Width) / 2);

    /// <summary>The largest handle that has room at the ends of the base, below the links.</summary>
    /// <returns>Half its length, and the height of its lower side.</returns>
    (double Half, double Low)? FindGrip(double height)
    {
        double pivot = BasePivots[1], up = BasePivotHeight(height), middle = f.Depth / 2;
        double wanted = Style.SideHandleLength / 2;
        for (double half = wanted; half >= Math.Min(44, wanted); half -= 2)
        {
            if (middle - half < corner + 2) continue;
            // Closed links rise towards the middle by 45°, so there is more room further in.
            double beside = middle - half - pivot, top = Math.Min(height - 4, beside > LinkWidth / 2 + 1 ? up + beside - LinkWidth / Math.Sqrt(2) - 1 : up - LinkWidth / 2 - 1), low = top - GripHeight;
            if (low >= 1 && low + GripHeight / 2 - ScrewHole / 2 >= f.Floor + 3) return (half, low);
        }
        return null;
    }

    /// <summary>A handle that is screwed on, as it is printed: along X, with its feet at the front. So its layers run along the bar.</summary>
    TriangleMesh Grip(double half)
    {
        const double bevel = 8;
        double reach = Style.SideHandleReach, bar = Style.SideHandleBar, leg = Math.Clamp(bar * .625, 4, 7);
        double e = half - GripFoot + leg, i = half - GripFoot;
        var mesh = new TriangleMesh();
        foreach (int side in new[] { -1, 1 })
        {
            double middle = side * (half - GripScrew);
            Solids.FrontToBack(mesh, Outlines.Rectangle(new(side < 0 ? -half : i, 0, GripFoot, GripHeight)), new[] { Circle(middle, GripHeight / 2, ScrewHole) }, 0, 4);
        }
        Outline outline;
        if (Style.SideHandle == SideHandle.Arch) outline = Arch(0, .5, e, reach - .5).Concat(Enumerable.Reverse(Arch(0, .5, i, reach - bar - .5))).ToList();
        else
        {
            outline = new() { (i, .5), (e, .5), (e, reach - bevel), (e - bevel, reach), (-e + bevel, reach), (-e, reach - bevel), (-e, .5), (-i, .5) };
            double inside = reach - bar, edge = i - 4;
            if (Style.SideHandle == SideHandle.Bar) outline.AddRange(new[] { (-i, inside - 4), (-edge, inside), (edge, inside), (i, inside - 4) });
            else
            {
                // Ridges between the fingers. The bar is as thick as set at the hollows.
                const double ridge = 3;
                int fingers = Math.Clamp((int)Math.Round(2 * edge / 19), 2, 5), steps = 12 * fingers;
                outline.Add((-i, inside - 4 - ridge));
                outline.AddRange(Enumerable.Range(0, steps + 1).Select(k => (edge * (2.0 * k / steps - 1), inside - ridge * (.5 + .5 * Math.Cos(2 * Math.PI * fingers * k / steps)))));
                outline.Add((i, inside - 4 - ridge));
            }
        }
        Solids.Upright(mesh, outline, null, 0, GripHeight);
        return mesh;
    }

    /// <summary>Half of an oval with full shoulders, from the right to the left.</summary>
    static Outline Arch(double middle, double low, double half, double high) => Enumerable.Range(0, 41).Select(k => k * Math.PI / 40).Select(a => (middle + half * Math.Sign(Math.Cos(a)) * Math.Pow(Math.Abs(Math.Cos(a)), .8), low + high * Math.Pow(Math.Max(0, Math.Sin(a)), .8))).ToList();

    /// <summary>The plates of a handle, from left to right.</summary>
    IEnumerable<(double Middle, double Half)> HandlePieces()
    {
        double half = Math.Min(Style.HandleWidth / 2, HandleRoom(f)), middle = f.Width / 2;
        if (Style.Handle is TrayHandle.Plate or TrayHandle.Arch || !FitsPair(f)) return new[] { (middle, half) };
        half = Math.Max(half, LeastPair / 2);
        double own = Style.Handle == TrayHandle.Strap ? 20 : (half - 6) / 2;
        return new[] { (middle - half + own, own), (middle + half - own, own) };
    }

    /// <summary>Plates on the inner wall of a tray. A hand goes through those of both trays, and so keeps the box closed.</summary>
    void AddHandle(TriangleMesh mesh, double depth, double height, double tallest)
    {
        double top = tallest + Style.HandleHeight, high = top - 9;
        foreach (var (middle, half) in HandlePieces())
        {
            bool isPair = FitsPair(f) && Style.Handle is TrayHandle.Twin or TrayHandle.Strap, isArch = Style.Handle == TrayHandle.Arch;
            // The hole for a strap is only as high as that needs.
            double hold = Math.Max(half * .4, half - (Style.Handle == TrayHandle.Strap && isPair ? 6 : isPair ? 10 : 14)), low = Style.Handle == TrayHandle.Strap && isPair ? high - 11 : tallest + 3;
            double slope = Math.Min(16, half / 2), bevel = Math.Min(Math.Min(isArch ? 24 : 13, hold * .7), (high - low) * .8);
            // Below a round top, the hole gets narrower until enough is left around it.
            bool IsBelowArch(double x, double z) => Math.Pow(Math.Max(0, x) / (half - 6), 2.5) + Math.Pow(z / (Style.HandleHeight - 5), 2.5) <= 1;
            for (; isArch && hold > 4 && !(IsBelowArch(hold, high - bevel - tallest) && IsBelowArch(hold - bevel, high - tallest)); hold -= .5) bevel = Math.Min(bevel, hold * .7);
            Outline outline = new() { (middle - half, height - 1), (middle + half, height - 1) };
            outline.AddRange(isArch ? Arch(middle, tallest, half, Style.HandleHeight) : new() { (middle + half, top - slope), (middle + half - slope, top), (middle - half + slope, top), (middle - half, top - slope) });
            Solids.FrontToBack(mesh, outline, new[] { new Outline { (middle - hold, low), (middle + hold, low), (middle + hold, high - bevel), (middle + hold - bevel, high), (middle - hold + bevel, high), (middle - hold, high - bevel) } }, depth - HandleThickness, depth);
        }
    }

    /// <summary>A loose lid that rests on the rim of a tray. A step below keeps it in place.</summary>
    /// <param name="deep">How far it reaches back, which is up to the handle.</param>
    TriangleMesh Lid(BinDesign bin, double deep, double inner)
    {
        // Ridges in the tray need room beside the step.
        double play = project.FoldOut.LidHold == TrayLidHold.Snap ? RidgeOut + .1 : .4, step = Step;
        var mesh = new TriangleMesh();
        double back = HasHandle ? deep - .2 : deep - inner - play;
        var recesses = InnerPlaces(bin);
        if (recesses.Count > 0) back = Math.Min(back, TrayDepth - RecessDepth - RecessWall - .4);
        var below = Rounded(End + play, wall + play, f.Width - End - play, back, Math.Max(.5, corner - wall));
        double radius = Math.Min(corner, deep * .3);
        var plate = new LidPlate(bin.Lid.Finish, below, text);
        plate.AddTo(mesh, Rounded(0, 0, f.Width, deep, radius), (x, y, z) => new(x, y, z), 0, bin.Lid.Thickness);
        Solids.Upright(mesh, below, plate.Through, -step, Overlap);
        if (project.FoldOut.LidHold == TrayLidHold.Snap)
        {
            // Ridges come to lie below those in the tray, and reach .35 mm behind them.
            const double tip = .15, down = RidgeDown + .45;
            double other = TrayDepth - inner;
            // At a hinge, it would be in the way when the lid turns.
            if (HingeOf(bin) is null) AddRidge(mesh, wall + play + Overlap, wall + tip, -down);
            AddRidge(mesh, back - Overlap, other - tip, -down);
        }
        if (HasLatches)
        {
            // Arms with a hook below the catch, and a tab to pull. They bend by a little more than 1 mm.
            void Arm(double from, double to, double wall, int outwards)
            {
                const double gap = .3, arm = 1.4, inside = CatchOut + gap, hook = -CatchDown - gap;
                Outline side = new() { (-1, 0), (1, 0), (inside, -.7), (inside, hook + inside), (gap, hook + gap), (gap, hook), (inside, hook - 2), (inside + 1.5, -16.5), (inside + arm + 1.5, -16.5), (inside + arm, hook - 2), (inside + arm, bin.Lid.Thickness), (-1, bin.Lid.Thickness) };
                var outline = side.ConvertAll(q => (wall + outwards * q.X, q.Y));
                if (Polygons.SignedArea(outline) < 0) outline.Reverse();
                Solids.LeftToRight(mesh, outline, null, from + .5, to - .5);
            }
            if (Style.LidHold == TrayLidHold.Latches && HingeOf(bin) is null) foreach (var (from, to) in LatchPlaces(bin)) Arm(from, to, 0, -1);
            foreach (var (from, to) in recesses)
            {
                Arm(from, to, TrayDepth - RecessDepth, 1);
                // Beside a thick handle, the lid ends before the recess.
                if (deep < TrayDepth - RecessDepth) Solids.Upright(mesh, Outlines.Rectangle(new(from + .7, deep - 1, to - from - 1.4, TrayDepth - RecessDepth + 1.4 - deep)), null, 0, bin.Lid.Thickness);
            }
            // The edge that levers hook over
            if (Style.LidHold == TrayLidHold.Levers && HingeOf(bin) is null)
                foreach (var (mesher, arm, _) in Levers(bin))
                    Solids.LeftToRight(mesh, new() { (1, 0), (1, LeverLid), (-1.6, LeverLid), (-1.6, 1.6), (0, 0) }, null, f.Width / 2 + arm.Middle - mesher.HalfCatch, f.Width / 2 + arm.Middle + mesher.HalfCatch);
        }
        if (HingeOf(bin) is { } hinge) foreach (double u in HingePlaces(bin)) hinge.AddToLid(mesh, LidHinge.Place(HingeSide.Front, FrontMiddle(0)), u);
        // The other tray and the handles are at the back.
        double overhang = Style.LidHold == TrayLidHold.Levers && HingeOf(bin) is null ? bin.Lid.Thickness > LeverLid ? 0 : Math.Min(bin.Lid.Finish.Overhang, 1.6) : bin.Lid.Finish.Overhang;
        if (overhang > 0) LidEdge.AddBand(mesh, new(0, 0, f.Width, deep), radius, bin.Lid.Finish, overhang, 0, bin.Lid.Thickness, (_, y) => y > 0 ? 1 - y : 1);
        return mesh;
    }

    /// <summary>A flat bar with a hole at each end. The first one is at the origin.</summary>
    TriangleMesh Link()
    {
        var mesh = new TriangleMesh();
        var outline = new Outline();
        foreach (var (x, start) in new[] { (LinkLength, -.5), (0.0, .5) })
            outline.AddRange(Enumerable.Range(0, 17).Select(k => (start + k / 16.0) * Math.PI).Select(a => (x + LinkWidth / 2 * Math.Cos(a), LinkWidth / 2 * Math.Sin(a))));
        Solids.Upright(mesh, outline, new[] { Circle(0, 0, ScrewHole), Circle(LinkLength, 0, ScrewHole) }, 0, LinkThickness);
        return mesh;
    }
}
