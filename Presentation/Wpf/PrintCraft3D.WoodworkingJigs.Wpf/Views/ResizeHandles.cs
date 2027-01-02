using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using PrintCraft3D.WoodworkingJigs.Features;
using PrintCraft3D.WoodworkingJigs.Geometry;
using PrintCraft3D.Geometry;
using ICommand = PrintCraft3D.Commands.ICommand;

namespace PrintCraft3D.WoodworkingJigs.Views;

/// <summary>Knobs over the 3D view that change the sizes of the selected unit. The project itself only changes when a knob is let go.</summary>
sealed class ResizeHandles
{
    const double Knob = 14, Reach = 24;

    /// <param name="Axis">Direction in which the size grows.</param>
    /// <param name="Gain">Change of the size for every millimeter along the axis.</param>
    sealed record Handle(string Name, Point3D Anchor, Vector3D Axis, double Gain, double Step, Func<JigProject, double> Read, Func<JigProject, double, JigProject> Write, Func<JigProject, ICommand> Command);

    readonly OrbitCamera camera;
    readonly IUnitPreferences units;
    readonly Func<JigProject> current;
    readonly Canvas view = new() { ClipToBounds = true };
    readonly Dictionary<string, (Thumb Knob, Line Line)> shown = new();
    readonly TextBlock value = Ui.Text("", "Caption");
    readonly Border valueChip;

    PreviewScene? scene;
    int selected;
    List<Handle> handles = new();
    Handle? dragged;
    JigProject? before, draft;
    double grabbedAt;

    /// <param name="current">Gets the project as it is now.</param>
    public ResizeHandles(OrbitCamera camera, IUnitPreferences units, Func<JigProject> current)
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
    public JigProject? Draft => draft;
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
        handles = scene is null || scene.Mode is PreviewMode.Print ? new() : Create(scene, draft ?? scene.Model.Project).ToList();
        Place();
    }

    IEnumerable<Handle> Create(PreviewScene scene, JigProject p)
    {
        if (selected >= p.Jigs.Count || selected >= scene.Model.Jigs.Count) yield break;
        int index = selected;
        var jig = p.Jigs[index];
        bool isInch = units.CurrentUnit == UnitSystem.Inches;
        double millimeter = isInch ? 1.27 : 1, shift = scene.Model.Jigs[index].Shift;
        Handle Size(string name, Point3D place, Vector3D axis, double gain, double step, Func<Jig, double> read, Func<Jig, double, Jig> write) => new(name, place, axis, gain, step,
            q => read(q.Jigs[index]), (q, v) => q with { Jigs = q.Jigs.Select((b, i) => i == index ? write(b, v) : b).ToArray() }, q => new ChangeJig(q.Jigs[index]));
        if (jig.Kind == JigKind.Setup)
        {
            var s = jig.Setup;
            double right = s.Kind == SetupKind.Stairs ? s.Count * s.Length : s.Length;
            yield return Size("Length", new(shift + right, s.Width / 2, s.First / 2), new(1, 0, 0), s.Kind == SetupKind.Stairs ? 1.0 / s.Count : 1, millimeter, a => a.Setup.Length, (a, v) => a with { Setup = a.Setup with { Length = v } });
            if (s.Kind != SetupKind.Spacers) yield return Size("Width", new(shift + right / 2, s.Width, 1), new(0, 1, 0), 1, millimeter, a => a.Setup.Width, (a, v) => a with { Setup = a.Setup with { Width = v } });
            yield break;
        }
        if (!jig.IsPlate)
        {
            double floor = Math.Max(3, jig.Holder.Wall), side = (jig.Board + jig.Holder.Play) / 2;
            // A jig is moved by as much as its leftmost place, so handles go by those of the model.
            switch (jig.Kind)
            {
                case JigKind.Panels: yield return Size("Arm length", new(shift + side + jig.Holder.Arm, 0, floor), new(1, 0, 0), 1, millimeter, a => a.Holder.Arm, (a, v) => a with { Holder = a.Holder with { Arm = v } }); break;
                case JigKind.Fronts:
                    yield return Size("Length", new(shift + jig.Front.Reach / 2, jig.Front.Length / 2, jig.Front.Wall), new(0, 1, 0), 2, millimeter, a => a.Front.Length, (a, v) => a with { Front = a.Front with { Length = v } });
                    yield return Size("Reach", new(shift + jig.Front.Reach, 0, jig.Front.Wall), new(1, 0, 0), 1, millimeter, a => a.Front.Reach, (a, v) => a with { Front = a.Front with { Reach = v } });
                    break;
                case JigKind.Clamping: yield return Size("Side length", new(shift + jig.Clamp.Length, 0, jig.Thickness), new(1, 0, 0), 1, millimeter, a => a.Clamp.Length, (a, v) => a with { Clamp = a.Clamp with { Length = v } }); break;
            }
            yield break;
        }
        var plate = new JigLayout(jig, p.Printer).Plates[0];
        var bounds = plate.Bounds;
        // Jigs stand beside each other from the left, and the wood reaches further than the plate.
        bool isMirrored = jig.Fence.IsMirrored && jig.FenceUsed == FenceKind.Corner;
        double way = isMirrored ? -1 : 1, top = jig.Thickness;
        yield return Size("Thickness", new(shift + bounds.X + bounds.Width / 2, bounds.Y, top), new(0, 0, 1), 1, millimeter, a => a.Thickness, (a, v) => a with { Thickness = v });
        if (jig.Kind == JigKind.Router)
        {
            if (jig.Router.Shape == RouterShape.Corner) yield break;
            var cut = jig.Router.Use == RouterUse.Around ? bounds : plate.Holes[0].Bounds;
            double middle = cut.X + cut.Width / 2, across = cut.Y + cut.Height / 2;
            // Without a stop, the shape grows to both sides.
            yield return Size("Cut width", new(shift + (isMirrored ? cut.X : cut.Right), across, top), new(way, 0, 0), jig.FenceUsed == FenceKind.Corner ? 1 : 2, millimeter, a => a.Router.Width, (a, v) => a with { Router = a.Router with { Width = v } });
            if (jig.Router.Shape is RouterShape.Rectangle or RouterShape.Slot) yield return Size("Cut depth", new(shift + middle, cut.Bottom, top), new(0, 1, 0), jig.FenceUsed != FenceKind.None ? 1 : 2, millimeter, a => a.Router.Depth, (a, v) => a with { Router = a.Router with { Depth = v } });
            yield break;
        }
        var (first, last) = (plate.Targets[0], plate.Targets[^1]);
        if (jig.Kind != JigKind.Hardware && jig.Drill.Columns > 1) yield return Size("Spacing", new(shift + last.X, first.Y, top), new(way, 0, 0), 1.0 / (jig.Drill.Columns - 1), millimeter / 2, a => a.Drill.SpacingX, (a, v) => a with { Drill = a.Drill with { SpacingX = v } });
        if (jig.Kind == JigKind.Hardware && jig.Hardware.Kind == HardwareKind.Handle) yield return Size("Spacing", new(shift + last.X, last.Y, top), jig.Hardware.IsUpright ? new(0, 1, 0) : new(way, 0, 0), 1, millimeter, a => a.Hardware.Spacing, (a, v) => a with { Hardware = a.Hardware with { Spacing = v } });
        bool isCup = jig.Kind == JigKind.Hardware && jig.Hardware.Kind == HardwareKind.HingeCup;
        if (jig.Kind != JigKind.Dowels && !isCup && jig.FenceUsed != FenceKind.None) yield return Size("From the front edge", new(shift + first.X, first.Y, top), new(0, 1, 0), 1, millimeter / 2, a => a.Fence.Front, (a, v) => a with { Fence = a.Fence with { Front = v } });
        if (jig.FenceUsed == FenceKind.Corner && !isCup) yield return Size("From the side edge", new(shift + first.X, first.Y - 4, top), new(way, 0, 0), 1, millimeter / 2, a => a.Fence.Side, (a, v) => a with { Fence = a.Fence with { Side = v } });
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
