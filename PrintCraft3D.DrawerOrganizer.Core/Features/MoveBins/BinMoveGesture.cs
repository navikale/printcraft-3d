using System.Diagnostics;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.MoveBins;

/// <summary>Dragging a bin. The project stays as it is until the drop; views draw <see cref="Landing"/> and <see cref="Displaced"/> as a preview.</summary>
public sealed class BinMoveGesture : IGesture
{
    readonly OrganizerDocument document;
    readonly double grabX, grabY;
    readonly Stopwatch sincePlanned = new();
    TimeSpan planning;
    double snapReach;

    /// <param name="grabX">Where the bin was grabbed, measured from its corner.</param>
    /// <param name="grabY">Where the bin was grabbed, measured from its corner.</param>
    public BinMoveGesture(OrganizerDocument document, int index, double grabX, double grabY)
    {
        (this.document, this.grabX, this.grabY, Index) = (document, grabX, grabY, index);
        (X, Y) = (Bin.X, Bin.Y);
    }

    public int Index { get; }
    public Bin Bin => document.Project.Bins[Index];
    public double X { get; private set; }
    public double Y { get; private set; }
    /// <summary>False until the bin is dragged for the first time.</summary>
    public bool IsMoving { get; private set; }
    public IReadOnlyDictionary<Bin, (double X, double Y)>? Plan { get; private set; }
    /// <summary>True if the plan is for an earlier position of the pointer.</summary>
    public bool IsBehind { get; private set; }
    public bool CanDrop => Plan is not null;
    /// <summary>Where the bin would land, or null if it cannot be dropped.</summary>
    public (double X, double Y)? Landing => Plan?[Bin];
    /// <summary>What the bin would be in line with.</summary>
    public IReadOnlyList<SnapGuide> Guides { get; private set; } = Array.Empty<SnapGuide>();

    /// <summary>The other bins that would give way.</summary>
    public IEnumerable<KeyValuePair<Bin, (double X, double Y)>> Displaced =>
        Plan?.Where(p => p.Key != Bin && DropPlanner.HasMoved(p.Key, p.Value)) ?? Enumerable.Empty<KeyValuePair<Bin, (double X, double Y)>>();

    public void MoveTo(double x, double y, double reach)
    {
        (X, Y, IsMoving, snapReach, IsBehind) = (x - grabX, y - grabY, true, reach, true);
        // Crowded or shaped layouts can take long to plan. The pointer then gets at least half of the time.
        if (Plan is null || planning.TotalMilliseconds < 8 || sincePlanned.Elapsed > planning) CatchUp();
    }

    /// <returns>True if there was something to plan.</returns>
    public bool CatchUp()
    {
        if (!IsBehind) return false;
        IsBehind = false;
        var watch = Stopwatch.StartNew();
        Plan = DropPlanner.Find(document.Project, Bin, X, Y, snapReach: snapReach);
        Guides = snapReach > 0 && Landing is { } spot
            ? EdgeSnapper.Guides(document.Project, new(spot.X, spot.Y, Bin.Width, Bin.Depth), Enum.GetValues<BinEdge>(), document.Project.Bins.Where(b => b != Bin).SelectMany(AreasInPlan).ToList())
            : Array.Empty<SnapGuide>();
        planning = watch.Elapsed;
        sincePlanned.Restart();
        return true;
    }

    IEnumerable<Rect2> AreasInPlan(Bin bin)
    {
        var (x, y) = Plan!.TryGetValue(bin, out var spot) ? spot : (bin.X, bin.Y);
        return bin.Cells.Select(c => new Rect2(c.X + x - bin.X, c.Y + y - bin.Y, c.Width, c.Depth));
    }

    public string? Complete()
    {
        if (!IsMoving) return null;
        CatchUp();
        if (Plan is null) return "That position is blocked. Move the preview until it turns green.";
        var before = document.Snapshot();
        var moved = Plan.Where(p => DropPlanner.HasMoved(p.Key, p.Value)).ToList();
        if (moved.Count == 0) return null;
        var bin = Bin;
        foreach (var (other, spot) in moved) other.MoveTo(spot.X, spot.Y);
        if (!LayoutRules.IsValid(document.Project))
        {
            document.Project = ProjectJson.Restore(before);
            return "The drop was cancelled because the final layout violates fit clearance or gap constraints.";
        }
        document.History.Record(before);
        int others = moved.Count(p => p.Key != bin);
        return others == 0 ? $"{bin.Name} moved." : $"{bin.Name} moved. {others} other bin(s) made room.";
    }

    // Nothing changes before the drop.
    public void Cancel() { }
}
