using System.Windows.Controls;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ToolViews;

/// <summary>A mounting that only one tool has, at the end of the common list.</summary>
/// <param name="Use">Puts it in the place of what was there.</param>
sealed record ExtraMounting(string Name, Func<bool> IsUsed, Action Use, Func<string?> Conflict);

/// <summary>The settings for hooks and what else holds something at its back, which are the same in all tools.</summary>
static class HookFields
{
    /// <param name="conflict">Tells what is in the way of a mounting of these measures.</param>
    public static Expander Section(SettingsForm form, Func<HookDesign> read, Action<HookDesign> write, Func<HookDesign, string?> conflict, params System.Windows.UIElement[] more) => Section(form, read, write, conflict, Array.Empty<ExtraMounting>(), more);

    public static Expander Section(SettingsForm form, Func<HookDesign> read, Action<HookDesign> write, Func<HookDesign, string?> conflict, IReadOnlyList<ExtraMounting> extras, params System.Windows.UIElement[] more)
    {
        ExtraMounting? Used() => extras.FirstOrDefault(e => e.IsUsed());
        // Extra entries have numbers below those of the common ones.
        static HookKind KeyOf(int index) => (HookKind)(-1 - index);
        bool Is(params HookKind[] kinds) => Used() is null && kinds.Contains(read().Kind);
        var kinds = new List<(HookKind, string)>
        {
            (HookKind.None, "None"), (HookKind.Loose, "Loose hooks, slide into holders"), (HookKind.Fixed, "Fixed hooks, need supports"), (HookKind.Keyholes, "Keyholes for screws in a wall"), (HookKind.Magnets, "Magnets in the back"),
            (HookKind.PlateAbove, "Screwed to a wall, vertical: plate above"), (HookKind.PlateSides, "Screwed to a wall, horizontal: plates at both sides"),
            (HookKind.Pegboard, "Pegboard, pegs that slide into holders"), (HookKind.Cleat, "French cleat, hooks that slide into holders")
        };
        kinds.AddRange(extras.Select((e, i) => (KeyOf(i), e.Name)));
        return form.Section("Mounting",
            form.Choice("Type", () => Used() is { } used ? KeyOf(extras.ToList().IndexOf(used)) : read().Kind, v =>
            {
                if (v < 0) extras[-1 - (int)v].Use();
                else write(Sized(read(), v));
            }, v => v == HookKind.None ? null : v < 0 ? extras[-1 - (int)v].Conflict() : conflict(Sized(read(), v)), kinds.ToArray()),
            form.When(() => Is(HookKind.Pegboard),
                form.Choice("Board", () => read().Board, v => write(On(read(), v)), v => conflict(On(read(), v)),
                    (PegBoard.Quarter, "Round holes of 6.35 mm (1/4 in), every 25.4 mm"), (PegBoard.Small, "Round holes of 4.8 mm (3/16 in), every 25.4 mm"), (PegBoard.Skadis, "IKEA SKÅDIS, slots of 5 × 15 mm"), (PegBoard.Square, "Steel tool wall, square holes of 10 mm every 38 mm"), (PegBoard.Custom, "Other holes")),
                form.When(() => read().Board == PegBoard.Custom,
                    form.Check("Round holes", () => read().IsHoleRound, on => write(read() with { IsHoleRound = on })),
                    form.When(() => read().IsHoleRound, form.Length("Hole diameter", () => read().HoleWidth, v => write(read() with { HoleWidth = v }), .1)),
                    form.When(() => !read().IsHoleRound, form.Row(form.Length("Hole width", () => read().HoleWidth, v => write(read() with { HoleWidth = v }), .1), form.Length("Hole height", () => read().HoleHeight, v => write(read() with { HoleHeight = v }), .1))),
                    form.Row(form.Length("Distance across", () => read().PitchAcross, v => write(read() with { PitchAcross = v }), .1, "Between the middles of the holes"), form.Length("Distance up", () => read().PitchUp, v => write(read() with { PitchUp = v }), .1, "Between the middles of the holes above each other"))),
                form.Choice("Pegs", () => read().Pegs, v => write(read() with { Pegs = v }), v => conflict(read() with { Pegs = v }),
                    (PegStyle.Swing, "Curled, swing in from below"), (PegStyle.Drop, "Hooks, push in and drop"), (PegStyle.Snap, "Straight, click in"), (PegStyle.Bolts, "Bolts with nuts, for heavy things")),
                form.Count("Rows of holes", () => read().Rows, v => write(read() with { Rows = v }), "1 to 4, as far as the back is high enough. More rows carry more."),
                form.When(() => read().Pegs != PegStyle.Bolts, form.Count("Lean (°)", () => (int)Math.Round(read().Tilt), v => write(read() with { Tilt = v }), "Leans it forward by 0 to 45 degrees, so that you see into a bin"))),
            form.When(() => Is(HookKind.Pegboard, HookKind.Cleat),
                form.Row(form.Count("Number of hooks", () => read().Count, v => write(read() with { Count = v }), "Up to 4, as far as they have room"), form.Length("Hook width", () => read().Width, v => write(read() with { Width = v }))),
                form.Row(form.Length("Board thickness", () => read().Gap, v => write(read() with { Gap = v }), .1, "Of the pegboard, or of the strip of the cleat"), form.Length("Hook thickness", () => read().Thickness, v => write(read() with { Thickness = v }), .5)), Spacing("Hook spacing")),
            form.When(() => Is(HookKind.Loose, HookKind.Fixed),
                form.Row(form.Count("Number of hooks", () => read().Count, v => write(read() with { Count = v }), "Up to 4, as far as they have room"), form.Length("Hook width", () => read().Width, v => write(read() with { Width = v }))),
                form.Row(form.Length("Edge thickness", () => read().Gap, v => write(read() with { Gap = v }), .5, "The free space in the hook. Measure the edge it goes over and add a little."), form.Length("Hook length", () => read().Drop, v => write(read() with { Drop = v }), tip: "How far it reaches down behind the edge")),
                form.Row(form.Length("Hook thickness", () => read().Thickness, v => write(read() with { Thickness = v }), .5), Spacing("Hook spacing"))),
            form.When(() => Is(HookKind.Keyholes),
                form.Row(form.Count("Keyholes", () => read().Count, v => write(read() with { Count = v }), "Up to 4, as far as they have room"), Screw()), Spacing("Keyhole spacing")),
            form.When(() => Is(HookKind.Magnets),
                form.Row(form.Count("Magnets", () => read().Count, v => write(read() with { Count = v }), "Up to 4, as far as they have room"), Spacing("Magnet spacing")),
                form.Row(form.Length("Diameter", () => read().MagnetDiameter, v => write(read() with { MagnetDiameter = v }), .5), form.Length("Thickness", () => read().MagnetThickness, v => write(read() with { MagnetThickness = v }), .5))),
            form.When(() => Is(HookKind.PlateAbove, HookKind.PlateSides),
                form.Row(form.Count("Screws", () => read().Count, v => write(read() with { Count = v }), "Up to 4. Plates at both sides share them, with the same number at each."), Screw()),
                form.Length("Plate thickness", () => read().Thickness, v => write(read() with { Thickness = v }), .2)),
            form.Caption("Hooks hang it over the edge of a panel, a shelf or a larger box. Loose hooks are printed lying, which is strong and needs no supports. Keyholes, magnets and plates hold it on a wall, and print without supports. A lid with its hinge at the back still opens: the mounting goes below the hinge, and a high lid turns at its upper edge. Pegs go into a pegboard, and are printed lying as well. Measure how thick the board is. A French cleat hangs on a strip with an edge of 45°, which the tool Brackets and Holders has. Vertical puts the plate above the back, horizontal puts one at its left and right. Screwdrivers reach the screws from the front."),
            Ui.Stack(more));

        // Each board has its usual thickness, and pegs that suit it.
        static HookDesign On(HookDesign design, PegBoard board)
        {
            var on = design with { Board = board, Gap = board is PegBoard.Custom || board == design.Board ? design.Gap : PegHoles.UsualThickness(board) };
            return on.Obstacle is null && board != PegBoard.Skadis ? on : on with { Pegs = PegHanger.BestFor(board) };
        }
        // The boards of pegs and cleats are thinner than the edges that hooks go over.
        static HookDesign Sized(HookDesign design, HookKind kind) => design with { Kind = kind, Gap = kind == design.Kind || design.Gap != new HookDesign().Gap ? design.Gap : kind switch { HookKind.Pegboard => PegHoles.UsualThickness(design.Board), HookKind.Cleat => 12, _ => design.Gap } };
        System.Windows.FrameworkElement Spacing(string name) => form.Length(name, () => read().Spread, v => write(read() with { Spread = v }), tip: "Distance between the middles of the outer ones. 0 for as far apart as they can be.");
        System.Windows.FrameworkElement Screw() => form.Length("Screw diameter", () => read().Screw, v => write(read() with { Screw = v }), .5, "4 mm for common countersunk wood screws");
    }
}
