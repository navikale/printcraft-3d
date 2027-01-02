namespace PrintCraft3D.HoseAdapters.Domain;

/// <summary>Tells which settings do not go with the rest of a design, and why. Everything returns null if there is no conflict.</summary>
public static class Conflicts
{
    public static string? Shape(End end, EndShape shape) => shape == EndShape.Round ? null : end.IsThread ? "A thread is round." : end.Kind == EndKind.Barb ? "Hoses for barbs are round." : null;
}
