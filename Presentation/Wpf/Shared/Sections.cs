using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace PrintCraft3D.ToolViews;

/// <summary>
/// Panels made of sections that open and close. The app remembers which are open; at first, those with the most used settings are.
/// The only section of a panel is always open.
/// </summary>
static class Sections
{
    const string NoteTag = "Note", FixedTag = "Fixed", SingleTag = "Single";
    static readonly string Tool = typeof(Sections).Assembly.GetName().Name ?? "";
    static readonly HashSet<string> OpenAtFirst = new() { "Size", "Size and shape", "Lid", "Inside", "Cells, from the left to the right", "Selected cells", "Paper" };

    public static Expander Create(string title, params UIElement[] content)
    {
        var section = new Expander { Header = title, Content = Ui.Stack(content) }.Styled("Section");
        AutomationProperties.SetName(section, title);
        return section;
    }

    /// <summary>A section that is always open.</summary>
    public static Expander Fixed(string title, params UIElement[] content)
    {
        var section = Create(title, content);
        (section.Tag, section.IsExpanded) = (FixedTag, true);
        return section;
    }

    /// <summary>Makes a text the help of the section it is in, instead of a part of it.</summary>
    public static TextBlock Note(TextBlock text)
    {
        (text.Tag, text.Visibility) = (NoteTag, Visibility.Collapsed);
        return text;
    }

    public static StackPanel Pane(params UIElement[] content)
    {
        var pane = Ui.Fill(new StackPanel(), content);
        void SetAll(bool isOpen) { foreach (var section in Closable(pane)) section.IsExpanded = isOpen; }
        // Buttons are as low as the fields beside them.
        foreach (var button in Within(pane).OfType<Button>().Where(b => b.MinHeight > PropertyRow.FieldHeight)) (button.MinHeight, button.FontSize) = (PropertyRow.FieldHeight, 12);
        var menu = new ContextMenu();
        menu.Items.Add(MenuEntry.Create("Expand all", () => SetAll(true)));
        menu.Items.Add(MenuEntry.Create("Collapse all", () => SetAll(false)));
        pane.ContextMenu = menu;
        foreach (var section in Closable(pane))
        {
            string key = $"{Tool}/{section.Header}";
            section.IsExpanded = CraftPreferences.Shared.IsSectionOpen(key) ?? OpenAtFirst.Contains((string)section.Header);
            void Remember(object sender, RoutedEventArgs e) { if (e.OriginalSource == section && section.Tag is not SingleTag) CraftPreferences.Shared.SetSectionOpen(key, section.IsExpanded); }
            section.Expanded += Remember;
            section.Collapsed += Remember;
        }
        bool wasOpen = false;
        Expander? single = null;
        // Which sections and notes there are depends on the design.
        pane.LayoutUpdated += (_, _) =>
        {
            foreach (var section in In(pane))
            {
                var help = string.Join("\n\n", Notes(section).Where(n => n.Text.Length > 0 && n.Parent is FrameworkElement parent && IsShown(parent, section)).Select(n => n.Text));
                if (AutomationProperties.GetHelpText(section) != help) AutomationProperties.SetHelpText(section, help);
            }
            var shown = Closable(pane).Where(s => IsShown(s, pane)).Take(2).ToList();
            var only = shown.Count == 1 ? shown[0] : null;
            if (only == single) return;
            if (single is not null) (single.Tag, single.IsExpanded) = (null, wasOpen);
            if (only is not null) (wasOpen, only.Tag, only.IsExpanded) = (only.IsExpanded, SingleTag, true);
            single = only;
        };
        return pane;
    }

    static bool IsShown(FrameworkElement element, FrameworkElement within)
    {
        for (DependencyObject? e = element; e is not null && e != within; e = LogicalTreeHelper.GetParent(e))
            if (e is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    static IEnumerable<Expander> Closable(DependencyObject parent) => In(parent).Where(s => s.Tag is not FixedTag);

    /// <summary>All sections, also those that are hidden at the moment.</summary>
    static IEnumerable<Expander> In(DependencyObject parent) => Within(parent).OfType<Expander>();
    static IEnumerable<TextBlock> Notes(DependencyObject parent) => Within(parent).OfType<TextBlock>().Where(t => t.Tag is NoteTag);
    static IEnumerable<DependencyObject> Within(DependencyObject parent) => LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>().SelectMany(child => Within(child).Prepend(child));

    /// <summary>
    /// Brings a panel from a layout file into the same form as the others: names and fields become rows, and plain captions become help.
    /// Elements that have a name stay where they can be hidden.
    /// </summary>
    public static void Adopt(DependencyObject root)
    {
        var (label, caption) = (Application.Current.TryFindResource("FieldLabel"), Application.Current.TryFindResource("Caption"));
        foreach (var element in Within(root).Prepend(root).OfType<FrameworkElement>().ToList())
        {
            if (element.Margin.Bottom is >= 8 and <= 10) element.Margin = element.Margin with { Bottom = PropertyRow.Gap };
            if (element is TextBlock { Name: "" } text && text.Style == caption && caption is not null) Note(text);
        }
        foreach (var panel in Within(root).Prepend(root).OfType<StackPanel>().Where(p => p.Orientation == Orientation.Vertical).ToList())
            for (int i = 0; i + 1 < panel.Children.Count; i++)
            {
                if (panel.Children[i] is not TextBlock name || name.Style != label || label is null || panel.Children[i + 1] is not FrameworkElement field || !(field is Control || field is UniformGrid { Columns: 2 } grid && grid.Children[0] is TextBox)) continue;
                panel.Children.RemoveRange(i, 2);
                panel.Children.Insert(i, new PropertyRow(name, field));
                AutomationProperties.SetLabeledBy(field is UniformGrid pairOf ? pairOf.Children[0] : field, name);
                if (panel.Children.Count == 1) panel.Margin = default;
            }
        foreach (var grid in Within(root).OfType<UniformGrid>().Where(g => g.Columns == 2 && g.Children.Count == 2 && g.Children.OfType<StackPanel>().Count() == 2).ToList())
        {
            var pair = grid.Children.OfType<FrameworkElement>().ToArray();
            grid.Children.Clear();
            grid.Columns = 1;
            grid.Children.Add(new PropertyPair(pair[0], pair[1]));
        }
    }
}
