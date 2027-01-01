using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Domain;

/// <summary>Keeps every value within what can be built and printed.</summary>
public static class ProjectLimits
{
    const int MostStrokes = 400, MostLines = 60, MostCuts = 60;

    public static TraceProject Apply(TraceProject p)
    {
        var block = p.Block ?? new();
        // Older files have a clearance for each thing, and none for exact pockets.
        double clearance = Clamp(block.Clearance ?? (p.Items ?? Array.Empty<TracedItem>()).Where(i => i is { IsDrawn: false }).Select(i => i.Clearance).DefaultIfEmpty(TraceBlock.UsualClearance).Max(), 0, 10);
        // Older files had three walls. The one that counts is the one that gives the block its form, so it stays as it was.
        double wall = block.Margin is { } margin && block.Width < 1 && block.Depth < 1 && !(p.Items ?? Array.Empty<TracedItem>()).Any(i => i?.YieldsTo?.Count > 0) ? margin + Math.Max(0, block.Bevel) : block.Wall;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = (p.Items ?? Array.Empty<TracedItem>()).Where(i => i is not null && IsArea(i.Edge)).Take(TracedInset.MostPockets).Select(i =>
        {
            string wanted = string.IsNullOrWhiteSpace(i.Name) ? "Tool" : i.Name.Trim(), name = wanted, stem = wanted.TrimEnd("0123456789".ToCharArray()).TrimEnd();
            for (int k = 2; !used.Add(name); k++) name = $"{(stem.Length > 0 ? stem : wanted)} {k}";
            bool isExact = i.IsDrawn && (i.IsExact || block.Clearance is null && i.Clearance == 0);
            return Apply(i) with { Name = name, IsExact = isExact, Clearance = isExact ? 0 : clearance };
        }).ToArray();
        // Numbers are given once, and those that are used twice belong to the first.
        int next = items.Select(i => i.Id).Append(0).Max();
        var known = new HashSet<int>();
        items = items.Select(i => i.Id > 0 && known.Add(i.Id) ? i : i with { Id = ++next }).ToArray();
        items = items.Select(i => i with
        {
            Group = i.Group > 0 && items.Count(o => o.Group == i.Group) > 1 ? i.Group : 0,
            YieldsTo = (i.YieldsTo ?? Array.Empty<int>()).Where(id => id != i.Id && known.Contains(id)).Distinct().ToArray()
        }).ToArray();
        // An opening between two things goes when they are no longer merged.
        items = items.Where(i => i.Joins is not { } joined || i.Group > 0 && joined.Count == 2 && joined.All(id => items.Any(o => o.Id == id && o.Joins is null && o.Group == i.Group))).ToArray();
        var settled = p with
        {
            Printer = p.Printer is { } printer ? new() { Width = Clamp(printer.Width, 50, 2000), Depth = Clamp(printer.Depth, 50, 2000), Height = Clamp(printer.Height, 20, 2000) } : new(), Split = Apply(p.Split ?? new()),
            Name = string.IsNullOrWhiteSpace(p.Name) ? "Untitled" : p.Name.Trim(), Photo = p.Photo ?? "", Trace = Apply(p.Trace ?? new()), Items = items,
            Block = block with
            {
                Width = block.Width < 1 ? 0 : Clamp(block.Width, 15, 1000), Depth = block.Depth < 1 ? 0 : Clamp(block.Depth, 15, 1000), Height = block.Height < 1 ? 0 : Clamp(block.Height, 4, 200), Floor = Clamp(block.Floor, .8, 50),
                CornerRadius = Clamp(block.CornerRadius, 0, 50), PocketRadius = Clamp(block.PocketRadius, 0, 30), Margin = null, Gap = null, Wall = Clamp(wall, .8, 60), Bevel = block.Bevel < .1 ? 0 : Clamp(block.Bevel, .2, 4), Text = (block.Text ?? "").Trim(),
                Clearance = clearance, CaptionStyle = Enum.IsDefined(block.CaptionStyle) ? block.CaptionStyle : default, CaptionSide = Enum.IsDefined(block.CaptionSide) ? block.CaptionSide : default, CaptionAt = Clamp(double.IsFinite(block.CaptionAt) ? block.CaptionAt : 0, -1000, 1000), CaptionSize = Clamp(block.CaptionSize, 2.5, 30)
            }
        };
        // Tools are as high as the box. What was changed by hand keeps its size when the box changes.
        double height = Clamp(Geometry.TraceModelBuilder.HeightOf(settled), .5, 200);
        return settled with { Items = settled.Items.Select(i => i.IsDrawn || i.IsEdited ? i : i with { Thickness = height, IsWideOnTop = false }).ToArray() };
    }

    static SplitDesign Apply(SplitDesign s) => s with
    {
        Mode = Enum.IsDefined(s.Mode) ? s.Mode : default, Link = SideLink.Limited(s.Link ?? new SplitDesign().Link) with { IsFlat = false, JointWall = 0 }, Joints = Math.Clamp(s.Joints, 0, 12),
        Cuts = (s.Cuts ?? Array.Empty<BoxCut>()).Where(c => c is not null && double.IsFinite(c.At) && (c.Beside is not { } b || double.IsFinite(b))).Take(MostCuts).Select(c => c with { At = Math.Round(c.At, 2), Beside = c.Beside is { } b ? Math.Round(b, 2) : null }).ToArray()
    };

    static TraceSettings Apply(TraceSettings t)
    {
        var paper = t.Paper ?? new();
        return t with
        {
            Paper = paper with { Size = Enum.IsDefined(paper.Size) ? paper.Size : new Paper().Size, CustomWidth = Clamp(paper.CustomWidth, 30, 1500), CustomHeight = Clamp(paper.CustomHeight, 30, 1500) },
            Corners = t.Corners is { Count: 8 } corners && corners.All(double.IsFinite) ? corners.Select(c => Math.Round(Math.Clamp(c, -.5, 1.5), 6)).ToArray() : new TraceSettings().Corners,
            Sensitivity = Clamp(t.Sensitivity, 0, 100), LeastSize = Clamp(t.LeastSize, 2, 100), CameraHeight = t.CameraHeight < 1 ? 0 : Clamp(t.CameraHeight, 100, 5000),
            Strokes = (t.Strokes ?? Array.Empty<Stroke>()).Where(s => s?.Points is { Count: >= 2 } points && points.All(double.IsFinite)).TakeLast(MostStrokes).Select(s => s with { Width = Clamp(s.Width, .5, 60) }).ToArray()
        };
    }

    static TracedItem Apply(TracedItem i) => i with
    {
        Kept = (i.Kept ?? Array.Empty<IReadOnlyList<IReadOnlyList<double>>>()).Where(a => a is not null).Take(TracedInset.MostPockets).Select(a => (IReadOnlyList<IReadOnlyList<double>>)a.Where(IsArea).ToArray()).Where(a => a.Count > 0).ToArray(),
        Holes = (i.Holes ?? Array.Empty<IReadOnlyList<double>>()).Where(IsArea).ToArray(), Style = Enum.IsDefined(i.Style) ? i.Style : default, Use = Enum.IsDefined(i.Use) ? i.Use : default, Form = i.Form is { } form && Enum.IsDefined(form) && i.IsDrawn ? form : null,
        Straight = i.Straight & StraightSides.All, StraightTurn = (i.Straight & StraightSides.All) == 0 ? 0 : Math.Round(Clamp(i.StraightTurn, -45, 45), 1),
        StraightLines = (i.StraightLines ?? Array.Empty<StraightLine>()).Where(l => l is not null && new[] { l.FromX, l.FromY, l.ToX, l.ToY }.All(double.IsFinite)).TakeLast(MostLines).ToArray(),
        Smoothing = Clamp(i.Smoothing, 0, 10), GapWidth = Clamp(i.GapWidth, 0, 40), Thickness = Clamp(i.Thickness, .5, 200), Depth = Clamp(i.Depth < .5 ? TracedItem.UsualDepth(Clamp(i.Thickness, .5, 200)) : i.Depth, 1, 180),
        X = Clamp(i.X, -2000, 2000), Y = Clamp(i.Y, -2000, 2000), Turn = double.IsFinite(i.Turn) ? Math.Round((i.Turn % 360 + 360) % 360, 2) : 0,
        Grabs = (i.Grabs ?? Array.Empty<FingerGrab>()).Where(g => g is not null).Take(TracedInset.MostGrabs).Select(FingerGrabs.Limited).ToArray()
    };

    static bool IsArea(IReadOnlyList<double>? points) => points is { Count: >= 6 and <= 20000 } && points.All(double.IsFinite) && Polygons.Area(TracedInset.ToOutline(points)) >= 4;
    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
}
