using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace PrintCraft3D.ToolViews;

/// <summary>An entry of a list that is greyed out while it conflicts with the rest of the design. Its tooltip says why.</summary>
sealed class Option : INotifyPropertyChanged
{
    readonly string text;
    string? conflict;
    public Option(string text) => this.text = text;

    public event PropertyChangedEventHandler? PropertyChanged;
    public bool IsFree => conflict is null;
    public string? Conflict
    {
        get => conflict;
        set
        {
            if (conflict == value) return;
            conflict = value;
            PropertyChanged?.Invoke(this, new(null));
        }
    }

    /// <summary>What lists show and screen readers say.</summary>
    public override string ToString() => text;

    public static Style Style()
    {
        var style = new Style(typeof(ComboBoxItem), Application.Current?.TryFindResource(typeof(ComboBoxItem)) as Style);
        style.Setters.Add(new Setter(UIElement.IsEnabledProperty, new Binding(nameof(IsFree))));
        style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(nameof(Conflict))));
        style.Setters.Add(new Setter(ToolTipService.ShowOnDisabledProperty, true));
        return style;
    }
}
