using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.ElectronicsCases.Editing;
using PrintCraft3D.ElectronicsCases.Geometry;
using PrintCraft3D.Geometry;
using PrintCraft3D.ElectronicsCases.Features;

namespace PrintCraft3D.ElectronicsCases.Views;

/// <summary>Shows the cases in 3D, with their measures above.</summary>
sealed class PreviewArea
{
    const double PlaGramsPerCubicMillimeter = .00124;

    static readonly Color BodyColor = Color.FromRgb(204, 184, 156), SelectedColor = Color.FromRgb(120, 180, 222), LidColor = Color.FromRgb(232, 226, 214), DarkColor = Color.FromRgb(58, 62, 68), BoardColor = Color.FromRgb(40, 128, 84);

    readonly EnclosureSession session;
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
    int shownCount;
    double shownSize;
    Point last;

    public PreviewArea(EnclosureSession session, Selection selection, IUnitPreferences units)
    {
        (this.session, this.units) = (session, units);
        camera = new(viewport);
        handles = new(camera, units, () => session.Project, selection);
        sizes = new(camera, units);
        notesChip = new Border { Child = notes, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(14, 4, 14, 0), MaxWidth = 620, IsHitTestVisible = false }.Styled("HintChip");
        notes.SetResourceReference(TextBlock.ForegroundProperty, "DangerText");

        var segments = Ui.Across();
        foreach (var (value, name, tip) in new[] { (PreviewMode.Use, "Closed", "With the lid on. A wall would be behind them."), (PreviewMode.Open, "Open", "The board in its place, with the lid turned open or taken off"), (PreviewMode.Exploded, "Exploded", "All parts pulled apart"), (PreviewMode.Print, "Print layout", "All parts and copies as they are printed") })
        {
            segments.Children.Add(modes[value] = Ui.Button(name, () => Show(value), "SegmentButton", tip));
            modeEntries[value] = MenuEntry.Create(name, () => Show(value));
        }
        onlySelected.Checked += (_, _) => Reframe();
        onlySelected.Unchecked += (_, _) => Reframe();
        Toolbar = Ui.Across(new Border { Child = segments }.Styled("SegmentGroup"), Ui.ToolSeparator(), onlySelected.Spaced(0, 0, 12, 0), sizes.Switch, Ui.ToolSeparator(),
            Ui.Tool("M4,12 H20 M12,12 H12", "Zoom out", () => camera.Zoom(1 / 1.2)), Ui.Tool("M12,4 V20 M4,12 H20", "Zoom in", () => camera.Zoom(1.2)), Ui.Button("Fit view", Fit, "ToolbarTextButton"));
        MenuEntries = modeEntries.Values.Append(MenuEntry.Create("_Fit view", Fit)).ToList();
        var hint = new Border { Child = Ui.Text("Click a case to select it  ·  Drag a knob to resize the board or to move an opening  ·  Drag to orbit  ·  Right-drag to pan  ·  Scroll to zoom", "Caption"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(12, 0, 12, 12), IsHitTestVisible = false }.Styled("HintChip");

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
            // Taking the focus applies what was typed for the case selected so far.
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
            if (!hasMoved && e.ChangedButton == MouseButton.Left && HitAt(e.GetPosition(surface)) is { } owner) session.Select(owner);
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

    /// <summary>The unit that is seen at a point of the screen.</summary>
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
        // Selecting a case only changes colors.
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
        fitNext |= size > shownSize * 1.2 || size < shownSize * .8 || built.Model.Project.Enclosures.Count != shownCount;
        if (fitNext) shownSize = size;
        shownCount = built.Model.Project.Enclosures.Count;
        if (fitNext) Fit();
    }

    static double Size(PreviewScene shown)
    {
        var unit = Rect3D.Empty;
        foreach (var part in shown.Parts) unit.Union(Rect3D.Offset(part.Mesh.Bounds, part.Offset));
        return unit.IsEmpty ? 0 : new Vector3D(unit.SizeX, unit.SizeY, unit.SizeZ).Length;
    }

    /// <summary>The meshes of a scene in their colors.</summary>
    /// <param name="selected">Index of what stands out, or -1.</param>
    public static IEnumerable<PaintedMesh> Paint(PreviewScene shown, int selected)
    {
        foreach (var (part, owner, mesh, offset) in shown.Parts)
            yield return new(mesh, part?.Kind switch { null => BoardColor, PartKind.Base => owner == selected ? SelectedColor : BodyColor, PartKind.Lid => LidColor, _ => DarkColor }, offset, owner);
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

    /// <summary>The outside of the selected case, with its mounting.</summary>
    IEnumerable<SizeMark> Sizes(PreviewScene shown)
    {
        int index = Math.Min(session.Document.Selected, shown.Model.Enclosures.Count - 1);
        if (index < 0 || shown.Parts.FirstOrDefault(p => p.Owner == index && p.Part?.Kind == PartKind.Base) is not { } found) yield break;
        var place = Rect3D.Offset(found.Mesh.Bounds, found.Offset);
        yield return new(place, "", place.SizeX, place.SizeY, place.SizeZ);
    }

    /// <summary>The print bed, or the floor below the cases.</summary>
    GeometryModel3D Ground(PreviewScene shown)
    {
        var printer = shown.Model.Project.Printer;
        var unit = Rect3D.Empty;
        foreach (var part in shown.Parts) unit.Union(part.Mesh.Bounds);
        const double around = 30;
        var (x, y, width, depth) = shown.Mode == PreviewMode.Print || unit.IsEmpty ? (0, 0, printer.Width, printer.Depth) : (unit.X - around, unit.Y - around, unit.SizeX + 2 * around, unit.SizeY + 2 * around);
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
        var unit = Rect3D.Empty;
        foreach (var part in scene.Parts) unit.Union(Rect3D.Offset(part.Mesh.Bounds, part.Offset));
        if (!unit.IsEmpty) camera.Fit(unit);
    }

    void Describe(EnclosureModel model)
    {
        int index = Math.Min(session.Document.Selected, model.Enclosures.Count - 1);
        var enclosure = model.Enclosures[index];
        string Size(params double[] sizes) => $"{string.Join(" × ", sizes.Select(units.Format))} {units.Label()}";
        PresetMenu.Show(template, model.Project.Enclosures[index].Template);
        title.Text = $"{enclosure.Name}  ·  {Size(enclosure.Outside.X, enclosure.Outside.Y, enclosure.Outside.Z)}  ·  inside {Size(enclosure.Inside.X, enclosure.Inside.Y, enclosure.Inside.Z)}";
        details.Text = $"About {enclosure.Material * PlaGramsPerCubicMillimeter:0} g of PLA  ·  all together {model.Parts.Sum(p => EnclosureModelBuilder.Volume(p.Printed)) * PlaGramsPerCubicMillimeter:0} g, {model.Parts.Count} part{(model.Parts.Count == 1 ? "" : "s")}{(model.Hardware.Count > 0 ? $"  ·  to buy: {string.Join(", ", model.Hardware)}" : "")}";
        // What applies to several units is said once.
        var all = model.Enclosures.SelectMany(b => b.Notes.Select(n => (b.Name, Note: n))).GroupBy(n => n.Note).Select(g => $"{(g.Count() == model.Enclosures.Count && g.Count() > 1 ? "All cases" : string.Join(", ", g.Select(n => n.Name).Distinct()))}: {g.Key}").ToList();
        const int most = 6;
        notes.Text = string.Join("\n", all.Take(most)) + (all.Count > most ? $"\n… and {all.Count - most} more" : "");
        notesChip.Visibility = Ui.VisibleIf(all.Count > 0);
    }
}
