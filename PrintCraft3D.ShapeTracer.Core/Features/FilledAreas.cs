using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Geometry;
using PrintCraft3D.ShapeTracer.Imaging;

namespace PrintCraft3D.ShapeTracer.Features;

/// <summary>Areas where the material stays. Each belongs to the cutout that it lies over, and goes along when that is moved, but can be moved by itself.</summary>
public static class FilledAreas
{
    const double Least = 1;

    /// <summary>What a filled area and a cutout have in common, in square millimeters.</summary>
    static double Shared(TracedPart filled, TracedPart cutout)
    {
        if (filled.Filled.Count == 0 || cutout.Placed is not { } placed) return 0;
        var area = new TracedPocket { Points = TracedInset.ToPoints(filled.Filled[0]), Holes = filled.Filled.Skip(1).Select(TracedInset.ToPoints).ToArray(), Clearance = 0 };
        return TraceModelBuilder.Opening(area).Shared(TraceModelBuilder.Opening(placed with { Kept = Array.Empty<IReadOnlyList<IReadOnlyList<double>>>() }));
    }

    public static bool IsOver(TracedPart filled, IEnumerable<TracedPart> cutouts) => cutouts.Any(c => Shared(filled, c) > Least);

    /// <summary>Lets every filled area belong to the cutout below it. It stays with the one it had as long as it is over that.</summary>
    public static TraceProject Joined(TraceProject project, CameraPose? camera)
    {
        if (!project.Items.Any(i => i.IsFilled)) return project;
        var parts = TraceModelBuilder.Whole(project, camera);
        var items = project.Items.ToArray();
        foreach (var part in parts.Where(p => p.Filled.Count > 0))
        {
            var below = parts.Select(p => (p.Index, Area: Shared(part, p))).Where(p => p.Area > Least).OrderByDescending(p => p.Area).Select(p => p.Index).ToList();
            if (below.Any(i => items[i].IsJoinedWith(items[part.Index]))) continue;
            int group = 0;
            if (below.Count > 0)
            {
                group = items[below[0]].Group > 0 ? items[below[0]].Group : items.Max(i => i.Group) + 1;
                items[below[0]] = items[below[0]] with { Group = group };
            }
            items[part.Index] = items[part.Index] with { Group = group };
        }
        return project with { Items = items };
    }
}
