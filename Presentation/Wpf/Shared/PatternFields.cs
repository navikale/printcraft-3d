using System.Windows;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ToolViews;

/// <summary>The settings for the pattern of a wall, with the same names in all tools.</summary>
static class PatternFields
{
    public static readonly (PatternKind, string)[] Reliefs =
    {
        (PatternKind.None, "None"), (PatternKind.Diamonds, "Diamond knurl"), (PatternKind.Ribs, "Upright ribs"), (PatternKind.Reeds, "Round reeds"), (PatternKind.Planks, "Planks, or broad flutes"), (PatternKind.Spiral, "Spiral ribs"), (PatternKind.Rings, "Rings"),
        (PatternKind.Waves, "Waves"), (PatternKind.Honeycomb, "Honeycomb"), (PatternKind.Bumps, "Bumps"), (PatternKind.Bricks, "Bricks"), (PatternKind.Weave, "Basket weave"), (PatternKind.Chevrons, "Chevrons"), (PatternKind.Scales, "Scales"), (PatternKind.Tripods, "Interlocking Y shapes"), (PatternKind.Leather, "Leather grain"), (PatternKind.Slashes, "Slanted bars")
    };

    /// <summary>What goes through a wall, at the end of the list in tools whose walls can have holes.</summary>
    public static readonly (PatternKind, string)[] Holes = { (PatternKind.CircleHoles, "Holes, round"), (PatternKind.HexHoles, "Holes, hexagonal") };

    public static UIElement Faces(SettingsForm form, Func<WallPattern> read, Action<WallPattern> write) =>
        form.Choice("Pattern on", () => read().Faces, v => write(read() with { Faces = v }), (PatternFaces.Around, "All around, with the corners"), (PatternFaces.Flat, "Flat sides, with smooth corners"), (PatternFaces.FrontAndBack, "Front and back only"));

    /// <summary>The section for walls whose pattern stands out.</summary>
    /// <param name="conflict">Tells what is in the way of a kind.</param>
    public static UIElement Raised(SettingsForm form, Func<WallPattern> read, Action<WallPattern> write, string caption, Func<PatternKind, string?>? conflict = null, bool hasHoles = false) => form.Section("Wall pattern",
        // Large shapes start large.
        form.Choice("Pattern", () => read().Kind, v => write(read() with { Kind = v, Size = Patterns.SizeFor(v, read()) }), conflict ?? (_ => null), hasHoles ? Reliefs.Concat(Holes).ToArray() : Reliefs),
        form.When(() => read().Kind != PatternKind.None,
            form.When(() => !Patterns.IsHoles(read().Kind), form.Row(form.Length("Pattern size", () => read().Size, v => write(read() with { Size = v }), .5), form.Length("Pattern depth", () => read().Depth, v => write(read() with { Depth = v }), .1))),
            form.When(() => Patterns.IsHoles(read().Kind), form.Row(form.Length("Hole size", () => read().Size, v => write(read() with { Size = v }), .5), form.Length("Gap between holes", () => read().Gap, v => write(read() with { Gap = v }), .5))),
            form.Row(form.Length("Plain below", () => read().Bottom, v => write(read() with { Bottom = v })), form.Length("Plain above", () => read().Top, v => write(read() with { Top = v }))),
            Faces(form, read, write), form.Caption(caption)));
}
