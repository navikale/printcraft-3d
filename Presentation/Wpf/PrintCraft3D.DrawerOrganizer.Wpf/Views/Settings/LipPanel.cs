using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Lips;

namespace PrintCraft3D.DrawerOrganizer.Views.Settings;

/// <summary>The lip profile. Nothing is applied until the user asks for it, except with the arrow keys.</summary>
sealed class LipPanel : SettingsPanel
{
    [Part] ComboBox LipPicker = null!, LipScopePicker = null!;
    [Part] TextBox LipWidthBox = null!, LipHeightBox = null!;
    [Part] TextBlock LipWidthLabel = null!, LipHeightLabel = null!;
    [Part] CheckBox LipFrontCheck = null!, LipBackCheck = null!, LipLeftCheck = null!, LipRightCheck = null!;
    [Part] Button ApplyLipButton = null!;

    readonly NumberField width, height;
    readonly Dictionary<LipWalls, CheckBox> walls;

    public LipPanel(FrameworkElement root, DrawerSession session, IUnitPreferences units) : base(root, session, units)
    {
        width = Number(LipWidthBox, Apply, commitOnLeave: false);
        height = Number(LipHeightBox, Apply, commitOnLeave: false);
        walls = new() { [LipWalls.Front] = LipFrontCheck, [LipWalls.Back] = LipBackCheck, [LipWalls.Left] = LipLeftCheck, [LipWalls.Right] = LipRightCheck };
        LipScopePicker.SelectedIndex = 1;
        ApplyLipButton.Click += (_, _) => Apply();
    }

    void Apply() => Run(new ApplyLip(
        LipPicker.SelectedIndex == 1 ? LipContour.Inside : LipContour.Outside,
        walls.Where(w => w.Value.IsChecked == true).Aggregate(LipWalls.None, (all, w) => all | w.Key),
        width.Value, height.Value, AllBins: LipScopePicker.SelectedIndex == 1));

    protected override void Show(OrganizerDocument document, bool force)
    {
        LipWidthLabel.Text = "Lip width";
        LipHeightLabel.Text = "Lip height";
        var (project, bin) = (document.Project, document.SelectedBin);
        LipPicker.SelectedIndex = (bin?.Lip ?? project.Lip) is LipContour.Inside or LipContour.LegacyInside ? 1 : 0;
        width.Show(bin?.LipWidth ?? project.LipWidth, force);
        height.Show(bin?.LipHeight ?? project.LipHeight, force);
        if (bin is not null) foreach (var (wall, check) in walls) check.IsChecked = bin.LipWalls.HasFlag(wall);
    }
}
