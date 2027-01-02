namespace PrintCraft3D.HoseAdapters.Domain;

/// <summary>Keeps every value within what can be built and printed.</summary>
public static class ProjectLimits
{
    public static AdapterProject Apply(AdapterProject p)
    {
        var printer = p.Printer ?? new();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var all = (p.Adapters ?? Array.Empty<Adapter>()).Where(b => b is not null).Take(24).Select(b =>
        {
            var one = Apply(b);
            // Exported files are named after the adapters, so names must differ.
            var (name, stem) = (one.Name, one.Name.TrimEnd("0123456789".ToCharArray()).TrimEnd());
            for (int k = 2; !used.Add(name); k++) name = $"{(stem.Length > 0 ? stem : one.Name)} {k}";
            return one with { Name = name };
        }).ToArray();
        return p with
        {
            Name = string.IsNullOrWhiteSpace(p.Name) ? "Untitled" : p.Name.Trim(),
            Printer = new() { Width = Clamp(printer.Width, 50, 2000), Depth = Clamp(printer.Depth, 50, 2000), Height = Clamp(printer.Height, 50, 2000) },
            Adapters = all.Length > 0 ? all : new[] { Apply(new Adapter()) }
        };
    }

    static Adapter Apply(Adapter a) => a with
    {
        Name = string.IsNullOrWhiteSpace(a.Name) ? "Adapter" : a.Name.Trim(), Copies = Math.Clamp(a.Copies, 1, 50), Wall = Clamp(a.Wall, .8, 10),
        Below = Apply(a.Below ?? new()), Above = Apply(a.Above ?? new()), Middle = Clamp(a.Middle, 0, 400), Bend = Clamp(a.Bend, 0, 90), BendRadius = Clamp(a.BendRadius, 5, 500)
    };

    static End Apply(End e)
    {
        double size = Clamp(e.Size, 4, 400), depth = Clamp(e.Depth, 4, 400), pitch = Clamp(e.Pitch, 1, 12), step = Clamp(e.Step, .5, 30);
        // The smallest step still has room for air.
        double narrow = e.Shape == EndShape.Round ? size : Math.Min(size, depth);
        int steps = Math.Clamp(e.Steps, 1, 6);
        if (e.Kind == EndKind.Into) steps = Math.Min(steps, 1 + (int)Math.Max(0, (narrow - 8) / step));
        return e with
        {
            Kind = Known(e.Kind), Shape = Known(e.Shape), Size = size, Depth = depth, CornerRadius = Clamp(e.CornerRadius, .5, 100), Length = Clamp(e.Length, 5, 300), Play = Clamp(e.Play, 0, 2), Taper = Clamp(e.Taper, 0, Math.Min(6, narrow / 4)),
            Steps = steps, Step = step, Barbs = Math.Clamp(e.Barbs, 1, 10), Thread = Known(e.Thread), Pitch = pitch, ThreadDepth = Clamp(e.ThreadDepth, .5, Math.Min(4, pitch * .6)), Starts = Math.Clamp(e.Starts, 1, 6),
            Grip = Known(e.Grip), GripCount = Math.Clamp(e.GripCount, 4, 90),
            Plate = Clamp(e.Plate, 1.6, 20), PlateSize = Clamp(e.PlateSize, 15, 600), Screws = Math.Clamp(e.Screws, 0, 16), Spacing = Clamp(e.Spacing, 5, 580), Screw = Clamp(e.Screw, 2, 12)
        };
    }

    static T Known<T>(T value) where T : struct, Enum => Enum.IsDefined(value) ? value : default;
    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
}
