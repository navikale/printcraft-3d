using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using PrintCraft3D.ElectronicsCases.Features;
using PrintCraft3D.ElectronicsCases.Geometry;
using PrintCraft3D.Geometry;
using ICommand = PrintCraft3D.Commands.ICommand;

namespace PrintCraft3D.ElectronicsCases.Views;

/// <summary>Knobs over the 3D view that change the sizes of the selected unit. The project itself only changes when a knob is let go.</summary>
sealed class ResizeHandles
{
    const double Knob = 14, Reach = 24;

    /// <param name="Axis">Direction in which the size grows.</param>
    /// <param name="Gain">Change of the size for every millimeter along the axis.</param>
    sealed record Handle(string Name, Point3D Anchor, Vector3D Axis, double Gain, double Step, Func<EnclosureProject, double> Read, Func<EnclosureProject, double, EnclosureProject> Write, Func<EnclosureProject, ICommand> Command);

    readonly OrbitCamera camera;
    readonly IUnitPreferences units;
    readonly Func<EnclosureProject> current;
    readonly Selection selection;
    readonly Canvas view = new() { ClipToBounds = true };
    readonly Dictionary<string, (Thumb Knob, Line Line)> shown = new();
    readonly TextBlock value = Ui.Text("", "Caption");
    readonly Border valueChip;

    PreviewScene? scene;
    int selected;
    List<Handle> handles = new();
    Handle? dragged;
    EnclosureProject? before, draft;
    double grabbedAt;

    /// <param name="current">Gets the project as it is now.</param>
    public ResizeHandles(OrbitCamera camera, IUnitPreferences units, Func<EnclosureProject> current, Selection selection)
    {
        (this.camera, this.units, this.current, this.selection) = (camera, units, current, selection);
        valueChip = new Border { Child = value, IsHitTestVisible = false, Visibility = Visibility.Collapsed }.Styled("HintChip");
        Panel.SetZIndex(valueChip, 2);
        view.Children.Add(valueChip);
        camera.Changed += Place;
        view.SizeChanged += (_, _) => Place();
    }

    public FrameworkElement View => view;
    /// <summary>What the project becomes if the knob is let go now. Null while none is held.</summary>
    public EnclosureProject? Draft => draft;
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
        handles = scene is null || scene.Mode is PreviewMode.Print or PreviewMode.Exploded ? new() : Create(scene, draft ?? scene.Model.Project).ToList();
        Place();
    }

    IEnumerable<Handle> Create(PreviewScene scene, EnclosureProject p)
    {
        if (selected >= p.Enclosures.Count || scene.Parts.FirstOrDefault(s => s.Owner == selected && s.Part?.Kind == PartKind.Base) is not { } body) yield break;
        int index = selected;
        var e = p.Enclosures[index];
        var layout = new EnclosureLayout(e);
        var box = body.Mesh.Bounds;
        // Cases are beside each other from the left, so only their right side moves. To the front and the back, everything stands symmetrical to the middle, except ears and hinges, which the layout leaves out.
        double millimeter = units.CurrentUnit == UnitSystem.Inches ? 1.27 : 1, fine = units.CurrentUnit == UnitSystem.Inches ? .635 : .5, x = scene.Model.Parts.First(q => q.Owner == index && q.Kind == PartKind.Base).Assembled.Vertices[0].X - layout.Around(0)[0].X;
        Handle Size(string name, Point3D place, Vector3D axis, double gain, double step, Func<Enclosure, double> read, Func<Enclosure, double, Enclosure> write) => new(name, place, axis, gain, step,
            q => read(q.Enclosures[index]), (q, v) => q with { Enclosures = q.Enclosures.Select((b, i) => i == index ? write(b, v) : b).ToArray() }, q => new ChangeEnclosure(q.Enclosures[index]));
        Point3D At(V3 v) => new(v.X + x, v.Y, v.Z);
        yield return Size("Width", new(box.X + box.SizeX, box.Y, 0), new(1, 0, 0), 1, millimeter, b => b.BoardWidth, (b, v) => b with { BoardWidth = v });
        yield return Size("Depth", new(box.X, box.Y, 0), new(0, -1, 0), 2, millimeter, b => b.BoardDepth, (b, v) => b with { BoardDepth = v });
        if (scene.Mode == PreviewMode.Open) yield return Size("Height", new(box.X, box.Y, layout.Top), new(0, 0, 1), 1, millimeter, b => b.Above, (b, v) => b with { Above = v });

        // The selected opening moves along its wall and up, or over the lid.
        if (e.Ports.Count == 0) yield break;
        int at = Math.Min(selection.Port, e.Ports.Count - 1);
        var port = e.Ports[at];
        bool isLid = port.Side == PortSide.Lid;
        if (isLid && scene.Mode != PreviewMode.Use) yield break;
        Enclosure Changed(Enclosure b, Func<Port, Port> change) => b with { Ports = b.Ports.Select((q, i) => i == at ? change(q) : q).ToArray() };
        V3 anchor, along, up;
        if (isLid) (anchor, along, up) = (new(layout.BoardX + port.Along, layout.BoardY + port.Up, layout.Top + e.LidThickness), new(1, 0, 0), new(0, 1, 0));
        else
        {
            var place = layout.At(EnclosureLayout.SideOf(port.Side), 0);
            anchor = place(.5, layout.BoardTop + port.Up, -layout.RightOf(port));
            along = port.Side is PortSide.Left or PortSide.Right ? new(0, 1, 0) : new(1, 0, 0);
            up = new(0, 0, 1);
        }
        yield return Size($"{port.Name}, along", At(anchor), new(along.X, along.Y, along.Z), 1, fine, b => b.Ports[at].Along, (b, v) => Changed(b, q => q with { Along = v }));
        yield return Size($"{port.Name}, {(isLid ? "from the front" : "up")}", At(anchor), new(up.X, up.Y, up.Z), 1, fine, b => b.Ports[at].Up, (b, v) => Changed(b, q => q with { Up = v }));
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
