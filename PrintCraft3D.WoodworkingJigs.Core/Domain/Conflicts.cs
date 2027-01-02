namespace PrintCraft3D.WoodworkingJigs.Domain;

/// <summary>Tells which settings do not go with the rest of a design, and why. Everything returns null if there is no conflict.</summary>
public static class Conflicts
{
    public static string? Fence(Jig jig, FenceKind kind) => kind == FenceKind.None ? jig.Kind == JigKind.Dowels ? "A dowel jig lies against the faces of the board." : null
        : !jig.IsPlate ? "This jig has its own stops."
        : jig.Kind != JigKind.Router ? null
        : jig.Router.Shape == RouterShape.Corner ? "A template for a corner has its own stops."
        : jig.Router.Use != RouterUse.Opening ? "The router goes around the template, and would hit a fence." : null;

    public static string? Use(Jig jig, RouterUse use) => use != RouterUse.Around && jig.Router.Shape == RouterShape.Corner ? "A corner is cut around the template." : null;

    public static string? Sleeve(Jig jig) => jig.Drill.Sleeve < jig.Drill.Bit + 1 ? "The sleeve has to be larger than the drill by 1 mm or more." : null;

    public static string? Mirrored(Jig jig) => jig.FenceUsed == FenceKind.Corner ? null : "Without a stop at the side, the jig is the same for both sides.";

    public static string? Test(Jig jig) => jig.IsDrilled || jig.Kind == JigKind.RadiusGauge ? null : "Only jigs with holes for a drill, and the gauge for calipers, have a test piece.";

    public static string? Lever(Jig jig) => jig.Holder.Joint == PanelJoint.Cross ? "Panels at all four sides leave no outer wall for a lever." : jig.Holder.Height < 8 ? "The walls are too low for a lever. They need 8 mm." : null;
}
