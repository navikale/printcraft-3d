using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace PrintCraft3D.ToolViews;

/// <summary>The sizes of a box, to write beside the model. A size of null is left out.</summary>
/// <param name="Name">Goes before the first size. Empty for what is selected.</param>
sealed record SizeMark(Rect3D Place, string Name, double? Width, double? Depth, double? Height)
{
    public bool IsSelected => Name.Length == 0;

    /// <summary>A box of some size on the same ground and around the same middle as a part, whose hinges and latches do not count.</summary>
    public static Rect3D Around(Rect3D part, double width, double depth, double height) => new(part.X + (part.SizeX - width) / 2, part.Y + (part.SizeY - depth) / 2, part.Z, width, depth, height);
}

enum SizeSide { Width, Depth, Height }

/// <summary>What follows while a size is dragged.</summary>
/// <param name="Drop">Gets the new size when it is let go.</param>
/// <param name="Move">Gets how far the pointer is from where the drag began, to the right, back or up. Without it, only the marking itself changes until it is let go.</param>
sealed record SizeDrag(Action<double> Drop, Action<double>? Move = null, Action? Cancel = null);

/// <summary>
/// Writes the sizes of things around a 3D view the way drawings do: thin lines on the ground beside everything that is shown, what is
/// selected in the first row and what it is part of in the next, with the numbers in gaps of the lines. Nothing is written over the model.
/// The lines and numbers can be dragged to change the size.
/// </summary>
sealed class SizeMarks : FrameworkElement
{
    /// <summary>The hints at the bottom of the view cover this much.</summary>
    const double Covered = 58;
    /// <summary>From the model to the first line, and from there to the next one, in pixels.</summary>
    const double FirstRow = 24, NextRow = 24;
    const double Arrow = 9;
    readonly Func<Point3D, Point?> project;
    readonly IUnitPreferences units;
    IReadOnlyList<SizeMark> marks = Array.Empty<SizeMark>();

    /// <summary>A line on the screen that can be dragged.</summary>
    /// <param name="From">Its ends, with the number if that is beside it.</param>
    /// <param name="Start">Where the measured length begins.</param>
    /// <param name="Along">Pixels for a millimeter.</param>
    sealed record Line(SizeMark Mark, SizeSide Side, double Size, Point From, Point To, Point Start, Vector Way, double Reach, double Along);
    readonly Dictionary<(bool IsSelected, SizeSide Side), Line> lines = new();
    readonly Dictionary<(bool IsSelected, SizeSide Side), Thumb> grips = new();
    bool isPlacing;
    /// <summary>The line under the pointer.</summary>
    (bool, SizeSide)? hot;
    /// <summary>The line that is dragged, and how much longer it gets if nothing else shows that.</summary>
    ((bool, SizeSide) Key, Line Line, SizeDrag Drag, Point At, bool IsLow)? held;
    double growth;

    /// <param name="project">Where a point of the scene is on the screen.</param>
    public SizeMarks(Func<Point3D, Point?> project, IUnitPreferences units)
    {
        (this.project, this.units) = (project, units);
        (IsHitTestVisible, ClipToBounds) = (false, true);
        SizeChanged += (_, _) => InvalidateVisual();
        // Lines are gone at once with the view that they belong to.
        IsVisibleChanged += (_, _) => Grips.Visibility = Ui.VisibleIf(IsVisible);
        Switch.Checked += (_, _) => View.SetShowsSizes(true);
        Switch.Unchecked += (_, _) => View.SetShowsSizes(false);
        ShowSwitched();
        // Only while the view is open, as the preferences outlive it.
        Loaded += (_, _) =>
        {
            View.ShowsSizesChanged -= ShowSwitched;
            View.ShowsSizesChanged += ShowSwitched;
            ShowSwitched();
        };
        Unloaded += (_, _) => View.ShowsSizesChanged -= ShowSwitched;
    }

    static IViewPreferences View => CraftPreferences.Shared;

    /// <summary>Shows or hides the sizes in all tools, for the toolbar.</summary>
    public CheckBox Switch { get; } = new() { Content = "Sizes", VerticalAlignment = VerticalAlignment.Center, ToolTip = "Show the sizes in the 3D views of all tools" };

    void ShowSwitched()
    {
        Switch.IsChecked = View.ShowsSizes;
        InvalidateVisual();
    }

    public SizeMarks(OrbitCamera camera, IUnitPreferences units) : this(camera.Project, units) => camera.Changed += InvalidateVisual;

    /// <summary>Where the lines can be grabbed. Goes above what turns the view.</summary>
    public Canvas Grips { get; } = new() { ClipToBounds = true };
    /// <summary>Tells which sizes can be dragged.</summary>
    public Func<SizeMark, SizeSide, bool> CanDrag { get; set; } = (_, _) => false;
    /// <summary>Begins to drag a size, by its left, front end if the last value is true. Returns null if it cannot be changed now.</summary>
    public Func<SizeMark, SizeSide, bool, SizeDrag?> Begin { get; set; } = (_, _, _) => null;

    /// <summary>Lets the knobs of a tool do the work.</summary>
    /// <param name="knob">The name of the knob for a size, or null for none.</param>
    /// <param name="drag">Gets by how much the size grows.</param>
    public void Follow(Func<SizeMark, SizeSide, string?> knob, Func<string, bool> exists, Func<string, bool> start, Action<double> drag, Action<bool> drop)
    {
        CanDrag = (mark, side) => knob(mark, side) is { } name && exists(name);
        Begin = (mark, side, isLow) => knob(mark, side) is { } name && start(name) ? new(_ => drop(false), by => drag(isLow ? -by : by), () => drop(true)) : null;
    }

    public void Show(params SizeMark[] shown)
    {
        marks = shown;
        InvalidateVisual();
    }

    // ---- Dragging

    /// <summary>Puts the grips over the lines, after these are drawn.</summary>
    void PlaceGrips()
    {
        isPlacing = false;
        foreach (var (key, grip) in grips) if (!lines.ContainsKey(key) && held?.Key != key) grip.Visibility = Visibility.Collapsed;
        foreach (var (key, line) in lines)
        {
            if (!CanDrag(line.Mark, line.Side))
            {
                if (grips.TryGetValue(key, out var unused) && held?.Key != key) unused.Visibility = Visibility.Collapsed;
                continue;
            }
            if (!grips.TryGetValue(key, out var grip)) Grips.Children.Add(grip = grips[key] = Grip(key));
            const double thick = 18;
            (grip.Width, grip.Height, grip.Visibility) = ((line.To - line.From).Length, thick, Visibility.Visible);
            Canvas.SetLeft(grip, line.From.X);
            Canvas.SetTop(grip, line.From.Y - thick / 2);
            grip.RenderTransformOrigin = new(0, .5);
            double angle = Math.Atan2(line.Way.Y, line.Way.X) * 180 / Math.PI;
            grip.RenderTransform = new RotateTransform(angle);
            grip.Cursor = ((int)Math.Round((angle + 360) / 45) % 4) switch { 0 => Cursors.SizeWE, 1 => Cursors.SizeNWSE, 2 => Cursors.SizeNS, _ => Cursors.SizeNESW };
        }
    }

    Thumb Grip((bool IsSelected, SizeSide Side) key)
    {
        var area = new FrameworkElementFactory(typeof(Border));
        area.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        string name = key.Side.ToString().ToLowerInvariant();
        var grip = new Thumb { Focusable = false, Template = new ControlTemplate(typeof(Thumb)) { VisualTree = area }, ToolTip = $"Drag to change the {name}" };
        AutomationProperties.SetName(grip, key.IsSelected ? $"Drag the {name} marking" : $"Drag the {name} marking of the whole");
        void Glow(bool isOn)
        {
            hot = isOn ? key : null;
            InvalidateVisual();
        }
        grip.MouseEnter += (_, _) => Glow(true);
        grip.MouseLeave += (_, _) => Glow(false);
        grip.DragStarted += (_, _) => Take(key, grip, Mouse.GetPosition(Grips));
        grip.DragDelta += (_, _) => Drag(Mouse.GetPosition(Grips));
        grip.DragCompleted += (_, e) => Drop(e.Canceled);
        return grip;
    }

    void Take((bool, SizeSide) key, Thumb grip, Point at)
    {
        if (!lines.TryGetValue(key, out var line)) return;
        // Whoever takes the left third moves that end. Things stand on the ground, so heights always change at the top.
        bool isLow = line.Side != SizeSide.Height && Vector.Multiply(at - line.Start, line.Way) < line.Reach * .35;
        if (Begin(line.Mark, line.Side, isLow) is not { } drag) return;
        (held, growth) = ((key, line, drag, at, isLow), 0);
        if (Window.GetWindow(this) is not { } window) return;
        // Esc gives up, wherever the focus is.
        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            grip.CancelDrag();
        }
        void OnEnd(object sender, DragCompletedEventArgs e)
        {
            window.PreviewKeyDown -= OnKey;
            grip.DragCompleted -= OnEnd;
        }
        window.PreviewKeyDown += OnKey;
        grip.DragCompleted += OnEnd;
    }

    void Drag(Point to)
    {
        if (held is not { } h) return;
        double by = Vector.Multiply(to - h.At, h.Line.Way) / h.Line.Along;
        if (h.Drag.Move is { } move)
        {
            move(by);
            return;
        }
        double step = units.CurrentUnit == UnitSystem.Inches ? 1.27 : 1, before = h.Line.Size;
        growth = Math.Max(step, Math.Round((before + (h.IsLow ? -by : by)) / step) * step) - before;
        InvalidateVisual();
    }

    void Drop(bool isCancelled)
    {
        if (held is not { } h) return;
        double size = h.Line.Size + growth;
        bool isChanged = h.Drag.Move is not null || Math.Abs(growth) > 1e-9;
        (held, growth) = (null, 0);
        InvalidateVisual();
        if (isCancelled) h.Drag.Cancel?.Invoke();
        else if (isChanged) h.Drag.Drop(size);
    }

    // ---- Drawing

    protected override void OnRender(DrawingContext d)
    {
        lines.Clear();
        if (!isPlacing)
        {
            isPlacing = true;
            Dispatcher.BeginInvoke(PlaceGrips, DispatcherPriority.Loaded);
        }
        if (!View.ShowsSizes) return;
        // What is selected comes first, so it is in the row next to the model.
        var shown = marks.Where(m => !m.Place.IsEmpty).OrderBy(m => !m.IsSelected).ToList();
        var all = Rect3D.Empty;
        foreach (var mark in shown) all.Union(mark.Place);
        if (all.IsEmpty) return;
        double left = all.X, right = all.X + all.SizeX, front = all.Y, back = all.Y + all.SizeY, ground = all.Z;
        double Low(double x, double y) => project(new(x, y, ground))?.Y ?? -1e6;
        double Left(Point3D q) => project(q)?.X ?? 1e6;
        // The sides of the ground that are in front, and the corner furthest to the left.
        bool isFront = Low(left, front) + Low(right, front) >= Low(left, back) + Low(right, back), isLeft = Low(left, front) + Low(left, back) > Low(right, front) + Low(right, back);
        double y = isFront ? front : back, x = isLeft ? left : right;
        var corner = new[] { (X: left, Y: front), (X: right, Y: front), (X: right, Y: back), (X: left, Y: back) }.MinBy(q => Left(new(q.X, q.Y, ground)));
        var aside = new[] { new Vector3D(corner.X == left ? -1 : 1, 0, 0), new Vector3D(0, corner.Y == front ? -1 : 1, 0) }.MinBy(v => Left(new Point3D(corner.X, corner.Y, ground) + v));

        Measure(d, shown, SizeSide.Width, m => m.Width, m => (m.Place.X, m.Place.X + m.Place.SizeX), at => new(at, y, ground), new(0, isFront ? -1 : 1, 0), _ => true);
        Measure(d, shown, SizeSide.Depth, m => m.Depth, m => (m.Place.Y, m.Place.Y + m.Place.SizeY), at => new(x, at, ground), new(isLeft ? -1 : 1, 0, 0), m => m.Width is null);
        Measure(d, shown, SizeSide.Height, m => m.Height, m => (m.Place.Z, m.Place.Z + m.Place.SizeZ), at => new(corner.X, corner.Y, at), aside, m => m.Width is null && m.Depth is null);
    }

    /// <summary>Rows of lines along one side.</summary>
    /// <param name="place">The point of the side at some way along it.</param>
    void Measure(DrawingContext d, IEnumerable<SizeMark> shown, SizeSide side, Func<SizeMark, double?> size, Func<SizeMark, (double From, double To)> range, Func<double, Point3D> place, Vector3D outward, Func<SizeMark, bool> isNamed)
    {
        var rows = new List<(double From, double To)>();
        foreach (var mark in shown)
        {
            var (from, to) = range(mark);
            // The same length at the same place is written once.
            if (size(mark) is not { } length || rows.Any(r => Math.Abs(r.From - from) < .05 && Math.Abs(r.To - to) < .05)) continue;
            rows.Add((from, to));
            if (growth != 0 && held is { } h && h.Key == (mark.IsSelected, side))
            {
                (from, to) = h.IsLow ? (from - growth, to) : (from, to + growth);
                length += growth;
            }
            Draw(d, mark, side, length, place(from), place(to), outward, FirstRow + (rows.Count - 1) * NextRow, isNamed(mark) ? $"{mark.Name} {units.Format(length)}".Trim() : units.Format(length));
        }
    }

    /// <param name="away">How far the line is from the model, in pixels.</param>
    void Draw(DrawingContext d, SizeMark mark, SizeSide side, double size, Point3D start, Point3D end, Vector3D outward, double away, string text)
    {
        bool isSelected = mark.IsSelected, isHot = held is { } h ? h.Key == (isSelected, side) : hot == (isSelected, side);
        var center = start + (end - start) / 2;
        double length = (end - start).Length;
        if (length < 1e-6 || project(start) is not { } from || project(end) is not { } to || project(center) is not { } middle || project(center + outward) is not { } beside) return;
        // Pixels for a millimeter along the line, and away from the model. Seen from a low place, the rows get wider apart to stay readable.
        double along = (to - from).Length / length, across = (beside - middle).Length;
        if ((to - from).Length < 6 || across < 1e-6) return;
        double unit = 1 / Math.Max(across, along * .45);
        Point? At(Point3D q, double pixels) => project(q + outward * (pixels * unit));
        if (At(start, away) is not { } a || At(end, away) is not { } b || At(start, 5) is not { } nearA || At(end, 5) is not { } nearB || At(start, away + 5) is not { } farA || At(end, away + 5) is not { } farB) return;

        var brush = (Brush)FindResource(isSelected ? "Accent" : "MutedText");
        var line = new Pen(brush, isHot ? 2 : 1);
        var way = b - a;
        double reach = way.Length;
        way.Normalize();
        var letters = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new("Segoe UI"), FontStyles.Normal, isSelected ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), 13, (Brush)FindResource("Text"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double half = letters.Width / 2 + 6;
        bool isInside = reach > 2 * half + 2 * Arrow + 6;
        Point Along(double part) => a + way * (reach * part);
        bool IsSeen(Point q) => q.X > half && q.X < ActualWidth - half && q.Y > 12 && q.Y < ActualHeight - Covered;
        // In the middle, or where the hints and the edges of the view leave it readable.
        double at = new[] { .5, .38, .62, .26, .74, .14, .86 }.Where(p => Math.Min(p, 1 - p) * reach > half + Arrow).Append(.5).FirstOrDefault(p => IsSeen(Along(p)), .5);

        d.PushOpacity(isHot ? 1 : isSelected ? .7 : .45);
        d.DrawLine(line, nearA, farA);
        d.DrawLine(line, nearB, farB);
        Point written;
        if (isInside)
        {
            written = Along(at);
            d.DrawLine(line, a, written - way * half);
            d.DrawLine(line, written + way * half, b);
            DrawArrow(d, brush, a, -way);
            DrawArrow(d, brush, b, way);
        }
        else
        {
            // Too short for the number: the arrows point at it from outside, and the number follows on one of them.
            d.DrawLine(line, a - way * (Arrow + 8), a);
            d.DrawLine(line, b, b + way * (Arrow + 8));
            DrawArrow(d, brush, a, way);
            DrawArrow(d, brush, b, -way);
            var (after, before) = (b + way * (Arrow + 8 + half), a - way * (Arrow + 8 + half));
            written = IsSeen(after) ? after : before;
        }
        d.Pop();
        var (first, last) = isInside ? (a, b) : Vector.Multiply(written - a, way) > 0 ? (a - way * (Arrow + 8), written + way * half) : (written - way * half, b + way * (Arrow + 8));
        lines[(isSelected, side)] = new(mark, side, size, first, last, a, way, reach, along);

        // From the left to the right, and upwards along upright lines. The letters lie in the plane of the lines, but never so flat or slanted that they are hard to read.
        var reading = (Math.Abs(way.X) < .4 ? way.Y > 0 : way.X < 0) ? -way : way;
        var upright = new Vector(-reading.Y, reading.X);
        var down = beside - middle;
        down.Normalize();
        if (Vector.Multiply(down, upright) < 0) down = -down;
        if (Vector.Multiply(down, upright) < .75) down = upright;
        down *= Math.Clamp(across / Math.Max(along, 1e-6), .8, 1);
        d.PushTransform(new MatrixTransform(reading.X, reading.Y, down.X, down.Y, written.X, written.Y));
        var shape = letters.BuildGeometry(new(-letters.Width / 2, -letters.Height / 2));
        d.PushOpacity(.6);
        d.DrawGeometry(null, new((Brush)FindResource("CanvasSurface"), 3) { LineJoin = PenLineJoin.Round }, shape);
        d.Pop();
        d.DrawGeometry(isSelected ? brush : (Brush)FindResource("Text"), null, shape);
        d.Pop();
    }

    /// <summary>A slim, filled arrow.</summary>
    static void DrawArrow(DrawingContext d, Brush brush, Point tip, Vector way)
    {
        var (back, side) = (tip - way * Arrow, new Vector(-way.Y, way.X) * 2.2);
        var shape = new StreamGeometry();
        using (var c = shape.Open())
        {
            c.BeginFigure(tip, true, true);
            c.PolyLineTo(new[] { back + side, back - side }, false, false);
        }
        d.DrawGeometry(brush, null, shape);
    }
}
