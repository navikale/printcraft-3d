using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ToolViews;

/// <summary>
/// Picks dividers and groups of cells in a 3D view, and drags them. A click picks, and a drag moves what it begins on.
/// The view still turns when a drag begins anywhere else, also on cells that fill their block and so cannot move.
/// </summary>
sealed class InsideMarks : FrameworkElement
{
    /// <summary>How far the mouse moves before it drags, and how far beside a thin divider it still takes it, in pixels.</summary>
    const double Still = 4, Reach = 7;

    readonly Func<Point3D, Point?> project;
    readonly Func<Point, double, Point?> onPlane;
    readonly Func<Point, (Point3D At, int Owner)?> hit;
    readonly IUnitPreferences units;
    readonly InsidePick pick;
    IReadOnlyList<(InsideItem Item, Vector3D Shift)> items = Array.Empty<(InsideItem, Vector3D)>();
    InsideId? hovered;
    readonly Dictionary<InsideItem, bool> movable = new(ReferenceEqualityComparer.Instance);
    (InsideItem Item, Vector3D Shift, Point From, double Height)? drag;
    Point pressed;
    bool hasMoved;
    InsideStep? step;

    /// <param name="project">Where a point is on the screen.</param>
    /// <param name="onPlane">What is seen at some height at a point of the screen.</param>
    /// <param name="hit">The point of the model that is seen at a point of the screen, and the container it belongs to.</param>
    public InsideMarks(Func<Point3D, Point?> project, Func<Point, double, Point?> onPlane, Func<Point, (Point3D, int)?> hit, IUnitPreferences units, InsidePick pick)
    {
        (this.project, this.onPlane, this.hit, this.units, this.pick) = (project, onPlane, hit, units, pick);
        IsHitTestVisible = false;
        ClipToBounds = true;
        pick.Changed += InvalidateVisual;
    }

    public bool IsDragging => drag is not null;
    /// <summary>Raised while something is dragged, with where it would go.</summary>
    public event Action<InsideStep>? Moved;
    /// <summary>Raised when it is let go. Carries null if it was cancelled or stays where it was.</summary>
    public event Action<InsideStep?>? Dropped;

    /// <param name="items">What can be picked, with how far it is from its place in the closed container.</param>
    public void Show(IReadOnlyList<(InsideItem, Vector3D)> items)
    {
        this.items = items;
        movable.Clear();
        InvalidateVisual();
    }

    /// <summary>Finds out how far items are from their places, from the parts that carry them.</summary>
    /// <param name="items">With the way they slide out when the container is open.</param>
    /// <param name="parts">The bounds of the parts of a container that can carry something, without the offset at which they are shown.</param>
    public static IReadOnlyList<(InsideItem, Vector3D)> Carried(IEnumerable<(InsideItem Item, Vector3D Slide)> items, Func<int, IEnumerable<(Rect3D Bounds, Vector3D Offset)>> parts)
    {
        var known = new Dictionary<int, List<(Rect3D Bounds, Vector3D Offset)>>();
        var result = new List<(InsideItem, Vector3D)>();
        foreach (var (item, slide) in items)
        {
            if (!known.TryGetValue(item.Id.Owner, out var own)) known[item.Id.Owner] = own = parts(item.Id.Owner).ToList();
            double z = (item.Low + item.Top) / 2;
            var middle = new Point3D(item.Area.X + item.Area.Width / 2, item.Area.Y + item.Area.Height / 2 - item.Lean(z), z) + slide;
            // A loose part is smaller than the container it is in.
            var around = own.Where(p => p.Bounds.Contains(middle)).ToList();
            if (around.Count > 0) result.Add((item, slide + around.MinBy(p => p.Bounds.SizeX * p.Bounds.SizeY * p.Bounds.SizeZ).Offset));
        }
        return result;
    }

    /// <summary>What is seen at a point of the screen. Walls between compartments come before the cells they are part of.</summary>
    public (InsideItem Item, Vector3D Shift, Point3D At)? Find(Point at)
    {
        // Finding the point of the model takes much longer than this.
        var near = items.Where(i => Around(i.Item, i.Shift).Contains(at)).ToList();
        if (near.Count == 0) return null;
        (InsideItem Item, Vector3D Shift, Point3D At)? found = null;
        if (hit(at) is var (point, owner))
            foreach (var (item, shift) in near)
                if (IsOn(item, shift, point, owner))
                {
                    found = (item, shift, point);
                    break;
                }
        if (found is { Item.Id.Part: not InsidePart.Cells }) return found;
        // Thin plates are taken by their upper edge from a little beside it too, if it is not hidden there.
        foreach (var (item, shift, on, _) in near.Where(i => i.Item.Id.Part != InsidePart.Cells).Select(i => (i.Item, i.Shift, On: EdgeAt(i.Item, i.Shift, at), 0)).Where(i => i.On is { } on && (on - at).Length < Reach).OrderBy(i => (i.On!.Value - at).Length))
            if (hit(on!.Value) is var (beside, its) && IsOn(item, shift, beside, its)) return (item, shift, beside);
        return found;
    }

    static bool IsOn(InsideItem item, Vector3D shift, Point3D point, int owner) => item.Id.Owner == owner && point - shift is var own && item.Contains(new(own.X, own.Y, own.Z));

    /// <summary>The point closest to another one on the line along the middle of the upper side.</summary>
    Point? EdgeAt(InsideItem item, Vector3D shift, Point at)
    {
        var q = Corners(item, item.Area, item.Shape, shift).Take(4).ToList();
        var (first, second) = ((q[1] - q[0]).Length > (q[2] - q[1]).Length) ? (Middle(q[3], q[0]), Middle(q[1], q[2])) : (Middle(q[0], q[1]), Middle(q[2], q[3]));
        if (project(first) is not { } from || project(second) is not { } to) return null;
        var way = to - from;
        return way.LengthSquared < 1 ? from : from + way * Math.Clamp((at - from) * way / way.LengthSquared, 0, 1);

        static Point3D Middle(Point3D a, Point3D b) => a + (b - a) / 2;
    }

    Rect Around(InsideItem item, Vector3D shift)
    {
        var around = Rect.Empty;
        foreach (var q in Corners(item, item.Area, item.Shape, shift)) if (project(q) is { } on) around.Union(on);
        if (!around.IsEmpty) around.Inflate(Reach, Reach);
        return around;
    }

    /// <summary>The corners of the upper side, and then those of the lower side.</summary>
    static IEnumerable<Point3D> Corners(InsideItem item, Rect2 area, IReadOnlyList<(double X, double Y)>? shape, Vector3D shift) => new[] { item.Top, item.Low }.SelectMany(z => (shape ?? Outlines.Rectangle(area)).Select(q => new Point3D(q.X, q.Y - item.Lean(z), z) + shift));

    /// <summary>The pointer to show at a place. Null for the usual one.</summary>
    public Cursor? Hover(Point at)
    {
        var found = Find(at)?.Item;
        if (found?.Id != hovered)
        {
            hovered = found?.Id;
            InvalidateVisual();
        }
        return found is null ? null : !CanMove(found) ? Cursors.Hand : found.Id.Part == InsidePart.Cells || found.Shape is not null ? Cursors.SizeAll : found.Id.IsAcross ? Cursors.SizeNS : Cursors.SizeWE;
    }

    /// <summary>False for cells that fill their block, with nothing to change places with.</summary>
    bool CanMove(InsideItem item)
    {
        if (item.Id.Part != InsidePart.Cells) return true;
        if (movable.TryGetValue(item, out bool known)) return known;
        const double some = 10;
        return movable[item] = items.Any(i => i.Item.Id.Part == InsidePart.Cells && i.Item.Id.Owner == item.Id.Owner && i.Item.Id != item.Id)
            || new[] { (some, 0.0), (-some, 0), (0, some), (0, -some) }.Any(w => item.Follow(w.Item1, w.Item2, 0) is not { X: 0, Y: 0 });
    }

    /// <summary>What a click at a place would pick. Null for nothing.</summary>
    public InsideId? At(Point at) => Find(at)?.Item.Id;

    /// <summary>Begins to drag what is at that place, if it can move.</summary>
    public bool Press(Point at)
    {
        if (Find(at) is not var (item, shift, point) || !CanMove(item) || onPlane(at, point.Z) is not { } from) return false;
        if (item.Held is { } held) item = held(from.X - shift.X, from.Y - shift.Y);
        (drag, step, pressed, hasMoved) = ((item, shift, from, point.Z), null, at, false);
        return true;
    }

    public void Move(Point at)
    {
        // A click can shake a little.
        if (!hasMoved && (at - pressed).Length < Still || drag is not var (item, _, from, height) || onPlane(at, height) is not { } now) return;
        hasMoved = true;
        // Sizes in between are only for those who ask for them.
        double even = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 0 : units.CurrentUnit == UnitSystem.Inches ? 1.27 : 1;
        var next = item.Follow(now.X - from.X, now.Y - from.Y, even);
        if (step is not null && next.X == step.X && next.Y == step.Y && next.Id == step.Id) return;
        step = next;
        InvalidateVisual();
        Moved?.Invoke(next);
    }

    public void Drop(bool isCancelled = false)
    {
        if (drag is null) return;
        var last = step;
        (drag, step) = (null, null);
        InvalidateVisual();
        if (isCancelled || last is null || last.X == 0 && last.Y == 0)
        {
            Dropped?.Invoke(null);
            return;
        }
        Dropped?.Invoke(last);
        // Groups that changed places have new numbers.
        pick.Set(last.Id);
    }

    protected override void OnRender(DrawingContext d)
    {
        var accent = (TryFindResource("Accent") as SolidColorBrush)?.Color ?? Colors.DeepSkyBlue;
        Brush Tint(byte alpha) => new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B));
        if (drag is var (held, by, _, _))
        {
            Box(d, held, step?.Area ?? held.Area, step is null ? held.Shape : step.Shape, by, Tint(90), new Pen(Tint(255), 2));
            if (step?.Room is { } room && Corners(held, step.Area, step.Shape, by).Take(4).Select(project).OfType<Point>().ToList() is { Count: 4 } top)
                Write(d, $"{units.Format(room.Before)}  |  {units.Format(room.After)} {units.Label()}", new(top.Average(q => q.X), top.Min(q => q.Y) - 16));
            return;
        }
        foreach (var (item, shift) in items)
            if (item.Id == pick.Id) Box(d, item, item.Area, item.Shape, shift, Tint(70), new Pen(Tint(255), 2));
            else if (item.Id == hovered) Box(d, item, item.Area, item.Shape, shift, Tint(28), new Pen(Tint(150), 1));
    }

    void Box(DrawingContext d, InsideItem item, Rect2 area, IReadOnlyList<(double X, double Y)>? shape, Vector3D shift, Brush fill, Pen pen)
    {
        if (Corners(item, area, shape, shift).Select(project).OfType<Point>().ToList() is not { Count: 8 } q) return;
        d.DrawGeometry(fill, pen, Face(q[0], q[1], q[2], q[3]));
        // The sides that are seen are those that go around clockwise on the screen.
        for (int i = 0; i < 4; i++)
        {
            var (a, b) = (q[i], q[(i + 1) % 4]);
            var (c, e) = (q[4 + (i + 1) % 4], q[4 + i]);
            if (Vector.CrossProduct(b - a, c - b) > 0 == Vector.CrossProduct(q[1] - q[0], q[2] - q[1]) > 0) continue;
            d.DrawGeometry(fill, pen, Face(a, b, c, e));
        }
    }

    static System.Windows.Media.Geometry Face(params Point[] corners)
    {
        var face = new StreamGeometry();
        using (var draw = face.Open())
        {
            draw.BeginFigure(corners[0], true, true);
            draw.PolyLineTo(corners.Skip(1).ToArray(), true, true);
        }
        return face;
    }

    void Write(DrawingContext d, string text, Point middle)
    {
        var words = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 13, TryFindResource("OnAccent") as Brush ?? Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var area = new Rect(middle.X - words.Width / 2 - 7, middle.Y - words.Height / 2 - 3, words.Width + 14, words.Height + 6);
        d.DrawRoundedRectangle(TryFindResource("Accent") as Brush ?? Brushes.DeepSkyBlue, null, area, 4, 4);
        d.DrawText(words, new(area.X + 7, area.Y + 3));
    }

    /// <summary>The point of a model that a ray met, where the model is shown.</summary>
    public static Point3D PointOf(RayMeshGeometry3DHitTestResult hit)
    {
        var (p, a, b, c) = (hit.MeshHit.Positions, hit.VertexWeight1, hit.VertexWeight2, hit.VertexWeight3);
        var (u, v, w) = (p[hit.VertexIndex1], p[hit.VertexIndex2], p[hit.VertexIndex3]);
        return hit.ModelHit.Transform.Transform(new Point3D(u.X * a + v.X * b + w.X * c, u.Y * a + v.Y * b + w.Y * c, u.Z * a + v.Z * b + w.Z * c));
    }
}
