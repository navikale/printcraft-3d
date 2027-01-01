using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace PrintCraft3D.Shell;

/// <summary>Keeps the frame that Windows draws around a window dark or light like the theme.</summary>
static class TitleBarTheme
{
    const int UseImmersiveDarkMode = 20, UseImmersiveDarkModeBeforeWindows10Version2004 = 19;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    public static void Follow(Window window, AppThemes themes)
    {
        void Update() => Apply(window, themes.Current.IsDark);
        window.SourceInitialized += (_, _) => Update();
        themes.Changed += Update;
        window.Closed += (_, _) => themes.Changed -= Update;
    }

    static void Apply(Window window, bool isDark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        int dark = isDark ? 1 : 0;
        if (DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(handle, UseImmersiveDarkModeBeforeWindows10Version2004, ref dark, sizeof(int));
    }
}
