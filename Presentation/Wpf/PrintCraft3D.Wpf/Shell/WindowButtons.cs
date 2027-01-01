using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace PrintCraft3D.Shell;

/// <summary>Minimize, maximize and close, for a window that draws its own title bar.</summary>
public sealed class WindowButtons : StackPanel
{
    const int HitTest = 0x84, ButtonDown = 0xA1, ButtonUp = 0xA2, MouseLeave = 0x2A2, OnMaximize = 9;
    const int FrameHeight = 33, PaddedBorder = 92;

    [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref MouseTracking tracking);

    [StructLayout(LayoutKind.Sequential)]
    struct MouseTracking
    {
        public int Size, Flags;
        public IntPtr Window;
        public int HoverTime;
    }

    readonly Button minimize = Create("Minimize", "M0,5 H10"), maximize = Create("Maximize", Maximized), close = Create("Close", "M0,0 L10,10 M10,0 L0,10");
    const string Maximized = "M0,0 H10 V10 H0 Z", Restored = "M0,2 H8 V10 H0 Z M2,2 V0 H10 V8 H8";
    Window window = null!;

    public WindowButtons()
    {
        Orientation = Orientation.Horizontal;
        close.SetResourceReference(StyleProperty, "WindowCloseButton");
        foreach (var button in new[] { minimize, maximize, close }) Children.Add(button);
    }

    /// <param name="content">All that is in the window. A maximized window is a little larger than the screen, so it gets a margin then.</param>
    public void Attach(Window owner, FrameworkElement content)
    {
        window = owner;
        minimize.Click += (_, _) => SystemCommands.MinimizeWindow(window);
        maximize.Click += (_, _) => ToggleMaximized();
        close.Click += (_, _) => SystemCommands.CloseWindow(window);
        void Update()
        {
            bool isMaximized = window.WindowState == WindowState.Maximized;
            string name = isMaximized ? "Restore" : "Maximize";
            maximize.ToolTip = name;
            AutomationProperties.SetName(maximize, name);
            ((System.Windows.Shapes.Path)maximize.Content).Data = System.Windows.Media.Geometry.Parse(isMaximized ? Restored : Maximized);
            content.Margin = new Thickness(isMaximized ? Overhang() : 0);
        }
        window.StateChanged += (_, _) => Update();
        window.DpiChanged += (_, _) => Update();
        window.SourceInitialized += (_, _) =>
        {
            Update();
            ((HwndSource)PresentationSource.FromVisual(window)).AddHook(Handle);
        };
    }

    double Overhang()
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        uint value = (uint)dpi.PixelsPerInchX;
        return (GetSystemMetricsForDpi(FrameHeight, value) + GetSystemMetricsForDpi(PaddedBorder, value)) / dpi.DpiScaleX;
    }

    void ToggleMaximized()
    {
        if (window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(window);
        else SystemCommands.MaximizeWindow(window);
    }

    /// <summary>Tells Windows where the maximize button is, so Windows 11 shows its snap layouts there. The button then gets no mouse input of its own.</summary>
    IntPtr Handle(IntPtr handle, int message, IntPtr wide, IntPtr place, ref bool handled)
    {
        switch (message)
        {
            case HitTest:
                if (!IsOverMaximize(place))
                {
                    maximize.Tag = null;
                    break;
                }
                if (maximize.Tag is null)
                {
                    maximize.Tag = "Hover";
                    // TME_LEAVE | TME_NONCLIENT
                    var tracking = new MouseTracking { Size = Marshal.SizeOf<MouseTracking>(), Flags = 0x12, Window = handle };
                    TrackMouseEvent(ref tracking);
                }
                handled = true;
                return (IntPtr)OnMaximize;
            case MouseLeave:
                maximize.Tag = null;
                break;
            case ButtonDown when wide == (IntPtr)OnMaximize:
                maximize.Tag = "Pressed";
                handled = true;
                break;
            case ButtonUp when wide == (IntPtr)OnMaximize:
                bool wasPressed = Equals(maximize.Tag, "Pressed");
                maximize.Tag = null;
                handled = true;
                if (wasPressed) ToggleMaximized();
                break;
        }
        return IntPtr.Zero;
    }

    bool IsOverMaximize(IntPtr place)
    {
        if (!maximize.IsVisible) return false;
        long value = place.ToInt64();
        var point = maximize.PointFromScreen(new Point((short)value, (short)(value >> 16)));
        // The upper edge stays free for resizing the window.
        double top = window.WindowState == WindowState.Maximized ? 0 : 5;
        return point.X >= 0 && point.X < maximize.ActualWidth && point.Y >= top && point.Y < maximize.ActualHeight;
    }

    static Button Create(string name, string icon)
    {
        var shape = new System.Windows.Shapes.Path { Data = System.Windows.Media.Geometry.Parse(icon), StrokeThickness = 1, Width = 11, Height = 11, SnapsToDevicePixels = true };
        shape.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
        var button = new Button { Content = shape, ToolTip = name };
        button.SetResourceReference(StyleProperty, "WindowButton");
        AutomationProperties.SetName(button, name);
        return button;
    }
}
