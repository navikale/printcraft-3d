using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Shapes;

namespace PrintCraft3D.DrawerOrganizer.Views.Settings;

/// <summary>Chooses and sizes an outline. The panels for drawers and bins only differ in the commands they run.</summary>
abstract class ShapePanel : SettingsPanel
{
    [Part] ComboBox ShapePicker = null!, CornerPicker = null!, CornerStylePicker = null!, SidesPicker = null!;
    [Part] FrameworkElement CornerPart = null!, CornerSizePart = null!, CutPart = null!, CutWidthPart = null!, CutDepthPart = null!, CutOffsetPart = null!, CutOffsetField = null!, SidesPart = null!;
    [Part] TextBlock CornerWidthLabel = null!, CornerDepthLabel = null!, CutWidthLabel = null!, CutDepthLabel = null!, CutOffsetLabel = null!, HintText = null!;
    [Part] TextBox CornerWidthBox = null!, CornerDepthBox = null!, CutWidthBox = null!, CutDepthBox = null!, CutOffsetBox = null!;
    [Part] CheckBox CenterCheck = null!;
    [Part] Button TurnButton = null!, FlipSidewaysButton = null!, FlipBackButton = null!, ImportButton = null!;

    readonly IReadOnlyList<(ShapeKind Kind, string Name)> kinds;
    readonly NumberField cornerWidth, cornerDepth, cutWidth, cutDepth, cutOffset;

    /// <param name="pickOutline">Asks for a file and reads its outline, or returns null.</param>
    protected ShapePanel(FrameworkElement root, DrawerSession session, IUnitPreferences units, Func<Outline?> pickOutline, params (ShapeKind Kind, string Name)[] kinds) : base(root, session, units)
    {
        this.kinds = new[] { (ShapeKind.Rectangle, "Rectangle"), (ShapeKind.Corners, "Rectangle with shaped corners") }.Concat(kinds)
            .Concat(new[] { (ShapeKind.LShape, "L shape"), (ShapeKind.TShape, "T shape"), (ShapeKind.UShape, "U shape"), (ShapeKind.Trapezoid, "Trapezoid"), (ShapeKind.Triangle, "Triangle") })
            .Append((ShapeKind.Custom, "Custom points")).ToList();
        ShapePicker.ItemsSource = this.kinds.Select(k => k.Name).ToList();
        SidesPicker.ItemsSource = Enumerable.Range(FootprintShape.MinimumSides, FootprintShape.MaximumSides - FootprintShape.MinimumSides + 1).ToList();
        CornerPicker.SelectedIndex = 0;

        cornerWidth = Number(CornerWidthBox, ApplyCorner);
        cornerDepth = Number(CornerDepthBox, ApplyCorner);
        cutWidth = Number(CutWidthBox, ApplyCut);
        cutDepth = Number(CutDepthBox, ApplyCut);
        cutOffset = Number(CutOffsetBox, ApplyCut);
        OnSelected(ShapePicker, i => Run(Choose(this.kinds[i].Kind)));
        OnSelected(CornerPicker, _ => Refresh(force: true));
        OnSelected(CornerStylePicker, i => Run(Edit(new(Corner, (CornerStyle)i))));
        OnSelected(SidesPicker, i => Run(Edit(new(Sides: FootprintShape.MinimumSides + i))));
        OnToggled(CenterCheck, centered => Run(Edit(centered ? new(Center: true) : new(CutOffset: cutOffset.Value))));
        TurnButton.Click += (_, _) => Run(Turn());
        FlipSidewaysButton.Click += (_, _) => Run(Flip(sideways: true));
        FlipBackButton.Click += (_, _) => Run(Flip(sideways: false));
        ImportButton.Click += (_, _) => { if (pickOutline() is { } outline) Run(Import(outline)); };
    }

    protected abstract ICommand Choose(ShapeKind kind);
    protected abstract ICommand Edit(ShapeEdit edit);
    protected abstract ICommand Turn();
    protected abstract ICommand Flip(bool sideways);
    protected abstract ICommand Import(Outline outline);

    int? Corner => CornerPicker.SelectedIndex is var i and > 0 ? i - 1 : null;
    void ApplyCorner() => Run(Edit(new(Corner, CornerWidth: cornerWidth.TakeEdit(), CornerDepth: cornerDepth.TakeEdit())));
    void ApplyCut() => Run(Edit(new(CutWidth: cutWidth.TakeEdit(), CutDepth: cutDepth.TakeEdit(), CutOffset: cutOffset.TakeEdit())));

    protected static Visibility VisibleIf(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    /// <param name="shape">Null for a rectangle.</param>
    /// <param name="isChosen">False if the outline is none of the choices.</param>
    /// <param name="hint">Shown instead of the hint for the kind of shape.</param>
    protected void ShowShape(FootprintShape? shape, double width, double depth, bool force, bool isChosen = true, string? hint = null)
    {
        var kind = shape?.Kind ?? ShapeKind.Rectangle;
        ShapePicker.SelectedIndex = isChosen ? Enumerable.Range(0, kinds.Count).FirstOrDefault(i => kinds[i].Kind == kind) : -1;

        CornerPart.Visibility = VisibleIf(kind == ShapeKind.Corners);
        if (shape?.Corners is { Count: 4 } corners)
        {
            var corner = corners[Corner ?? 0];
            CornerStylePicker.SelectedIndex = (int)corner.Style;
            CornerSizePart.Visibility = VisibleIf(corner.Style != CornerStyle.Square);
            CornerWidthLabel.Text = "Width";
            CornerDepthLabel.Text = "Depth";
            cornerWidth.Show(corner.Width, force);
            cornerDepth.Show(corner.Depth, force);
        }

        bool hasCut = kind is ShapeKind.LShape or ShapeKind.TShape or ShapeKind.UShape, hasWidth = hasCut || kind == ShapeKind.Trapezoid;
        CutPart.Visibility = VisibleIf(hasWidth);
        CutDepthPart.Visibility = VisibleIf(hasCut);
        CutOffsetPart.Visibility = VisibleIf(kind is ShapeKind.UShape or ShapeKind.Trapezoid or ShapeKind.Triangle);
        CutWidthLabel.Text = kind switch { ShapeKind.Trapezoid => "Short side", ShapeKind.TShape => "Cut each side", ShapeKind.UShape => "Opening width", _ => "Cut width" };
        CutDepthLabel.Text = kind == ShapeKind.UShape ? "Opening depth" : "Cut depth";
        CutOffsetLabel.Text = kind switch { ShapeKind.Triangle => "Tip position", ShapeKind.Trapezoid => "Short side starts at", _ => "Opening starts at" };
        CutOffsetField.Visibility = VisibleIf(shape?.CutOffset is not null);
        CenterCheck.IsChecked = shape?.CutOffset is null;
        if (shape is not null)
        {
            double along = shape.Turns % 2 == 0 ? width : depth;
            cutWidth.Show(shape.CutWidth, force);
            cutDepth.Show(shape.CutDepth, force);
            cutOffset.Show(shape.CutOffset ?? Math.Max(0, (along - (hasWidth ? shape.CutWidth : 0)) / 2), force);
            SidesPicker.SelectedIndex = shape.Sides - FootprintShape.MinimumSides;
        }
        SidesPart.Visibility = VisibleIf(kind == ShapeKind.Polygon);

        hint ??= kind == ShapeKind.Custom ? "Top view: drag a point to move it, drag a small dot to add one, right-click a point to remove it." : null;
        HintText.Text = hint ?? "";
        HintText.Visibility = VisibleIf(hint is not null);
    }
}

sealed class DrawerShapePanel : ShapePanel
{
    [Part] FrameworkElement ScopePart = null!, RadiusPart = null!, LockCheck = null!, RegularButton = null!;

    public DrawerShapePanel(FrameworkElement root, DrawerSession session, IUnitPreferences units, Func<Outline?> pickOutline) : base(root, session, units, pickOutline, (ShapeKind.Ellipse, "Circle / oval"))
    {
        ScopePart.Visibility = RadiusPart.Visibility = LockCheck.Visibility = Visibility.Collapsed;
        RegularButton.Visibility = Visibility.Collapsed;
    }

    protected override ICommand Choose(ShapeKind kind) => new SetDrawerShape(kind);
    protected override ICommand Edit(ShapeEdit edit) => new EditDrawerShape(edit);
    protected override ICommand Turn() => new TurnDrawerShape();
    protected override ICommand Flip(bool sideways) => new FlipDrawerShape(sideways);
    protected override ICommand Import(Outline outline) => new ImportDrawerOutline(outline);

    protected override void Show(OrganizerDocument document, bool force) => ShowShape(document.Project.DrawerShape, document.Project.DrawerWidth, document.Project.DrawerDepth, force);
}

sealed class BinShapePanel : ShapePanel
{
    [Part] ComboBox ScopePicker = null!;
    [Part] TextBlock RadiusLabel = null!;
    [Part] TextBox BinRadiusBox = null!;
    [Part] CheckBox LockCheck = null!;
    [Part] Button DefaultRadiusButton = null!, RegularButton = null!;

    readonly NumberField radius;

    public BinShapePanel(FrameworkElement root, DrawerSession session, IUnitPreferences units, Func<Outline?> pickOutline) : base(root, session, units, pickOutline,
        (ShapeKind.Drawer, "Follow drawer walls"), (ShapeKind.Ellipse, "Circle / oval"), (ShapeKind.Capsule, "Capsule"), (ShapeKind.Polygon, "Polygon"))
    {
        ScopePicker.SelectedIndex = 0;
        radius = Number(BinRadiusBox, () => Run(new SetBinRadius(radius!.TakeEdit() ?? radius.Value, AllBins)));
        DefaultRadiusButton.Click += (_, _) => Run(new SetBinRadius(null, AllBins));
        RegularButton.Click += (_, _) => Run(new MakeBinRegular());
        OnToggled(LockCheck, locked => Run(new LockBinProportions(locked)));
    }

    bool AllBins => ScopePicker.SelectedIndex == 1;

    protected override ICommand Choose(ShapeKind kind) => new SetBinShape(kind, AllBins);
    protected override ICommand Edit(ShapeEdit edit) => new EditBinShape(edit, AllBins);
    protected override ICommand Turn() => new TurnBin();
    protected override ICommand Flip(bool sideways) => new FlipBin(sideways);
    protected override ICommand Import(Outline outline) => new ImportBinOutline(outline);

    protected override void Show(OrganizerDocument document, bool force)
    {
        if (document.SelectedBin is not { } bin) return;
        ShowShape(bin.Shape, bin.Width, bin.Depth, force, isChosen: !bin.IsComposite,
            bin.IsComposite ? "Merged from several bins. Choosing an outline replaces the merged one." : bin.FollowsDrawer ? "The bin is cut off where it would leave the drawer." : null);
        RadiusLabel.Text = "Corner radius";
        radius.Show(bin.CornerRadius ?? document.Project.Radius, force);
        DefaultRadiusButton.IsEnabled = bin.CornerRadius is not null;
        RegularButton.IsEnabled = bin.Shape?.Kind is ShapeKind.Ellipse or ShapeKind.Polygon;
        LockCheck.Visibility = VisibleIf(bin is { IsShaped: true, FollowsDrawer: false });
        LockCheck.IsChecked = bin.Shape?.LockedRatio is not null;
    }
}
