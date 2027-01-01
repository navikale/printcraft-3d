namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>A side of a bin, seen from above. Front is at Y = 0.</summary>
public enum BinEdge { Left, Right, Front, Back }

public static class BinEdges
{
    public static LayoutAxis Axis(this BinEdge edge) => edge is BinEdge.Left or BinEdge.Right ? LayoutAxis.X : LayoutAxis.Y;
    /// <summary>True for the edges at the lower coordinate, left and front.</summary>
    public static bool IsLow(this BinEdge edge) => edge is BinEdge.Left or BinEdge.Front;
    public static double Position(this BinEdge edge, Bin bin) => edge.IsLow() ? edge.Axis().Start(bin) : edge.Axis().End(bin);
}
