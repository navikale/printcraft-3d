namespace PrintCraft3D.Geometry;

/// <summary>A screw thread, as the height of its ridge above the core. The same ridge is cut into the part that goes over it, wider by some play.</summary>
/// <param name="Depth">From the core to the crest.</param>
public sealed record ScrewThread(double Pitch, double Depth, int Starts = 1)
{
    /// <summary>How far a flank goes along the axis for every millimeter outwards. 1 is a slope of 45°, which needs no support, whichever way up a part is printed. Pipes and bottles have steeper ones.</summary>
    public double Flank { get; init; } = 1;
    /// <summary>A turn to the left closes it.</summary>
    public bool IsLeft { get; init; }

    /// <summary>Height that a full turn gains.</summary>
    public double Lead => Pitch * Starts;

    /// <summary>Height of the ridge at an angle and a height.</summary>
    public double Ridge(double angle, double z)
    {
        double along = z - (IsLeft ? -Lead : Lead) * angle / (2 * Math.PI), from = Math.Abs(along - Pitch * Math.Round(along / Pitch)), crest = (Pitch - 2 * Depth * Flank) / 4;
        return Math.Clamp(Depth + (crest - from) / Flank, 0, Depth);
    }
}
