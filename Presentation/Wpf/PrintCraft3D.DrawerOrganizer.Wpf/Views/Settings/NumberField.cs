using System.Globalization;
using System.Windows.Controls;
using System.Windows.Input;

namespace PrintCraft3D.DrawerOrganizer.Views.Settings;

/// <summary>A text box for a length. Stored in millimeters, shown in the user's unit.</summary>
sealed class NumberField
{
    const double Step = .01;

    readonly TextBox box;
    readonly IUnitPreferences units;
    double? stored;
    bool showing;

    /// <param name="commit">Applies the edited value: after Enter, an arrow key, and, unless turned off, when the box loses focus.</param>
    public NumberField(TextBox box, IUnitPreferences units, Action commit, bool commitOnLeave = true)
    {
        (this.box, this.units) = (box, units);
        box.TextChanged += (_, _) =>
        {
            if (showing) return;
            IsEdited = true;
            Edited?.Invoke();
        };
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Up or Key.Down) || Parse() is not { } shown) return;
            e.Handled = true;
            SetText(Math.Round(shown + (e.Key == Key.Up ? Step : -Step), 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture));
            IsEdited = true;
            commit();
            box.CaretIndex = box.Text.Length;
        };
        if (box.Parent is PrintCraft3D.ToolViews.PropertyRow row) PrintCraft3D.ToolViews.Scrubbing.Attach(row.Label, box, Parse, () => units.CurrentUnit == UnitSystem.Inches ? .02 : .5, v => Math.Round(v, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture), () => { if (IsEdited) commit(); });
        if (!commitOnLeave) return;
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (IsEdited) commit();
        };
        // A box that was not edited must not write back its rounded display value.
        box.LostKeyboardFocus += (_, _) =>
        {
            if (IsEdited) commit();
            Show(stored, force: true);
        };
    }

    /// <summary>Raised while the user types.</summary>
    public event Action? Edited;

    /// <summary>True if the box holds input that was not applied yet.</summary>
    public bool IsEdited { get; private set; }
    public bool IsValid => Parse() is not null;

    /// <summary>The value as shown, in millimeters, or null if the box does not hold a number.</summary>
    public double? Value => !IsEdited ? stored : Parse() is { } shown ? units.ToMillimeters(shown) : null;

    /// <summary>Returns the value if the user changed it, and treats it as applied from then on.</summary>
    public double? TakeEdit()
    {
        var value = IsEdited ? Value : null;
        IsEdited = false;
        return value;
    }

    /// <summary>Shows a stored value. A box the user is typing in is left alone, since reformatting it would interrupt the input.</summary>
    public void Show(double? millimeters, bool force = false)
    {
        stored = millimeters;
        box.Tag = units.Label();
        if (!force && box.IsKeyboardFocusWithin) return;
        SetText(millimeters is { } value ? units.Format(value) : "");
        IsEdited = false;
    }

    public void Focus() => box.Focus();

    double? Parse() => double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;

    void SetText(string text)
    {
        showing = true;
        box.Text = text;
        showing = false;
    }
}
