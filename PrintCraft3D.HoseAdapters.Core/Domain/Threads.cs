using PrintCraft3D.Geometry;

namespace PrintCraft3D.HoseAdapters.Domain;

/// <summary>The threads of pipes, garden hoses and bottles.</summary>
public static class Threads
{
    // Flanks of 27.5° and 30° to the plane across the axis
    const double Whitworth = .5206, Sixty = .5774;
    static (double, ScrewThread) Pipe(double diameter, double pitch) => (diameter, new(pitch, .6403 * pitch) { Flank = Whitworth });

    /// <summary>The diameter over the crests of the outside thread, and the thread.</summary>
    public static (double Diameter, ScrewThread Thread) Of(End end) => end.Thread switch
    {
        ThreadSize.Pipe14 => Pipe(13.157, 1.337), ThreadSize.Pipe38 => Pipe(16.662, 1.337), ThreadSize.Pipe12 => Pipe(20.955, 1.814), ThreadSize.Pipe34 => Pipe(26.441, 1.814), ThreadSize.Pipe1 => Pipe(33.249, 2.309),
        ThreadSize.Garden => (26.9, new(2.209, 1.35) { Flank = Sixty }),
        ThreadSize.Bottle => (27.4, new(2.7, 1.2) { Flank = Sixty }),
        // Own threads have slopes of 45°, if the pitch has room for them.
        _ => (end.Size, new(end.Pitch, end.ThreadDepth, end.Starts) { Flank = Math.Min(1, end.Pitch * .45 / end.ThreadDepth) })
    };
}
