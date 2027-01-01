using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Shapes;

/// <summary>Changes to the sizes of a shape. Values left out stay as they are.</summary>
/// <param name="Corner">The corner to change, from front left counter-clockwise, or all of them.</param>
/// <param name="Center">Puts an opening or tip back in the middle.</param>
public sealed record ShapeEdit(int? Corner = null, CornerStyle? Style = null, double? CornerWidth = null, double? CornerDepth = null,
    double? CutWidth = null, double? CutDepth = null, double? CutOffset = null, bool Center = false, int? Sides = null)
{
    public FootprintShape ApplyTo(FootprintShape shape)
    {
        var corners = shape.Corners;
        if (corners is { Count: 4 } && (Style is not null || CornerWidth is not null || CornerDepth is not null))
            corners = corners.Select((c, i) => Corner is null || Corner == i
                ? new ShapeCorner(Style ?? c.Style, Math.Max(0, CornerWidth ?? c.Width), Math.Max(0, CornerDepth ?? c.Depth)) : c).ToList();
        return shape with
        {
            Corners = corners, CutWidth = Math.Max(0, CutWidth ?? shape.CutWidth), CutDepth = Math.Max(0, CutDepth ?? shape.CutDepth),
            CutOffset = Center ? null : CutOffset is { } offset ? Math.Max(0, offset) : shape.CutOffset, Sides = Math.Clamp(Sides ?? shape.Sides, FootprintShape.MinimumSides, FootprintShape.MaximumSides)
        };
    }
}

static class CustomOutline
{
    /// <summary>How far an editable outline may be from the curve it replaces.</summary>
    const double CurveTolerance = .15;

    /// <summary>The bin's present outline as points that can be edited.</summary>
    public static FootprintShape Of(Bin bin, OrganizerProject project) => bin.Shape is { Kind: ShapeKind.Custom, Turns: 0, Mirrored: false } custom ? custom
        : FootprintShape.FromPoints(Outlines.Simplify(BinOutlines.Sharp(bin, project), CurveTolerance), bin.Area);

    public static FootprintShape OfDrawer(OrganizerProject project)
    {
        if (project.DrawerShape is { Kind: ShapeKind.Custom, Turns: 0, Mirrored: false } custom) return custom;
        var outline = (project.DrawerShape ?? new()).Outline(project.DrawerWidth, project.DrawerDepth);
        return FootprintShape.FromPoints(Outlines.Simplify(outline, CurveTolerance), new(0, 0, project.DrawerWidth, project.DrawerDepth));
    }
}
