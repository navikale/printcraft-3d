using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using PrintCraft3D.StackableBins.Features.Bins;
using PrintCraft3D.StackableBins.Features.Frame;
using PrintCraft3D.StackableBins.Geometry;
using ICommand = PrintCraft3D.Commands.ICommand;

namespace PrintCraft3D.StackableBins.Views;

/// <summary>Knobs over the 3D view that change the sizes of the selected bin. The project itself only changes when a knob is let go.</summary>
sealed class ResizeHandles
{
    const double Knob = 14, Reach = 24;

    /// <param name="Axis">Direction in which the size grows.</param>
    /// <param name="Gain">Change of the size for every millimeter along the axis.</param>
    sealed record Handle(string Name, Point3D Anchor, Vector3D Axis, double Gain, double Step, Func<StackProject, double> Read, Func<StackProject, double, StackProject> Write, Func<StackProject, ICommand> Command);

    readonly OrbitCamera camera;
    readonly IUnitPreferences units;
    readonly Func<StackProject> current;
    readonly Canvas view = new() { ClipToBounds = true };
    readonly Dictionary<string, (Thumb Knob, Line Line)> shown = new();
    readonly TextBlock value = Ui.Text("", "Caption");
    readonly Border valueChip;

    PreviewScene? scene;
    int selected;
    List<Handle> handles = new();
    Handle? dragged;
    StackProject? before, draft;
    double grabbedAt;

    /// <param name="current">Gets the project as it is now.</param>
    public ResizeHandles(OrbitCamera camera, IUnitPreferences units, Func<StackProject> current)
    {
        (this.camera, this.units, this.current) = (camera, units, current);
        valueChip = new Border { Child = value, IsHitTestVisible = false, Visibility = Visibility.Collapsed }.Styled("HintChip");
        Panel.SetZIndex(valueChip, 2);
        view.Children.Add(valueChip);
        camera.Changed += Place;
        view.SizeChanged += (_, _) => Place();
    }

    public FrameworkElement View => view;
    /// <summary>What the project becomes if the knob is let go now. Null while none is held.</summary>
    public StackProject? Draft => draft;
    /// <summary>A knob is taken. Raised before the project is read.</summary>
    public event Action? Started;
    public event Action? Dragged;
    /// <summary>A knob is let go. Carries the change, or null if it was cancelled.</summary>
    public event Action<ICommand?>? Dropped;

    public void Cancel() { if (dragged is { } handle) shown[handle.Name].Knob.CancelDrag(); }

    public void Show(PreviewScene scene, int selected)
    {
        (this.scene, this.selected) = (scene, selected);
        Rebuild();
    }

    void Rebuild()
    {
        handles = scene is null || scene.Mode == PreviewMode.Print ? new() : Create(scene, draft ?? scene.Model.Project).ToList();
        Place();
    }

    IEnumerable<Handle> Create(PreviewScene scene, StackProject p)
    {
        int index = selected;
        ShownPart? Find(PartKind kind, int bin) => scene.Parts.FirstOrDefault(s => s.Part.Bin == bin && s.Part.Kind == kind);
        if (index >= p.Bins.Count || Find(PartKind.Bin, index) is not { } own) yield break;
        double millimeter = units.CurrentUnit == UnitSystem.Inches ? 1.27 : 1;
        Rect3D Bounds(ShownPart shown) => Rect3D.Offset(shown.Mesh.Bounds, shown.Offset);
        Handle Frame(string name, Point3D at, Vector3D axis, Func<StackFrame, double> read, Func<StackFrame, double, StackFrame> write) => new(name, at, axis, 1, millimeter, q => read(q.Frame), (q, v) => SteppedStack.Resized(q, q with { Frame = write(q.Frame, v) }), q => new ChangeFrame(q.Frame));
        Handle Bin(string name, Point3D at, double step, Func<BinDesign, double> read, Func<BinDesign, double, BinDesign> write) => new(name, at, new(0, 0, 1), 1, step, q => read(q.Bins[index]), (q, v) => q with { Bins = q.Bins.Select((b, i) => i == index ? write(b, v) : b).ToArray() }, q => new ChangeBin(q.Bins[index]));
        var (bin, area) = (p.Bins[index], Bounds(own));
        double left = own.Offset.X, middle = area.Y + area.SizeY / 2;
        yield return Frame("Width", new(left + p.Frame.Width, middle, area.Z + bin.Height / 2), new(1, 0, 0), f => f.Width, (f, v) => f with { Width = v });
        yield return Bin("Height", new(left, middle, area.Z + bin.Height), millimeter, b => b.Height, (b, v) => b with { Height = v });
        // The trays of a toolbox share the depth of its base, and stay at the front and the back of it.
        if ((p.FoldOut.IsUsed ? Find(PartKind.Bin, 0) : own) is { } deep)
        {
            var whole = Bounds(deep);
            yield return Frame("Depth", new(left + p.Frame.Width / 2, whole.Y + whole.SizeY, whole.Z + p.Bins[deep.Part.Bin].Height / 2), new(0, 1, 0), f => f.Depth, (f, v) => f with { Depth = v });
        }
        if (bin.Lid.Style == LidStyle.Flat && Find(PartKind.Lid, index) is { } lid && Bounds(lid) is var top)
            yield return Bin("Lid thickness", new(left + p.Frame.Width / 2, top.Y + top.SizeY / 2, top.Z + top.SizeZ), millimeter / 5, b => b.Lid.Thickness, (b, v) => b with { Lid = b.Lid with { Thickness = v } });
    }

    // ---- On the screen

    void Place()
    {
        foreach (var (name, (knob, line)) in shown)
            if (handles.All(h => h.Name != name)) knob.Visibility = line.Visibility = Visibility.Collapsed;
        foreach (var handle in handles)
        {
            var (knob, line) = shown.TryGetValue(handle.Name, out var known) ? known : shown[handle.Name] = Add(handle.Name);
            // Seen from the end, an axis has no direction in which to drag.
            bool isVisible = camera.Project(handle.Anchor) is { } from && camera.Project(handle.Anchor + handle.Axis) is { } to && ((to - from).Length > .3 * camera.PixelsPerMillimeter(handle.Anchor) || handle.Name == dragged?.Name);
            knob.Visibility = line.Visibility = Ui.VisibleIf(isVisible);
            if (!isVisible) continue;
            var start = camera.Project(handle.Anchor)!.Value;
            var way = camera.Project(handle.Anchor + handle.Axis)!.Value - start;
            if (way.Length > 1e-9) way.Normalize();
            var end = start + way * Reach;
            (line.X1, line.Y1, line.X2, line.Y2) = (start.X, start.Y, end.X, end.Y);
            Canvas.SetLeft(knob, end.X - Knob / 2);
            Canvas.SetTop(knob, end.Y - Knob / 2);
            knob.Cursor = Math.Abs(way.X) > Math.Abs(way.Y) ? Cursors.SizeWE : Cursors.SizeNS;
            if (handle.Name != dragged?.Name) continue;
            Canvas.SetLeft(valueChip, end.X + Knob);
            Canvas.SetTop(valueChip, end.Y - Knob);
        }
    }

    (Thumb, Line) Add(string name)
    {
        var ellipse = new FrameworkElementFactory(typeof(Ellipse));
        ellipse.SetResourceReference(Shape.FillProperty, "Accent");
        ellipse.SetResourceReference(Shape.StrokeProperty, "OnAccent");
        ellipse.SetValue(Shape.StrokeThicknessProperty, 2.0);
        var knob = new Thumb { Width = Knob, Height = Knob, ToolTip = $"{name}: drag to change it", Template = new ControlTemplate(typeof(Thumb)) { VisualTree = ellipse } };
        AutomationProperties.SetName(knob, $"Drag {name.ToLowerInvariant()}");
        var line = new Line { StrokeThickness = 2, IsHitTestVisible = false };
        line.SetResourceReference(Shape.StrokeProperty, "Accent");
        Panel.SetZIndex(knob, 1);
        view.Children.Add(line);
        view.Children.Add(knob);
        knob.DragStarted += (_, _) => Start(name);
        knob.DragDelta += (_, _) => Drag();
        knob.DragCompleted += (_, e) => Drop(e.Canceled);
        return (knob, line);
    }

    void Start(string name)
    {
        var at = Mouse.GetPosition(view);
        Started?.Invoke();
        dragged = handles.FirstOrDefault(h => h.Name == name);
        if (dragged is null || camera.Along(dragged.Anchor, dragged.Axis, at) is not { } along) { dragged = null; return; }
        (before, draft, grabbedAt) = (current(), current(), along);
        Tell();
    }

    public bool Has(string name) => handles.Any(h => h.Name == name);

    /// <summary>Takes a knob without the pointer being on it, for a size that is dragged by its marking.</summary>
    public bool Take(string name)
    {
        Started?.Invoke();
        if ((dragged = handles.FirstOrDefault(h => h.Name == name)) is null) return false;
        (before, draft) = (current(), current());
        Tell();
        return true;
    }

    // The axis stays where it was at the start, although the knob moves.
    void Drag() { if (dragged is not null && camera.Along(dragged.Anchor, dragged.Axis, Mouse.GetPosition(view)) is { } along) Drag(along - grabbedAt); }

    /// <param name="by">How far the knob is from where it was taken.</param>
    public void Drag(double by)
    {
        if (dragged is null || before is null) return;
        double wanted = Math.Round((dragged.Read(before) + by * dragged.Gain) / dragged.Step) * dragged.Step;
        var changed = ProjectLimits.Apply(dragged.Write(before, wanted));
        if (Math.Abs(dragged.Read(changed) - dragged.Read(draft!)) < 1e-9) return;
        draft = changed;
        Rebuild();
        Tell();
        Dragged?.Invoke();
    }

    public void Drop(bool isCancelled)
    {
        if (dragged is not { } handle || draft is not { } wanted) return;
        bool isChanged = !isCancelled && Math.Abs(handle.Read(wanted) - handle.Read(before!)) > 1e-9;
        (dragged, before, draft) = (null, null, null);
        valueChip.Visibility = Visibility.Collapsed;
        Rebuild();
        Dropped?.Invoke(isChanged ? handle.Command(wanted) : null);
    }

    void Tell()
    {
        value.Text = $"{dragged!.Name} {units.Format(dragged.Read(draft!))} {units.Label()}";
        valueChip.Visibility = Visibility.Visible;
        Place();
    }
}
