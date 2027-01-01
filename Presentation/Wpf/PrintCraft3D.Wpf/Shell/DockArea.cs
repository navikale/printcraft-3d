using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PrintCraft3D.Shell;

/// <summary>The documents with the panels of the open tool around them. Panels can be resized, moved to the other side, hidden at the edge and closed.</summary>
public sealed class DockArea : Grid
{
    const double MinDocumentWidth = 320, SplitterWidth = 4;

    sealed record Side(DockSide Place, ColumnDefinition Column, ColumnDefinition Gap, GridSplitter Splitter, DockGroup Group, StackPanel Strip);

    readonly Side[] sides;
    readonly ContentControl document = new() { Focusable = false };
    readonly DockGroup flyoutGroup = new();
    readonly Border flyout = new() { Visibility = Visibility.Collapsed };
    readonly Border dropMark = new() { Opacity = .35, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    /// <summary>The scrolling part around each panel of the open tool.</summary>
    readonly Dictionary<ToolPane, ScrollViewer> hosts = new();
    DockLayout layout = new();
    string path = "", toolId = "";
    IReadOnlyList<ToolPane> panes = Array.Empty<ToolPane>();

    public DockArea()
    {
        var columns = Enumerable.Range(0, 6).Select(_ => new ColumnDefinition { Width = GridLength.Auto }).ToArray();
        (columns[2].Width, columns[2].MinWidth) = (new(1, GridUnitType.Star), MinDocumentWidth);
        foreach (var column in columns) ColumnDefinitions.Add(column);
        sides = new[] { CreateSide(DockSide.Left, columns[0], columns[1]), CreateSide(DockSide.Right, columns[4], columns[3]) };
        Place(document, 2);
        Place(sides[1].Strip, 5);

        flyout.SetResourceReference(Border.BackgroundProperty, "PopupSurface");
        flyout.SetResourceReference(Border.BorderBrushProperty, "StrongEdge");
        flyout.Child = flyoutGroup;
        flyout.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            CloseFlyout();
            e.Handled = true;
        };
        Place(flyout, 0);
        SetColumnSpan(flyout, 5);
        Attach(flyoutGroup);
        dropMark.SetResourceReference(Border.BackgroundProperty, "Accent");
        Place(dropMark, 0);
        SetColumnSpan(dropMark, 6);

        Loaded += (_, _) => { if (Window.GetWindow(this) is { } window) window.PreviewMouseDown += OnWindowMouseDown; };
    }

    /// <summary>What the panels are docked around.</summary>
    public UIElement? Document { get => document.Content as UIElement; set => document.Content = value; }

    /// <summary>Tabs of the hidden panels at the left. The window places it.</summary>
    public StackPanel LeftStrip => sides[0].Strip;

    public IReadOnlyList<ToolPane> Panes => panes;

    void Place(UIElement element, int column)
    {
        SetColumn(element, column);
        Children.Add(element);
    }

    Side CreateSide(DockSide place, ColumnDefinition column, ColumnDefinition gap)
    {
        var splitter = new GridSplitter { Width = SplitterWidth, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext, Background = Brushes.Transparent, Focusable = false };
        splitter.DragCompleted += (_, _) =>
        {
            layout.SetWidth(place, column.ActualWidth);
            Save();
        };
        var side = new Side(place, column, gap, splitter, new DockGroup(), new StackPanel());
        Attach(side.Group);
        Place(side.Group, ColumnDefinitions.IndexOf(column));
        Place(splitter, ColumnDefinitions.IndexOf(gap));
        return side;
    }

    void Attach(DockGroup group)
    {
        group.Picked += pane =>
        {
            Select(pane);
            Arrange();
            pane.OnPicked();
        };
        group.PinToggled += pane => Change(pane, state => state.Mode = state.Mode == PaneMode.Docked ? PaneMode.AutoHide : PaneMode.Docked);
        group.CloseRequested += pane => Change(pane, state => state.Mode = PaneMode.Closed);
        group.MenuRequested += ShowMenu;
        group.TabCreated += (pane, tab) => MakeDraggable(tab, () => pane);
        MakeDraggable(group.DragHandle, () => group.Current);
    }

    // ---- State

    public void Load(string file) => layout = DockLayout.Load(path = file);

    void Save() { if (path.Length > 0) layout.Save(path); }

    PaneLayout StateOf(ToolPane pane)
    {
        var key = $"{toolId}/{pane.Id}";
        return layout.Panes.TryGetValue(key, out var state) ? state : layout.Panes[key] = new();
    }

    IReadOnlyList<ToolPane> PanesIn(DockSide side, PaneMode mode) => panes.Where(p => StateOf(p) is var state && state.Side == side && state.Mode == mode).ToList();

    void Select(ToolPane pane)
    {
        var side = StateOf(pane).Side;
        foreach (var other in panes.Where(p => StateOf(p).Side == side)) StateOf(other).IsSelected = other == pane;
    }

    void Change(ToolPane pane, Action<PaneLayout> change)
    {
        change(StateOf(pane));
        if (StateOf(pane).Mode == PaneMode.Docked) Select(pane);
        Arrange();
    }

    /// <summary>Shows the panels of another tool.</summary>
    public void Show(string tool, IReadOnlyList<ToolPane> shown)
    {
        if (tool == toolId && shown == panes) return;
        Release();
        foreach (var host in hosts.Values) host.Content = null;
        hosts.Clear();
        (toolId, panes) = (tool, shown);
        foreach (var pane in panes)
        {
            hosts[pane] = new() { Content = pane.Content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            AutomationProperties.SetName(hosts[pane], pane.Title);
        }
        Arrange();
    }

    /// <summary>Brings a panel to the front, wherever it is.</summary>
    public void Reveal(ToolPane pane)
    {
        if (StateOf(pane).Mode == PaneMode.AutoHide) OpenFlyout(pane);
        else Change(pane, state => state.Mode = PaneMode.Docked);
        pane.OnPicked();
    }

    /// <summary>Puts the panels of the open tool back where they were at first.</summary>
    public void Reset()
    {
        foreach (var pane in panes) layout.Panes.Remove($"{toolId}/{pane.Id}");
        (layout.LeftWidth, layout.RightWidth) = (DockLayout.DefaultWidth, DockLayout.DefaultWidth);
        Arrange();
    }

    // ---- Layout

    /// <summary>Takes the panels out of their places, so they can be put elsewhere.</summary>
    void Release()
    {
        // Leaving a box applies what was typed in it.
        if (sides.Any(s => s.Group.IsKeyboardFocusWithin) || flyout.IsKeyboardFocusWithin) Keyboard.ClearFocus();
        flyout.Visibility = Visibility.Collapsed;
        flyoutGroup.Clear();
        foreach (var side in sides) side.Group.Clear();
    }

    void Arrange()
    {
        Release();
        foreach (var side in sides)
        {
            var docked = PanesIn(side.Place, PaneMode.Docked);
            bool isShown = docked.Count > 0;
            if (isShown)
            {
                var front = docked.FirstOrDefault(p => StateOf(p).IsSelected) ?? docked[0];
                side.Group.Show(docked, front, hosts[front], isPinned: true);
            }
            side.Group.Visibility = side.Splitter.Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;
            side.Column.MinWidth = isShown ? DockLayout.MinWidth : 0;
            side.Column.MaxWidth = isShown ? DockLayout.MaxWidth : double.PositiveInfinity;
            side.Column.Width = new(isShown ? layout.WidthOf(side.Place) : 0);

            side.Strip.Children.Clear();
            foreach (var pane in PanesIn(side.Place, PaneMode.AutoHide)) side.Strip.Children.Add(CreateStripTab(pane));
            side.Strip.Visibility = side.Strip.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Save();
    }

    Button CreateStripTab(ToolPane pane)
    {
        var tab = new Button { Content = pane.Title, LayoutTransform = new RotateTransform(90) };
        tab.SetResourceReference(StyleProperty, "StripTab");
        AutomationProperties.SetName(tab, $"{pane.Title} panel");
        tab.Click += (_, _) =>
        {
            if (flyout.IsVisible && flyoutGroup.Current == pane) CloseFlyout();
            else Reveal(pane);
        };
        return tab;
    }

    // ---- Hidden panels slide over the document

    void OpenFlyout(ToolPane pane)
    {
        CloseFlyout();
        var side = StateOf(pane).Side;
        flyoutGroup.Show(new[] { pane }, pane, hosts[pane], isPinned: false);
        flyout.Width = layout.WidthOf(side);
        flyout.HorizontalAlignment = side == DockSide.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        flyout.BorderThickness = side == DockSide.Left ? new(0, 0, 1, 0) : new(1, 0, 0, 0);
        flyout.Visibility = Visibility.Visible;
    }

    void CloseFlyout()
    {
        if (flyout.Visibility != Visibility.Visible) return;
        if (flyout.IsKeyboardFocusWithin) Keyboard.ClearFocus();
        flyout.Visibility = Visibility.Collapsed;
        flyoutGroup.Clear();
    }

    void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (flyout.Visibility != Visibility.Visible) return;
        // Lists that drop down from the panel are not inside it on the screen, but their owner is.
        for (var at = e.OriginalSource as DependencyObject; at is not null; at = (at is Visual ? VisualTreeHelper.GetParent(at) : null) ?? LogicalTreeHelper.GetParent(at))
            if (at == flyout || sides.Any(s => at == s.Strip)) return;
        CloseFlyout();
    }

    // ---- Moving panels

    void ShowMenu(ToolPane pane, UIElement target)
    {
        var state = StateOf(pane);
        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom, MinWidth = 180 };
        void Add(string header, bool isCurrent, Action<PaneLayout> change)
        {
            var item = MenuEntry.Create(header, () => Change(pane, change));
            item.IsChecked = isCurrent;
            menu.Items.Add(item);
        }
        Add("Dock left", state is { Mode: PaneMode.Docked, Side: DockSide.Left }, s => (s.Mode, s.Side) = (PaneMode.Docked, DockSide.Left));
        Add("Dock right", state is { Mode: PaneMode.Docked, Side: DockSide.Right }, s => (s.Mode, s.Side) = (PaneMode.Docked, DockSide.Right));
        Add("Auto-hide", state.Mode == PaneMode.AutoHide, s => s.Mode = PaneMode.AutoHide);
        menu.Items.Add(new Separator());
        // Panels bring the entries for their sections along.
        if (pane.Content is FrameworkElement { ContextMenu.Items: { Count: > 0 } sections })
        {
            foreach (var entry in sections.OfType<MenuItem>()) menu.Items.Add(MenuEntry.Create((string)entry.Header, () => entry.RaiseEvent(new(MenuItem.ClickEvent))));
            menu.Items.Add(new Separator());
        }
        Add("Close", false, s => s.Mode = PaneMode.Closed);
        menu.IsOpen = true;
    }

    /// <summary>Lets the user drag a panel to the left or right half of the area.</summary>
    void MakeDraggable(UIElement handle, Func<ToolPane?> paneOf)
    {
        Point? start = null;
        ToolPane? dragged = null;
        void Stop()
        {
            (start, dragged) = (null, null);
            dropMark.Visibility = Visibility.Collapsed;
        }
        handle.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(this);
        handle.PreviewMouseMove += (_, e) =>
        {
            if (start is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
            var now = e.GetPosition(this);
            if (dragged is null)
            {
                if ((now - from).Length < 12 || paneOf() is not { } pane || !handle.CaptureMouse()) return;
                dragged = pane;
            }
            var side = SideAt(now);
            dropMark.Width = layout.WidthOf(side);
            dropMark.HorizontalAlignment = side == DockSide.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            dropMark.Visibility = Visibility.Visible;
        };
        handle.PreviewMouseLeftButtonUp += (_, e) =>
        {
            var pane = dragged;
            var side = SideAt(e.GetPosition(this));
            Stop();
            if (pane is null) return;
            handle.ReleaseMouseCapture();
            e.Handled = true;
            Change(pane, state => (state.Mode, state.Side) = (PaneMode.Docked, side));
        };
        handle.LostMouseCapture += (_, _) => Stop();
    }

    DockSide SideAt(Point at) => at.X < ActualWidth / 2 ? DockSide.Left : DockSide.Right;
}
