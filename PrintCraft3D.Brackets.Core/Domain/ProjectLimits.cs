using PrintCraft3D.Geometry;

namespace PrintCraft3D.Brackets.Domain;

/// <summary>Keeps every value within what can be built and printed.</summary>
public static class ProjectLimits
{
    public static BracketProject Apply(BracketProject p)
    {
        var printer = p.Printer ?? new();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var all = (p.Brackets ?? Array.Empty<Bracket>()).Where(b => b is not null).Take(24).Select(b =>
        {
            var bracket = Apply(b);
            // Exported files are named after the brackets, so names must differ.
            var (name, stem) = (bracket.Name, bracket.Name.TrimEnd("0123456789".ToCharArray()).TrimEnd());
            for (int k = 2; !used.Add(name); k++) name = $"{(stem.Length > 0 ? stem : bracket.Name)} {k}";
            return bracket with { Name = name };
        }).ToArray();
        return p with
        {
            Name = string.IsNullOrWhiteSpace(p.Name) ? "Untitled" : p.Name.Trim(),
            Printer = new() { Width = Clamp(printer.Width, 50, 2000), Depth = Clamp(printer.Depth, 50, 2000), Height = Clamp(printer.Height, 50, 2000) },
            Brackets = all.Length > 0 ? all : new[] { Apply(new Bracket()) }
        };
    }

    static Bracket Apply(Bracket b) => b with
    {
        Name = string.IsNullOrWhiteSpace(b.Name) ? "Bracket" : b.Name.Trim(), Copies = Math.Clamp(b.Copies, 1, 50), Kind = Known(b.Kind),
        Width = Clamp(b.Width, 10, 400), Height = Clamp(b.Height, 10, 400), Thickness = Clamp(b.Thickness, 2, 15),
        Diameter = Clamp(b.Diameter, 2, 160), Reach = Clamp(b.Reach, 5, 300), Gap = Clamp(b.Gap, 1, 300), Length = Clamp(b.Length, 5, 300), Lip = Clamp(b.Lip, 0, 150), Wall = Clamp(b.Wall, 1.6, 12), Play = Clamp(b.Play, 0, 2),
        Count = Math.Clamp(b.Count, 1, 12), Mouth = !(b.Mouth >= .5) ? 0 : Clamp(b.Mouth, .5, 160),
        Angle = Clamp(b.Angle, 45, 135), Rib = Known(b.Rib), Leg = Known(b.Leg), LegScrews = Math.Clamp(b.LegScrews, 0, 8), Motor = Known(b.Motor), Bearing = Known(b.Bearing),
        OpeningWidth = Clamp(b.OpeningWidth, 2, 200), OpeningLength = Clamp(b.OpeningLength, 2, 200), Shape = Known(b.Shape), Offset = Clamp(b.Offset, 2, 150),
        BoardWidth = Clamp(b.BoardWidth, 8, 300), BoardHeight = Clamp(b.BoardHeight, 8, 300), Standoff = Clamp(b.Standoff, 2, 30), MagnetDiameter = Clamp(b.MagnetDiameter, 3, 30), MagnetThickness = Clamp(b.MagnetThickness, 1, 10),
        Bolt = Clamp(b.Bolt, 2, 8), Fixing = Known(b.Fixing), Hooks = HookDesign.Limited(b.Hooks), Screw = Clamp(b.Screw, 2, 10), Head = Known(b.Head), Screws = Math.Clamp(b.Screws, 1, 12), ScrewsAt = Known(b.ScrewsAt),
        SlotLength = Clamp(b.SlotLength, 0, 40), Profile = Known(b.Profile), Edge = Clamp(b.Edge, 3, 100), ClampDepth = Clamp(b.ClampDepth, 20, 100), ClampBolt = Clamp(b.ClampBolt, 4, 10), TieWidth = Clamp(b.TieWidth, 2, 15)
    };

    static T Known<T>(T value) where T : struct, Enum => Enum.IsDefined(value) ? value : default;
    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
}
