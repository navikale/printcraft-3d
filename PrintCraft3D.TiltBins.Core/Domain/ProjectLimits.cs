using PrintCraft3D.Geometry;
using PrintCraft3D.TiltBins.Geometry;

namespace PrintCraft3D.TiltBins.Domain;

/// <summary>Keeps every value within what can be built and printed.</summary>
public static class ProjectLimits
{
    public static TiltProject Apply(TiltProject p)
    {
        var printer = p.Printer ?? new();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        double cell = Clamp(p.Grid?.Cell ?? 42, 34, 100);
        var j = p.Joints ?? new();
        var link = SideLink.Limited(j.StackLink ?? new TiltJoints().StackLink);
        var joints = j with { Stacked = Known(j.Stacked), Sides = Known(j.Sides), StackLink = link with { MagnetThickness = Math.Min(link.MagnetThickness, 4) }, SideLink = SideLink.Limited(j.SideLink) };
        var units = (p.Units ?? Array.Empty<TiltUnit>()).Where(b => b is not null).Take(24).Select((b, i) =>
        {
            var unit = Apply(b, cell);
            // Exported files are named after the units, so names must differ.
            var (name, stem) = (unit.Name, unit.Name.TrimEnd("0123456789".ToCharArray()).TrimEnd());
            for (int k = 2; !used.Add(name); k++) name = $"{(stem.Length > 0 ? stem : unit.Name)} {k}";
            return unit with { Name = name, IsOnTop = i > 0 && unit.IsOnTop };
        }).ToArray();
        return p with
        {
            Name = string.IsNullOrWhiteSpace(p.Name) ? "Untitled" : p.Name.Trim(), Joints = joints, Grid = null,
            Printer = new() { Width = Clamp(printer.Width, 50, 2000), Depth = Clamp(printer.Depth, 50, 2000), Height = Clamp(printer.Height, 50, 2000) },
            Units = units.Length > 0 ? units : new[] { Apply(new TiltUnit(), cell) }
        };
    }

    static TiltUnit Apply(TiltUnit u, double cell)
    {
        double wall = Clamp(u.Wall, 2.4, 5);
        return u with
        {
            Name = string.IsNullOrWhiteSpace(u.Name) ? "Bin" : u.Name.Trim(), Width = Clamp(u.Columns * cell ?? u.Width, 34, 800), Depth = Clamp(u.Rows * cell ?? u.Depth, 34, 600), Height = Clamp(u.Height, 45, 400), Offset = Clamp(u.Shift * cell ?? u.Offset, 0, 2000),
            Columns = null, Rows = null, Shift = null,
            Wall = wall, Floor = Clamp(u.Floor, 1.2, 5), BinWall = Clamp(u.BinWall, 1.2, 3), Angle = Clamp(u.Angle, 10, 60), Compartments = Math.Clamp(u.Compartments, 1, 12), Scoop = Clamp(u.Scoop, 4, 60),
            Pivot = Known(u.Pivot), Latch = Known(u.Latch), MagnetDiameter = Clamp(u.MagnetDiameter, 3, 10), MagnetThickness = Clamp(u.MagnetThickness, 1, 3),
            Handle = null, HasGrip = u.Handle is { } old ? old == TiltHandle.Grip : u.HasGrip,
            Knob = u.Handle switch { TiltHandle.Ledge => DrawerKnob.Bar, TiltHandle.Notch => DrawerKnob.Notch, _ => Enum.IsDefined(u.Knob) ? u.Knob : DrawerKnob.None }, KnobSize = Clamp(u.KnobSize, 8, 40), HandleWidth = !(u.HandleWidth >= 1) ? 0 : Clamp(u.HandleWidth, 16, 800),
            Front = WallRelief.Limited(u.Front, 2), Sides = WallRelief.Limited(u.Sides, wall - TiltLayout.Inner), Top = LidFinish.Limited(u.Top) with { HasSeal = false }, Hooks = HookDesign.Limited(u.Hooks),
            LabelStyle = Known(u.LabelStyle), Label = (u.Label ?? "").Trim(), LabelWidth = Clamp(u.LabelWidth, LabelHolder.LeastWidth, 500), LabelHeight = Clamp(u.LabelHeight, LabelHolder.LeastHeight, 60)
        };
    }

    static T Known<T>(T value) where T : struct, Enum => Enum.IsDefined(value) ? value : default;
    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, Math.Max(minimum, maximum)) : minimum;
}
