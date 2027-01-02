using System.Windows;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ToolViews;

/// <summary>The settings for the look of a lid, which are the same in all tools.</summary>
static class LidFields
{
    /// <summary>Holes of a lid. Those of the bin have its pattern and size.</summary>
    enum Holes { None, Shaker, Bin }

    /// <summary>The sections for the top, the edge and the seal of a lid, in the order they have in all tools.</summary>
    /// <param name="edgeTip">What the overhang means. Null for lids whose edge cannot stand out.</param>
    /// <param name="sealTip">Null for lids without a seal.</param>
    /// <param name="hasOwnGrip">True if the grip needs no overhang to be cut into.</param>
    public static UIElement Cards(SettingsForm form, Func<LidFinish> read, Action<LidFinish> write, string? edgeTip = null, string? sealTip = null, bool hasOwnGrip = false, Func<bool>? isVented = null, Action<LidFinish, bool>? writeVented = null, Func<bool>? hasEdge = null, Func<string?>? sealConflict = null)
    {
        var edge = Ui.Stack();
        if (edgeTip is not null) edge.Children.Add(form.Section("Edge of the lid", Edge(form, read, write, edgeTip, hasOwnGrip)));
        if (sealTip is not null) edge.Children.Add(form.Section("Seal", form.Check("Room for a soft seal", () => read().HasSeal, on => write(read() with { HasSeal = on }), sealTip, () => sealConflict?.Invoke())));
        return Ui.Stack(form.Section("Top of the lid", Top(form, read, write, isVented, writeVented)), form.When(hasEdge ?? (() => true), edge));
    }

    public static readonly (HingeSide, string)[] Sides = { (HingeSide.Back, "At the back"), (HingeSide.Front, "At the front"), (HingeSide.Left, "At the left"), (HingeSide.Right, "At the right") };

    /// <summary>The side at which a lid turns, with a caption about its axle.</summary>
    /// <param name="conflict">Tells what is in the way at a side.</param>
    public static UIElement Hinge(SettingsForm form, Func<HingeSide> read, Action<HingeSide> write, Func<HingeSide, string?> conflict) => Ui.Stack(
        form.Choice("Hinge", read, write, conflict, Sides.Prepend((HingeSide.None, "None, the lid comes off")).ToArray()),
        form.When(() => read() != HingeSide.None, form.Caption(HingeCaption)));
    public const string HingeCaption = "Knuckles are printed with both parts, without supports. The pins they turn on are parts of the model too. Pieces of 1.75 mm filament, 18 mm long, fit as well.";

    const HingeSide Flips = (HingeSide)(-1);
    /// <summary>The same for lids that can also flip between the walls.</summary>
    public static UIElement Hinge(SettingsForm form, Func<HingeSide> read, Action<HingeSide> write, Func<HingeSide, string?> conflict, Func<FlipDesign> readFlip, Action<FlipDesign> writeFlip, Func<string?> flipConflict) => Ui.Stack(
        form.Choice("Hinge", () => readFlip().IsUsed ? Flips : read(), v => { if (v == Flips) writeFlip(readFlip() with { IsUsed = true }); else write(v); }, v => v == Flips ? flipConflict() : conflict(v), Sides.Prepend((HingeSide.None, "None, the lid comes off")).Append((Flips, "Flip lid, on two pins between the walls")).ToArray()),
        form.When(() => !readFlip().IsUsed && read() != HingeSide.None, form.Caption(HingeCaption)),
        form.When(() => readFlip().IsUsed, Flip(form, readFlip, writeFlip)));

    /// <summary>The settings of a lid that flips.</summary>
    public static UIElement Flip(SettingsForm form, Func<FlipDesign> read, Action<FlipDesign> write) => Ui.Stack(
        form.Row(form.Count("Pins from the back (%)", () => (int)Math.Round(read().Axis), v => write(read() with { Axis = v }), "Place of the pins on the way to the front, 25 to 75. Above 52, the back is heavier and the lid falls shut by itself."), form.Length("Pin diameter", () => read().Pin, v => write(read() with { Pin = v }), .5)),
        form.Caption("A push on the front opens it. The pins are parts of the model, and go through the side walls into the lid. The text is cut into the half that is pushed."));

    static readonly (LidLatchKind, string)[] LatchNames = { (LidLatchKind.None, "None, held by its weight"), (LidLatchKind.Snap, "Snap on, with hidden ridges"), (LidLatchKind.SpringArm, "Latch, spring arm"), (LidLatchKind.Lever, "Latch, lever on an axle"), (LidLatchKind.Magnets, "Magnets in pockets") };
    /// <summary>What a latch is called in all tools.</summary>
    public static string NameOf(LidLatchKind kind) => LatchNames.First(n => n.Item1 == kind).Item2;

    /// <summary>What keeps a hinged lid closed at the other side.</summary>
    /// <param name="conflict">Tells what is in the way of a kind.</param>
    /// <param name="lever">What the lever is, where it is not the usual one.</param>
    /// <param name="countConflict">Tells what is in the way of a number of latches.</param>
    /// <param name="extra">What only one tool has to close a lid.</param>
    public static UIElement Latch(SettingsForm form, Func<LidLatchDesign> read, Action<LidLatchDesign> write, Func<LidLatchKind, string?> conflict, string lever = "A separate lever swings over the edge of the lid. Its axle is a printed pin, or a piece of 1.75 mm filament.", Func<int, string?>? countConflict = null, string name = "Latch opposite the hinge", ExtraMounting? extra = null)
    {
        // What only one tool has is at the end of the common list.
        const LidLatchKind own = (LidLatchKind)(-1);
        bool IsExtra() => extra?.IsUsed() == true;
        bool Is(LidLatchKind kind) => !IsExtra() && read().Kind == kind;
        return Ui.Stack(
            form.Choice(name, () => IsExtra() ? own : read().Kind, v => { if (v == own) extra!.Use(); else write(read() with { Kind = v }); }, v => v == own ? extra!.Conflict() : conflict(v), extra is null ? LatchNames : LatchNames.Append((own, extra.Name)).ToArray()),
            form.When(() => !IsExtra() && !Is(LidLatchKind.None),
                form.Choice("Number of latches", () => read().Count, v => write(read() with { Count = v }), countConflict ?? (_ => null), (1, "One, in the middle"), (2, "Two, if there is room")),
                form.When(() => !Is(LidLatchKind.Magnets), form.Length("Latch width", () => read().Width, v => write(read() with { Width = v }))),
                form.When(() => Is(LidLatchKind.Magnets), form.Row(form.Length("Magnet diameter", () => read().MagnetDiameter, v => write(read() with { MagnetDiameter = v }), .5), form.Length("Magnet thickness", () => read().MagnetThickness, v => write(read() with { MagnetThickness = v }), .5)),
                    form.Caption("Glue one magnet into the lid and one below it, so that they attract each other.")),
                form.When(() => Is(LidLatchKind.SpringArm), form.Caption("The arm is printed with the lid. Pull its lower end outwards to open it. PETG lasts longer than PLA.")),
                form.When(() => Is(LidLatchKind.Lever), form.Caption(lever)),
                form.When(() => Is(LidLatchKind.Snap), form.Caption("Ridges on the lid click below ridges in the wall. Nothing stands out."))));
    }

    /// <summary>What is cut into the top or goes through it.</summary>
    /// <param name="isVented">Reads if the lid has the same holes as its bin, for tools whose bins have holes.</param>
    public static UIElement Top(SettingsForm form, Func<LidFinish> read, Action<LidFinish> write, Func<bool>? isVented = null, Action<LidFinish, bool>? writeVented = null)
    {
        bool HasHoles() => read().HasHoles || isVented?.Invoke() == true;
        string? HoleConflict() => LidConflicts.Holes(read());
        FrameworkElement holes = isVented is null || writeVented is null ? form.Check("Holes, as in a shaker", () => read().HasHoles, on => write(read() with { HasHoles = on }), null, HoleConflict)
            : form.Choice("Holes in the lid", () => read().HasHoles ? Holes.Shaker : isVented() ? Holes.Bin : Holes.None, v => writeVented(read() with { HasHoles = v == Holes.Shaker }, v == Holes.Bin), v => v == Holes.None || HasHoles() ? null : HoleConflict(), (Holes.None, "None"), (Holes.Shaker, "Round, as in a shaker"), (Holes.Bin, "Pattern and size set under Wall pattern"));
        return Ui.Stack(
            form.Choice("Top pattern", () => read().Top, v => write(read() with { Top = v }), v => v == LidTop.Plain ? null : LidConflicts.Pattern(read(), isVented?.Invoke() == true), (LidTop.Plain, "Plain"), (LidTop.Stripes, "Diagonal stripes"), (LidTop.Rings, "Rings"), (LidTop.Rays, "Rays"), (LidTop.Diamonds, "Diamonds"), (LidTop.Tripods, "Interlocking Y shapes"), (LidTop.Leather, "Leather grain")),
            form.Text("Text cut into the top", () => read().Text, v => write(read() with { Text = v })), holes,
            form.When(() => read().HasHoles, form.Length("Lid hole size", () => read().HoleSize, v => write(read() with { HoleSize = v }), .5)),
            form.Blocked(() => LidConflicts.Opening(read()), () => read().OpeningLength > 0, form.Row(form.Length("Opening length", () => read().OpeningLength, v => write(read() with { OpeningLength = v }), tip: "A rounded opening in the middle, such as for tissues or cables. 0 for none."), form.Length("Opening width", () => read().OpeningWidth, v => write(read() with { OpeningWidth = v })))));
    }

    /// <summary>What grips are called in all tools.</summary>
    public static readonly (LidGrip, string)[] Grips = { (LidGrip.Smooth, "Smooth"), (LidGrip.Panels, "Hollows and knurled panels"), (LidGrip.Scallops, "Hollows"), (LidGrip.Ribs, "Ribs"), (LidGrip.Diamonds, "Diamond knurl") };

    /// <summary>What stands out at the side, and the grip in it.</summary>
    public static UIElement Edge(SettingsForm form, Func<LidFinish> read, Action<LidFinish> write, string tip, bool hasOwnGrip = false) => Ui.Stack(
        // A grip needs something to be cut into.
        form.Choice("Grip at the side", () => read().Grip, v => write(read() with { Grip = v, Overhang = hasOwnGrip || v == LidGrip.Smooth || read().Overhang > 0 ? read().Overhang : 2 }), Grips),
        form.Length("Overhang", () => read().Overhang, v => write(read() with { Overhang = v }), .5, tip),
        form.When(() => read().Grip != LidGrip.Smooth && (hasOwnGrip || read().Overhang > 0),
            form.Row(form.Length("Grip depth", () => read().GripDepth, v => write(read() with { GripDepth = v }), .1, hasOwnGrip ? null : "At most as deep as the overhang"), form.Count("Repeats", () => read().GripCount, v => write(read() with { GripCount = v }), "All around the lid"))));
}
