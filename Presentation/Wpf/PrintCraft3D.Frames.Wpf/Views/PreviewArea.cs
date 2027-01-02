using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.Frames.Editing;
using PrintCraft3D.Frames.Geometry;
using PrintCraft3D.Geometry;
using PrintCraft3D.Frames.Features;

namespace PrintCraft3D.Frames.Views;

/// <summary>Shows the frames in 3D, with their measures above.</summary>
sealed class PreviewArea
{
    const double PlaGramsPerCubicMillimeter = .00124;

    static readonly Color[] BodyColors = { Color.FromRgb(140, 164, 98), Color.FromRgb(204, 150, 104), Color.FromRgb(120, 160, 176), Color.FromRgb(196, 180, 128), Color.FromRgb(160, 140, 176) };
    static readonly Color SelectedColor = Color.FromRgb(120, 180, 222), DarkColor = Color.FromRgb(58, 62, 68), LightColor = Color.FromRgb(214, 218, 214), AccentColor = Color.FromRgb(224, 134, 60), SheetColor = Color.FromRgb(168, 196, 206), BackColor = Color.FromRgb(120, 126, 134), CardColor = Color.FromRgb(184, 154, 112), TextColor = Color.FromRgb(244, 244, 236);

    readonly FrameSession session;
    readonly IUnitPreferences units;
    readonly Viewport3D viewport = new() { ClipToBounds = true };
    readonly Border surface = new() { Background = Brushes.Transparent, Focusable = true, FocusVisualStyle = null };
    readonly OrbitCamera camera;
    readonly ResizeHandles handles;
    readonly SizeMarks sizes;
    readonly TextBlock template = PresetMenu.Mark();
    readonly TextBlock title = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock details = Ui.Text("", "Caption"), notes = Ui.Text("", "Caption");
    readonly Border notesChip;
    readonly CheckBox onlySelected = new() { Content = "Selected only", VerticalAlignment = VerticalAlignment.Center };
    readonly Dictionary<PreviewMode, Button> modes = new();
    readonly Dictionary<PreviewMode, MenuItem> modeEntries = new();
    readonly Dictionary<GeometryModel3D, int> ownerOf = new();

    PreviewMode mode;
    PreviewScene? scene;
    CancellationTokenSource? building;
    bool fitNext = true, hasMoved, isBuildingDraft, isDraftWaiting;
    int frameCount;
    double shownSize;
    Point last;

    public PreviewArea(FrameSession session, IUnitPreferences units)
    {
        (this.session, this.units) = (session, units);
        camera = new(viewport);
        handles = new(camera, units, () => session.Project);
        sizes = new(camera, units);
        notesChip = new Border { Child = notes, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(14, 4, 14, 0), MaxWidth = 620, IsHitTestVisible = false }.Styled("HintChip");
        notes.SetResourceReference(TextBlock.ForegroundProperty, "DangerText");

        var segments = Ui.Across();
        foreach (var (value, name, tip) in new[] { (PreviewMode.Standing, "Assembled", "As it hangs or stands, without the glass"), (PreviewMode.Exploded, "Exploded", "All parts pulled apart, in the order in which they are put in"), (PreviewMode.Print, "Print layout", "All parts as they are printed") })
        {
            segments.Children.Add(modes[value] = Ui.Button(name, () => Show(value), "SegmentButton", tip));
            modeEntries[value] = MenuEntry.Create(name, () => Show(value));
        }
        onlySelected.Checked += (_, _) => Reframe();
        onlySelected.Unchecked += (_, _) => Reframe();
        Toolbar = Ui.Across(new Border { Child = segments }.Styled("SegmentGroup"), Ui.ToolSeparator(), onlySelected.Spaced(0, 0, 12, 0), sizes.Switch, Ui.ToolSeparator(),
            Ui.Tool("M4,12 H20 M12,12 H12", "Zoom out", () => camera.Zoom(1 / 1.2)), Ui.Tool("M12,4 V20 M4,12 H20", "Zoom in", () => camera.Zoom(1.2)), Ui.Button("Fit view", Fit, "ToolbarTextButton"));
        MenuEntries = modeEntries.Values.Append(MenuEntry.Create("_Fit view", Fit)).ToList();
        var hint = new Border { Child = Ui.Text("Click a frame to select it  ·  Drag a knob or a size to resize  ·  Drag to orbit  ·  Right-drag to pan  ·  Scroll to zoom", "Caption"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(12, 0, 12, 12), IsHitTestVisible = false }.Styled("HintChip");

        var view = Ui.Fill(new DockPanel(), new UIElement[]
        {
            Ui.Stack(template, title, details.Spaced(0, 3, 0, 0)).Spaced(12, 7, 12, 6).Docked(Dock.Top),
            Ui.Fill(new Grid { ClipToBounds = true }, new UIElement[] { viewport, sizes, surface, sizes.Grips, handles.View, notesChip, hint })
        });
        view.SetResourceReference(Panel.BackgroundProperty, "CanvasSurface");
        View = view;

        surface.MouseDown += (_, e) =>
        {
            if (e.ChangedButton is not (MouseButton.Left or MouseButton.Right or MouseButton.Middle)) return;
            // Taking the focus applies what was typed for the frame selected so far.
            surface.Focus();
            (last, hasMoved) = (e.GetPosition(surface), false);
            surface.CaptureMouse();
            e.Handled = true;
        };
        surface.MouseMove += (_, e) =>
        {
            var now = e.GetPosition(surface);
            if (!surface.IsMouseCaptured) return;
            var moved = now - last;
            if (!hasMoved && moved.Length < 4) return;
            (last, hasMoved) = (now, true);
            if (e.LeftButton == MouseButtonState.Pressed) camera.Orbit(moved);
            else camera.Pan(moved);
        };
        surface.MouseUp += (_, e) =>
        {
            surface.ReleaseMouseCapture();
            if (hasMoved || e.ChangedButton != MouseButton.Left) return;
            if (HitAt(e.GetPosition(surface)) is { } owner) session.Select(owner);
        };
        surface.MouseWheel += (_, e) =>
        {
            camera.Zoom(e.Delta > 0 ? 1.12 : 1 / 1.12);
            e.Handled = true;
        };
        sizes.Follow((m, side) => side.ToString(), handles.Has, handles.Take, handles.Drag, handles.Drop);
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
            if (e.Key != Key.Escape || handles.Draft is null) return;
            handles.Cancel();
            e.Handled = true;
        };
        viewport.Loaded += (_, _) => Fit();
        session.DocumentChanged += () => fitNext = true;
        ShowMode();
    }

    /// <summary>The frame that is seen at a point of the screen.</summary>
    int? HitAt(Point at) => VisualTreeHelper.HitTest(viewport, at) is RayMeshGeometry3DHitTestResult { ModelHit: GeometryModel3D model } && ownerOf.TryGetValue(model, out int owner) ? owner : null;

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
        bool isDraft = handles.Draft is not null;
        // While a knob moves, each build is finished before the next begins. Otherwise nothing would show until it rests.
        if (isDraft && isBuildingDraft)
        {
            isDraftWaiting = true;
            return;
        }
        (isBuildingDraft, isDraftWaiting) = (isDraft, false);
        building?.Cancel();
        var cancel = (building = new()).Token;
        var (project, view, only) = (handles.Draft ?? session.Project, mode, onlySelected.IsChecked == true ? session.Document.Selected : (int?)null);
        // Selecting a frame only changes colors.
        var known = scene?.Model.Project == project ? scene.Model : null;
        Task.Run(() =>
        {
            Action show;
            try
            {
                var built = PreviewScene.Create(known ?? session.Models.Build(project, cancel), view, only);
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
        fitNext |= size > shownSize * 1.2 || size < shownSize * .8 || built.Model.Project.Frames.Count != frameCount;
        if (fitNext) shownSize = size;
        frameCount = built.Model.Project.Frames.Count;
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
            var color = part.Kind switch { PartKind.Mat or PartKind.Face => LightColor, PartKind.Spacer or PartKind.Stand => DarkColor, PartKind.Sheet => SheetColor, PartKind.Hands or PartKind.Key => AccentColor, PartKind.Back or PartKind.Button => BackColor, PartKind.BoughtBack => CardColor, PartKind.Letters => TextColor, _ => body };
            yield return new(mesh, color, offset, part.Owner);
            if (text is not null) yield return new(text, part.Kind == PartKind.Face ? DarkColor : TextColor, offset, part.Owner);
        }
    }

    void Draw(PreviewScene shown)
    {
        viewport.Children.Clear();
        ownerOf.Clear();
        var group = new Model3DGroup();
        foreach (var light in Scenery.Lights()) group.Children.Add(light);
        group.Children.Add(Ground(shown));
        foreach (var part in Paint(shown, session.Document.Selected))
        {
            var model = Scenery.Model(part);
            ownerOf[model] = part.Owner;
            group.Children.Add(model);
        }
        viewport.Children.Add(new ModelVisual3D { Content = group });
        handles.Show(shown, session.Document.Selected);
        sizes.Show(Sizes(shown).ToArray());
    }

    /// <summary>The outside of the selected frame, whose stand does not count.</summary>
    IEnumerable<SizeMark> Sizes(PreviewScene shown)
    {
        int index = Math.Min(session.Document.Selected, shown.Model.Frames.Count - 1);
        var frame = Rect3D.Empty;
        foreach (var part in shown.Parts.Where(p => p.Part.Owner == index && p.Part.Kind == PartKind.Frame)) frame.Union(Rect3D.Offset(part.Mesh.Bounds, part.Offset));
        if (shown.Mode == PreviewMode.Print || frame.IsEmpty) yield break;
        var size = shown.Model.Frames[index].Outside;
        yield return new(SizeMark.Around(frame, size.X, size.Y, size.Z), "", size.X, size.Y, size.Z);
    }

    /// <summary>The print bed, or the table the frames stand on.</summary>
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

    void Describe(FrameModel model)
    {
        int index = Math.Min(session.Document.Selected, model.Frames.Count - 1);
        var (frame, design) = (model.Frames[index], model.Project.Frames[index]);
        string Size(params double[] sizes) => $"{string.Join(" × ", sizes.Select(units.Format))} {units.Label()}";
        PresetMenu.Show(template, model.Project.Template);
        title.Text = $"{frame.Name}  ·  for {Size(design.Width, design.Height)}  ·  opening {Size(frame.Opening.Width, frame.Opening.Height)}  ·  outside {Size(frame.Outside.X, frame.Outside.Z, frame.Outside.Y)}{(frame.Pieces > 1 ? $"  ·  in {frame.Pieces} pieces" : "")}";
        details.Text = $"About {frame.Material * PlaGramsPerCubicMillimeter:0} g of PLA  ·  all together {model.Frames.Sum(f => f.Material) * PlaGramsPerCubicMillimeter:0} g, {model.Parts.Count(p => p.IsPrinted)} parts{(frame.Needs.Count > 0 ? $"  ·  not printed: {string.Join(", ", frame.Needs)}" : "")}";
        var all = model.Frames.SelectMany(f => f.Notes.Select(n => $"{f.Name}: {n}")).ToList();
        const int most = 6;
        notes.Text = string.Join("\n", all.Take(most)) + (all.Count > most ? $"\n… and {all.Count - most} more" : "");
        notesChip.Visibility = Ui.VisibleIf(all.Count > 0);
    }
}
