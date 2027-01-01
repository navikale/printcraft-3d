using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PrintCraft3D.Shell;

/// <summary>One tab per open document of every running tool, and a button for more.</summary>
public sealed class TabStrip : DockPanel
{
    sealed record Item(TabItem Tab, TextBlock Title, TextBlock Mark, Button Close);

    readonly TabControl tabs = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Dictionary<OpenTab, Item> items = new();
    readonly Button more = new() { Content = "+", FontSize = 16, ToolTip = "New or open", Margin = new Thickness(2, 0, 0, 0) };
    ToolHost host = null!;
    bool syncing;

    public TabStrip()
    {
        // As wide as the tabs, so the button follows the last one until there is no more room.
        HorizontalAlignment = HorizontalAlignment.Left;
        more.SetResourceReference(StyleProperty, "GhostIconButton");
        AutomationProperties.SetName(more, "New or open");
        SetDock(more, Dock.Right);
        Children.Add(more);
        Children.Add(tabs);
        tabs.SelectionChanged += (_, _) => { if (!syncing && tabs.SelectedItem is TabItem { Tag: OpenTab tab }) host.Show(tab); };
        tabs.SizeChanged += (_, _) => ShowSelected();
        tabs.PreviewMouseWheel += (_, e) =>
        {
            if (VisualTreeHelper.GetChildrenCount(tabs) > 0 && VisualTreeHelper.GetChild(tabs, 0) is ScrollViewer scroll) scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta / 2.0);
        };
    }

    public void Attach(ToolHost tools, Action openFiles)
    {
        host = tools;
        host.TabsChanged += Sync;
        host.ActiveChanged += Sync;
        more.Click += (_, _) => ShowMenu(more, openFiles);
        Sync();
    }

    void ShowMenu(Button target, Action openFiles)
    {
        var menu = new ContextMenu { MinWidth = 220, PlacementTarget = target, Placement = PlacementMode.Bottom };
        void Add(string header, object? icon, Action click)
        {
            var entry = new MenuItem { Header = header, Icon = icon };
            entry.Click += (_, _) => click();
            menu.Items.Add(entry);
        }
        foreach (var tool in host.Tools.Where(t => t.IsLoaded)) Add($"New in {tool.Name}", ToolIcon.Of(tool.Instance, 14), () => host.New(tool));
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        Add("Open files…", null, openFiles);
        menu.IsOpen = true;
    }

    void Sync()
    {
        syncing = true;
        foreach (var closed in items.Keys.Except(host.Tabs).ToList())
        {
            tabs.Items.Remove(items[closed].Tab);
            items.Remove(closed);
        }
        foreach (var tab in host.Tabs)
        {
            if (!items.TryGetValue(tab, out var item)) tabs.Items.Add((items[tab] = item = Create(tab)).Tab);
            item.Title.Text = tab.Title;
            item.Mark.Visibility = tab.Document?.IsChanged == true ? Visibility.Visible : Visibility.Collapsed;
            var place = tab.Document is not { } document ? "" : document.Path.Length > 0 ? $"\n{document.Path}" : "\nNot saved to a file yet";
            item.Tab.ToolTip = $"{tab.Running.Tool.Name}{place}";
            AutomationProperties.SetName(item.Tab, $"{tab.Title}, {tab.Running.Tool.Name}");
            AutomationProperties.SetName(item.Close, $"Close {tab.Title}");
        }
        var active = host.ActiveTab is { } shown ? items.GetValueOrDefault(shown)?.Tab : null;
        if (tabs.SelectedItem != active)
        {
            tabs.SelectedItem = active;
            // A new tab has no place before the next layout.
            Dispatcher.BeginInvoke(ShowSelected, System.Windows.Threading.DispatcherPriority.Loaded);
        }
        syncing = false;
    }

    void ShowSelected() => (tabs.SelectedItem as TabItem)?.BringIntoView();

    Item Create(OpenTab tab)
    {
        var title = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 160, TextTrimming = TextTrimming.CharacterEllipsis };
        var mark = new TextBlock { Text = "●", FontSize = 8, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Changes are not saved to the file" };
        mark.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        var close = new Button { Content = "×", Width = 18, Height = 18, MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Close tab" };
        close.SetResourceReference(StyleProperty, "GhostButton");
        close.Click += (_, _) => host.Close(tab);
        var icon = ToolIcon.Of(tab.Running.Tool.Instance, 14);
        icon.Margin = new Thickness(0, 0, 7, 0);
        var header = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var part in new UIElement[] { icon, title, mark, close }) header.Children.Add(part);
        var item = new TabItem { Header = header, Tag = tab };
        item.MouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            host.Close(tab);
            e.Handled = true;
        };
        return new(item, title, mark, close);
    }
}
