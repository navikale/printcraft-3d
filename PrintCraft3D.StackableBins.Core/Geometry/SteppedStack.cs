namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>The size of each bin in a stack. They only differ in a stepped stack, where bins get deeper from the top down.</summary>
public static class SteppedStack
{
    public const double DeepestBin = 600;

    /// <summary>The frames of all bins, from the bottom up.</summary>
    public static IReadOnlyList<StackFrame> Frames(StackProject project)
    {
        var frames = new StackFrame[project.Bins.Count];
        double depth = project.Frame.Depth;
        for (int i = frames.Length - 1; i >= 0; i--)
        {
            if (project is { IsStepped: true, Drawers.IsUsed: false } && i < frames.Length - 1) depth = Math.Min(DeepestBin, depth + StepOf(project, project.Bins[i]));
            frames[i] = project.Frame with { Depth = depth };
        }
        return frames;
    }

    public static StackFrame FrameOf(StackProject project, int bin) => Frames(project)[bin];

    /// <summary>The project after a change of its sizes, with the fixed partitions of all bins spread over their new inside.</summary>
    public static StackProject Resized(StackProject before, StackProject changed)
    {
        changed = ProjectLimits.Apply(changed);
        if (before.Bins.Count != changed.Bins.Count) return changed;
        var (old, now) = (Frames(before), Frames(changed));
        static double Inside(StackFrame f, Run run) => (run == Run.FrontToBack ? f.Width : f.Depth) - 2 * f.Wall;
        return changed with
        {
            Bins = changed.Bins.Select((bin, i) => bin with
            {
                // Where they were before, since a smaller bin may have pushed them together already.
                Partitions = before.Bins[i].Partitions.Select(q => Inside(old[i], q.Run) == Inside(now[i], q.Run) ? q : q with { Position = Math.Round(q.Position * Inside(now[i], q.Run) / Inside(old[i], q.Run), 3) }).ToArray()
            }).ToArray()
        };
    }

    static double StepOf(StackProject project, BinDesign bin)
    {
        if (project.Step > 0) return project.Step;
        if (!bin.Front.IsUsed) return Math.Ceiling(project.Frame.Depth * .35);
        double reach = Math.Max(bin.Front.Reach, project.Frame.CornerRadius + 4);
        return Math.Ceiling(bin.Lid.IsHinged ? reach + HingedLid.BehindReach + HingedLid.KnuckleRadius + 1 : reach);
    }
}
