using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;

namespace PrintCraft3D.Shell;

/// <summary>Panels that share one place: a tab for each in the title, or just the title of a single one, and the content of the one in front.</summary>
sealed class DockGroup : DockPanel
{
    const string Pinned = "M8,3 H16 L15,8 L19,12 V14 H5 V12 L9,8 Z M12,14 V22", Unpinned = "M21,8 V16 L16,15 L12,19 H10 V5 H12 L16,9 Z M10,12 H2";

    readonly Border caption = new() { Height = 26 };
    readonly TextBlock title = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    readonly StackPanel tabs = new() { Orientation = Orientation.Horizontal };
    readonly ScrollViewer tabScroll;
    readonly ContentControl body = new() { Focusable = false };
    readonly Button menu, pin, close;

    public DockGroup()
    {
        SetResourceReference(BackgroundProperty, "PanelSurface");
        menu = CaptionButton("M6,9 L12,15 18,9", "Panel options", pane => MenuRequested?.Invoke(pane, menu!));
        pin = CaptionButton(Pinned, "Auto-hide", pane => PinToggled?.Invoke(pane));
        close = CaptionButton("M5,5 L19,19 M19,5 L5,19", "Close panel", pane => CloseRequested?.Invoke(pane));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 3, 0) };
        foreach (var button in new[] { menu, pin, close }) buttons.Children.Add(button);
        SetDock(buttons, Dock.Right);
        // Dragging and the menu work on the free part of the title, not on its buttons.
        var handle = new Border { Child = title, Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        handle.MouseRightButtonUp += (_, e) =>
        {
            if (Current is { } pane) MenuRequested?.Invoke(pane, handle);
            e.Handled = true;
        };
        tabScroll = new() { Content = tabs, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var row = new DockPanel();
        row.Children.Add(buttons);
        row.Children.Add(tabScroll);
        row.Children.Add(handle);
        caption.Child = row;
        SetDock(caption, Dock.Top);
        // More tabs than fit are reached with the wheel.
        tabScroll.PreviewMouseWheel += (_, e) =>
        {
            tabScroll.ScrollToHorizontalOffset(tabScroll.HorizontalOffset - e.Delta / 3.0);
            e.Handled = true;
        };
        Children.Add(caption);
        Children.Add(body);
        IsKeyboardFocusWithinChanged += (_, _) => ShowFocus();
        ShowFocus();
        DragHandle = handle;
    }

    public ToolPane? Current { get; private set; }
    public UIElement DragHandle { get; }

    public event Action<ToolPane>? Picked, PinToggled, CloseRequested;
    public event Action<ToolPane, UIElement>? MenuRequested;
    /// <summary>A tab was created, for the owner to make it draggable.</summary>
    public event Action<ToolPane, UIElement>? TabCreated;

    Button CaptionButton(string icon, string tip, Action<ToolPane> click)
    {
        var path = new Path { Data = System.Windows.Media.Geometry.Parse(icon) };
        path.SetResourceReference(StyleProperty, "Icon");
        (path.Width, path.Height) = (10, 10);
        var button = new Button { Content = path, ToolTip = tip };
        button.SetResourceReference(StyleProperty, "CaptionButton");
        AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => { if (Current is { } pane) click(pane); };
        return button;
    }

    /// <summary>A line above the title shows that the user works in the panel.</summary>
    void ShowFocus()
    {
        caption.SetResourceReference(Border.BackgroundProperty, "CaptionSurface");
        caption.BorderThickness = new(0, 2, 0, 0);
        caption.SetResourceReference(Border.BorderBrushProperty, IsKeyboardFocusWithin ? "Accent" : "CaptionSurface");
        title.SetResourceReference(TextBlock.ForegroundProperty, IsKeyboardFocusWithin ? "Text" : "MutedText");
    }

    /// <param name="content">The element to show for the panel in front.</param>
    public void Show(IReadOnlyList<ToolPane> panes, ToolPane current, UIElement content, bool isPinned)
    {
        Current = current;
        title.Text = panes.Count > 1 ? "" : current.Title;
        body.Content = content;
        ((Path)pin.Content).Data = System.Windows.Media.Geometry.Parse(isPinned ? Pinned : Unpinned);
        pin.ToolTip = isPinned ? "Auto-hide" : "Dock";
        AutomationProperties.SetName(pin, (string)pin.ToolTip);
        tabScroll.Visibility = panes.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        tabs.Children.Clear();
        foreach (var pane in panes)
        {
            var tab = new Button { Content = pane.Title, Tag = pane == current ? "Active" : null };
            tab.SetResourceReference(StyleProperty, "PaneTab");
            AutomationProperties.SetName(tab, $"{pane.Title} panel");
            tab.Click += (_, _) => Picked?.Invoke(pane);
            tab.MouseRightButtonUp += (_, e) =>
            {
                MenuRequested?.Invoke(pane, tab);
                e.Handled = true;
            };
            tabs.Children.Add(tab);
            TabCreated?.Invoke(pane, tab);
            if (pane == current) tab.Loaded += (_, _) => tab.BringIntoView();
        }
    }

    public void Clear()
    {
        Current = null;
        body.Content = null;
        tabs.Children.Clear();
    }
}
