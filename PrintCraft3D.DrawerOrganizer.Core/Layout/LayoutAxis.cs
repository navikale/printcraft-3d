using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>One direction of the drawer. Lets every rule be written once and used for both width and depth.</summary>
public sealed class LayoutAxis
{
    public static readonly LayoutAxis X = new(true), Y = new(false);

    readonly bool isX;
    LayoutAxis(bool isX) => this.isX = isX;

    public LayoutAxis Other => isX ? Y : X;
    /// <summary>The partitions that stand across this axis, so that their offset is measured along it.</summary>
    public PartitionOrientation Crossing => isX ? PartitionOrientation.Vertical : PartitionOrientation.Horizontal;

    public static LayoutAxis CrossedBy(PartitionOrientation orientation) => orientation == PartitionOrientation.Vertical ? X : Y;

    public double Start(Bin b) => isX ? b.X : b.Y;
    public double Size(Bin b) => isX ? b.Width : b.Depth;
    public double End(Bin b) => Start(b) + Size(b);
    public double DrawerSize(OrganizerProject p) => isX ? p.DrawerWidth : p.DrawerDepth;
    public double Start(Rect2 area) => isX ? area.X : area.Y;
    public double End(Rect2 area) => isX ? area.Right : area.Bottom;
    public double LowInset(WallInsets insets) => isX ? insets.Left : insets.Front;
    public double HighInset(WallInsets insets) => isX ? insets.Right : insets.Back;

    public void SetStart(Bin b, double value) { if (isX) b.X = value; else b.Y = value; }
    public void SetSize(Bin b, double value) { if (isX) b.Width = value; else b.Depth = value; }

    /// <summary>Length over which two bins overlap along this axis; negative if they do not.</summary>
    public double Overlap(Bin a, Bin b) => Math.Min(End(a), End(b)) - Math.Max(Start(a), Start(b));
}
