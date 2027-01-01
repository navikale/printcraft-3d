namespace PrintCraft3D.Geometry;

/// <summary>Turns text into outlines, with whichever fonts the platform offers.</summary>
public interface ITextOutlines
{
    /// <summary>Outlines at any size, with Y pointing up. Inner outlines, as in an "o", are holes.</summary>
    IReadOnlyList<Outline> Outline(string text);

    /// <param name="isHeavy">Prefers narrow letters with thick strokes, for large names.</param>
    IReadOnlyList<Outline> Outline(string text, bool isHeavy) => Outline(text);
}
