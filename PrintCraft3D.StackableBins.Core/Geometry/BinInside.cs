using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>What can be moved inside of bins, drawers and trays.</summary>
public static class BinInside
{
    /// <summary>Fixed dividers in a space with its lower left corner at some place.</summary>
    /// <param name="space">The room between the walls, in which the partitions keep their share.</param>
    /// <param name="top">Of a partition, or null if it is left out.</param>
    internal static IEnumerable<InsideItem> Partitions(BinDesign bin, StackFrame f, Rect2 space, double low, Func<Partition, int, double?> top)
    {
        foreach (var run in new[] { Run.FrontToBack, Run.LeftToRight })
        {
            bool isAcross = run == Run.LeftToRight;
            var (from, length, inside) = isAcross ? (space.Y, space.Height, f.Depth - 2 * f.Wall) : (space.X, space.Width, f.Width - 2 * f.Wall);
            var own = bin.Partitions.Select((p, i) => (Partition: p, Index: i)).Where(q => q.Partition.Run == run).ToList();
            var rooms = InsideItem.Rooms(own.ConvertAll(q => (from + q.Partition.Position / inside * length, q.Partition.Thickness)), from, from + length);
            foreach (var ((p, i), room) in own.Zip(rooms))
            {
                if (top(p, i) is not { } high) continue;
                double at = p.Position / inside, middle = from + at * length - p.Thickness / 2;
                yield return InsideItem.Divider(new(0, InsidePart.Divider, 0, isAcross, i), isAcross ? new(space.X, middle, space.Width, p.Thickness) : new(middle, space.Y, p.Thickness, space.Height), low, high, at, length, room.Before, room.After, (ProjectLimits.Range(p, f).Least / inside, ProjectLimits.Range(p, f).Most / inside));
            }
        }
    }

    internal static IEnumerable<InsideItem> Partitions(BinLayout layout, StackFrame f) =>
        Partitions(layout.Bin, f, new(f.Wall, f.Wall, f.Width - 2 * f.Wall, f.Depth - 2 * f.Wall), f.Floor, (_, i) => layout.Partitions.FirstOrDefault(p => p.Index == i)?.Top);

    /// <summary>Dividers in slots, which can be put into every slot that is free.</summary>
    internal static IEnumerable<InsideItem> Dividers(BinLayout layout, StackFrame f, Run run, IReadOnlyList<PlacedSlot> slots, int[] taken)
    {
        bool isAcross = run == Run.LeftToRight;
        var design = layout.Bin.Slots;
        double top = design.DividerHeight > 0 ? Math.Min(f.Floor + design.DividerHeight, layout.UsableTop) : layout.UsableTop, half = design.DividerThickness / 2;
        for (int k = 0; k < taken.Length; k++)
        {
            int own = taken[k];
            double middle = (isAcross ? f.Depth : f.Width) / 2 + slots[own].Offset;
            var places = Enumerable.Range(0, slots.Count).Where(i => i == own || !taken.Contains(i)).Select(i => (slots[i].Offset - slots[own].Offset, (i + .5) / slots.Count)).ToList();
            yield return InsideItem.Slotted(new(0, InsidePart.Divider, 1, isAcross, k), isAcross ? new(f.Wall, middle - half, f.Width - 2 * f.Wall, 2 * half) : new(middle - half, f.Wall, 2 * half, f.Depth - 2 * f.Wall), f.Floor, top, places);
        }
    }

    /// <summary>The bin with something inside moved to another place.</summary>
    /// <param name="frame">Of the bin itself, which differs in stepped stacks.</param>
    public static BinDesign With(this BinDesign bin, InsideStep step, StackFrame frame)
    {
        if (step.Block is { } block) return bin with { Insert = block };
        var id = step.Id;
        if (id.Group == 0)
        {
            double inside = (id.IsAcross ? frame.Depth : frame.Width) - 2 * frame.Wall;
            return bin with { Partitions = bin.Partitions.Select((p, i) => i == id.Index ? p with { Position = step.At * inside } : p).ToArray() };
        }
        // Without places so far, all others stay in the slots that they are in.
        var run = id.IsAcross ? Run.LeftToRight : Run.FrontToBack;
        var before = bin.Slots.At(run) is { } known && known.Values.Count == bin.Slots.Dividers ? known.Values : Enumerable.Range(0, bin.Slots.Dividers).Select(k => (k + .5) / bin.Slots.Dividers).ToArray();
        var places = new Shares(before.Select((share, k) => k == id.Index ? step.At : share));
        return bin with { Slots = id.IsAcross ? bin.Slots with { LeftRightAt = places } : bin.Slots with { FrontBackAt = places } };
    }
}
