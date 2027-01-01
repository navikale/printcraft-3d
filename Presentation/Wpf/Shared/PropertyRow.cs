using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace PrintCraft3D.ToolViews;

/// <summary>A setting on one line: its name in a column at the left, and its field in the rest. The columns of all rows line up.</summary>
sealed class PropertyRow : Panel
{
    /// <summary>Space below every row.</summary>
    public const double Gap = 3;
    /// <summary>The same as FieldHeight of the theme.</summary>
    public const double FieldHeight = 22;
    const double Space = 6;

    public PropertyRow(TextBlock label, FrameworkElement field)
    {
        (Label, Field, Margin) = (label, field, new(0, 0, 0, Gap));
        (label.Margin, label.VerticalAlignment, field.Margin) = (default, VerticalAlignment.Center, default);
        Children.Add(label);
        Children.Add(field);
    }

    public TextBlock Label { get; }
    public FrameworkElement Field { get; }
    /// <summary>Set by a pair, which shares its width between two rows.</summary>
    public double? LabelWidth { get; set; }

    /// <summary>What the name needs at least.</summary>
    public double NameWidth => Label.DesiredSize.Width + Space;

    /// <summary>The column of names in a panel of some width.</summary>
    public static double Column(double width) => Math.Clamp(width * .36, 60, 150);

    /// <summary>A long name takes more than its column, as long as the field stays usable.</summary>
    double Split(double width) => Math.Min(width, LabelWidth ?? Math.Max(Column(width), Math.Min(NameWidth, width - (Field is ComboBox ? 124 : 74))));

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsFinite(available.Width) ? available.Width : 260;
        Label.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        Field.Measure(new(Math.Max(0, width - Split(width)), double.PositiveInfinity));
        return new(width, Math.Max(Label.DesiredSize.Height, Field.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        double at = Split(final.Width);
        Label.Arrange(new(0, 0, Math.Max(0, at - Space), final.Height));
        Field.Arrange(new(at, 0, Math.Max(0, final.Width - at), final.Height));
        bool isCut = NameWidth > at + .5;
        if (isCut && Label.ToolTip is null) Label.SetBinding(ToolTipProperty, new System.Windows.Data.Binding(nameof(TextBlock.Text)) { Source = Label });
        return final;
    }
}

/// <summary>Two short settings on one line, or one below the other if the panel is too narrow for that.</summary>
sealed class PropertyPair : Panel
{
    const double Space = 8;
    double split;

    public PropertyPair(FrameworkElement first, FrameworkElement second)
    {
        Margin = new(0, 0, 0, PropertyRow.Gap);
        Children.Add(first);
        Children.Add(second);
        foreach (var child in new[] { first, second })
        {
            child.Margin = default;
            if (child is Panel { Children.Count: 1 } && RowOf(child) is { } row) row.Margin = default;
        }
    }

    /// <summary>What a field needs to show its value: a choice more than a number, and a number more with a unit.</summary>
    static double Least(PropertyRow row) => row.Field is ComboBox ? 88 : row.Field is TextBox { Tag: string } ? 62 : 44;

    /// <summary>The row in an element, which may be wrapped to be hidden.</summary>
    static PropertyRow? RowOf(UIElement element) => element as PropertyRow ?? (element as Panel)?.Children.OfType<PropertyRow>().FirstOrDefault();

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsFinite(available.Width) ? available.Width : 260;
        var (first, second) = (Children[0], Children[1]);
        var (a, b) = (RowOf(first), RowOf(second));
        foreach (var row in new[] { a, b }) row?.Label.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        split = 0;
        if (first.Visibility == Visibility.Visible && second.Visibility == Visibility.Visible)
        {
            double name = a is null ? 0 : Math.Max(PropertyRow.Column(width), a.NameWidth), other = b?.NameWidth ?? 0;
            if (a is null || b is null)
            {
                // A button beside a field gets what it needs.
                if (b is null) second.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
                double rest = a is null ? width / 2 - Space / 2 : width - Space - second.DesiredSize.Width;
                if (a is null || rest - name >= Least(a)) split = rest;
            }
            else if ((width - name - other - Space) / 2 is var field && field >= Math.Max(Least(a), Least(b))) split = name + field;
            SetNames(a, split > 0 ? name : null);
            SetNames(b, split > 0 && a is not null ? other : null);
        }
        else
        {
            SetNames(a, null);
            SetNames(b, null);
        }
        first.Measure(new(split > 0 ? split : width, double.PositiveInfinity));
        second.Measure(new(split > 0 ? Math.Max(0, width - split - Space) : width, double.PositiveInfinity));
        double top = first.DesiredSize.Height, below = second.DesiredSize.Height;
        return new(width, split > 0 ? Math.Max(top, below) : top + below + (top > 0 && below > 0 ? PropertyRow.Gap : 0));
    }

    static void SetNames(PropertyRow? row, double? width)
    {
        if (row is null || row.LabelWidth == width) return;
        row.LabelWidth = width;
        row.InvalidateMeasure();
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (first, second) = (Children[0], Children[1]);
        if (split > 0)
        {
            first.Arrange(new(0, 0, split, final.Height));
            second.Arrange(new(split + Space, 0, Math.Max(0, final.Width - split - Space), final.Height));
            return final;
        }
        double top = first.DesiredSize.Height;
        first.Arrange(new(0, 0, final.Width, top));
        second.Arrange(new(0, top > 0 ? top + PropertyRow.Gap : 0, final.Width, second.DesiredSize.Height));
        return final;
    }
}

/// <summary>Changes a number by dragging its name to the left or right. A click selects the number.</summary>
static class Scrubbing
{
    const double PixelsPerStep = 5;

    /// <param name="read">The number as it is shown now. Null if there is none.</param>
    /// <param name="commit">Applies what the box shows, once the drag ends.</param>
    public static void Attach(TextBlock label, TextBox box, Func<double?> read, Func<double> step, Func<double, string> show, Action commit)
    {
        Point start = default;
        double from = 0;
        string before = "";
        bool isDown = false, hasMoved = false;
        label.Cursor = Cursors.SizeWE;
        label.Background = System.Windows.Media.Brushes.Transparent;
        void Back() => box.Text = before;
        label.MouseLeftButtonDown += (_, e) =>
        {
            if (!box.IsEnabled || read() is not { } now) return;
            (start, from, before, isDown, hasMoved) = (e.GetPosition(box), now, box.Text, true, false);
            label.CaptureMouse();
            e.Handled = true;
        };
        label.MouseMove += (_, e) =>
        {
            if (!isDown) return;
            int steps = (int)((e.GetPosition(box).X - start.X) / PixelsPerStep);
            if (steps == 0 && !hasMoved) return;
            hasMoved = true;
            box.Text = show(from + steps * step() * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1));
        };
        label.MouseLeftButtonUp += (_, e) =>
        {
            if (!isDown) return;
            isDown = false;
            label.ReleaseMouseCapture();
            e.Handled = true;
            if (hasMoved && box.Text != before) commit();
            if (hasMoved) return;
            box.Focus();
            box.SelectAll();
        };
        label.LostMouseCapture += (_, _) =>
        {
            if (!isDown) return;
            isDown = false;
            if (hasMoved) Back();
        };
    }
}
