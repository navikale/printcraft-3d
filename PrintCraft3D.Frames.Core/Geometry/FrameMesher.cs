using PrintCraft3D.Geometry;

namespace PrintCraft3D.Frames.Geometry;

/// <summary>Builds the parts of one frame as closed solids. They lie on their back, with the front up, and in their places to each other.</summary>
sealed class FrameMesher
{
    /// <summary>Layers reach this far into each other.</summary>
    const double Overlap = .2;
    const double TextHeight = .8;

    readonly FrameLayout l;
    readonly ITextOutlines text;
    readonly Outline face;
    FrameDesign F => l.F;

    public FrameMesher(FrameLayout layout, ITextOutlines text) => (l, this.text, face) = (layout, text, layout.FaceLine());

    static TriangleMesh Solid(Outline outline, IEnumerable<Outline>? holes, double from, double to)
    {
        var mesh = new TriangleMesh();
        Solids.Upright(mesh, outline, holes, from, to);
        return mesh;
    }

    // ---- The frame

    /// <summary>The frame in its pieces, with lettering last.</summary>
    public List<PartMesh> Frame()
    {
        var seams = l.Seams;
        if (seams.Count == 0) return new() { Piece(null) };
        return Enumerable.Range(0, seams.Count).Select(i =>
        {
            double from = seams[i], to = seams[(i + 1) % seams.Count];
            return Piece((from, to > from ? to : to + l.Edge.Length));
        }).ToList();
    }

    PartMesh Piece((double From, double To)? span)
    {
        var mesh = new TriangleMesh();
        AddFront(mesh, span);
        AddBack(mesh, span);
        AddRidges(mesh, span);
        AddPattern(mesh, span);
        int textStart = mesh.Vertices.Count;
        if (l.Label is not null && !F.HasLooseLetters && (span is not { } s || Holds(s, 0)))
            foreach (var (outline, holes) in Letters())
                Solids.Upright(mesh, outline, holes, FaceLow - .3, FaceHigh + TextHeight);
        return new(mesh, textStart);
    }

    bool Holds((double From, double To) s, double way)
    {
        double length = l.Edge.Length;
        way -= length * Math.Floor((way - s.From) / length);
        return way <= s.To;
    }

    /// <summary>Indices of the points between two places on the way, with both ends.</summary>
    List<int> Between(double from, double to)
    {
        int n = l.Edge.Points.Count, last = l.Edge.IndexOf(to);
        var result = new List<int> { l.Edge.IndexOf(from) };
        while (result[^1] != last) result.Add((result[^1] + 1) % n);
        return result;
    }

    /// <summary>The front with the lip, swept around the opening.</summary>
    void AddFront(TriangleMesh mesh, (double From, double To)? span)
    {
        double bottom = l.BackTop - Overlap;
        var section = new Outline();
        if (F.HasRebate) section.AddRange(new[] { (l.BandInset, l.Rebate), (l.BandInset, bottom) });
        else section.Add((F.Face, bottom));
        section.Add((0, bottom));
        section.AddRange(face);
        if (F.HasRebate) section.Add((F.Face, l.LipBottom));
        section = Polygons.RemoveDuplicateVertices(section);
        if (span is not { } s)
        {
            Solids.Tube(mesh, section.ConvertAll(q => l.Edge.Ring(q.X).ConvertAll(p => new V3(p.X, p.Y, q.Y))));
            return;
        }
        var stations = Between(s.From + FrameLayout.Seam, s.To - FrameLayout.Seam);
        Solids.Sweep(mesh, section, (inset, z, k) =>
        {
            var (x, y) = l.Edge.Ring(inset)[stations[(int)Math.Round(k)]];
            return new(x, y, z);
        }, 0, stations.Count - 1, stations.Count - 1);
    }

    /// <summary>The layer behind the front, with its pockets. Where its pockets change, a new solid begins.</summary>
    void AddBack(TriangleMesh mesh, (double From, double To)? span)
    {
        bool hasKeys = l.HasKeys && l.Seams.Count > 0, hasSides = l.SideKeys.Count > 0;
        var levels = l.Pockets.SelectMany(p => new[] { p.From, p.To }).Append(0).Append(l.BackTop);
        if (hasKeys || hasSides) levels = levels.Append(l.KeyDepth);
        var steps = levels.Where(z => z <= l.BackTop).Select(z => Math.Round(z, 4)).Distinct().OrderBy(z => z).ToList();
        for (int i = 0; i + 1 < steps.Count; i++)
        {
            double low = steps[i], high = steps[i + 1], middle = (low + high) / 2;
            bool isKeyed = middle < l.KeyDepth;
            var pockets = l.Pockets.Where(p => p.From < middle && p.To > middle).Select(p => p.Edge).ToList();
            foreach (var (outline, hole) in Bands(span, hasKeys && isKeyed, hasSides && isKeyed))
            {
                var holes = pockets.Where(p => Outlines.Contains(outline, p[0])).ToList();
                if (hole is not null) holes.Insert(0, hole);
                // Each layer goes on a little into the next one, so they are joined.
                Solids.Upright(mesh, outline, holes, low, high + (i + 2 < steps.Count ? Overlap : 0));
            }
        }
    }

    /// <summary>The areas of the back layer, between seams and the ways out of cables.</summary>
    IEnumerable<(Outline, Outline? Hole)> Bands((double From, double To)? span, bool isKeyed, bool hasSides)
    {
        var (outer, inner, length) = (l.Edge.Points, l.Edge.Ring(l.BandInset), l.Edge.Length);
        if (span is null && l.Gaps.Count == 0)
        {
            yield return (Outside(Enumerable.Range(0, outer.Count)), l.Edge.Inside(l.BandInset));
            yield break;
        }
        var (from, to) = span is { } s ? (s.From + FrameLayout.Seam, s.To - FrameLayout.Seam) : (l.Gaps[0].Way + l.Gaps[0].Half, l.Gaps[0].Way - l.Gaps[0].Half + length);
        var ends = new List<(double From, double To, bool IsSeamFirst, bool IsSeamLast)>();
        double at = from;
        bool isSeam = span is not null;
        if (span is { } whole)
            foreach (var gap in l.Gaps.Where(g => Holds(whole, g.Way)).Select(g => g with { Way = g.Way - length * Math.Floor((g.Way - whole.From) / length) }).OrderBy(g => g.Way))
            {
                ends.Add((at, gap.Way - gap.Half, isSeam, false));
                (at, isSeam) = (gap.Way + gap.Half, false);
            }
        ends.Add((at, to, isSeam, span is not null));
        foreach (var (first, last, isSeamFirst, isSeamLast) in ends)
        {
            var points = Between(first, last);
            var area = Outside(points);
            if (isKeyed && isSeamLast) area.AddRange(Notch(span!.Value.To, -1));
            area.AddRange(Enumerable.Reverse(points).Select(i => inner[i]));
            if (isKeyed && isSeamFirst) area.AddRange(Enumerable.Reverse(Notch(span!.Value.From, 1)));
            yield return (Polygons.RemoveDuplicateVertices(area), null);
        }

        Outline Outside(IEnumerable<int> points)
        {
            var result = new Outline();
            var starts = hasSides ? l.SideKeys.ToDictionary(k => l.Edge.IndexOf(k - FrameLayout.SideKeyWide / 2), k => k) : new();
            foreach (int i in points)
            {
                result.Add(outer[i]);
                if (!starts.TryGetValue(i, out double way)) continue;
                var beside = l.Edge.Beside(way);
                result.Add(beside(-FrameLayout.SideKeyWide, l.SideKeyLength));
                result.Add(beside(FrameLayout.SideKeyWide, l.SideKeyLength));
            }
            return result;
        }

        // From the outer edge inwards.
        Outline Notch(double seam, int side)
        {
            var beside = l.Edge.Beside(seam);
            double middle = l.BandInset / 2, wide = l.KeyWide, neck = wide / 2;
            return new() { beside(side * FrameLayout.Seam, middle - neck), beside(side * FrameLayout.KeyLength, middle - wide), beside(side * FrameLayout.KeyLength, middle + wide), beside(side * FrameLayout.Seam, middle + neck) };
        }
    }

    /// <summary>Small ridges in the wall behind the back, over which it snaps.</summary>
    void AddRidges(TriangleMesh mesh, (double From, double To)? span)
    {
        double far = FrameLayout.RidgeOf(F), z = l.Levels.Back - far - .1, root = .3;
        if (!F.HasRebate) return;
        var section = new Outline { (l.BandInset - root, z - far - root), (l.BandInset + far, z), (l.BandInset - root, z + far + root) };
        foreach (var ridge in l.Ridges.Where(r => span is not { } s || Holds(s, r.Way)))
        {
            const int pieces = 6;
            var beside = l.Edge.Beside(ridge.Way);
            Solids.Sweep(mesh, section, (inset, up, along) =>
            {
                // The ends stay square on straight sides, and follow curves.
                var (x, y) = beside(along, inset);
                if (l.F.Shape is not (FrameShape.Rectangle or FrameShape.Polygon)) (x, y) = l.Edge.At(ridge.Way + along, inset);
                return new(x, y, up);
            }, -ridge.Half, ridge.Half, pieces);
        }
    }

    void AddPattern(TriangleMesh mesh, (double From, double To)? span)
    {
        var p = F.Pattern;
        if (!p.IsRelief) return;
        double length = l.Edge.Length, least = 1 + (F.Profile is FaceProfile.Round or FaceProfile.Classic ? F.Face * .08 : F.Profile == FaceProfile.Flat ? face[^1].X - face[^2].X : 0), from = Math.Max(least, p.Bottom), to = F.Face - Math.Max(least, p.Top);
        var taken = new List<Rect2>();
        // The rest of the way, which begins within its first round.
        if (span is { } s) taken.Add(new(s.To - .2 - length * Math.Round(s.To / length), -1e4, length - (s.To - s.From) + .4, 2e4));
        if (l.Label is { } label)
        {
            double half = LabelWidth / 2 + 1.5;
            taken.Add(new(-half, -1e4, 2 * half, 2e4));
        }
        WallRelief.AddTo(mesh, p, length, from, _ => to, taken, (u, inset, height) =>
        {
            var (x, y) = l.Edge.At(u, inset);
            return new(x, y, FrameLayout.FaceAt(face, inset) + height);
        });
    }

    // ---- Lettering

    double FaceLow => Enumerable.Range(0, 21).Min(k => FaceUnderLabel(k / 20.0));
    double FaceHigh => Enumerable.Range(0, 21).Max(k => FaceUnderLabel(k / 20.0));
    double FaceUnderLabel(double share) => FrameLayout.FaceAt(face, l.Label!.Value.Y - l.Bounds.Y + share * l.Label.Value.Height);

    double LabelWidth
    {
        get
        {
            var points = Fitted(F.Label, l.Label!.Value).SelectMany(o => o).ToList();
            return points.Count == 0 ? 0 : 2 * points.Max(q => Math.Abs(q.X));
        }
    }
    List<Outline> Fitted(string words, Rect2 area) => Lettering.Fitted(text.Outline(words), area);
    List<(Outline Outline, List<Outline> Holes)> Letters() => Lettering.Grouped(Fitted(F.Label, l.Label!.Value));

    public TriangleMesh? LooseLetters()
    {
        if (l.Label is null || !F.HasLooseLetters) return null;
        var mesh = new TriangleMesh();
        foreach (var (outline, holes) in Letters()) Solids.Upright(mesh, outline, holes, FaceHigh, FaceHigh + 1.6);
        return mesh.Vertices.Count == 0 ? null : mesh;
    }

    // ---- What is in the frame

    /// <summary>The outline of the content, as large as was entered.</summary>
    Outline Filling => l.Edge.Inside(FrameLayout.GrowthOf(F));
    Outline Opening => l.Edge.Inside(F.Face);

    /// <summary>The picture, the canvas or the glass alone, which are not printed.</summary>
    public TriangleMesh? Sheet() => F.Content switch
    {
        FrameContent.Picture => Solid(Filling, null, l.Levels.Sheet, l.Levels.Sheet + F.ContentThickness),
        FrameContent.Canvas => Solid(Filling, null, l.BackTop, l.BackTop + F.ContentThickness),
        FrameContent.Open when F.Back == BackKind.Ring => Solid(Filling, null, l.Levels.Sheet, l.Levels.Sheet + .3),
        _ => null
    };

    public TriangleMesh? Back()
    {
        if (!F.HasRebate || F.HasFace || F.Back is BackKind.None or BackKind.Bought) return null;
        return Solid(Filling, F.Back == BackKind.Ring ? new[] { Opening } : null, l.Levels.Back, l.Levels.Back + F.BackThickness);
    }
    /// <summary>A back that is cut from something else.</summary>
    public TriangleMesh? BoughtBack() => F.HasRebate && !F.HasFace && F.Back == BackKind.Bought ? Solid(Filling, null, l.Levels.Back, l.Levels.Back + F.BackThickness) : null;

    /// <summary>Keeps the glass away from what is behind it.</summary>
    public TriangleMesh? Spacer() => F.HasRebate && F.Space > 0 ? Solid(Filling, new[] { Opening }, l.Levels.Spacer, l.Levels.Spacer + F.Space) : null;

    public TriangleMesh? Mat(List<string> notes)
    {
        if (!FrameLayout.HasMat(F)) return null;
        var m = F.Mat;
        var (opening, b) = (Opening, Polygons.Bounds(Opening));
        double bevel = m.Thickness * .6, width = (b.Width - 2 * m.Margin - (m.Columns - 1) * m.Gap) / m.Columns, height = (b.Height - 2 * m.Margin - (m.Rows - 1) * m.Gap) / m.Rows;
        var windows = new List<(Outline, Outline)>();
        int left = 0;
        for (int row = 0; row < m.Rows; row++)
            for (int column = 0; column < m.Columns; column++)
            {
                if (width < 5 || height < 5) { left++; continue; }
                var area = new Rect2(b.X + m.Margin + column * (width + m.Gap), b.Y + m.Margin + row * (height + m.Gap), width, height);
                Outline Window(double by) => m.Window == MatWindow.Oval ? Outlines.Ellipse(area.Inflate(by)) : Outlines.Rectangle(area.Inflate(by));
                var wide = Window(Math.Min(bevel, m.Gap / 2 - .4));
                if (m.Margin < bevel ? !Outlines.Surrounds(Filling, wide) : !Outlines.Surrounds(opening, wide)) { left++; continue; }
                windows.Add((Window(0), wide));
            }
        if (left > 0) notes.Add($"There is no room for {(left == 1 ? "a window" : $"{left} windows")} of the mat. Make its margins smaller, or take fewer windows.");
        var mesh = new TriangleMesh();
        Solids.Bevelled(mesh, Filling, Array.Empty<Outline>(), windows, l.Levels.Mat, l.Levels.Mat + m.Thickness, bevel);
        return mesh;
    }

    static readonly string[] Roman = { "XII", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI" };

    /// <summary>Middle of the dial, and the distance from it to the opening.</summary>
    (double X, double Y, double Radius) DialPlace()
    {
        var opening = Opening;
        double Reach(double x, double y) => Outlines.Contains(opening, (x, y)) ? Enumerable.Range(0, opening.Count).Min(i => Outlines.DistanceToSegment((x, y), opening[i], opening[(i + 1) % opening.Count])) : 0;
        var b = Polygons.Bounds(opening);
        // The shapes are the same on the left and the right.
        double y = Enumerable.Range(20, 61).Select(k => b.Y + b.Height * k / 100).OrderByDescending(v => Math.Round(Reach(0, v), 2)).ThenBy(v => Math.Abs(v - b.Y - b.Height / 2)).First();
        return (0, y, Reach(0, y));
    }

    /// <summary>The dial of a clock or the plate of a sign, with what is raised on it last.</summary>
    public PartMesh? FacePlate(List<string> notes)
    {
        if (!F.HasFace) return null;
        double low = l.Levels.Back, high = low + F.BackThickness;
        var mesh = new TriangleMesh();
        if (F.Content == FrameContent.Sign)
        {
            mesh.Append(Solid(Filling, null, low, high));
            int first = mesh.Vertices.Count;
            var area = SignArea();
            bool hasLine = F.SignLine.Length > 0, hasText = F.SignText.Length > 0;
            double line = hasText ? .28 : 1;
            if (hasText) Raise(F.SignText, hasLine ? area with { Y = area.Y + area.Height * .36, Height = area.Height * .64 } : area);
            if (hasLine) Raise(F.SignLine, area with { Height = area.Height * line });
            return new(mesh, first);
        }
        var (cx, cy, reach) = DialPlace();
        mesh.Append(Solid(Filling, new[] { Outlines.Ellipse(new(cx - F.ShaftHole / 2, cy - F.ShaftHole / 2, F.ShaftHole, F.ShaftHole), 48) }, low, high));
        int textStart = mesh.Vertices.Count;
        double radius = reach - 2, size = Math.Min(F.MarkHeight, radius * .36);
        if (size < F.MarkHeight - .5 && F.Marks is not (DialMarks.None or DialMarks.Bars)) notes.Add($"The numbers of the dial are only {size:0.#} mm high, to fit into it.");
        // Numbers beside each other must not touch, and all are as high as the widest one can be.
        double wide = Math.Min(size * 1.5, radius * .4);
        string Words(int hour) => F.Marks == DialMarks.Roman ? Roman[hour] : (hour == 0 ? 12 : hour).ToString();
        if (F.Marks is not (DialMarks.None or DialMarks.Bars)) size = Enumerable.Range(0, 12).Select(h => Fitted(Words(h), new(-wide / 2, 0, wide, size)).SelectMany(o => o).ToList()).Where(o => o.Count > 0).Select(o => Polygons.Bounds(o).Height).DefaultIfEmpty(size).Min();
        for (int hour = 0; hour < 12 && F.Marks != DialMarks.None; hour++)
        {
            var (sin, cos) = Math.SinCos(hour * Math.PI / 6);
            bool isQuarter = hour % 3 == 0;
            if (F.Marks is DialMarks.Numbers or DialMarks.Roman || F.Marks == DialMarks.Quarters && isQuarter)
            {
                string words = Words(hour);
                var letters = Fitted(words, new(-wide / 2, -size / 2, wide, size)).SelectMany(o => o).ToList();
                if (letters.Count == 0) continue;
                double at = radius;
                while (at > 0 && letters.Any(q => Outlines.Length(q, (-at * sin, -at * cos)) > radius)) at -= .25;
                Raise(words, new(cx + at * sin - wide / 2, cy + at * cos - size / 2, wide, size));
                continue;
            }
            double length = Math.Min(size, radius * .2) * (isQuarter ? 1 : .7), half = Math.Max(.8, radius * (isQuarter ? .025 : .015));
            var bar = new[] { (-half, radius - length), (half, radius - length), (half, radius), (-half, radius) }.Select(q => (cx + q.Item1 * cos + q.Item2 * sin, cy - q.Item1 * sin + q.Item2 * cos)).ToList();
            Solids.Upright(mesh, bar, null, high - Overlap, high + TextHeight);
        }
        return new(mesh, textStart);

        void Raise(string words, Rect2 area)
        {
            foreach (var (outline, holes) in Lettering.Grouped(Fitted(words, area))) Solids.Upright(mesh, outline, holes, high - Overlap, high + TextHeight);
        }
    }

    /// <summary>The largest part of the opening with room for text.</summary>
    Rect2 SignArea()
    {
        var opening = Opening;
        var b = Polygons.Bounds(opening);
        double shift = F.Shape is FrameShape.Heart or FrameShape.Arch ? b.Height * (F.Shape == FrameShape.Heart ? .08 : -.08) : 0;
        for (double share = .88; share > .2; share -= .04)
        {
            double w = b.Width * share, h = Math.Min(b.Height * share, w * 1.2);
            var area = new Rect2(-w / 2, b.Y + b.Height / 2 - h / 2 + shift, w, h);
            if (Outlines.Rectangle(area).All(q => Outlines.Contains(opening, q))) return area;
        }
        return new(-b.Width * .1, b.Y + b.Height * .4, b.Width * .2, b.Height * .2);
    }

    /// <summary>Hands that show ten past ten. They come with the movement.</summary>
    public TriangleMesh? Hands()
    {
        if (F.Content != FrameContent.Clock) return null;
        var (cx, cy, reach) = DialPlace();
        double z = l.Levels.Back + F.BackThickness + TextHeight + .4;
        var mesh = new TriangleMesh();
        foreach (var (hour, length, half, up) in new[] { (10.17, .45, .03, 0.0), (2.0, .68, .02, .6) })
        {
            var (sin, cos) = Math.SinCos(hour * Math.PI / 6);
            var bar = new[] { (-half, -.1), (half, -.1), (half * .5, length), (-half * .5, length) }.Select(q => (cx + reach * (q.Item1 * cos + q.Item2 * sin), cy + reach * (-q.Item1 * sin + q.Item2 * cos))).ToList();
            Solids.Upright(mesh, bar, null, z + up, z + up + .5);
        }
        Solids.Upright(mesh, Outlines.Ellipse(new(cx - reach * .05, cy - reach * .05, reach * .1, reach * .1), 32), null, z - .4, z + 1.4);
        return mesh;
    }

    // ---- Loose parts

    static Outline Bow(double length, double wide, double neck) => Outlines.Offset(new() { (-length, -wide), (0, -neck), (length, -wide), (length, wide), (0, neck), (-length, wide) }, .15);

    /// <summary>The keys between pieces, lying as they are printed, with their places.</summary>
    public IEnumerable<(TriangleMesh Printed, TriangleMesh Placed)> Keys()
    {
        if (!l.HasKeys) yield break;
        var bow = Bow(FrameLayout.KeyLength, l.KeyWide, l.KeyWide / 2);
        foreach (double seam in l.Seams) yield return Key(bow, l.Edge.Beside(seam), l.BandInset / 2);
    }

    /// <summary>The key to the neighbor at the right.</summary>
    /// <param name="gap">Between the frames.</param>
    public (TriangleMesh Printed, TriangleMesh Placed)? SideKey(double gap)
    {
        if (l.SideKeys.Count == 0) return null;
        // It lies across the edge, while the others lie along it.
        var bow = Bow(l.SideKeyLength, FrameLayout.SideKeyWide, FrameLayout.SideKeyWide / 2);
        var beside = l.Edge.Beside(l.SideKeys[0]);
        return Key(bow, (across, along) => beside(-along, -across), 0, gap / 2);
    }

    (TriangleMesh, TriangleMesh) Key(Outline bow, Func<double, double, (double X, double Y)> beside, double inset, double shift = 0) =>
        (Solid(bow, null, 0, l.KeyDepth - .3), Solid(bow.ConvertAll(q => beside(q.X + shift, q.Y + inset)), null, 0, l.KeyDepth - .3));

    public const double ButtonThickness = 2.4;
    /// <summary>A button that turns on a screw and holds the back, with its place.</summary>
    public IEnumerable<(TriangleMesh Printed, TriangleMesh Placed)> Buttons()
    {
        double reach = FrameLayout.ScrewInset + F.Clearance + 5, r = FrameLayout.ButtonHalf;
        var outline = Enumerable.Range(0, 17).Select(k => Math.PI + Math.PI * k / 16).Select(a => (r * Math.Cos(a), r * Math.Sin(a))).Concat(Enumerable.Range(0, 17).Select(k => Math.PI * k / 16).Select(a => (r * Math.Cos(a), reach + r * Math.Sin(a)))).ToList();
        var hole = Outlines.Ellipse(new(-1.7, -1.7, 3.4, 3.4), 24);
        foreach (double way in l.Buttons)
        {
            var beside = l.Edge.Beside(way);
            Outline Placed(Outline o) => o.ConvertAll(q => beside(q.X, q.Y + l.BandInset - FrameLayout.ScrewInset));
            yield return (Solid(outline, new[] { hole }, 0, ButtonThickness), Solid(Placed(outline), new[] { Placed(hole) }, -ButtonThickness - .1, -.1));
        }
    }

    /// <summary>A stand with a slot that leans back. It is built where it stands, with the front towards negative Y.</summary>
    public TriangleMesh? Stand()
    {
        if (F.Mount != MountKind.Stand) return null;
        const double play = .4, cheek = 3.5, plate = 4;
        double lean = F.Lean * Math.PI / 180, tan = Math.Tan(lean), half = l.StandHalf, floor = FrameLayout.StandFloor, slot = (F.Depth + play) / Math.Cos(lean), height = l.Bounds.Height;
        double grip = Math.Min(F.Content == FrameContent.Canvas ? 6 : F.Face * .5, 9), behind = Math.Min(16, height * .2);
        // The back of the frame stands at Y = 0, and its edge below is not level but tilted. The slot is a little deeper for that.
        double back = play / 2 / Math.Cos(lean), front = back - slot;
        // The outline below is a curve on round frames. Its own corners are among the places, because a straight line between two places would cut into it.
        var xs = Enumerable.Range(0, 41).Select(k => half * (k / 20.0 - 1)).Concat(l.Edge.Points.Where(p => Math.Abs(p.X) < half && Math.Abs(p.Y - l.Bounds.Y - l.Rise(p.X)) < .01).Select(p => p.X)).Order().ToList();
        xs = xs.Where((x, i) => i == 0 || x - xs[i - 1] > 1e-6).ToList();
        double Lowest(double x) => floor - .1 + (l.Rise(x) is var rise && rise < .01 ? 0 : (rise - .2) * Math.Cos(lean));
        Outline Area(double from, double above) => xs.Select(x => (x, Lowest(x) + above)).Reverse().Prepend((half, from)).Prepend((-half, from)).ToList();
        var mesh = new TriangleMesh();
        void Add(Outline area, double nearest, double farthest) => Solids.Prism(mesh, Outlines.Clean(area, .001), null, (x, z, d) => new(x, -d + (z - floor) * tan, z), -farthest, -nearest);
        Add(Area(0, 0), front - cheek, back + cheek);
        Add(Area(0, grip), front - cheek, front);
        Add(Area(0, behind), back, back + cheek);
        // A foot keeps it from tipping over backwards.
        double reach = Math.Max(20, height * (.12 + .75 * tan));
        Solids.Upright(mesh, Outlines.Rectangle(Rect2.Between((-half, front - cheek - floor * tan - 6), (half, reach))), null, 0, plate);
        return mesh;
    }
}
