using PrintCraft3D.Geometry;

namespace PrintCraft3D.ElectronicsCases.Domain;

/// <summary>Keeps every value within what can be built and printed.</summary>
public static class ProjectLimits
{
    public const int MostPorts = 24, MostHoles = 12;
    /// <summary>The fans that lids can carry.</summary>
    public static readonly double[] Fans = { 0, 25, 30, 40, 50, 60, 80 };

    public static EnclosureProject Apply(EnclosureProject p)
    {
        var printer = p.Printer ?? new();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var all = (p.Enclosures ?? Array.Empty<Enclosure>()).Where(b => b is not null).Take(24).Select(b =>
        {
            var one = Apply(b);
            // Exported files are named after the cases, so names must differ.
            var (name, stem) = (one.Name, one.Name.TrimEnd("0123456789".ToCharArray()).TrimEnd());
            for (int k = 2; !used.Add(name); k++) name = $"{(stem.Length > 0 ? stem : one.Name)} {k}";
            return one with { Name = name };
        }).ToArray();
        return p with
        {
            Name = string.IsNullOrWhiteSpace(p.Name) ? "Untitled" : p.Name.Trim(),
            Printer = new() { Width = Clamp(printer.Width, 50, 2000), Depth = Clamp(printer.Depth, 50, 2000), Height = Clamp(printer.Height, 50, 2000) },
            Enclosures = all.Length > 0 ? all : new[] { Apply(new Enclosure()) }
        };
    }

    static Enclosure Apply(Enclosure e)
    {
        double width = Clamp(e.BoardWidth, 10, 400), depth = Clamp(e.BoardDepth, 10, 400);
        return e with
        {
            Name = string.IsNullOrWhiteSpace(e.Name) ? "Case" : e.Name.Trim(), Copies = Math.Clamp(e.Copies, 1, 50), Board = e.Board?.Trim() ?? "",
            BoardWidth = width, BoardDepth = depth, BoardThickness = Clamp(e.BoardThickness, .6, 5), HoleDiameter = Clamp(e.HoleDiameter, 1.5, 8), Hold = Known(e.Hold), Bolt = Clamp(e.Bolt, 1.6, 6),
            Holes = (e.Holes ?? Array.Empty<BoardHole>()).Where(h => h is not null).Take(MostHoles).Select(h => new BoardHole(Clamp(h.X, 0, width), Clamp(h.Y, 0, depth))).ToArray(),
            Standoff = Clamp(e.Standoff, 1.5, 40), Above = Clamp(e.Above, 3, 200),
            Ports = (e.Ports ?? Array.Empty<Port>()).Where(q => q is not null).Take(MostPorts).Select(q => Apply(q, width, depth)).ToArray(),
            Room = Clamp(e.Room, .2, 50), ExtraLeft = Clamp(e.ExtraLeft, 0, 200), ExtraRight = Clamp(e.ExtraRight, 0, 200), ExtraFront = Clamp(e.ExtraFront, 0, 200), ExtraBack = Clamp(e.ExtraBack, 0, 200),
            Wall = Clamp(e.Wall, 1.2, 5), Floor = Clamp(e.Floor, 1, 6), CornerRadius = Clamp(e.CornerRadius, .5, 30), Pattern = Limited(e.Pattern),
            LidThickness = Clamp(e.LidThickness, 1.6, 6), Hinge = Known(e.Hinge), LidBolt = Clamp(e.LidBolt, 2, 5), Latch = LidLatchDesign.Limited(e.Latch), Lid = LidFinish.Limited(e.Lid) with { Overhang = 0, HasSeal = false },
            Fan = double.IsFinite(e.Fan) ? Fans.MinBy(f => Math.Abs(f - e.Fan)) : 0,
            Fixing = Known(e.Fixing), Hooks = HookDesign.Limited(e.Hooks), Screw = Clamp(e.Screw, 2.5, 6)
        };
    }

    static Port Apply(Port q, double width, double depth)
    {
        double along = q.Side is PortSide.Left or PortSide.Right ? depth : width;
        return q with
        {
            Name = string.IsNullOrWhiteSpace(q.Name) ? "Opening" : q.Name.Trim(), Side = Known(q.Side), Along = Clamp(q.Along, -200, along + 200), Up = Clamp(q.Up, -200, 600), Width = Clamp(q.Width, 1.5, 300), Height = Clamp(q.Height, 1.5, 300), Overhang = Clamp(q.Overhang, 0, 30)
        };
    }

    static WallPattern Limited(WallPattern? p) => p is not null && Patterns.IsHoles(p.Kind)
        ? p with { Size = Clamp(p.Size, 2, 20), Gap = Clamp(p.Gap, .8, 20), Depth = Clamp(p.Depth, .2, 2), IsRaised = true, Bottom = Clamp(p.Bottom, 0, 500), Top = Clamp(p.Top, 0, 500), Faces = Known(p.Faces) } : WallRelief.Limited(p, 2) with { Gap = Clamp(p?.Gap ?? 2, .8, 20) };

    static T Known<T>(T value) where T : struct, Enum => Enum.IsDefined(value) ? value : default;
    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
}
