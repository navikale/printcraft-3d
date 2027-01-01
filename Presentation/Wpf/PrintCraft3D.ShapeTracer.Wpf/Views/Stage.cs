using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.ShapeTracer.Editing;

namespace PrintCraft3D.ShapeTracer.Views;

/// <summary>The middle of the window: the photo, the traced sheet, the layout or the block in 3D, with measures above and notes.</summary>
sealed class Stage
{
    static readonly Color BodyColor = Color.FromRgb(96, 128, 158), TextColor = Color.FromRgb(244, 244, 236), ToolColor = Color.FromRgb(224, 134, 60);

    readonly TraceSession session;
    readonly IUnitPreferences units;
    readonly Viewport3D viewport = new() { ClipToBounds = true };
    readonly SizeMarks sizeMarks;
    readonly OrbitCamera camera;
    readonly TextBlock title = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock details = Ui.Text("", "Caption"), notes = Ui.Text("", "Caption"), hint = Ui.Text("", "Caption"), size = Ui.Text("", "Caption");
    readonly Border notesChip;
    readonly CheckBox showsTools = new() { Content = "Show the tools", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Puts the traced tools into their pockets" };
    readonly CheckBox showsApart = new() { Content = "Pieces apart", VerticalAlignment = VerticalAlignment.Center, Margin = new(12, 0, 0, 0), ToolTip = "Shows the pieces of a box that is cut for the printer with some space between them, so the joints can be seen from all sides" };
    readonly FrameworkElement tools, welcome, solid, shapes;
    readonly Dictionary<StageMode, Button> modes = new();
    readonly Dictionary<StageMode, MenuItem> modeEntries = new();
    readonly Dictionary<TraceTool, Button> toolButtons = new();
    readonly Button photoButton, paperButton;
    /// <summary>Where the real length of a measured distance is entered.</summary>
    readonly FrameworkElement ruler, brushSizes, evenEdges;
    /// <summary>The photo each project had when it was last shown.</summary>
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<TraceDocument, string> known = new();

    StageMode mode = StageMode.Trace;
    TraceScene? scene;
    CancellationTokenSource? building;
    bool fitNext = true;

    public Stage(TraceSession session, IUnitPreferences units, ProjectFiles files, Action openPhoto, Action pastePhoto)
    {
        (this.session, this.units) = (session, units);
        camera = new(viewport);
        Canvas = new(session, units, camera);
        sizeMarks = new(camera, units) { CanDrag = (mark, side) => !Canvas!.IsPlacing && (!mark.IsSelected || side == SizeSide.Height || Side(side) is not null), Begin = BeginSize };
        Canvas.PlacingChanged += ShowMode;
        notesChip = new Border { Child = notes, HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 620, IsHitTestVisible = false }.Styled("HintChip").Spaced(0, 6, 0, 0);
        notes.SetResourceReference(TextBlock.ForegroundProperty, "DangerText");

        var segments = Ui.Across();
        foreach (var (value, name, tip) in new[] { (StageMode.Photo, "Photo", "The photo, with the corners of the paper"), (StageMode.Trace, "Trace", "The paper from above, with the traced shapes and finger grabs"), (StageMode.Layout, "Layout", "The pockets in their places"), (StageMode.Solid, "3D", "The finished block") })
        {
            segments.Children.Add(modes[value] = Ui.Button(name, () => Show(value), "SegmentButton", tip));
            modeEntries[value] = MenuEntry.Create(name, () => Show(value));
        }
        showsTools.Checked += (_, _) => DrawSolid();
        showsTools.Unchecked += (_, _) => DrawSolid();
        showsApart.Click += (_, _) =>
        {
            ShowMode();
            DrawSolid();
            FitSolid();
        };
        Toolbar = Ui.Across(new Border { Child = segments }.Styled("SegmentGroup"), Ui.ToolSeparator(), RotateMenu.Button(session, this), Ui.ToolSeparator(), Ui.Tool("M4,12 H20 M12,12 H12", "Zoom out", () => Zoom(1 / 1.2)), Ui.Tool("M12,4 V20 M4,12 H20", "Zoom in", () => Zoom(1.2)), Ui.Button("Fit view", Fit, "ToolbarTextButton"), Ui.ToolSeparator(), sizeMarks.Switch.Spaced(0, 0, 12, 0), showsTools, showsApart);
        MenuEntries = modeEntries.Values.Append(MenuEntry.Create("_Fit view", Fit)).ToList();

        var brushes = Ui.Across();
        foreach (var (value, name, tip) in new[]
        {
            (TraceTool.Select, "Select", "Click a tool to select it. Drag its finger grabs to move them, and their ends to turn and stretch them"), (TraceTool.Add, "Paint", "Paint over what belongs to a tool or a cutout, to make it larger there. Hold Shift for a straight line"),
            (TraceTool.Erase, "Erase", "Paint over what does not belong to a tool or a cutout, or between two that were taken for one. Hold Shift for a straight line, and go across a cutout to put a wall there"), (TraceTool.Edit, "Edit edge", "Drag the straight edges, corners and curves of a shape. Click a round corner to make it sharp"),
            (TraceTool.Straighten, "Straighten", "Click one of the red lines to go straight there or to take out a step, or drag a line along a part of an edge. Go on from its end with the next line to draw corners beside the tool"), (TraceTool.Measure, "Measure", "Measure any distance. On the paper, all sizes can be corrected by one that is known")
        }) brushes.Children.Add(toolButtons[value] = Ui.Button(name, () => Use(value), "SegmentButton", tip));
        size.VerticalAlignment = VerticalAlignment.Center;
        var sizes = Ui.Across(Ui.Tool("M5,12 H19", "Smaller brush (Ctrl and mouse wheel)", () => Canvas.Brush--), size.Spaced(4, 0, 4, 0), Ui.Tool("M12,5 V19 M5,12 H19", "Larger brush (Ctrl and mouse wheel)", () => Canvas.Brush++));
        brushSizes = new Border { Child = sizes, Padding = new(2, 0, 2, 0) }.Styled("HintChip").Spaced(8, 0, 0, 0);
        evenEdges = Ui.Button("Even out all edges", () => Waiting.For(() => session.Execute(new Features.EvenEdges())), tip: "Takes small steps and bumps from all straight edges of the selected tool").Spaced(8, 0, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(evenEdges, "Even out all edges");
        tools = Ui.Across(ShapeMenu.Button(session, Place).Spaced(0, 0, 8, 0), new Border { Child = brushes, VerticalAlignment = VerticalAlignment.Center }.Styled("SegmentGroup"), brushSizes, evenEdges);
        Canvas.BrushChanged += ShowTool;
        double Measured() => Canvas.Measured is { } line ? (line.To - line.From).Length : 0;
        var real = new SettingsForm(units);
        ruler = new Border
        {
            Child = Ui.Across(new Border { Width = 170, Child = real.Length("It is really", Measured, v =>
            {
                if (Canvas.Measured is { } line && v > 0 && Math.Abs(v - Measured()) > .005) Waiting.For(() => session.Execute(new Features.Calibrate((line.From.X, line.From.Y), (line.To.X, line.To.Y), v)));
            }, tip: "The real length of what was measured, for example with a ruler. All sizes are corrected by it") }, new Border { MaxWidth = 330, VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "Measure a line whose length you know, and enter that length. Do it once across and once from top to bottom.", TextWrapping = TextWrapping.Wrap } }.Spaced(12, 0, 0, 0)),
            HorizontalAlignment = HorizontalAlignment.Left
        }.Styled("HintChip").Spaced(0, 6, 0, 0);
        Canvas.MeasureChanged += () =>
        {
            real.Refresh();
            ruler.IsEnabled = Canvas.Measured is not null;
        };
        units.UnitSystemChanged += _ => real.Refresh();
        ruler.IsEnabled = false;

        welcome = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 470,
            Child = Ui.Stack(Ui.Text("Trace tools from a photo", "SectionHeading"),
                Paragraph("1.  Lay the tools on a white sheet of US Letter or A4 paper, with some space between them. The paper should lie on something darker."),
                Paragraph("2.  Take the photo from straight above, from about half a meter away, with all four corners of the paper in view. Even light without a flash works best."),
                Paragraph("3.  Open the photo here. The size of the paper tells how large the tools are."),
                Ui.Across(Ui.Button("Open a photo…", openPhoto, "PrimaryButton"), Ui.Button("Paste a picture", pastePhoto).Spaced(8, 0, 0, 0)).Spaced(0, 8, 0, 0),
                Ui.Text("A photo can also be dropped on the window.", "Caption").Spaced(0, 10, 0, 0))
        }.Styled("Card");

        solid = Ui.Fill(new Grid(), new UIElement[] { viewport, sizeMarks });
        var hintChip = new Border { Child = hint, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(12, 0, 12, 12), IsHitTestVisible = false }.Styled("HintChip");
        var fit = Ui.Button("Fit bin to cutouts", () => session.Execute(new Features.ChangeBlock(session.Project.Block with { Width = 0, Depth = 0 })), tip: "The bin follows the cutouts again, instead of keeping its size");
        System.Windows.Automation.AutomationProperties.SetName(fit, "Fit bin to cutouts");
        session.Changed += () => fit.IsEnabled = session.Project.Block is not { Width: 0, Depth: 0 };
        fit.IsEnabled = session.Project.Block is not { Width: 0, Depth: 0 };
        photoButton = Ui.Button("Show on the photo", () =>
        {
            Canvas.ShowsPhoto = !Canvas.ShowsPhoto;
            ShowMode();
        }, "SegmentButton", "Puts the layout over the photo in its true size, to compare the bin and the cutouts with what lies there");
        System.Windows.Automation.AutomationProperties.SetName(photoButton, "Show on the photo");
        paperButton = Ui.Button("", () =>
        {
            var trace = session.Project.Trace;
            if (scene?.Model.LikelyPaper is { } size) Waiting.For(() => session.Execute(new Features.ChangeTrace(trace with { Paper = trace.Paper with { Size = size } })));
        }, "PrimaryButton", "Takes the size that suits the proportions of the paper in the photo");
        (paperButton.HorizontalAlignment, paperButton.Visibility) = (HorizontalAlignment.Left, Visibility.Collapsed);
        shapes = Ui.Across(new Border { Child = photoButton, VerticalAlignment = VerticalAlignment.Center }.Styled("SegmentGroup").Spaced(0, 0, 8, 0), ArrangeMenu.Button(session).Spaced(0, 0, 8, 0), fit, SaveMenu.Button(session, files).Spaced(8, 0, 0, 0)).Spaced(0, 6, 0, 0);
        var above = Ui.Stack(tools, ruler, shapes, notesChip, paperButton.Spaced(0, 6, 0, 0)).Spaced(12, 4, 12, 0);
        (above.VerticalAlignment, above.HorizontalAlignment) = (VerticalAlignment.Top, HorizontalAlignment.Left);
        var view = Ui.Fill(new DockPanel(), new UIElement[] { Ui.Stack(title, details.Spaced(0, 3, 0, 0)).Spaced(12, 7, 12, 6).Docked(Dock.Top), Ui.Fill(new Grid { ClipToBounds = true }, new UIElement[] { solid, Canvas, sizeMarks.Grips, above, hintChip, welcome }) });
        view.SetResourceReference(Panel.BackgroundProperty, "CanvasSurface");
        View = view;

        viewport.SizeChanged += (_, _) => { if (fitNext) FitSolid(); };
        session.DocumentChanged += () => fitNext = true;
        Use(TraceTool.Select);
        ShowMode();

        static TextBlock Paragraph(string text) => new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }.Spaced(0, 0, 0, 7);
    }

    public FrameworkElement View { get; }
    public TraceCanvas Canvas { get; }
    /// <summary>Where the block is cut, as it was built last.</summary>
    public PrintCraft3D.ShapeTracer.Geometry.BoxSplit? Split => scene?.Model.Split;
    /// <summary>Another scene is shown.</summary>
    public event Action? Built;
    /// <summary>The photo is shown, and not the block.</summary>
    public bool IsPlain => mode is StageMode.Photo or StageMode.Trace;
    /// <summary>The block as it was built last.</summary>
    public PrintCraft3D.Geometry.Rect2 Area => scene?.Model.Area ?? default;
    public FrameworkElement Toolbar { get; }
    /// <summary>What the views add to the View menu.</summary>
    public IReadOnlyList<Control> MenuEntries { get; }
    /// <summary>The preview could not be built. Carries a message for the user.</summary>
    public event Action<string>? Failed;

    public void Show(StageMode value)
    {
        mode = value;
        ShowMode();
    }

    /// <summary>Lets the user draw something new where they are: on the photo, in the layout, or in 3D.</summary>
    public void Place(Placement next)
    {
        bool isOnPhoto = mode == StageMode.Trace && session.Project.Items.Any(i => i is { IsDrawn: false, IsUsed: true });
        if (!isOnPhoto && (mode != StageMode.Solid || Area.Width <= 0)) Show(StageMode.Layout);
        // It can be moved right after it was drawn.
        Use(TraceTool.Select);
        Canvas.Place(next);
    }

    // What is turned is shown, so it can be seen what a turn did.
    public void RotatePhoto(bool isLeft)
    {
        Canvas.Cancel();
        if (mode is StageMode.Layout or StageMode.Solid) Show(StageMode.Photo);
        Waiting.For(() => session.Execute(new Features.RotatePhoto(isLeft)));
    }

    public void RotateBox(bool isLeft)
    {
        ShowLayout();
        Canvas.FitLayout();
        Waiting.For(() => session.Execute(new Features.RotateLayout(isLeft)));
    }

    /// <summary>Turns only the selected tool in the box.</summary>
    public void RotateTool(bool isLeft)
    {
        ShowLayout();
        if (session.Document.SelectedItem is { } item) Waiting.For(() => session.Execute(new Features.ChangeItem(item with { Turn = item.Turn + (isLeft ? 90 : -90) })));
    }

    void ShowLayout()
    {
        Canvas.Cancel();
        if (mode is StageMode.Photo or StageMode.Trace) Show(StageMode.Layout);
    }

    void Use(TraceTool value)
    {
        Canvas.Tool = value;
        ShowTool();
    }

    void ShowTool()
    {
        foreach (var (value, button) in toolButtons) button.Tag = value == Canvas.Tool ? "Active" : null;
        brushSizes.Visibility = Ui.VisibleIf(Canvas.HasBrush);
        evenEdges.Visibility = Ui.VisibleIf(Canvas.Tool is TraceTool.Edit or TraceTool.Straighten);
        ShowRuler();
        size.Text = $"{units.Format(Canvas.Brush)} {units.Label()}";
        ShowHint();
    }

    void ShowRuler() => ruler.Visibility = Ui.VisibleIf(mode == StageMode.Trace && Canvas.Tool == TraceTool.Measure && session.Document.Photo is not null);

    void ShowMode()
    {
        ShowRuler();
        foreach (var (value, button) in modes) button.Tag = value == mode ? "Active" : null;
        foreach (var (value, entry) in modeEntries) entry.IsChecked = value == mode;
        Canvas.Mode = mode;
        solid.Visibility = Ui.VisibleIf(mode == StageMode.Solid);
        showsApart.Visibility = Ui.VisibleIf(mode == StageMode.Solid && scene?.Pieces.Count > 0);
        if (Canvas.IsApart != IsApart) Canvas.IsApart = IsApart;
        showsTools.Visibility = sizeMarks.Switch.Visibility = Ui.VisibleIf(mode == StageMode.Solid);
        bool hasPhoto = session.Document.Photo is not null;
        tools.Visibility = Ui.VisibleIf(mode is StageMode.Layout or StageMode.Solid || mode == StageMode.Trace && hasPhoto);
        shapes.Visibility = Ui.VisibleIf(mode is StageMode.Layout or StageMode.Solid);
        ((UIElement)photoButton.Parent).Visibility = Ui.VisibleIf(mode == StageMode.Layout);
        photoButton.IsEnabled = hasPhoto;
        photoButton.Tag = hasPhoto && Canvas.ShowsPhoto ? "Active" : null;
        welcome.Visibility = Ui.VisibleIf(!hasPhoto && !Canvas.IsPlacing && (mode is StageMode.Photo or StageMode.Trace || session.Project.Items.Count == 0));
        ShowHint();
    }

    bool IsApart => showsApart.IsChecked == true && scene?.Pieces.Count > 0;

    void ShowHint() => hint.Text = mode switch
    {
        _ when Canvas.IsPlacing => "Drag from one corner to the opposite one to draw the shape, or click for the usual size  ·  Shift makes both sides alike  ·  Ctrl turns snapping off  ·  Esc to stop",
        StageMode.Photo => "Drag the corners to those of the paper  ·  Drag beside them to move the photo  ·  Scroll to zoom",
        _ when Canvas.Tool != TraceTool.Select => Canvas.Tool switch
        {
            TraceTool.Add => "Paint what belongs to a tool or a cutout  ·  Hold Shift for a straight line",
            TraceTool.Erase => "Paint what does not belong to a tool or a cutout  ·  Hold Shift for a straight line, across a cutout for a wall",
            TraceTool.Edit => "Drag an edge, a corner or a curve  ·  Double-click an edge to fill the space beside it  ·  Shift and drag an edge for a new corner, Delete takes one away  ·  Click a red dot for a sharp corner  ·  Ctrl turns snapping off",
            TraceTool.Measure => mode == StageMode.Trace ? "Drag from one end to the other of something flat on the paper  ·  Then enter how long it really is, if that differs" : "Drag from one place to another",
            _ => "Click a red line to go straight there, or a red dot for an even edge or a sharp corner  ·  Or drag a line of your own along an edge  ·  Ctrl turns snapping off"
        } + (Canvas.Tool is TraceTool.Add or TraceTool.Erase ? "  ·  Ctrl turns snapping off  ·  Ctrl and scroll changes the brush" : "") + "  ·  Right-drag to pan",
        StageMode.Layout when Canvas.ShowsPhoto && session.Document.Photo is not null => "The photo is as large as everything else  ·  Drag the squares of the orange bin to where it should end  ·  If something is not as large as in reality, use Measure under Trace",
        StageMode.Layout => "Drag a cutout or the caption to move it, also over others to merge or cut back  ·  Shift and click another one to merge both  ·  Double-click an edge to fill the space beside it  ·  Squares resize an added pocket or the bin, the knob turns  ·  Ctrl turns snapping off, Shift keeps proportions",
        StageMode.Solid when IsApart => "The pieces as they are printed  ·  Drag to orbit  ·  Right-drag to pan  ·  Scroll to zoom",
        _ when mode is StageMode.Layout or StageMode.Solid && scene?.Model.Split is { Lines.Count: > 0 } => "Drag a dashed cut to move it, it stops where the walls beside it are thick enough  ·  Drag a cutout to move it  ·  Shift and click another cutout to merge both  ·  Double-click an edge to fill the space beside it  ·  Ctrl turns snapping off",
        StageMode.Solid => "Drag a cutout or the caption to move it, double-click its edge to fill the space beside it, squares or sizes to resize, the knob to turn  ·  Drag beside them to orbit  ·  Right-drag to pan  ·  Scroll to zoom",
        _ => "Click a tool to select it  ·  Double-click its edge to fill the space beside it  ·  Drag orange finger grabs, and pockets that were added  ·  Drag beside the tools to pan  ·  Scroll to zoom"
    };

    void Zoom(double factor)
    {
        if (mode == StageMode.Solid) camera.Zoom(factor);
        else Canvas.Zoom(factor);
    }

    void Fit()
    {
        if (mode == StageMode.Solid) FitSolid();
        else Canvas.Fit();
    }

    public void Close() => building?.Cancel();

    /// <summary>Draws the same scene in the colors of the theme.</summary>
    public void Redraw()
    {
        Canvas.InvalidateVisual();
        DrawSolid();
    }

    /// <summary>Builds the scene in the background and shows it, unless the project changes before it is done.</summary>
    public void Refresh()
    {
        // A new photo shows what was found in it, or its corners if the paper was not.
        var (document, isKnown) = (session.Document, known.TryGetValue(session.Document, out var before));
        // One that was only turned is not new.
        string source = TracePhoto.SourceOf(session.Project.Photo);
        if (isKnown && before != source) mode = session.Project.Trace.Corners.SequenceEqual(new TraceSettings().Corners) ? StageMode.Photo : StageMode.Trace;
        known.AddOrUpdate(document, source);
        ShowMode();
        ShowTool();
        building?.Cancel();
        var cancel = (building = new()).Token;
        var (project, photo, shown) = (session.Project, session.Document.Photo, scene);
        // Selecting only changes colors.
        if (shown?.Model.Project == project)
        {
            Canvas.Show(shown);
            DrawSolid();
            return;
        }
        Task.Run(() =>
        {
            Action show;
            try
            {
                var built = TraceScene.Create(session.Models, session.Studio, project, photo, shown, cancel);
                show = () => Present(built);
            }
            catch (OperationCanceledException) { return; }
            catch (AggregateException) when (cancel.IsCancellationRequested) { return; }
            catch (Exception ex) { show = () => Failed?.Invoke($"The preview could not be built: {ex.Message}"); }
            // An await would come back on any thread if this was called before the window's message loop runs.
            viewport.Dispatcher.BeginInvoke(() => { if (!cancel.IsCancellationRequested) show(); });
        }, cancel);
    }

    void Present(TraceScene built)
    {
        fitNext |= scene is null || Math.Abs(scene.Model.Area.Width - built.Model.Area.Width) + Math.Abs(scene.Model.Area.Height - built.Model.Area.Height) > 30;
        scene = built;
        ShowMode();
        Canvas.Show(built);
        DrawSolid();
        if (fitNext) FitSolid();
        var (model, used) = (built.Model, built.Parts.Count(p => p.Part.Placed is not null));
        title.Text = model.Mesh is null ? model.Project.Name : $"{model.Project.Name}  ·  block {units.Format(model.Area.Width)} × {units.Format(model.Area.Height)} × {units.Format(model.Height)} {units.Label()}";
        string camera = built.Camera is { } pose ? $"  ·  camera {units.Format(Math.Round(pose.Height))} {units.Label()} above the paper" : "";
        string own = Cutout(built) is { } cut ? $"  ·  {cut.Name}: cutout {units.Format(cut.Size.Width)} × {units.Format(cut.Size.Height)} × {units.Format(cut.Depth)} {units.Label()}" : "";
        details.Text = used == 0 ? "No pockets yet" : $"{(used == 1 ? "1 pocket" : $"{used} pockets")}{(model.Pieces.Count > 1 ? $"  ·  cut into {model.Pieces.Count} pieces{(model.Keys.Count > 0 ? $" with {model.Keys.Count} keys" : "")}" : "")}{own}{camera}";
        const int most = 5;
        notes.Text = string.Join("\n", model.Notes.Take(most)) + (model.Notes.Count > most ? $"\n… and {model.Notes.Count - most} more" : "");
        notesChip.Visibility = Ui.VisibleIf(model.Notes.Count > 0);
        paperButton.Visibility = Ui.VisibleIf(model.LikelyPaper is not null);
        Built?.Invoke();
        paperButton.Content = $"Correct all sizes: the paper is {model.LikelyPaper}";
    }

    /// <summary>The selected cutout with its clearance and finger grabs.</summary>
    (string Name, PrintCraft3D.Geometry.Rect2 Size, double Depth)? Cutout(TraceScene shown)
    {
        int index = session.Document.Selected;
        if (index >= shown.Parts.Count || shown.Parts[index] is not { Part.Placed: { } placed, Edges.Count: > 0 } part) return null;
        return (part.Part.Item.Name, PrintCraft3D.Geometry.Polygons.Bounds(part.Edges.SelectMany(o => o).ToList()), placed.Depth > 0 ? Math.Min(placed.Depth, shown.Model.Height) : shown.Model.Height);
    }

    /// <summary>The outside of the bin, and the selected cutout.</summary>
    IEnumerable<SizeMark> Sizes(TraceScene shown)
    {
        var (area, height) = (shown.Model.Area, shown.Model.Height);
        if (shown.Body is null) yield break;
        yield return new(new(-area.Width / 2, -area.Height / 2, 0, area.Width, area.Height, height), "Bin", area.Width, area.Height, height);
        if (Cutout(shown) is not { } cut) yield break;
        yield return new(new(cut.Size.X - area.X - area.Width / 2, cut.Size.Y - area.Y - area.Height / 2, height - cut.Depth, cut.Size.Width, cut.Size.Height, cut.Depth), "", cut.Size.Width, cut.Size.Height, cut.Depth);
    }

    /// <summary>Which side of the selected pocket faces to the right, or to the back. Null for a tool from the photo, whose size is real, and for a slanted pocket.</summary>
    (int Across, int Along)? Side(SizeSide side)
    {
        if (session.Document.SelectedItem is not { IsDrawn: true } item) return null;
        var (x, y) = Features.Snapping.Turned(side == SizeSide.Width ? (1, 0) : (0, 1), -item.Turn);
        return Math.Max(Math.Abs(x), Math.Abs(y)) < .9999 ? null : ((int)Math.Round(x), (int)Math.Round(y));
    }

    /// <summary>Changes the bin or the selected cutout when its size is let go.</summary>
    SizeDrag? BeginSize(SizeMark mark, SizeSide side, bool isLow)
    {
        // Moving the focus applies what was typed before.
        Canvas.Focus();
        if (scene is not { } shown) return null;
        void Run(PrintCraft3D.Commands.ICommand command) => Waiting.For(() => session.Execute(command));
        var area = shown.Model.Area;
        if (!mark.IsSelected)
            return new(size => Run(side switch
            {
                SizeSide.Height => new Features.ChangeBlock(session.Project.Block with { Height = size }),
                SizeSide.Width => new Features.ResizeBin(new(isLow ? area.Right - Math.Max(15, size) : area.X, area.Y, Math.Max(15, size), area.Height)),
                _ => new Features.ResizeBin(new(area.X, isLow ? area.Bottom - Math.Max(15, size) : area.Y, area.Width, Math.Max(15, size)))
            }));
        if (session.Document.SelectedItem is not { } item) return null;
        if (side == SizeSide.Height) return new(size => Run(new Features.ChangeItem(item with { Depth = size })));
        if (Side(side) is not { } to || (side == SizeSide.Width ? mark.Width : mark.Depth) is not { } before) return null;
        var (across, along) = isLow ? (-to.Across, -to.Along) : to;
        var own = PocketForms.SizeOf(item);
        return new(size => Run(new Features.ChangeItem(PocketForms.Dragged(item, across, along, own.Width + Math.Abs(across) * (size - before), own.Height + Math.Abs(along) * (size - before)), IsAlone: true)));
    }

    void DrawSolid()
    {
        viewport.Children.Clear();
        sizeMarks.Show(scene is null || IsApart ? Array.Empty<SizeMark>() : Sizes(scene).ToArray());
        if (scene is null) return;
        var group = new Model3DGroup();
        foreach (var light in Scenery.Lights()) group.Children.Add(light);
        if (IsApart)
            foreach (var (mesh, offset) in scene.Pieces)
            {
                var piece = Scenery.Model(new(mesh, BodyColor, default, 0));
                group.Children.Add(new Model3DGroup { Children = { piece }, Transform = new TranslateTransform3D(offset.X, offset.Y, offset.Z) });
            }
        else if (scene.Body is { } body) group.Children.Add(Scenery.Model(new(body, BodyColor, default, 0)));
        if (!IsApart && scene.Text is { } text) group.Children.Add(Scenery.Model(new(text, TextColor, default, 0)));
        if (!IsApart && showsTools.IsChecked == true && scene.Body is not null)
            foreach (var part in scene.Parts) if (part.Solid is { } tool) group.Children.Add(Scenery.Model(new(tool, ToolColor, default, 0)));
        const double around = 30;
        var box = Box();
        if (!box.IsEmpty)
        {
            var ground = new MeshGeometry3D
            {
                Positions = new() { new(box.X - around, box.Y - around, -.4), new(box.X + box.SizeX + around, box.Y - around, -.4), new(box.X + box.SizeX + around, box.Y + box.SizeY + around, -.4), new(box.X - around, box.Y + box.SizeY + around, -.4) },
                TriangleIndices = new() { 0, 1, 2, 0, 2, 3 }
            };
            group.Children.Add(new GeometryModel3D(ground, new DiffuseMaterial((Brush)viewport.FindResource("GroundSurface"))));
        }
        viewport.Children.Add(new ModelVisual3D { Content = group });
    }

    Rect3D Box() => IsApart ? scene!.Pieces.Select(p => Rect3D.Offset(p.Mesh.Bounds, p.Offset.X, p.Offset.Y, p.Offset.Z)).Aggregate(Rect3D.Union) : scene?.Body?.Bounds ?? Rect3D.Empty;

    void FitSolid()
    {
        if (Box() is not { IsEmpty: false } box || viewport.ActualWidth < 1) return;
        fitNext = false;
        camera.Fit(box);
    }
}
