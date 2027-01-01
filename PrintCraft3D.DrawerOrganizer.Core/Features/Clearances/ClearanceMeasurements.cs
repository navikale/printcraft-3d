using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.Clearances;

/// <summary>The bins closest to each drawer wall and the space they leave.</summary>
public sealed record ClearanceMeasurements(Bin Left, Bin Right, Bin Front, Bin Back, double LeftWall, double RightWall, double FrontWall, double BackWall)
{
    public static ClearanceMeasurements? Of(OrganizerProject project)
    {
        var leaves = project.Bins.SelectMany(b => b.Leaves()).ToList();
        if (leaves.Count == 0) return null;
        var left = leaves.MinBy(b => b.X)!;
        var right = leaves.MaxBy(b => b.X + b.Width)!;
        var front = leaves.MinBy(b => b.Y)!;
        var back = leaves.MaxBy(b => b.Y + b.Depth)!;
        var area = DrawerArea.Of(project);
        return new(left, right, front, back, area.OuterWalls(LayoutAxis.X, left).Low, area.OuterWalls(LayoutAxis.X, right).High, area.OuterWalls(LayoutAxis.Y, front).Low, area.OuterWalls(LayoutAxis.Y, back).High);
    }

    public double LeftGap => Math.Max(0, Left.X - LeftWall);
    public double RightGap => Math.Max(0, RightWall - Right.X - Right.Width);
    public double FrontGap => Math.Max(0, Front.Y - FrontWall);
    public double BackGap => Math.Max(0, BackWall - Back.Y - Back.Depth);
}
