using PrintCraft3D.Brackets.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Brackets.Domain;

/// <summary>Tells which settings do not go with the rest of a design, and why. Everything returns null if there is no conflict.</summary>
public static class Conflicts
{
    /// <summary>What is in the way of a mounting that only brackets have.</summary>
    public static string? Mounting(Bracket b, Fixing fixing) => BracketLayout.Missing(b with { Fixing = fixing });
    /// <summary>What is in the way of a mounting that all tools have.</summary>
    public static string? Mounting(Bracket b, HookDesign design) => BracketLayout.Missing(b with { Fixing = Fixing.Wall, Hooks = design });
    public static string? Screws(Bracket b, ScrewPlace place) => BracketLayout.ScrewObstacle(b, new BracketLayout(b).Way, place);
    public static string? Rib(Bracket b, RibKind rib) => BracketLayout.RibObstacle(b, rib);
}
