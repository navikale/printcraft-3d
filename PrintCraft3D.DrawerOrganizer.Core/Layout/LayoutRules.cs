using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>The rules every layout must follow: bins keep the wall insets and the gap between each other.</summary>
public static class LayoutRules
{
    /// <summary>Rounded or imported edges may miss the exact spacing by this much.</summary>
    public const double SpacingTolerance = .25;
    public const double ExactTolerance = .001;

    public static bool IsValid(OrganizerProject project, double tolerance = SpacingTolerance)
    {
        double gap = project.LayoutGap;
        var pieces = project.Bins.Select(b => Footprints.Of(project, b)).ToList();
        for (int i = 0; i < pieces.Count; i++)
        {
            if (!Footprints.IsInBounds(project, project.Bins[i], project.Bins[i].X, project.Bins[i].Y, tolerance)) return false;
            for (int j = i + 1; j < pieces.Count; j++)
                if (pieces[i].Any(a => pieces[j].Any(b => a.IsCloserThan(gap, b, tolerance)))) return false;
        }
        return true;
    }

    /// <summary>The tolerance to search with, so that a layout without errors gets none.</summary>
    public static double SearchTolerance(OrganizerProject project) => project.HasShapes && IsValid(project, ExactTolerance) ? ExactTolerance : SpacingTolerance;

    /// <summary>True if the area is within the width and depth of the drawer. See <see cref="Footprints.IsInBounds"/> for its shape.</summary>
    public static bool IsInside(OrganizerProject project, WallInsets insets, Rect2 area, double tolerance) =>
        area.X >= insets.Left - tolerance && area.Y >= insets.Front - tolerance &&
        area.Right <= project.DrawerWidth - insets.Right + tolerance && area.Bottom <= project.DrawerDepth - insets.Back + tolerance;

    /// <summary>The rectangles taken by every bin other than this one.</summary>
    public static List<Bin> ObstaclesFor(OrganizerProject project, Bin bin) => project.Bins.Where(o => o != bin).SelectMany(o => o.Cells).ToList();
}
