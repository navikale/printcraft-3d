using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>Space that must stay free around the blocked areas of the drawer.</summary>
public static class BlockedSpace
{
    static double Distance(OrganizerProject project, BlockedArea area) => Math.Max(area.Clearance, project.LipOverhang);

    public static bool IsHit(OrganizerProject project, Piece piece, double tolerance)
    {
        foreach (var blocked in project.BlockedAreas)
        {
            double distance = Distance(project, blocked);
            if (!piece.Area.IsCloserThan(distance, blocked.Area, tolerance)) continue;
            if (piece.Outline is null && blocked.Kind == BlockedKind.Rectangle) return true;
            // Made smaller by the tolerance, because shapes that merely touch would count as overlapping.
            var core = Outlines.Offset(blocked.Outline, Math.Min(tolerance, Math.Min(blocked.Width, blocked.Depth) / 4), check: false);
            if (Outlines.AreCloserThan(piece.Outline ?? Outlines.Rectangle(piece.Area), core, distance)) return true;
        }
        return false;
    }

    /// <summary>The blocked areas as rectangles that keep their distance if bins stay one gap away.</summary>
    public static IEnumerable<Rect2> AsObstacles(OrganizerProject project) =>
        project.BlockedAreas.Select(a => a.Area.Inflate(Distance(project, a) - project.LayoutGap)).Where(r => r.Width > 0 && r.Height > 0);
}
