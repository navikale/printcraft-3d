using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.ResizeBins;

/// <summary>Moves one outer edge of a merged bin, with every cell that ends on it. Partitions keep their place and end at the walls.</summary>
public sealed class CompositeBinResizer : IBinResizer
{
    const double Tolerance = .25, Facing = .2;

    public bool CanResize(OrganizerProject project, Bin bin) => bin.IsComposite;

    public void Resize(OrganizerProject project, Bin bin, ResizeStep step, double distance)
    {
        var axis = step.Edge.Axis();
        bool isLow = step.Edge.IsLow();
        var moving = bin.Cells.Where(c => Math.Abs(step.Edge.Position(c) - step.Line) < Tolerance && IsOutside(c)).ToList();
        if (moving.Count > 0 && Limits() is var (low, high) && low <= high)
        {
            double change = Math.Clamp(distance, low, high);
            var partitions = new PlacedPartitions(project, bin);
            foreach (var cell in moving)
            {
                double size = axis.Size(cell);
                if (isLow) axis.SetStart(cell, axis.Start(cell) + change);
                axis.SetSize(cell, isLow ? size - change : size + change);
                KeptPartitions.Adjust(project, cell, axis, isLow, size, change);
            }
            bin.FitBoundsToCells();
            partitions.PutBack();
        }

        bool IsOutside(Bin cell) => !bin.Cells.Any(o => o != cell && axis.Other.Overlap(cell, o) > Facing &&
            Math.Abs(isLow ? axis.End(o) + bin.JoinGap(project) - axis.Start(cell) : axis.End(cell) + bin.JoinGap(project) - axis.Start(o)) < Tolerance);

        (double Low, double High) Limits()
        {
            var area = DrawerArea.Of(project);
            double gap = project.LayoutGap, min = project.MinimumBinSize;
            double low = moving.Max(c => isLow ? area.Walls(axis, c).Low - axis.Start(c) : Math.Min(0, min - axis.Size(c)));
            double high = moving.Min(c => isLow ? Math.Max(0, axis.Size(c) - min) : area.Walls(axis, c).High - axis.End(c));
            var obstacles = LayoutRules.ObstaclesFor(project, bin);
            foreach (var c in moving)
                foreach (var o in obstacles.Where(o => axis.Other.Overlap(c, o) > Facing))
                {
                    if (isLow && axis.End(o) <= axis.Start(c) + Tolerance) low = Math.Max(low, axis.End(o) + gap - axis.Start(c));
                    if (!isLow && axis.Start(o) >= axis.End(c) - Tolerance) high = Math.Min(high, axis.Start(o) - gap - axis.End(c));
                }
            return (low, high);
        }
    }
}
