using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace PrintCraft3D.ToolViews;

/// <summary>Fields that show values of the project and pass on what the user enters. Each field knows how to read its value, so all of them refresh together.</summary>
sealed class SettingsForm
{
    readonly IUnitPreferences units;
    readonly List<Action> refreshers = new();
    readonly List<Action> commits = new();
    bool refreshing;

    public SettingsForm(IUnitPreferences units) => this.units = units;

    public void Refresh()
    {
        bool nested = refreshing;
        refreshing = true;
        try { foreach (var refresh in refreshers) refresh(); }
        finally { refreshing = nested; }
    }

    /// <summary>Applies what is typed but not entered yet.</summary>
    public void Commit() { foreach (var commit in commits) commit(); }

    /// <summary>Runs whenever the fields show the project again. For views that are not made of the fields below.</summary>
    public void OnRefresh(Action refresh) => refreshers.Add(refresh);

    // ---- Layout

    /// <summary>A part of a panel that is always visible.</summary>
    public Expander Card(string title, params UIElement[] content) => Sections.Fixed(title, content);

    /// <summary>A part of a panel that opens and closes.</summary>
    public Expander Section(string title, params UIElement[] content) => Sections.Create(title, content);

    /// <summary>Help about a section. It takes no room: the title of the section gets a sign that shows it.</summary>
    public UIElement Caption(string text) => Sections.Note(Ui.Text(text, "Caption"));

    /// <summary>Text that is always visible, about the present state.</summary>
    public UIElement Status(string text) => Ui.Text(text, "Caption").Spaced(0, 0, 0, PropertyRow.Gap);

    /// <summary>Buttons above the sections of a panel, such as for ready-made designs.</summary>
    public UIElement Top(params UIElement[] content) => Ui.Stack(content).Spaced(10, 6, 8, 3);

    /// <summary>Puts elements side by side, as far as there is room.</summary>
    public UIElement Row(params FrameworkElement[] elements)
    {
        if (elements.Length == 2 && elements.Any(e => e is PropertyRow)) return new PropertyPair(elements[0], elements[1]);
        var grid = new UniformGrid { Rows = 1 };
        for (int i = 0; i < elements.Length; i++)
        {
            var m = elements[i].Margin;
            elements[i].Margin = new(i == 0 ? 0 : 2, m.Top, i == elements.Length - 1 ? 0 : 2, m.Bottom);
            grid.Children.Add(elements[i]);
        }
        return grid;
    }

    /// <summary>Shows elements only while the condition holds.</summary>
    public UIElement When(Func<bool> condition, params UIElement[] content)
    {
        var panel = Ui.Stack(content);
        refreshers.Add(() => panel.Visibility = Ui.VisibleIf(condition()));
        return panel;
    }

    public Button Button(string text, Action click, Func<bool>? isEnabled = null, bool isDangerous = false)
    {
        var button = Ui.Button(text, click).Spaced(0, 0, 0, PropertyRow.Gap);
        if (isDangerous) button.SetResourceReference(Control.ForegroundProperty, "DangerText");
        return isEnabled is null ? button : Enabled(button, isEnabled);
    }

    /// <summary>Buttons that belong together, behind what they are for.</summary>
    public FrameworkElement Actions(string name, params Button[] buttons)
    {
        var grid = new UniformGrid { Rows = 1 };
        foreach (var button in buttons)
        {
            AutomationProperties.SetName(button, $"{name}: {button.Content}");
            (button.Margin, button.Padding) = (new(grid.Children.Count == 0 ? 0 : 4, 0, 0, 0), new(4, 0, 4, 0));
            grid.Children.Add(button);
        }
        return new PropertyRow(Ui.Text(name, "FieldLabel"), grid);
    }

    /// <summary>Lets an element be used only while the condition holds.</summary>
    public T Enabled<T>(T element, Func<bool> condition) where T : UIElement
    {
        refreshers.Add(() => element.IsEnabled = condition());
        return element;
    }

    /// <summary>Greys out a button while it conflicts with the design, and says why in its tooltip.</summary>
    public Button Blocked(Button button, Func<string?> conflict)
    {
        var tip = button.ToolTip;
        ToolTipService.SetShowOnDisabled(button, true);
        refreshers.Add(() => (button.IsEnabled, button.ToolTip) = conflict() is { } reason ? (false, reason) : (true, tip));
        return button;
    }

    /// <summary>Settings that few people need, behind a button that shows them.</summary>
    public UIElement More(string title, params UIElement[] content)
    {
        var panel = Ui.Stack(content);
        panel.Visibility = Visibility.Collapsed;
        Button button = null!;
        button = Ui.Button($"{title}  ▾", () =>
        {
            bool isShown = panel.Visibility != Visibility.Visible;
            panel.Visibility = Ui.VisibleIf(isShown);
            button.Content = isShown ? $"{title}  ▴" : $"{title}  ▾";
        }, "GhostButton").Spaced(0, 0, 0, PropertyRow.Gap);
        AutomationProperties.SetName(button, title);
        return Ui.Stack(button, panel);
    }

    /// <summary>A list that shows all of its entries at once.</summary>
    /// <param name="most">No more entries than this are shown.</param>
    public FrameworkElement Entries(string name, int most, Func<IReadOnlyList<string>> entries, Func<int> read, Action<int> write)
    {
        // The rows stay the same, so the keyboard focus does too.
        var rows = Enumerable.Range(0, most).Select(i =>
        {
            return Ui.Button("", () => write(i), "ListRow");
        }).ToArray();
        refreshers.Add(() =>
        {
            var texts = entries();
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i].Visibility = Ui.VisibleIf(i < texts.Count);
                if (i >= texts.Count) continue;
                rows[i].Content = new TextBlock { Text = texts[i], TextTrimming = TextTrimming.CharacterEllipsis };
                rows[i].ToolTip = texts[i].Trim();
                rows[i].Tag = i == read() ? "Active" : null;
                AutomationProperties.SetName(rows[i], $"{name} {i + 1}: {texts[i].Trim()}{(i == read() ? ", selected" : "")}");
            }
        });
        var list = new Border { Child = Ui.Fill(new StackPanel(), rows) }.Styled("ListBox").Spaced(0, 0, 0, PropertyRow.Gap);
        refreshers.Add(() => list.Visibility = Ui.VisibleIf(rows[0].Visibility == Visibility.Visible));
        return list;
    }

    // ---- Fields

    static FrameworkElement Labeled(TextBlock label, Control field, string name)
    {
        AutomationProperties.SetName(field, name);
        return new PropertyRow(label, field);
    }

    /// <summary>A length, stored in millimeters and shown in the user's unit.</summary>
    /// <param name="step">Change in millimeters for the arrow keys.</param>
    public FrameworkElement Length(string name, Func<double> read, Action<double> write, double step = 1, string? tip = null) => Number(name, read, write,
        show: v => units.Format(v), parse: v => units.ToMillimeters(v), step: () => units.CurrentUnit == UnitSystem.Inches ? Math.Max(.01, Math.Round(step / 25.4, 2)) : step, hasUnit: true, tip);

    public FrameworkElement Count(string name, Func<int> read, Action<int> write, string? tip = null) => Number(name, () => read(), v => write((int)Math.Clamp(Math.Round(v), -1e6, 1e6)),
        show: v => v.ToString("0", CultureInfo.InvariantCulture), parse: v => v, step: () => 1, hasUnit: false, tip);

    FrameworkElement Number(string name, Func<double> read, Action<double> write, Func<double, string> show, Func<double, double> parse, Func<double> step, bool hasUnit, string? tip)
    {
        var label = Ui.Text(name, "FieldLabel");
        var box = Box(() => show(read()), text => { if (Parse(text) is { } value) write(parse(value)); });
        box.ToolTip = tip;
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Up or Key.Down) || Parse(box.Text) is not { } value) return;
            e.Handled = true;
            write(parse(value + (e.Key == Key.Up ? step() : -step())));
            box.Text = show(read());
            box.CaretIndex = box.Text.Length;
        };
        // The unit is in the field, at its right end.
        if (hasUnit) refreshers.Add(() => box.Tag = units.Label());
        Scrubbing.Attach(label, box, () => Parse(box.Text), step, v => Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture), commits[^1]);
        return Labeled(label, box, name);

        // A comma is taken as a decimal point, since many keyboards have no other.
        static double? Parse(string text) => double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;
    }

    public FrameworkElement Text(string name, Func<string> read, Action<string> write, string? tip = null)
    {
        var box = Box(read, write);
        box.ToolTip = tip;
        return Labeled(Ui.Text(name, "FieldLabel"), box, name);
    }

    TextBox Box(Func<string> read, Action<string> write)
    {
        var box = new TextBox();
        // Text the user has not changed must not be written back, since it is rounded.
        string shown = "";
        bool isActive = false;
        void Show() => box.Text = shown = read();
        void Commit()
        {
            if (isActive || box.Text == shown) return;
            isActive = true;
            var text = box.Text;
            shown = text;
            try { write(text); }
            finally { isActive = false; }
            Show();
        }
        refreshers.Add(() => { if (box.Text == shown || !box.IsKeyboardFocusWithin) Show(); });
        commits.Add(Commit);
        box.LostKeyboardFocus += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Commit();
            else if (e.Key == Key.Escape) Show();
            else return;
            e.Handled = true;
        };
        return box;
    }

    public FrameworkElement Choice<T>(string name, Func<T> read, Action<T> write, params (T Value, string Text)[] options) where T : struct => Choice(name, read, write, _ => null, options);

    /// <param name="conflict">Why an option does not go with the rest of the design. It is greyed out then, unless it is the present one.</param>
    public FrameworkElement Choice<T>(string name, Func<T> read, Action<T> write, Func<T, string?> conflict, params (T Value, string Text)[] options) where T : struct
    {
        var entries = options.Select(o => new Option(o.Text)).ToList();
        var box = new ComboBox { ItemsSource = entries, ItemContainerStyle = Option.Style() };
        string? Conflict(int i) => options[i].Value.Equals(read()) ? null : conflict(options[i].Value);
        void Show()
        {
            for (int i = 0; i < options.Length; i++) entries[i].Conflict = Conflict(i);
            box.SelectedIndex = Array.FindIndex(options, o => o.Value.Equals(read()));
            box.ToolTip = box.SelectedIndex >= 0 ? options[box.SelectedIndex].Text : null;
        }
        refreshers.Add(Show);
        box.SelectionChanged += (_, _) =>
        {
            if (refreshing || box.SelectedIndex < 0) return;
            // The arrow keys reach options of a closed list that are greyed out.
            if (Conflict(box.SelectedIndex) is null) write(options[box.SelectedIndex].Value);
            else Refresh();
        };
        return Labeled(Ui.Text(name, "FieldLabel"), box, name);
    }

    /// <summary>Greys out fields while they conflict with the rest of the design, and says why below them.</summary>
    /// <param name="conflict">Null if there is none.</param>
    /// <param name="isSet">True while the fields have a value that can be taken away, which stays possible.</param>
    public FrameworkElement Blocked(Func<string?> conflict, Func<bool>? isSet, params UIElement[] content)
    {
        var fields = Ui.Stack(content);
        var reason = Ui.Text("", "Caption").Spaced(0, 0, 0, PropertyRow.Gap);
        refreshers.Add(() =>
        {
            var text = conflict();
            fields.IsEnabled = text is null || isSet?.Invoke() == true;
            reason.Text = text ?? "";
            reason.Visibility = Ui.VisibleIf(text is not null);
        });
        return Ui.Stack(fields, reason);
    }

    /// <summary>A list whose entries change with the project.</summary>
    public FrameworkElement Picker(string name, Func<IReadOnlyList<string>> entries, Func<int> read, Action<int> write)
    {
        var box = new ComboBox().Spaced(0, 0, 0, PropertyRow.Gap);
        AutomationProperties.SetName(box, name);
        refreshers.Add(() =>
        {
            box.ItemsSource = entries();
            box.SelectedIndex = read();
        });
        box.SelectionChanged += (_, _) => { if (!refreshing && box.SelectedIndex >= 0) write(box.SelectedIndex); };
        return box;
    }

    /// <param name="conflict">Why it cannot be switched on. Null if it can.</param>
    public FrameworkElement Check(string name, Func<bool> read, Action<bool> write, string? tip, Func<string?> conflict) => Blocked(conflict, read, Check(name, read, write, tip));

    public FrameworkElement Check(string name, Func<bool> read, Action<bool> write, string? tip = null)
    {
        var box = new CheckBox { Content = name, ToolTip = tip }.Spaced(0, 0, 0, PropertyRow.Gap);
        refreshers.Add(() => box.IsChecked = read());
        // Not only for clicks: screen readers change the state itself.
        void Changed(object sender, RoutedEventArgs e)
        {
            if (box.IsChecked == true != read()) write(box.IsChecked == true);
        }
        box.Checked += Changed;
        box.Unchecked += Changed;
        return box;
    }
}
