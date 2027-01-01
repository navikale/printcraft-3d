using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.MoveBins;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Views.Shell;

/// <summary>Arrow keys move the selected bin by .01, and by .1 in total when pressed twice quickly. With Ctrl they resize it.</summary>
sealed class NudgeKeys
{
    static readonly TimeSpan DoubleTap = TimeSpan.FromMilliseconds(500);
    readonly DrawerSession session;
    readonly IUnitPreferences units;
    (Key Key, bool Resize, DateTime Time) last;

    public NudgeKeys(DrawerSession session, IUnitPreferences units) => (this.session, this.units) = (session, units);

    public void Handle(KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBoxBase or ComboBox or ComboBoxItem or Button or MenuItem or TabItem || session.Active.SelectedBin is null) return;
        BinEdge? direction = e.Key switch { Key.Left => BinEdge.Left, Key.Right => BinEdge.Right, Key.Up => BinEdge.Back, Key.Down => BinEdge.Front, _ => null };
        if (direction is null) return;
        bool resize = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var now = DateTime.UtcNow;
        bool isSecondTap = !e.IsRepeat && e.Key == last.Key && resize == last.Resize && now - last.Time <= DoubleTap;
        last = (e.Key, resize, now);
        session.Execute(new NudgeBin(direction.Value, units.ToMillimeters(isSecondTap ? .09 : .01), resize));
        e.Handled = true;
    }
}
