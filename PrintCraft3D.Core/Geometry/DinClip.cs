namespace PrintCraft3D.Geometry;

/// <summary>A clip for a DIN rail of 35 mm behind a plate, as distance back from the plate and height. A leaf in front of the rail bends down when it snaps on.
/// It has the same section over its whole width, so it is printed lying on its side.</summary>
public static class DinClip
{
    /// <summary>What the leaf and the slit take up of the plate, and the least height of the plate.</summary>
    public const double Low = 5, High = 39;
    /// <summary>How far the tab of the leaf goes out below the front of the plate, and up to which height.</summary>
    public const double TabOut = 14.6, TabUp = 3.6;
    const double Edge = -1.2, Rail = 35, Play = .3, Thin = 2.2, Slit = 1.8;

    /// <summary>Height of the middle of the rail.</summary>
    public const double Middle = Edge + Rail / 2;

    public const string Guide = "Hang the upper hook over a DIN rail of 35 mm and press the lower end on until it clicks. Pull the leaf below down to take it off. PETG lasts longer than PLA here.";

    /// <summary>The hook above and the leaf below. The plate itself goes up from height 0.</summary>
    /// <param name="plate">Thickness of the plate.</param>
    /// <param name="bite">How far they reach into it.</param>
    public static IEnumerable<Outline> Sections(double plate, double bite)
    {
        double top = Edge + Rail + Play, front = -plate - 12, leaf = -Slit;
        // The fixed hook goes behind the upper edge of the rail.
        yield return Outlines.Clean(new Outline { (-bite, top), (1.3, top), (1.3, top - 1.9), (2, top - 1.9), (3.8, top - .4), (3.8, top + 1), (2, top + 3), (-bite, top + 3) });
        // Out from the plate, around, and back below it to a barb behind the lower edge
        yield return Outlines.Clean(new Outline
        {
            (-plate + bite, 0), (-plate + bite, TabUp), (front, TabUp), (front - 2.6, 1), (front - 2.6, leaf - Thin + .8), (front - 1.8, leaf - Thin), (2.6, leaf - Thin), (3.6, leaf - Thin + 1),
            (3.6, Edge - .6), (1.9, Edge + 1.2), (1.3, Edge + 1.2), (1.3, leaf), (front, leaf), (front, 0)
        });
    }

    /// <param name="half">Half the width.</param>
    public static void AddTo(TriangleMesh mesh, double half, double plate, double bite) { foreach (var section in Sections(plate, bite)) Solids.LeftToRight(mesh, section, null, -half, half); }
}
