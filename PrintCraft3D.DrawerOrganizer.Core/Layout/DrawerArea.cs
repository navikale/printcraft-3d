using System.Runtime.CompilerServices;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>The drawer's outline and the part of it that bins may use.</summary>
public sealed class DrawerArea
{
    /// <summary>Corners that turn by less than this belong to a curve.</summary>
    const double CurveTurn = .4;

    sealed class Cached
    {
        public (double, double, FootprintShape?, WallInsets) Key;
        public DrawerArea? Area;
    }
    static readonly ConditionalWeakTable<OrganizerProject, Cached> Cache = new();

    DrawerArea(double width, double depth, FootprintShape? shape, WallInsets insets)
    {
        IsPlain = shape is null or { IsPlain: true };
        var bounds = new Rect2(insets.Left, insets.Front, width - insets.Left - insets.Right, depth - insets.Front - insets.Back);
        Outline = IsPlain ? Outlines.Rectangle(new(0, 0, width, depth)) : shape!.Outline(width, depth);
        // Slanted walls keep a mixture of the clearances of the two sides they face.
        Usable = IsPlain ? Outlines.Rectangle(bounds)
            : Outlines.Clean(Outlines.Offset(Outline, (x, y) => x * x * (x > 0 ? insets.Left : insets.Right) + y * y * (y > 0 ? insets.Front : insets.Back)));
    }

    public static DrawerArea Of(OrganizerProject project)
    {
        var insets = WallInsets.Of(project);
        var key = (project.DrawerWidth, project.DrawerDepth, project.DrawerShape, insets);
        var cached = Cache.GetOrCreateValue(project);
        if (cached.Area is null || !cached.Key.Equals(key)) (cached.Key, cached.Area) = (key, Of(project, insets));
        return cached.Area;
    }

    /// <summary>The area as it was with other insets.</summary>
    public static DrawerArea Of(OrganizerProject project, WallInsets insets) => new(project.DrawerWidth, project.DrawerDepth, project.DrawerShape, insets);

    public bool IsPlain { get; }
    /// <summary>The inside of the drawer walls.</summary>
    public Outline Outline { get; }
    /// <summary>What is left inside the clearances. Empty if the drawer is too narrow for them.</summary>
    public Outline Usable { get; }

    /// <summary>The largest usable part of a rectangle, or an empty outline.</summary>
    public Outline Trim(Rect2 area) => Pieces(area).FirstOrDefault() ?? new();
    /// <summary>All usable parts of a rectangle, largest first.</summary>
    public List<Outline> Pieces(Rect2 area) => Usable.Count < 3 ? new() : Outlines.Clip(Usable, area);

    /// <summary>The usable space along an axis, in the stretch of the drawer where the bin stands.</summary>
    public (double Low, double High) Walls(LayoutAxis axis, Bin bin) =>
        Between(Usable, axis, axis.Other.Start(bin), axis.Other.End(bin), (axis.Start(bin) + axis.End(bin)) / 2);

    /// <summary>The drawer walls themselves, on a line through the middle of a bin.</summary>
    public (double Low, double High) OuterWalls(LayoutAxis axis, Bin bin)
    {
        double middle = (axis.Other.Start(bin) + axis.Other.End(bin)) / 2;
        return Between(Outline, axis, middle, middle, (axis.Start(bin) + axis.End(bin)) / 2);
    }

    (double Low, double High) Between(Outline outline, LayoutAxis axis, double from, double to, double through)
    {
        if (outline.Count < 3) return default;
        if (IsPlain) return axis == LayoutAxis.X ? (outline[0].X, outline[2].X) : (outline[0].Y, outline[2].Y);
        var whole = Polygons.Bounds(outline);
        // A bin that only touches the corner of a step is not behind it.
        double slack = Math.Min(.5, (to - from) / 4);
        (from, to) = to - from < .1 ? (from - .05, to + .05) : (from + slack, to - slack);
        var strip = axis == LayoutAxis.X ? new Rect2(whole.X - 1, from, whole.Width + 2, to - from) : new Rect2(from, whole.Y - 1, to - from, whole.Height + 2);
        var spans = Outlines.Clip(outline, strip).Select(o => Polygons.Bounds(o)).Select(b => (Low: axis.Start(b), High: axis.End(b))).ToList();
        return spans.Count == 0 ? (axis.Start(whole), axis.End(whole)) : spans.MinBy(s => through < s.Low ? s.Low - through : through > s.High ? through - s.High : 0);
    }

    /// <summary>Coordinates of the corners, where bins can line up. Curves have none.</summary>
    public (List<double> Xs, List<double> Ys) CornerLines()
    {
        var (xs, ys) = (new List<double>(), new List<double>());
        for (int i = 0; i < Usable.Count; i++)
        {
            var (a, b, c) = (Usable[(i + Usable.Count - 1) % Usable.Count], Usable[i], Usable[(i + 1) % Usable.Count]);
            double turn = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
            if (Math.Abs(turn) < CurveTurn * Outlines.Length(a, b) * Outlines.Length(b, c)) continue;
            xs.Add(b.X);
            ys.Add(b.Y);
        }
        return (xs, ys);
    }
}
