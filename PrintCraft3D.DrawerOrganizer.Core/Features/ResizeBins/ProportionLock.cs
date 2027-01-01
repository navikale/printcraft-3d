using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.ResizeBins;

/// <summary>Keeps width and depth of a bin in proportion after one of its edges moved.</summary>
public static class ProportionLock
{
    public static void Follow(Bin bin, BinEdge moved)
    {
        if (bin.Shape?.LockedRatio is not { } ratio) return;
        if (moved.Axis() == LayoutAxis.X) bin.Depth = bin.Width / ratio;
        else bin.Width = bin.Depth * ratio;
    }
}
