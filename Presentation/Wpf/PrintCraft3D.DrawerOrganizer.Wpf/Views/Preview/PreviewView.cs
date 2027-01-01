using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.MoveBins;
using PrintCraft3D.DrawerOrganizer.Features.ResizeBins;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Views.Preview;

/// <summary>A way to look at the layout. The dragging of handles is the same in every view; a view only converts between screen and drawer.</summary>
abstract class PreviewView
{
    protected const double ZoomStep = 1.12;
    /// <summary>On the screen, so that zooming in allows finer work.</summary>
    const double SnapPixels = 9;
    const double DragThreshold = 4, DoubleClickReach = 6;
    static readonly TimeSpan DoubleClickTime = TimeSpan.FromMilliseconds(500);

    static readonly Color[] BinColors =
    {
        Color.FromRgb(115, 178, 164), Color.FromRgb(227, 161, 133), Color.FromRgb(221, 194, 126), Color.FromRgb(124, 164, 194),
        Color.FromRgb(172, 151, 190), Color.FromRgb(155, 179, 133), Color.FromRgb(119, 171, 155), Color.FromRgb(221, 170, 133)
    };

    (BinHandle? Handle, DateTime Time, Point Point) lastClick;
    Point pressed, grabbed;
    bool isDragging;

    protected PreviewView(Canvas surface, DrawerSession session, IUnitPreferences units)
    {
        (Surface, Session, Units) = (surface, session, units);
        surface.MouseLeftButtonUp += (_, _) => session.CompleteGesture();
        // Still dragging here means that something else took the mouse, not that the button was released.
        surface.LostMouseCapture += (_, _) => session.CancelGesture();
    }

    /// <summary>The canvas that takes the input.</summary>
    protected Canvas Surface { get; }
    protected DrawerSession Session { get; }
    protected IUnitPreferences Units { get; }
    protected OrganizerProject Project => Session.Active.Project;

    /// <summary>The drag to preview: null until the bin is really moved.</summary>
    protected BinMoveGesture? Move => Session.Gesture is BinMoveGesture { IsMoving: true } move ? move : null;

    public bool IsShown { get; private set; }
    /// <summary>What an image of this view contains.</summary>
    public abstract IReadOnlyList<FrameworkElement> ImageLayers { get; }
    protected abstract IEnumerable<UIElement> Layers { get; }

    public void SetShown(bool shown)
    {
        IsShown = shown;
        foreach (var layer in Layers) layer.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        if (shown) Draw();
    }

    public void Focus() => Surface.Focus();
    public abstract void Draw();
    /// <summary>Shows the whole drawer again.</summary>
    public abstract void Fit();
    /// <param name="factor">Above 1 to come closer.</param>
    public abstract void Zoom(double factor);

    /// <summary>Finds the place in the drawer under a point on the screen.</summary>
    /// <param name="height">Height above the drawer floor, for views where it matters.</param>
    protected abstract bool TryToDrawer(Point screen, double height, out Point drawer);

    /// <summary>A color of the theme, for lines drawn on the background.</summary>
    protected Brush Themed(string key) => (Brush)Surface.FindResource(key);
    protected Brush MeasureBrush => Themed("MeasureLine");
    protected static Color ColorOf(int bin) => BinColors[bin % BinColors.Length];
    protected string Length(double millimeters) => $"{Units.Format(millimeters)} {Units.Label()}";
    protected static bool IsExtending => (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;

    /// <summary>The outline of a bin that is being dragged.</summary>
    protected Outline GhostOutline(Bin ghost)
    {
        var outline = ghost.HasOutline ? BinOutlines.OuterOutline(ghost, Project) : new();
        // Nothing may be left of a bin that follows the drawer while it is dragged outside.
        return outline.Count >= 3 ? outline : Outlines.Rectangle(ghost.Area);
    }

    protected void Select(int bin, bool extend)
    {
        // Moving the focus applies what was typed for the bin selected so far.
        Focus();
        Session.SelectBin(bin, extend);
    }

    /// <summary>Starts dragging if a handle was pressed, or expands the bin on a double-click.</summary>
    protected bool TryPressHandle(MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement { Tag: BinHandle handle } || handle.Bin >= Project.Bins.Count) return false;
        Focus();
        pressed = e.GetPosition(Surface);
        if (handle is { Edge: { } clicked, Second: null } && IsDoubleClick(handle, e.ClickCount))
        {
            Session.SelectBin(handle.Bin);
            Session.Execute(new ExpandBin(handle.Bin, clicked));
        }
        else Begin(handle);
        return true;
    }

    /// <summary>Starts moving a bin that was pressed itself, instead of a handle.</summary>
    protected void PressBin(int bin, MouseButtonEventArgs e)
    {
        Focus();
        pressed = e.GetPosition(Surface);
        Begin(new(bin));
    }

    void Begin(BinHandle handle)
    {
        if (!TryToDrawer(pressed, Project.Bins[handle.Bin].Height, out grabbed)) return;
        isDragging = false;
        if (handle.Edge is null) Session.BeginMove(handle.Bin, grabbed.X, grabbed.Y);
        else Session.BeginResize(handle.Bin, handle.Edges);
        Surface.CaptureMouse();
        Draw();
    }

    /// <summary>Counts clicks itself as well, because the first click redraws the handle.</summary>
    bool IsDoubleClick(BinHandle handle, int clickCount)
    {
        var now = DateTime.UtcNow;
        bool isRepeated = lastClick.Handle == handle && now - lastClick.Time <= DoubleClickTime &&
            Math.Abs(pressed.X - lastClick.Point.X) <= DoubleClickReach && Math.Abs(pressed.Y - lastClick.Point.Y) <= DoubleClickReach;
        bool isDouble = clickCount >= 2 || isRepeated;
        lastClick = (isDouble ? null : handle, now, pressed);
        return isDouble;
    }

    /// <summary>The distance in the drawer at which edges line up; none while Ctrl is held.</summary>
    double SnapReach(Point screen, Point inDrawer, double height)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return 0;
        return TryToDrawer(screen + new Vector(SnapPixels, 0), height, out var beside) ? Math.Clamp((beside - inDrawer).Length, .3, 12) : 0;
    }

    /// <returns>True if a bin is being dragged.</returns>
    protected bool TryDragHandle(MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || Session.Gesture is not (BinMoveGesture or BinResizeGesture)) return false;
        var point = e.GetPosition(Surface);
        // A click must not change anything, however unsteady the hand is.
        isDragging |= (point - pressed).Length > DragThreshold;
        if (!isDragging) return true;
        switch (Session.Gesture)
        {
            case BinMoveGesture move when TryToDrawer(point, move.Bin.Height, out var at):
                Session.ContinueMove(at.X, at.Y, SnapReach(point, at, move.Bin.Height));
                if (move.IsBehind) Surface.Dispatcher.BeginInvoke(Session.CatchUpMove, DispatcherPriority.Background);
                break;
            case BinResizeGesture resize when TryToDrawer(point, resize.Bin.Height, out var at):
                Session.ContinueResize(at.X - grabbed.X, at.Y - grabbed.Y, SnapReach(point, at, resize.Bin.Height));
                break;
        }
        return true;
    }
}
