using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.ResizeBins;

/// <summary>Moves the edge of one bin until it meets a neighbor or the drawer wall.</summary>
public sealed class SingleBinResizer : IBinResizer
{
    public bool CanResize(OrganizerProject project, Bin bin) => !bin.IsComposite;

    public void Resize(OrganizerProject project, Bin bin, ResizeStep step, double distance)
    {
        var axis = step.Edge.Axis();
        var (lowWall, highWall) = DrawerArea.Of(project).Walls(axis, bin);
        double gap = project.LayoutGap, min = project.MinimumBinSize, start = axis.Start(bin), size = axis.Size(bin), end = start + size;
        // Same tolerance as the layout rules: a row gap a few hundredths short must not turn the row behind into a side neighbor.
        double reach = gap - LayoutRules.SpacingTolerance;
        var across = axis.Other;
        var facing = LayoutRules.ObstaclesFor(project, bin).Where(o => across.Start(bin) < across.End(o) + reach && across.End(bin) + reach > across.Start(o)).ToList();
        if (step.Edge.IsLow())
        {
            double low = lowWall - start, high = size - min;
            foreach (var o in facing) if (axis.End(o) <= start + .001) low = Math.Max(low, axis.End(o) + gap - start);
            if (low > high) return;
            double change = Math.Clamp(distance, low, high);
            axis.SetStart(bin, start + change);
            axis.SetSize(bin, size - change);
            KeptPartitions.Adjust(project, bin, axis, isLow: true, size, change);
        }
        else
        {
            double low = min - size, high = highWall - end;
            foreach (var o in facing) if (axis.Start(o) >= end - .001) high = Math.Min(high, axis.Start(o) - gap - end);
            if (low > high) return;
            double change = Math.Clamp(distance, low, high);
            axis.SetSize(bin, size + change);
            KeptPartitions.Adjust(project, bin, axis, isLow: false, size, change);
        }
    }
}
