using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Geometry;
using PrintCraft3D.ShapeTracer.Imaging;

namespace PrintCraft3D.ShapeTracer.Features;

/// <summary>What happens where a cutout overlaps another one.</summary>
public enum OverlapChoice { Merge, CutBackThis, CutBackOther }

/// <summary>Things that are merged into one cutout, and those that make room for others.</summary>
public static class Together
{
    /// <summary>The places in the list of all things that are one cutout with a thing.</summary>
    public static IReadOnlyList<int> Unit(TraceProject project, int index) =>
        Enumerable.Range(0, project.Items.Count).Where(i => i == index || project.Items[i].IsJoinedWith(project.Items[index])).ToList();

    /// <summary>What goes along when a thing is moved. A filled area moves by itself within its cutout.</summary>
    public static IReadOnlyList<int> Moving(TraceProject project, int index) => project.Items[index].IsFilled ? new[] { index } : Unit(project, index);

    /// <summary>The names of the cutouts that are one with a thing.</summary>
    public static string Names(TraceProject project, int index) => string.Join(" + ", Unit(project, index).Where(i => i == index || project.Items[i] is { Joins: null, IsFilled: false }).Select(i => project.Items[i].Name));

    /// <summary>Splits things into cutouts.</summary>
    public static IReadOnlyList<IReadOnlyList<int>> Units(TraceProject project, IEnumerable<int> things) =>
        things.GroupBy(i => project.Items[i].Group > 0 ? project.Items[i].Group : -1 - i).Select(g => (IReadOnlyList<int>)g.ToList()).ToList();

    /// <summary>Changes a thing, and takes those that are merged with it along when it is moved or turned.</summary>
    public static TraceProject Changed(TraceProject project, int index, TracedItem changed)
    {
        var old = project.Items[index];
        double turn = changed.Turn - old.Turn, a = turn * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
        bool isMoved = (old.X, old.Y, old.Turn) != (changed.X, changed.Y, changed.Turn);
        return project with
        {
            Items = project.Items.Select((item, i) =>
            {
                if (i == index) return changed;
                if (!isMoved || old.IsFilled || !item.IsJoinedWith(old)) return item;
                double x = item.X - old.X, y = item.Y - old.Y;
                return item with { X = Math.Round(changed.X + x * cos - y * sin, 3), Y = Math.Round(changed.Y + x * sin + y * cos, 3), Turn = item.Turn + turn };
            }).ToArray()
        };
    }

    /// <summary>Carries out what was decided about two cutouts.</summary>
    /// <param name="one">Any thing of the first cutout.</param>
    public static TraceProject Settled(TraceProject project, int one, int other, OverlapChoice choice)
    {
        var (first, second) = (Unit(project, one), Unit(project, other));
        int[] Ids(IEnumerable<int> unit) => unit.Select(i => project.Items[i].Id).ToArray();
        var (firstIds, secondIds) = (Ids(first), Ids(second));
        int group = project.Items[one].Group > 0 ? project.Items[one].Group : project.Items[other].Group > 0 ? project.Items[other].Group : project.Items.Max(i => i.Group) + 1;
        return project with
        {
            Items = project.Items.Select((item, i) =>
            {
                if (!first.Contains(i) && !second.Contains(i)) return item;
                var opposite = first.Contains(i) ? secondIds : firstIds;
                var others = item.YieldsTo.Except(opposite);
                if (choice == OverlapChoice.Merge) return item with { Group = group, YieldsTo = others.ToArray() };
                return item with { YieldsTo = (first.Contains(i) == (choice == OverlapChoice.CutBackThis) ? others.Concat(opposite) : others).ToArray() };
            }).ToArray()
        };
    }

    /// <summary>Forgets what was decided about a thing.</summary>
    public static TraceProject Separated(TraceProject project, int index)
    {
        int id = project.Items[index].Id;
        return project with { Items = project.Items.Select((item, i) => i == index ? item with { Group = 0, YieldsTo = Array.Empty<int>(), IsTrimmed = false } : item with { YieldsTo = item.YieldsTo.Where(k => k != id).ToArray() }).ToArray() };
    }

    /// <summary>A thing that the cutout of another thing overlaps, while nothing was decided about them.</summary>
    /// <param name="isKnown">Pairs, by their numbers, that are not looked at.</param>
    public static int? Overlapped(TraceProject project, CameraPose? camera, int index, Func<int, int, bool>? isKnown = null)
    {
        var parts = TraceModelBuilder.Whole(project, camera);
        var unit = Unit(project, index);
        foreach (int i in unit)
            for (int k = 0; k < parts.Count; k++)
                if (!unit.Contains(k) && parts[i].Placed is { } own && parts[k].Placed is { } other && !parts[i].Item.IsSettledWith(parts[k].Item) && isKnown?.Invoke(parts[i].Item.Id, parts[k].Item.Id) != true && TraceModelBuilder.Overlap(own, other)) return k;
        return null;
    }

    /// <summary>Whether a decision leaves enough of a cutout to be of use.</summary>
    public static bool LeavesSomething(TraceProject project, CameraPose? camera, int index)
    {
        double Area(IReadOnlyList<TracedPart> parts) => Unit(project, index).Sum(i => parts[i].Placed is { } placed ? TraceModelBuilder.Opening(placed).Area : 0);
        double left = Area(TraceModelBuilder.Parts(project, camera));
        return left > 30 && left > .05 * Area(TraceModelBuilder.Whole(project, camera));
    }
}
