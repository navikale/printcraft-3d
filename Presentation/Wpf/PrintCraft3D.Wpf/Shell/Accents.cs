using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Microsoft.Win32;

namespace PrintCraft3D.Shell;

/// <param name="Hue">In degrees, in the color space OKLCH. Null for gray.</param>
public sealed record Accent(string Id, string Name, double? Hue);

/// <summary>
/// Gives the accent of a theme another hue. The brightness of each color stays, so that the contrast with text on it and beside it does too.
/// </summary>
public static class Accents
{
    /// <summary>The choice to keep the colors that a theme comes with.</summary>
    public const string OfTheme = "Theme";
    /// <summary>The choice to use the accent color of Windows.</summary>
    public const string FollowWindows = "Windows";

    public static readonly IReadOnlyList<Accent> All = new Accent[]
    {
        new("Red", "Red", 22), new("Orange", "Orange", 52), new("Amber", "Amber", 82), new("Green", "Green", 148), new("Teal", "Teal", 190),
        new("Blue", "Blue", 248), new("Purple", "Purple", 302), new("Pink", "Pink", 352), new("Gray", "Gray", null)
    };

    /// <summary>Of the accent itself. Paler ones would hardly differ.</summary>
    public const double LeastChroma = .12;

    public static bool IsKnown(string? id) => id is OfTheme or FollowWindows || All.Any(a => a.Id == id);

    /// <summary>The accent of a choice. Null to keep the colors of the theme.</summary>
    public static Accent? Of(string choice) => choice == FollowWindows ? OfWindows() : All.FirstOrDefault(a => a.Id == choice);

    /// <summary>What shows the accent in every theme. A gray there, such as for a button below the pointer, stays gray.</summary>
    static readonly string[] Tinted = { "Accent", "AccentSurface", "HoverSurface", "PressedSurface", "TabSurface", "StatusSurface", "FocusGlow" };

    /// <param name="more">Other keys that show the accent of this theme.</param>
    public static void Apply(ResourceDictionary theme, Accent accent, IEnumerable<string> more)
    {
        foreach (string key in Tinted.Concat(more))
        {
            if (!theme.Contains(key)) continue;
            double least = key is "Accent" or "AccentSurface" ? LeastChroma : 0;
            switch (theme[key])
            {
                case SolidColorBrush brush: theme[key] = Frozen(new SolidColorBrush(Turned(brush.Color, accent, least))); break;
                case GradientBrush brush:
                    var gradient = brush.Clone();
                    foreach (var stop in gradient.GradientStops) stop.Color = Turned(stop.Color, accent, least);
                    theme[key] = Frozen(gradient);
                    break;
                case DropShadowEffect effect:
                    var glow = effect.Clone();
                    glow.Color = Turned(glow.Color, accent, least);
                    theme[key] = Frozen(glow);
                    break;
            }
        }
    }

    static T Frozen<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }

    /// <summary>A color with the hue of an accent, and its own brightness and opacity.</summary>
    /// <param name="least">The chroma it gets at least, as far as a screen can show it.</param>
    public static Color Turned(Color color, Accent accent, double least = 0)
    {
        var (light, chroma, _) = ToLch(color);
        if (chroma < .01) return color;
        chroma = accent.Hue is null ? 0 : Math.Max(chroma, least);
        double angle = (accent.Hue ?? 0) * Math.PI / 180;
        // Hues of the same lightness differ a little in the brightness that contrast depends on.
        double brightness = Brightness(Linear(color.R), Linear(color.G), Linear(color.B)), low = 0, high = 1;
        for (int i = 0; i < 20; i++)
        {
            light = (low + high) / 2;
            var (r, g, b) = Shown(light);
            if (Brightness(r, g, b) < brightness) low = light;
            else high = light;
        }
        var (red, green, blue) = Shown(light);
        return Color.FromArgb(color.A, Encoded(red), Encoded(green), Encoded(blue));

        // With as much chroma as a screen can show
        (double R, double G, double B) Shown(double at)
        {
            for (double c = chroma; ; c -= .002)
            {
                var (r, g, b) = ToLinear(at, Math.Max(0, c) * Math.Cos(angle), Math.Max(0, c) * Math.Sin(angle));
                if (c <= 0 || new[] { r, g, b }.All(v => v is >= -.0005 and <= 1.0005)) return (r, g, b);
            }
        }
    }

    static double Brightness(double r, double g, double b) => .2126 * r + .7152 * g + .0722 * b;

    static Accent? OfWindows()
    {
        // Stored as alpha, blue, green, red
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is not int value) return null;
        var (_, chroma, hue) = ToLch(Color.FromRgb((byte)value, (byte)(value >> 8), (byte)(value >> 16)));
        return new(FollowWindows, "Same as Windows", chroma < .03 ? null : Math.Round(hue));
    }

    static (double Light, double Chroma, double Hue) ToLch(Color color)
    {
        var (r, g, b) = (Linear(color.R), Linear(color.G), Linear(color.B));
        double l = Math.Cbrt(.4122214708 * r + .5363325363 * g + .0514459929 * b), m = Math.Cbrt(.2119034982 * r + .6806995451 * g + .1073969566 * b), s = Math.Cbrt(.0883024619 * r + .2817188376 * g + .6299787005 * b);
        double x = 1.9779984951 * l - 2.4285922050 * m + .4505937099 * s, y = .0259040371 * l + .7827717662 * m - .8086757660 * s;
        return (.2104542553 * l + .7936177850 * m - .0040720468 * s, Math.Sqrt(x * x + y * y), (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360);
    }

    static (double R, double G, double B) ToLinear(double light, double x, double y)
    {
        double l = Math.Pow(light + .3963377774 * x + .2158037573 * y, 3), m = Math.Pow(light - .1055613458 * x - .0638541728 * y, 3), s = Math.Pow(light - .0894841775 * x - 1.2914855480 * y, 3);
        return (4.0767416621 * l - 3.3077115913 * m + .2309699292 * s, -1.2684380046 * l + 2.6097574011 * m - .3413193965 * s, -.0041960863 * l - .7034186147 * m + 1.7076147010 * s);
    }

    static double Linear(byte value) => value / 255.0 is var v && v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
    static byte Encoded(double value) => (byte)Math.Round(255 * Math.Clamp(value <= .0031308 ? 12.92 * value : 1.055 * Math.Pow(value, 1 / 2.4) - .055, 0, 1));
}
