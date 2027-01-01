using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.BlockedAreas;

namespace PrintCraft3D.DrawerOrganizer.Views.Settings;

/// <summary>Places in the drawer that bins must keep free.</summary>
sealed class BlockedAreasPanel : SettingsPanel
{
    [Part] Button AddBlockedRectangleButton = null!, AddBlockedCircleButton = null!, DeleteBlockedButton = null!;
    [Part] ComboBox BlockedPicker = null!;
    [Part] StackPanel BlockedFields = null!;
    [Part] TextBlock BlockedXLabel = null!, BlockedYLabel = null!, BlockedWidthLabel = null!, BlockedDepthLabel = null!, BlockedClearanceLabel = null!;
    [Part] TextBox BlockedXBox = null!, BlockedYBox = null!, BlockedWidthBox = null!, BlockedDepthBox = null!, BlockedClearanceBox = null!;

    readonly NumberField x, y, width, depth, clearance;
    int selected;

    public BlockedAreasPanel(FrameworkElement root, DrawerSession session, IUnitPreferences units) : base(root, session, units)
    {
        x = Number(BlockedXBox, Apply);
        y = Number(BlockedYBox, Apply);
        width = Number(BlockedWidthBox, Apply);
        depth = Number(BlockedDepthBox, Apply);
        clearance = Number(BlockedClearanceBox, Apply);
        AddBlockedRectangleButton.Click += (_, _) => Add(BlockedKind.Rectangle);
        AddBlockedCircleButton.Click += (_, _) => Add(BlockedKind.Circle);
        DeleteBlockedButton.Click += (_, _) => Run(new DeleteBlockedArea(selected));
        OnSelected(BlockedPicker, i =>
        {
            selected = i;
            Refresh(force: true);
        });
    }

    void Add(BlockedKind kind)
    {
        selected = Project.BlockedAreas.Count;
        Run(new AddBlockedArea(kind));
    }

    void Apply() => Run(new SetBlockedArea(selected, x.TakeEdit(), y.TakeEdit(), width.TakeEdit(), depth.TakeEdit(), clearance.TakeEdit()));

    protected override void Show(OrganizerDocument document, bool force)
    {
        var areas = document.Project.BlockedAreas;
        BlockedFields.Visibility = areas.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (areas.Count == 0) return;
        selected = Math.Clamp(selected, 0, areas.Count - 1);
        BlockedPicker.ItemsSource = areas.Select((a, i) => $"{i + 1}  ·  {a.Kind}  ·  {Units.Format(a.Width)} × {Units.Format(a.Depth)} {Units.Label()}").ToList();
        BlockedPicker.SelectedIndex = selected;
        BlockedXLabel.Text = "From left";
        BlockedYLabel.Text = "From front";
        BlockedWidthLabel.Text = "Width";
        BlockedDepthLabel.Text = "Depth";
        BlockedClearanceLabel.Text = "Clearance around it";
        var area = areas[selected];
        x.Show(area.X, force);
        y.Show(area.Y, force);
        width.Show(area.Width, force);
        depth.Show(area.Depth, force);
        clearance.Show(area.Clearance, force);
    }
}
