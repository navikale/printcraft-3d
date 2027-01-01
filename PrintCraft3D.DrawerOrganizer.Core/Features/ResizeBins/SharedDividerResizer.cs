using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.ResizeBins;

/// <summary>Moves a whole divider: the bins on one side grow by what the bins on the other side lose.</summary>
public sealed class SharedDividerResizer : IBinResizer
{
    public bool CanResize(OrganizerProject project, Bin bin) => project.SharedDivider && !bin.IsComposite && bin.Shape?.LockedRatio is null;

    public void Resize(OrganizerProject project, Bin bin, ResizeStep step, double distance)
    {
        var axis = step.Edge.Axis();
        var area = DrawerArea.Of(project);
        double min = project.MinimumBinSize;
        double LowWall(Bin b) => area.Walls(axis, b).Low;
        double HighWall(Bin b) => area.Walls(axis, b).High;
        var participants = SharedDividers.Participants(project, bin, step.Edge);
        var sources = participants.Select(p => p.Source).Distinct().DefaultIfEmpty(bin).ToList();
        var neighbors = participants.SelectMany(p => p.Neighbors).Distinct().ToList();

        double low, high;
        if (step.Edge.IsLow())
        {
            low = sources.Max(s => LowWall(s) - axis.Start(s));
            high = sources.Min(s => axis.Size(s) - min);
            if (neighbors.Count > 0) low = Math.Max(low, neighbors.Max(n => min - axis.Size(n)));
        }
        else
        {
            low = sources.Max(s => min - axis.Size(s));
            high = sources.Min(s => HighWall(s) - axis.End(s));
            if (neighbors.Count > 0)
            {
                low = Math.Max(low, neighbors.Max(n => LowWall(n) - axis.Start(n)));
                high = Math.Min(high, neighbors.Min(n => axis.Size(n) - min));
            }
        }
        var (before, after) = step.Edge.IsLow() ? (neighbors, sources) : (sources, neighbors);
        KeepClearOfOthers();
        if (low > high) return;
        double change = Math.Clamp(distance, low, high);
        foreach (var b in before)
        {
            KeptPartitions.Adjust(project, b, axis, isLow: false, axis.Size(b), change);
            axis.SetSize(b, axis.Size(b) + change);
        }
        foreach (var b in after)
        {
            KeptPartitions.Adjust(project, b, axis, isLow: true, axis.Size(b), change);
            axis.SetStart(b, axis.Start(b) + change);
            axis.SetSize(b, axis.Size(b) - change);
        }

        // Bins that do not take part in the divider, such as merged ones, can be in the way as well.
        void KeepClearOfOthers()
        {
            const double touching = .001;
            double gap = project.LayoutGap, reach = gap - LayoutRules.SpacingTolerance;
            var across = axis.Other;
            bool Faces(Bin b, Bin o) => across.Start(b) < across.End(o) + reach && across.End(b) + reach > across.Start(o);
            var others = project.Bins.Where(b => !before.Contains(b) && !after.Contains(b)).SelectMany(b => b.Cells).ToList();
            foreach (var o in others)
            {
                foreach (var b in before)
                    if (Faces(b, o) && axis.Start(o) >= axis.End(b) - touching) high = Math.Min(high, Math.Max(0, axis.Start(o) - gap - axis.End(b)));
                foreach (var b in after)
                    if (Faces(b, o) && axis.End(o) <= axis.Start(b) + touching) low = Math.Max(low, Math.Min(0, axis.End(o) + gap - axis.Start(b)));
            }
        }
    }
}
