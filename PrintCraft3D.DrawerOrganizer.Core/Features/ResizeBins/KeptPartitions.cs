using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.ResizeBins;

/// <summary>Partitions are measured from the low walls of their bin. Keeps them in place in the drawer when a wall moves.</summary>
static class KeptPartitions
{
    const double Touching = .25;

    /// <param name="oldSize">Size of the owner along the axis before the wall moved.</param>
    /// <param name="change">How far the wall moved.</param>
    public static void Adjust(OrganizerProject project, Bin owner, LayoutAxis axis, bool isLow, double oldSize, double change)
    {
        foreach (var part in owner.Partitions)
        {
            if (part.Orientation == axis.Crossing)
            {
                if (isLow) part.Offset -= change;
            }
            // Those that reach the wall follow it.
            else if (isLow && part.Start <= Touching) part.Length -= change;
            else if (isLow) part.Start -= change;
            else if (part.Start + part.Length >= oldSize - 2 * project.Wall - Touching) part.Length += change;
        }
    }
}
