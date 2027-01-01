namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>Space that must stay free along each drawer wall: the fit clearance, or the lip if that reaches further.</summary>
public readonly record struct WallInsets(double Left, double Right, double Front, double Back)
{
    public static WallInsets Of(OrganizerProject p)
    {
        double lip = p.LipOverhang;
        return new(Math.Max(lip, p.ClearanceLeft ?? 0), Math.Max(lip, p.ClearanceRight ?? 0), Math.Max(lip, p.ClearanceFront ?? 0), Math.Max(lip, p.ClearanceBack ?? 0));
    }
}
