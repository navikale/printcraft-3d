using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Labels;

namespace PrintCraft3D.DrawerOrganizer.Views.Settings;

/// <summary>The label of the selected bins.</summary>
sealed class LabelPanel : SettingsPanel
{
    static readonly LipWalls[] Walls = { LipWalls.Front, LipWalls.Back, LipWalls.Left, LipWalls.Right };

    [Part] ComboBox LabelStylePicker = null!, LabelWallPicker = null!;
    [Part] TextBox LabelTextBox = null!, LabelPlateWidthBox = null!, LabelPlateHeightBox = null!;
    [Part] TextBlock LabelPlateWidthLabel = null!, LabelPlateHeightLabel = null!;
    [Part] StackPanel LabelFields = null!;
    [Part] CheckBox LabelLooseCheck = null!, LabelStraightCheck = null!;
    [Part] Button LabelAllButton = null!;

    readonly NumberField width, height;
    (OrganizerDocument Document, int Bin) shown;

    public LabelPanel(FrameworkElement root, DrawerSession session, IUnitPreferences units) : base(root, session, units)
    {
        width = Number(LabelPlateWidthBox, () => Set(Label with { Width = width!.TakeEdit() ?? Label.Width }));
        height = Number(LabelPlateHeightBox, () => Set(Label with { Height = height!.TakeEdit() ?? Label.Height }));
        OnSelected(LabelStylePicker, index => Set(Label with { Style = (LabelStyle)index }));
        OnSelected(LabelWallPicker, index => Set(Label with { Wall = Walls[index] }));
        LabelTextBox.LostKeyboardFocus += (_, _) => ApplyText();
        LabelTextBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            ApplyText();
        };
        OnToggled(LabelStraightCheck, on => Set(Label with { IsStraight = on }));
        OnToggled(LabelLooseCheck, on => Set(Label with { HasLooseLetters = on }));
        LabelAllButton.Click += (_, _) => Run(new SetLabel(Label, AllBins: true));
    }

    BinLabel Label => Session.Active.SelectedBin?.Label ?? new();
    void Set(BinLabel label) => Run(new SetLabel(label));

    void ApplyText()
    {
        // The box may still hold the text of a bin that is no longer selected.
        if (shown == (Session.Active, Project.SelectedBin) && LabelTextBox.Text.Trim() != Label.Text) Set(Label with { Text = LabelTextBox.Text });
    }

    protected override void Show(OrganizerDocument document, bool force)
    {
        var now = (document, document.Project.SelectedBin);
        if (shown != now) (shown, force) = (now, true);
        for (int i = 0; i < LabelStylePicker.Items.Count; i++)
        {
            if (LabelStylePicker.Items[i] is not ComboBoxItem item) continue;
            string? conflict = i != (int)Label.Style && document.SelectedBin is { } bin ? Conflicts.Label(bin, (LabelStyle)i) : null;
            (item.IsEnabled, item.ToolTip) = (conflict is null, conflict);
            ToolTipService.SetShowOnDisabled(item, true);
        }
        LabelStylePicker.SelectedIndex = (int)Label.Style;
        LabelWallPicker.SelectedIndex = Array.IndexOf(Walls, Label.Wall);
        LabelFields.Visibility = Label.Style == LabelStyle.None ? Visibility.Collapsed : Visibility.Visible;
        LabelTextBox.IsEnabled = document.SelectedBins.Count <= 1;
        if (force || !LabelTextBox.IsKeyboardFocused) LabelTextBox.Text = Label.Text;
        LabelPlateWidthLabel.Text = "Label width";
        LabelPlateHeightLabel.Text = "Label height";
        LabelStraightCheck.IsChecked = Label.IsStraight;
        LabelLooseCheck.IsChecked = Label.HasLooseLetters;
        LabelLooseCheck.Visibility = Label.Style == LabelStyle.RaisedText ? Visibility.Visible : Visibility.Collapsed;
        width.Show(Label.Width, force);
        height.Show(Label.Height, force);
    }
}
