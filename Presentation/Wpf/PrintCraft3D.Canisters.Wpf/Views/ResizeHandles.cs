using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using PrintCraft3D.Canisters.Features;
using PrintCraft3D.Canisters.Geometry;
using ICommand = PrintCraft3D.Commands.ICommand;

namespace PrintCraft3D.Canisters.Views;

/// <summary>Knobs over the 3D view that change the sizes of the selected canister and of the lid. The project itself only changes when a knob is let go.</summary>
sealed class ResizeHandles
{
    const double Knob = 14, Reach = 24;

    /// <param name="Axis">Direction in which the size grows.</param>
    /// <param name="Gain">Change of the size for every millimeter along the axis.</param>
    sealed record Handle(string Name, Point3D Anchor, Vector3D Axis, double Gain, double Step, Func<CanisterProject, double> Read, Func<CanisterProject, double, CanisterProject> Write, Func<CanisterProject, ICommand> Command);

    readonly OrbitCamera camera;
    readonly IUnitPreferences units;
    readonly Func<CanisterProject> current;
    readonly Canvas view = new() { ClipToBounds = true };
    readonly Dictionary<string, (Thumb Knob, Line Line)> shown = new();
    readonly TextBlock value = Ui.Text("", "Caption");
    readonly Border valueChip;

    PreviewScene? scene;
    int selected;
    List<Handle> handles = new();
    Handle? dragged;
    CanisterProject? before, draft;
    double grabbedAt;

    /// <param name="current">Gets the project as it is now.</param>
    public ResizeHandles(OrbitCamera camera, IUnitPreferences units, Func<CanisterProject> current)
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
    public CanisterProject? Draft => draft;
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

    IEnumerable<Handle> Create(PreviewScene scene, CanisterProject p)
    {
        if (selected >= p.Canisters.Count) yield break;
        var (frame, lid, design) = (p.Frame, p.LidOf(selected), p.Canisters[selected]);
        if (frame.IsOpen)
        {
            foreach (var handle in OpenHandles(p)) yield return handle;
            yield break;
        }
        double x = frame.Stacks ? 0 : selected * CanisterModelBuilder.Spacing(p), z = frame.Stacks ? p.Canisters.Take(selected).Sum(c => c.Height) : 0;
        double millimeter = units.CurrentUnit == UnitSystem.Inches ? 1.27 : 1, tenth = units.CurrentUnit == UnitSystem.Inches ? .254 : .2;
        var body = new Body(frame, design with { Twist = 0 });
        bool isLong = frame.Shape is BodyShape.Oval or BodyShape.Rectangle;
        static ICommand Frame(CanisterProject p) => new ChangeFrame(p.Frame);
        int own = selected;
        ICommand Lid(CanisterProject p) => new ChangeLid(p.LidOf(own));
        CanisterProject WithLid(CanisterProject q, LidDesign lid) => q.Frame.Stacks ? q with { Lid = lid } : q with { Canisters = q.Canisters.Select((c, i) => i == own ? c with { Lid = lid } : c).ToArray() };

        if (scene.Parts.FirstOrDefault(s => s.Part.Kind == PartKind.Canister && s.Part.Owner == selected) is { } canister)
        {
            double low = z + canister.Offset.Z, top = low + design.Height, middle = low + design.Height / 2, right = body.Radius(0, design.Height / 2), front = body.Radius(Body.Front, design.Height / 2);
            int index = selected;
            yield return new("Height", new(x, -body.Radius(Body.Front, design.Height), top), new(0, 0, 1), 1, millimeter, q => q.Canisters[index].Height,
                (q, v) => q with { Canisters = q.Canisters.Select((c, i) => i == index ? c with { Height = v } : c).ToArray() }, q => new ChangeCanister(q.Canisters[index]));
            if (isLong)
            {
                yield return new("Width", new(x + right, 0, middle), new(1, 0, 0), 2, millimeter, q => q.Frame.Length, (q, v) => q with { Frame = q.Frame with { Length = v } }, Frame);
                yield return new("Depth", new(x, -front, middle), new(0, -1, 0), 2, millimeter, q => q.Frame.Size, (q, v) => q with { Frame = q.Frame with { Size = v } }, Frame);
            }
            else yield return new("Width", new(x + right, 0, middle), new(1, 0, 0), frame.Size / right, millimeter, q => q.Frame.Size, (q, v) => q with { Frame = q.Frame with { Size = v } }, Frame);

            bool isNeckFree = scene.Mode == PreviewMode.Exploded || !scene.Parts.Any(s => s.Part.Owner == selected && s.Part.Kind == PartKind.Lid || s.Part.Owner == selected + 1 && frame.Stacks);
            if (isNeckFree && HingedLids.Neck(p, selected) > 0)
            {
                var joint = new Joint(frame, Body.SmallestRadius(frame));
                yield return new("Neck width", new(x + joint.At(0, joint.Outer), 0, top + frame.NeckHeight / 2), new(1, 0, 0), 2, millimeter, q => 2 * new Joint(q.Frame, Body.SmallestRadius(q.Frame)).Outer, (q, v) => q with { Frame = q.Frame with { NeckWidth = Math.Max(1, v) } }, Frame);
                yield return new("Neck height", new(x, joint.At(Math.PI / 2, joint.Inner), top + frame.NeckHeight), new(0, 0, 1), 1, millimeter, q => q.Frame.NeckHeight, (q, v) => q with { Frame = q.Frame with { NeckHeight = v } }, Frame);
            }
        }
        if (lid.IsUsed && scene.Mode != PreviewMode.Open && scene.Parts.FirstOrDefault(s => s.Part.Kind == PartKind.Lid && (frame.Stacks || s.Part.Owner == selected)) is { } cover)
        {
            bool isHinged = HingedLids.Neck(p, frame.Stacks ? p.Canisters.Count - 1 : selected) == 0;
            double shoulder = (frame.Stacks ? p.Canisters.Sum(c => c.Height) : design.Height) + cover.Offset.Z, height = isHinged ? lid.Depth + lid.Thickness : frame.NeckHeight + (lid.HasSeal ? Joint.SealThickness : Joint.RimGap) + lid.Thickness;
            double side = new Body(PartMesher.LidFrame(frame, lid)).Radius(Math.PI, 0) + lid.Overhang;
            if (isHinged && lid.Depth > 0) yield return new("Space in the lid", new(x, 0, shoulder + height), new(0, 0, 1), 1, 1, q => q.LidOf(own).Depth, (q, v) => WithLid(q, q.LidOf(own) with { Depth = Math.Max(6, v) }), Lid);
            else yield return new("Lid thickness", new(x, 0, shoulder + height), new(0, 0, 1), 1, tenth, q => q.LidOf(own).Thickness, (q, v) => WithLid(q, q.LidOf(own) with { Thickness = v }), Lid);
            if (!isHinged) yield return new("Lid overhang", new(x - side, 0, shoulder + height / 2), new(-1, 0, 0), 1, tenth, q => q.LidOf(own).Overhang, (q, v) => WithLid(q, q.LidOf(own) with { Overhang = v }), Lid);
        }
    }

    /// <summary>The knobs of an open container.</summary>
    IEnumerable<Handle> OpenHandles(CanisterProject p)
    {
        var (frame, design) = (p.Frame, p.Canisters[selected]);
        double x = selected * CanisterModelBuilder.Spacing(p), millimeter = units.CurrentUnit == UnitSystem.Inches ? 1.27 : 1;
        var body = new Body(frame, design with { Twist = 0 });
        double front = design.FrontHeight > 0 ? design.FrontHeight : design.Height, middle = front / 2, right = body.Radius(0, middle), deep = body.Radius(Body.Front, middle);
        int index = selected;
        static ICommand Frame(CanisterProject p) => new ChangeFrame(p.Frame);
        CanisterProject With(CanisterProject q, Func<CanisterDesign, CanisterDesign> change) => q with { Canisters = q.Canisters.Select((c, i) => i == index ? change(c) : c).ToArray() };
        ICommand Design(CanisterProject q) => new ChangeCanister(q.Canisters[index]);
        double Lean(double z) => OpenLayout.LeanAt(design, z);

        // The container stands on its feet, and is lifted in the exploded view.
        double up = Feet.Rise(design.Feet) + (scene!.Parts.FirstOrDefault(s => s.Part.Kind == PartKind.Canister && s.Part.Owner == selected)?.Offset.Z ?? 0);

        // A level rim stays level.
        yield return new("Height", new(x, body.Radius(-Body.Front, design.Height) - Lean(design.Height), up + design.Height), new(0, 0, 1), 1, millimeter, q => q.Canisters[index].Height, (q, v) => With(q, c => c with { Height = v }), Design);
        yield return new("Front height", new(x, -deep - Lean(front), up + front), new(0, 0, 1), 1, millimeter, q => q.Canisters[index] is { FrontHeight: > 0 } c ? c.FrontHeight : q.Canisters[index].Height, (q, v) => With(q, c => c with { FrontHeight = Math.Max(1, v) }), Design);
        if (frame.Shape is BodyShape.Oval or BodyShape.Rectangle)
        {
            yield return new("Width", new(x + right, -Lean(middle), up + middle), new(1, 0, 0), 2, millimeter, q => q.Frame.Length, (q, v) => q with { Frame = q.Frame with { Length = v } }, Frame);
            yield return new("Depth", new(x, -deep - Lean(middle), up + middle), new(0, -1, 0), 2, millimeter, q => q.Frame.Size, (q, v) => q with { Frame = q.Frame with { Size = v } }, Frame);
        }
        else yield return new("Width", new(x + right, -Lean(middle), up + middle), new(1, 0, 0), frame.Size / right, millimeter, q => q.Frame.Size, (q, v) => q with { Frame = q.Frame with { Size = v } }, Frame);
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
