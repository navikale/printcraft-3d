using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.HingedBoxes.Editing;
using PrintCraft3D.HingedBoxes.Geometry;
using PrintCraft3D.Geometry;
using PrintCraft3D.HingedBoxes.Features;

namespace PrintCraft3D.HingedBoxes.Views;

/// <summary>Shows the boxes in 3D, with their measures above.</summary>
sealed class PreviewArea
{
    const double PlaGramsPerCubicMillimeter = .00124;

    static readonly Color[] BodyColors = { Color.FromRgb(140, 164, 98), Color.FromRgb(204, 150, 104), Color.FromRgb(120, 160, 176), Color.FromRgb(196, 180, 128), Color.FromRgb(160, 140, 176) };
    static readonly Color SelectedColor = Color.FromRgb(120, 180, 222), DarkColor = Color.FromRgb(58, 62, 68), LightColor = Color.FromRgb(214, 218, 214), LatchColor = Color.FromRgb(224, 134, 60), MetalColor = Color.FromRgb(176, 182, 190), TextColor = Color.FromRgb(244, 244, 236);

    readonly HingedSession session;
    readonly IUnitPreferences units;
    readonly Viewport3D viewport = new() { ClipToBounds = true };
    readonly Border surface = new() { Background = Brushes.Transparent, Focusable = true, FocusVisualStyle = null };
    readonly OrbitCamera camera;
    readonly ResizeHandles handles;
    readonly SizeMarks sizes;
    readonly InsideMarks inside;
    /// <summary>The project with what is dragged inside in its new place.</summary>
    HingedProject? moved;
    readonly TextBlock template = PresetMenu.Mark();
    readonly TextBlock title = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock details = Ui.Text("", "Caption"), notes = Ui.Text("", "Caption");
    readonly Border notesChip;
    readonly CheckBox onlySelected = new() { Content = "Selected only", VerticalAlignment = VerticalAlignment.Center };
    readonly Dictionary<PreviewMode, Button> modes = new();
    readonly Dictionary<PreviewMode, MenuItem> modeEntries = new();
    readonly Dictionary<GeometryModel3D, int> binOf = new();

    PreviewMode mode;
    PreviewScene? scene;
    CancellationTokenSource? building;
    bool fitNext = true, hasMoved, isBuildingDraft, isDraftWaiting;
    int binCount;
    double shownSize;
    Point last;

    public PreviewArea(HingedSession session, IUnitPreferences units)
    {
        (this.session, this.units) = (session, units);
        camera = new(viewport);
        handles = new(camera, units, () => session.Project);
        sizes = new(camera, units);
        inside = new(camera.Project, camera.OnPlane, HitAt, units, session.Inside);
        camera.Changed += inside.InvalidateVisual;
        notesChip = new Border { Child = notes, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(14, 4, 14, 0), MaxWidth = 620, IsHitTestVisible = false }.Styled("HintChip");
        notes.SetResourceReference(TextBlock.ForegroundProperty, "DangerText");

        var segments = Ui.Across();
        foreach (var (value, name, tip) in new[] { (PreviewMode.Open, "Open", "With open lids"), (PreviewMode.Closed, "Closed", "With closed lids and latches"), (PreviewMode.Exploded, "Exploded", "All parts pulled apart"), (PreviewMode.Print, "Print layout", "All parts as they are printed") })
        {
            segments.Children.Add(modes[value] = Ui.Button(name, () => Show(value), "SegmentButton", tip));
            modeEntries[value] = MenuEntry.Create(name, () => Show(value));
        }
        onlySelected.Checked += (_, _) => Reframe();
        onlySelected.Unchecked += (_, _) => Reframe();
        Toolbar = Ui.Across(new Border { Child = segments }.Styled("SegmentGroup"), Ui.ToolSeparator(), onlySelected.Spaced(0, 0, 12, 0), sizes.Switch, Ui.ToolSeparator(),
            Ui.Tool("M4,12 H20 M12,12 H12", "Zoom out", () => camera.Zoom(1 / 1.2)), Ui.Tool("M12,4 V20 M4,12 H20", "Zoom in", () => camera.Zoom(1.2)), Ui.Button("Fit view", Fit, "ToolbarTextButton"));
        MenuEntries = modeEntries.Values.Append(MenuEntry.Create("_Fit view", Fit)).ToList();
        var hint = new Border { Child = Ui.Text("Click a box, a divider or cells to select them  ·  Drag dividers and cells to move them, also in Exploded if a lid covers them  ·  Drag a knob or a size to resize  ·  Drag to orbit  ·  Right-drag to pan  ·  Scroll to zoom", "Caption"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(12, 0, 12, 12), IsHitTestVisible = false }.Styled("HintChip");

        var view = Ui.Fill(new DockPanel(), new UIElement[]
        {
            Ui.Stack(template, title, details.Spaced(0, 3, 0, 0)).Spaced(12, 7, 12, 6).Docked(Dock.Top),
            Ui.Fill(new Grid { ClipToBounds = true }, new UIElement[] { viewport, sizes, inside, surface, sizes.Grips, handles.View, notesChip, hint })
        });
        view.SetResourceReference(Panel.BackgroundProperty, "CanvasSurface");
        View = view;

        surface.MouseDown += (_, e) =>
        {
            if (e.ChangedButton is not (MouseButton.Left or MouseButton.Right or MouseButton.Middle)) return;
            // Taking the focus applies what was typed for the bin selected so far.
            surface.Focus();
            (last, hasMoved) = (e.GetPosition(surface), false);
            surface.CaptureMouse();
            if (e.ChangedButton == MouseButton.Left) inside.Press(last);
            e.Handled = true;
        };
        surface.MouseMove += (_, e) =>
        {
            var now = e.GetPosition(surface);
            if (!surface.IsMouseCaptured)
            {
                surface.Cursor = inside.Hover(now);
                return;
            }
            var moved = now - last;
            if (!hasMoved && moved.Length < 4) return;
            (last, hasMoved) = (now, true);
            if (inside.IsDragging)
            {
                inside.Move(now);
                return;
            }
            if (e.LeftButton == MouseButtonState.Pressed) camera.Orbit(moved);
            else camera.Pan(moved);
        };
        surface.MouseUp += (_, e) =>
        {
            bool wasDragged = inside.IsDragging && hasMoved;
            inside.Drop();
            surface.ReleaseMouseCapture();
            if (wasDragged || hasMoved || e.ChangedButton != MouseButton.Left) return;
            var picked = inside.At(e.GetPosition(surface));
            if (HitAt(e.GetPosition(surface)) is not var (_, owner)) return;
            session.Select(owner);
            session.Inside.Set(picked);
        };
        // Another window can take the mouse away.
        surface.LostMouseCapture += (_, _) => inside.Drop(isCancelled: true);
        inside.Moved += step =>
        {
            moved = With(step);
            Refresh();
        };
        inside.Dropped += step =>
        {
            moved = null;
            if (step is null) Refresh();
            else if (step.Id.Owner is var i && i < session.Project.Boxes.Count)
            {
                session.Select(i);
                session.Execute(new ChangeBox(With(step).Boxes[i]));
            }
        };
        surface.MouseWheel += (_, e) =>
        {
            camera.Zoom(e.Delta > 0 ? 1.12 : 1 / 1.12);
            e.Handled = true;
        };
        sizes.Follow((m, side) => side == SizeSide.Height ? "Base height" : side.ToString(), handles.Has, handles.Take, handles.Drag, handles.Drop);
        // Taking the focus applies what was typed before.
        handles.Started += () => surface.Focus();
        handles.Dragged += Refresh;
        handles.Dropped += change =>
        {
            if (change is not null) session.Execute(change);
            else Refresh();
        };
        surface.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || handles.Draft is null && !inside.IsDragging) return;
            handles.Cancel();
            inside.Drop(isCancelled: true);
            e.Handled = true;
        };
        viewport.Loaded += (_, _) => Fit();
        session.DocumentChanged += () => fitNext = true;
        ShowMode();
    }

    /// <summary>The project with something inside of a container moved.</summary>
    HingedProject With(InsideStep step) => ProjectLimits.Apply(session.Project with { Boxes = session.Project.Boxes.Select((b, i) => i == step.Id.Owner ? b with { Insert = b.Insert.Moved(step) } : b).ToArray() });

    /// <summary>The point of the model that is seen at a point of the screen, and what it belongs to.</summary>
    (Point3D, int)? HitAt(Point at) =>
        VisualTreeHelper.HitTest(viewport, at) is RayMeshGeometry3DHitTestResult { ModelHit: GeometryModel3D model } hit && binOf.TryGetValue(model, out int owner) ? (InsideMarks.PointOf(hit), owner) : null;

    public FrameworkElement View { get; }
    public FrameworkElement Toolbar { get; }
    /// <summary>What the preview adds to the View menu.</summary>
    public IReadOnlyList<Control> MenuEntries { get; }
    /// <summary>The preview could not be built. Carries a message for the user.</summary>
    public event Action<string>? Failed;

    void Show(PreviewMode value)
    {
        mode = value;
        ShowMode();
        Reframe();
    }

    void ShowMode()
    {
        foreach (var (value, button) in modes) button.Tag = value == mode ? "Active" : null;
        foreach (var (value, entry) in modeEntries) entry.IsChecked = value == mode;
    }

    void Reframe()
    {
        fitNext = true;
        Refresh();
    }

    public void Close() => building?.Cancel();

    /// <summary>Draws the same scene in the colors of the theme.</summary>
    public void Redraw() { if (scene is not null) Draw(scene); }

    /// <summary>Builds the model in the background and shows it, unless the project changes before it is done.</summary>
    public void Refresh()
    {
        bool isDraft = handles.Draft is not null || moved is not null;
        // While a knob moves, each build is finished before the next begins. Otherwise nothing would show until it rests.
        if (isDraft && isBuildingDraft)
        {
            isDraftWaiting = true;
            return;
        }
        (isBuildingDraft, isDraftWaiting) = (isDraft, false);
        building?.Cancel();
        var cancel = (building = new()).Token;
        var (project, view, bin) = (handles.Draft ?? moved ?? session.Project, mode, onlySelected.IsChecked == true ? session.Document.Selected : (int?)null);
        // Selecting a bin only changes colors.
        var known = scene?.Model.Project == project ? scene.Model : null;
        Task.Run(() =>
        {
            Action show;
            try
            {
                var built = PreviewScene.Create(known ?? session.Models.Build(project, cancel), view, bin);
                show = () => Present(built);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { show = () => Failed?.Invoke($"The preview could not be built: {ex.Message}"); }
            // An await would come back on any thread if this was called before the window's message loop runs.
            viewport.Dispatcher.BeginInvoke(() =>
            {
                if (cancel.IsCancellationRequested) return;
                show();
                isBuildingDraft = false;
                if (isDraftWaiting) Refresh();
            });
        }, cancel);
    }

    void Present(PreviewScene built)
    {
        scene = built;
        Draw(built);
        Describe(built.Model);
        // Small changes keep the view as it is.
        var size = Size(built);
        if (handles.Draft is not null) shownSize = size;
        fitNext |= size > shownSize * 1.2 || size < shownSize * .8 || built.Model.Project.Boxes.Count != binCount;
        if (fitNext) shownSize = size;
        binCount = built.Model.Project.Boxes.Count;
        if (fitNext) Fit();
    }

    static double Size(PreviewScene shown)
    {
        var box = Rect3D.Empty;
        foreach (var part in shown.Parts) box.Union(Rect3D.Offset(part.Mesh.Bounds, part.Offset));
        return box.IsEmpty ? 0 : new Vector3D(box.SizeX, box.SizeY, box.SizeZ).Length;
    }

    /// <summary>The meshes of a scene in their colors.</summary>
    /// <param name="selected">Index of what stands out, or -1.</param>
    public static IEnumerable<PaintedMesh> Paint(PreviewScene shown, int selected)
    {
        foreach (var (part, mesh, text, offset) in shown.Parts)
        {
            var body = part.Owner == selected ? SelectedColor : BodyColors[part.Owner % BodyColors.Length];
            var color = part.Kind switch { PartKind.Latch => LatchColor, PartKind.Gasket or PartKind.BaseRing or PartKind.Key or PartKind.Pin or PartKind.Hook => DarkColor, PartKind.Insert or PartKind.LabelInsert => LightColor, PartKind.Letters => TextColor, PartKind.Screw => MetalColor, _ => body };
            yield return new(mesh, color, offset, part.Owner);
            if (text is not null) yield return new(text, part.Kind is PartKind.Insert or PartKind.LabelInsert ? DarkColor : TextColor, offset, part.Owner);
        }
    }

    void Draw(PreviewScene shown)
    {
        viewport.Children.Clear();
        binOf.Clear();
        var group = new Model3DGroup();
        foreach (var light in Scenery.Lights()) group.Children.Add(light);
        group.Children.Add(Ground(shown));
        foreach (var part in Paint(shown, session.Document.Selected))
        {
            var model = Scenery.Model(part);
            binOf[model] = part.Owner;
            group.Children.Add(model);
        }
        viewport.Children.Add(new ModelVisual3D { Content = group });
        handles.Show(shown, session.Document.Selected);
        sizes.Show(Sizes(shown).ToArray());
        inside.Show(shown.Mode == PreviewMode.Print ? Array.Empty<(InsideItem, Vector3D)>() : InsideMarks.Carried(shown.Model.Inside.Select(q => (q, new Vector3D())),
            owner => shown.Parts.Where(p => p.Part.Owner == owner && p.Part.Kind is PartKind.Base or PartKind.Insert).Select(p => (p.Mesh.Bounds, p.Offset))));
    }

    /// <summary>The outside of the selected box, also while it is open.</summary>
    IEnumerable<SizeMark> Sizes(PreviewScene shown)
    {
        int index = Math.Min(session.Document.Selected, shown.Model.Boxes.Count - 1);
        if (index < 0 || shown.Parts.FirstOrDefault(p => p.Part.Owner == index && p.Part.Kind == PartKind.Base) is not { } found) yield break;
        var size = shown.Model.Boxes[index].Outside;
        yield return new(SizeMark.Around(Rect3D.Offset(found.Mesh.Bounds, found.Offset), size.X, size.Y, size.Z), "", size.X, size.Y, size.Z);
    }


    /// <summary>The print bed, or the table the boxes stand on.</summary>
    GeometryModel3D Ground(PreviewScene shown)
    {
        var printer = shown.Model.Project.Printer;
        var box = Rect3D.Empty;
        foreach (var part in shown.Parts) box.Union(part.Mesh.Bounds);
        const double around = 30;
        var (x, y, width, depth) = shown.Mode == PreviewMode.Print || box.IsEmpty ? (0, 0, printer.Width, printer.Depth) : (box.X - around, box.Y - around, box.SizeX + 2 * around, box.SizeY + 2 * around);
        var mesh = new MeshGeometry3D
        {
            Positions = new() { new(x, y, -.4), new(x + width, y, -.4), new(x + width, y + depth, -.4), new(x, y + depth, -.4) },
            TriangleIndices = new() { 0, 1, 2, 0, 2, 3 }
        };
        return new(mesh, new DiffuseMaterial((Brush)viewport.FindResource("GroundSurface")));
    }

    void Fit()
    {
        if (scene is null || viewport.ActualWidth < 1) return;
        fitNext = false;
        var box = Rect3D.Empty;
        foreach (var part in scene.Parts) box.Union(Rect3D.Offset(part.Mesh.Bounds, part.Offset));
        if (!box.IsEmpty) camera.Fit(box);
    }

    void Describe(HingedModel model)
    {
        int index = Math.Min(session.Document.Selected, model.Boxes.Count - 1);
        var (box, design) = (model.Boxes[index], model.Project.Boxes[index]);
        string Size(params double[] sizes) => $"{string.Join(" × ", sizes.Select(units.Format))} {units.Label()}";
        PresetMenu.Show(template, model.Project.Template);
        title.Text = $"{box.Name}  ·  inside {Size(design.Width, design.Depth, design.BaseHeight + design.LidHeight)}  ·  outside {Size(box.Outside.X, box.Outside.Y, box.Outside.Z)}{(box.Holes > 0 ? $"  ·  {box.Holes} holes" : "")}";
        details.Text = $"Holds {box.Capacity / 1000:0} ml  ·  about {box.Material * PlaGramsPerCubicMillimeter:0} g of PLA{(box.Screws.Count > 0 ? $"  ·  screws: {string.Join(", ", box.Screws)}" : "")}  ·  all together {model.Boxes.Sum(b => b.Material) * PlaGramsPerCubicMillimeter:0} g, {model.Parts.Count(p => p.IsPrinted)} parts";
        var all = model.Boxes.SelectMany(b => b.Notes.Select(n => $"{b.Name}: {n}")).ToList();
        const int most = 6;
        notes.Text = string.Join("\n", all.Take(most)) + (all.Count > most ? $"\n… and {all.Count - most} more" : "");
        notesChip.Visibility = Ui.VisibleIf(all.Count > 0);
    }
}
