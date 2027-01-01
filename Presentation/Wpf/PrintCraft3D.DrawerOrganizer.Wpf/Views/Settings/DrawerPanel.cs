using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Clearances;
using PrintCraft3D.DrawerOrganizer.Features.Drawer;
using PrintCraft3D.DrawerOrganizer.Features.Shapes;
using PrintCraft3D.DrawerOrganizer.Features.Spacing;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.DrawerOrganizer.Views.Preview;
using PrintCraft3D.ToolViews;

namespace PrintCraft3D.DrawerOrganizer.Views.Settings;

/// <summary>Ready-made layouts, drawer size, starter grid, gap and clearances.</summary>
sealed class DrawerPanel : SettingsPanel
{
    [Part] TextBox DrawerWidthBox = null!, DrawerDepthBox = null!, RowsBox = null!, ColsBox = null!, GapBox = null!, ClearanceLeftBox = null!, ClearanceRightBox = null!, ClearanceFrontBox = null!, ClearanceBackBox = null!;
    [Part] TextBlock DrawerWidthLabel = null!, DrawerDepthLabel = null!, GapLabel = null!, ClearanceLeftLabel = null!, ClearanceRightLabel = null!, ClearanceFrontLabel = null!, ClearanceBackLabel = null!;
    [Part] CheckBox TrimGridCheck = null!, SnapCheck = null!, ClearanceSameCheck = null!;
    [Part] Button GridButton = null!, RepairFitButton = null!;
    [Part] StackPanel ReadyMadeHost = null!;

    readonly NumberField width, depth, gap;
    readonly Dictionary<BinEdge, NumberField> clearances;

    public DrawerPanel(FrameworkElement root, DrawerSession session, IUnitPreferences units, BinMeshes meshes) : base(root, session, units)
    {
        ReadyMadeHost.Children.Add(Ui.Stack(
            PresetMenu.Button("Start from a ready-made layout…", "Replaces all bins. Layouts adapt to the size of your drawer", DrawerSets.All.Select(set => new PresetChoice(set.Name, set.Description, () => Picture(set.Example(), meshes), () => Run(new UseDrawerSet(set)), set.Group)))).Spaced(10, 6, 8, 6));
        width = Number(DrawerWidthBox, ApplySize);
        depth = Number(DrawerDepthBox, ApplySize);
        gap = Number(GapBox, () => Run(new SetGap(gap!.TakeEdit())));
        clearances = new()
        {
            [BinEdge.Left] = Number(ClearanceLeftBox, () => ApplyClearance(BinEdge.Left)), [BinEdge.Right] = Number(ClearanceRightBox, () => ApplyClearance(BinEdge.Right)),
            [BinEdge.Front] = Number(ClearanceFrontBox, () => ApplyClearance(BinEdge.Front)), [BinEdge.Back] = Number(ClearanceBackBox, () => ApplyClearance(BinEdge.Back))
        };
        GridButton.Click += (_, _) => Run(new ApplyGrid(Count(RowsBox), Count(ColsBox), gap.TakeEdit()));
        RepairFitButton.Click += (_, _) => Run(new RepairLayout());
        OnToggled(TrimGridCheck, trim => Run(new SetGridTrimming(trim)));
        OnToggled(SnapCheck, session.SetSnap);
        OnToggled(ClearanceSameCheck, same => { if (same) ApplyClearance(BinEdge.Left); else Run(new SeparateClearances()); });
    }

    static IReadOnlyList<PaintedMesh> Picture(OrganizerProject project, BinMeshes meshes) => project.Bins.Select((bin, i) =>
    {
        var mesh = ViewportMeshes.Convert(meshes.Build(bin, project));
        mesh.Freeze();
        return new PaintedMesh(mesh, Color.FromRgb(118, 166, 192), default, i);
    }).ToList();

    void ApplySize() => Run(new ResizeDrawer(width.TakeEdit(), depth.TakeEdit()));
    void ApplyClearance(BinEdge side) => Run(new SetClearance(side, clearances[side].TakeEdit(), ClearanceSameCheck.IsChecked == true));
    static int? Count(TextBox box) => int.TryParse(box.Text, out var count) ? count : null;

    protected override void Show(OrganizerDocument document, bool force)
    {
        var project = document.Project;
        DrawerWidthLabel.Text = "Width";
        DrawerDepthLabel.Text = "Depth";
        GapLabel.Text = "Fixed gap";
        ClearanceLeftLabel.Text = "Left";
        ClearanceRightLabel.Text = "Right";
        ClearanceFrontLabel.Text = "Front";
        ClearanceBackLabel.Text = "Back";
        width.Show(project.DrawerWidth, force);
        depth.Show(project.DrawerDepth, force);
        gap.Show(project.Gap, force);
        RowsBox.Text = project.Rows.ToString(CultureInfo.InvariantCulture);
        ColsBox.Text = project.Columns.ToString(CultureInfo.InvariantCulture);
        TrimGridCheck.IsChecked = project.TrimGrid;
        SnapCheck.IsChecked = project.Snap;
        ClearanceSameCheck.IsChecked = project.SameClearanceForAllSides;
        foreach (var (side, field) in clearances) field.Show(Clearance.Displayed(project, side), force);
    }
}
