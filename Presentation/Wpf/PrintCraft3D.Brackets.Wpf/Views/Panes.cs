using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.Brackets.Editing;
using PrintCraft3D.Brackets.Features;
using PrintCraft3D.Brackets.Features.Presets;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Brackets.Views;

/// <summary>The brackets of the project, and what the selected one holds.</summary>
sealed class HolderPane
{
    readonly BracketSession session;

    public HolderPane(BracketSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            form.Card("Brackets", List(session, form),
                Ui.ToolRow(Ui.RowTool(Icons.Add, "Add a copy of this bracket", () => session.Execute(new AddBracket())), Ui.RowTool(Icons.Left, "Move to the left", () => session.Execute(new MoveBracket(-1))), Ui.RowTool(Icons.Right, "Move to the right", () => session.Execute(new MoveBracket(1))), Ui.RowTool(Icons.Delete, "Delete bracket", () => session.Execute(new DeleteBracket()), isDangerous: true))),
            form.Top(SetButton("Use a ready-made bracket…", "Replace the selected bracket", false).Spaced(0, 0, 0, PropertyRow.Gap), SetButton("Add a ready-made bracket…", "Add one beside the selected bracket", true).Spaced(0, 0, 0, PropertyRow.Gap)),
            form.Section("Holder",
                form.Text("Name", () => It.Name, v => Set(It with { Name = v })),
                form.Choice("Type", () => It.Kind, v => Set(It with { Kind = v }),
                    (HolderKind.Angle, "Angle, for boards, motors and openings"), (HolderKind.Flat, "Flat plate over a joint"), (HolderKind.Corner, "Corner for three sides"), (HolderKind.Offset, "Offset, at a distance from the wall"),
                    (HolderKind.Channel, "Channel for a board or a panel"), (HolderKind.Hook, "Hook"), (HolderKind.Cradle, "Cradle for a box or a power supply"), (HolderKind.Ring, "Rings for tools and tubes"),
                    (HolderKind.Clip, "Clips for pipes and cables, snap in"), (HolderKind.Clamp, "Clamp in two halves, with screws"), (HolderKind.Saddle, "Saddle, a strap over a pipe"), (HolderKind.Socket, "Socket for the end of a rod"),
                    (HolderKind.TieBase, "Base for cable ties"), (HolderKind.Board, "Posts for a circuit board"), (HolderKind.MagnetBar, "Magnets that hold tools"), (HolderKind.ShelfPin, "Shelf pin for a row of holes"), (HolderKind.CleatStrip, "French cleat, strip for the wall")),
                form.Count("Copies", () => It.Copies, v => Set(It with { Copies = v }), "How many of it are printed"),

                // ---- Angles and plates
                When(b => b.Kind == HolderKind.Angle,
                    form.Row(Length("Second leg", b => b.Reach, (b, v) => b with { Reach = v }), form.Count("Angle (°)", () => (int)Math.Round(It.Angle), v => Set(It with { Angle = v }), "Between the legs, 45 to 135")),
                    form.Choice("The second leg is", () => It.IsLegOnTop, v => Set(It with { IsLegOnTop = v }), (false, "At the lower end"), (true, "At the upper end, below a shelf")),
                    form.Choice("Ribs", () => It.Rib, v => Set(It with { Rib = v }), v => Conflicts.Rib(It, v), (RibKind.None, "None"), (RibKind.OneSide, "At one side"), (RibKind.BothSides, "At both sides"), (RibKind.Middle, "In the middle")),
                    form.Choice("The second leg is for", () => It.Leg, v => Set(It with { Leg = v }), (LegUse.Screws, "Screws into a board"), (LegUse.Motor, "A stepper motor"), (LegUse.Bearing, "A ball bearing"), (LegUse.RoundOpening, "A round opening, for a switch or a cable"), (LegUse.Opening, "A rectangular opening, for a jack or a socket"), (LegUse.Magnet, "A magnet, as a catch for a door")),
                    When(b => b.Leg == LegUse.Motor, form.Choice("Motor", () => It.Motor, v => Set(It with { Motor = v }), (MotorSize.Nema14, "NEMA 14, 35 mm"), (MotorSize.Nema17, "NEMA 17, 42 mm"), (MotorSize.Nema23, "NEMA 23, 57 mm"))),
                    When(b => b.Leg == LegUse.Bearing, form.Choice("Bearing", () => It.Bearing, v => Set(It with { Bearing = v }), Enum.GetValues<BearingSize>().Select(b => (b, BearingName(b))).ToArray()), Play()),
                    When(b => b.Leg == LegUse.RoundOpening, Length("Opening diameter", b => b.Diameter, (b, v) => b with { Diameter = v }, .5)),
                    When(b => b.Leg == LegUse.Opening, form.Row(Length("Opening width", b => b.OpeningWidth, (b, v) => b with { OpeningWidth = v }, .1, "14.9 × 16.4 mm for a keystone jack"), Length("Opening length", b => b.OpeningLength, (b, v) => b with { OpeningLength = v }, .1))),
                    When(b => b.Leg == LegUse.Magnet, Magnet())),
                When(b => b.Kind == HolderKind.Flat,
                    form.Choice("Shape", () => It.Shape, v => Set(It with { Shape = v }), (FlatShape.Straight, "Straight"), (FlatShape.Corner, "Corner"), (FlatShape.Tee, "T"), (FlatShape.Cross, "Cross")),
                    form.Row(Width("Arm width"), Length("Arm length", b => b.Reach, (b, v) => b with { Reach = v }, tip: "From the middle"))),
                When(b => b.Kind == HolderKind.Corner, Length("Length of the sides", b => b.Reach, (b, v) => b with { Reach = v })),
                When(b => b.Kind == HolderKind.Offset, form.Row(Length("Distance", b => b.Offset, (b, v) => b with { Offset = v }, tip: "From the wall to the back of the front plate, less the thickness"), Length("Front plate", b => b.Reach, (b, v) => b with { Reach = v }, tip: "Its height")),
                    form.Choice("The front plate begins", () => It.IsLegOnTop, v => Set(It with { IsLegOnTop = v }), (false, "At the lower end, and goes down"), (true, "At the upper end, and goes up"))),
                When(b => b.Kind == HolderKind.Angle && b.Leg == LegUse.Screws || b.Kind == HolderKind.Offset, form.Count("Screws in the second part", () => It.LegScrews, v => Set(It with { LegScrews = v }), "0 to 8, as far as they have room. Their size is under Mounting.")),

                // ---- Along a pipe or a board
                When(b => b.IsProfile, form.Choice("Direction", () => It.IsUpright, v => Set(It with { IsUpright = v }), (true, "Upright, runs up and down"), (false, "Level, runs from left to right"))),
                When(b => b.Kind == HolderKind.Channel,
                    form.Row(Length("Board thickness", b => b.Gap, (b, v) => b with { Gap = v }, .5), Length("Depth", b => b.Reach, (b, v) => b with { Reach = v })),
                    form.Count("Screws at each side", () => It.LegScrews, v => Set(It with { LegScrews = v }), "They go through the sides into the board. 0 for none.")),
                When(b => b.Kind == HolderKind.Hook,
                    form.Choice("Shape", () => It.IsRound, v => Set(It with { IsRound = v }), (true, "Round"), (false, "Flat, for boards and wide things")),
                    form.Row(Length("Depth inside", b => b.Reach, (b, v) => b with { Reach = v }), Length("Lip height", b => b.Lip, (b, v) => b with { Lip = v }, tip: "How far the front goes up from the bottom of the hook"))),
                When(b => b.Kind == HolderKind.Cradle,
                    form.Row(Length("Box width", b => b.Gap, (b, v) => b with { Gap = v }), Length("Box depth", b => b.Reach, (b, v) => b with { Reach = v })),
                    form.Row(Length("Height of the sides", b => b.Length, (b, v) => b with { Length = v }), Length("Lips", b => b.Lip, (b, v) => b with { Lip = v }, tip: "How far the front reaches in from both sides. 0 for none, and half the width for a closed front."))),
                When(b => b.Kind is HolderKind.Ring or HolderKind.Clip or HolderKind.Clamp or HolderKind.Saddle or HolderKind.Socket or HolderKind.ShelfPin,
                    form.Row(Length("Diameter", b => b.Diameter, (b, v) => b with { Diameter = v }, .5, "Of the pipe, cable, rod, tool or hole"), Play())),
                When(b => b.Kind is HolderKind.Ring or HolderKind.Clip or HolderKind.TieBase or HolderKind.MagnetBar, form.Count("In a row", () => It.Count, v => Set(It with { Count = v }), "Up to 12")),
                When(b => b.Kind == HolderKind.Clip, Length("Mouth", b => b.Mouth, (b, v) => b with { Mouth = v }, .5, "Width of the opening at the front. 0 for 80 % of the diameter. A narrower one holds tighter.")),
                When(b => b.Kind == HolderKind.Saddle || b.IsProfile && b.IsUpright, Length("Length along it", b => b.Length, (b, v) => b with { Length = v })),
                When(b => b.Kind == HolderKind.Saddle, form.Check("Only one ear", () => It.IsOneSided, on => Set(It with { IsOneSided = on }))),
                When(b => b.Kind == HolderKind.Socket, Length("Depth", b => b.Reach, (b, v) => b with { Reach = v }), form.Check("Open at the top", () => It.IsOpen, on => Set(It with { IsOpen = on }), "The rod is laid in from above. Otherwise it is put in from the side.")),
                When(b => b.Kind == HolderKind.Cradle || b.IsUpright && b.Kind is HolderKind.Channel or HolderKind.Ring, form.Check("Floor", () => It.HasFloor, on => Set(It with { HasFloor = on }), "What it holds stands on it"),
                    When(b => b.HasFloor && b.Kind != HolderKind.Channel, form.Check("Opening in the floor", () => It.IsOpen, on => Set(It with { IsOpen = on }), "For a cable, or for dust and water"))),
                When(b => b.Kind == HolderKind.Clamp, Bolt()),

                // ---- Electronics and others
                When(b => b.Kind == HolderKind.TieBase, Length("Width of the ties", b => b.TieWidth, (b, v) => b with { TieWidth = v }, .5)),
                When(b => b.Kind == HolderKind.Board,
                    form.Row(Length("Holes apart, across", b => b.BoardWidth, (b, v) => b with { BoardWidth = v }, .5, "58 × 49 mm for a Raspberry Pi"), Length("Holes apart, up", b => b.BoardHeight, (b, v) => b with { BoardHeight = v }, .5)),
                    Length("Height of the posts", b => b.Standoff, (b, v) => b with { Standoff = v }, .5), Bolt()),
                When(b => b.Kind == HolderKind.MagnetBar, Magnet()),
                When(b => b.Kind == HolderKind.ShelfPin, form.Row(Length("Length in the hole", b => b.Length, (b, v) => b with { Length = v }), Length("Length below the shelf", b => b.Reach, (b, v) => b with { Reach = v }))),
                When(b => b.Kind == HolderKind.CleatStrip, Length("Cleat thickness", b => b.Gap, (b, v) => b with { Gap = v }, .5, "The same as in the mounting of what hangs on it")),
                form.Caption("Upright and level decide how the part is printed, and so which mountings go with it. Clips and leaves bend, so print them of PETG if you can.")),
            form.Section("Size",
                When(b => b.HasPlate || b.Kind == HolderKind.CleatStrip, form.Row(Width("Width"), Length("Height", b => b.Height, (b, v) => b with { Height = v }))),
                When(b => b.Kind == HolderKind.ShelfPin, Width("Width")),
                form.Row(Length("Thickness", b => b.Thickness, (b, v) => b with { Thickness = v }, .2, "Of the plates"), Length("Walls", b => b.Wall, (b, v) => b with { Wall = v }, .2, "Of hooks, clips, clamps, rings, channels and cradles")),
                form.Caption("The plate at the back grows if the holder or the mounting needs more room. A note above the preview says so.")),
            form.Section("Printer",
                form.Row(form.Length("Bed width", () => Printer.Width, v => Set(Printer with { Width = v })), form.Length("Depth", () => Printer.Depth, v => Set(Printer with { Depth = v }))),
                form.Length("Print height", () => Printer.Height, v => Set(Printer with { Height = v })),
                form.Caption("Parts that do not fit are reported above the preview.")));

        UIElement When(Func<Bracket, bool> condition, params UIElement[] content) => form.When(() => condition(It), content);
        FrameworkElement Length(string name, Func<Bracket, double> read, Func<Bracket, double, Bracket> write, double step = 1, string? tip = null) => form.Length(name, () => read(It), v => Set(write(It, v)), step, tip);
        FrameworkElement Width(string name) => Length(name, b => b.Width, (b, v) => b with { Width = v });
        FrameworkElement Play() => Length("Clearance", b => b.Play, (b, v) => b with { Play = v }, .05, "Gap around what it holds. Clips and clamps have none, so that they hold tight.");
        UIElement Bolt() => Ui.Stack(Length("Screw size (M)", b => b.Bolt, (b, v) => b with { Bolt = v }, .5, "3 for M3"), form.Check("Threaded inserts", () => It.HasInserts, on => Set(It with { HasInserts = on }), "Holes for brass inserts that are pressed in hot. Otherwise screws cut their thread into the plastic."));
        UIElement Magnet() => JointFields.Magnets(form, () => (It.MagnetDiameter, It.MagnetThickness), (d, t) => Set(It with { MagnetDiameter = d, MagnetThickness = t }));
    }

    static string BearingName(BearingSize size)
    {
        var (name, shaft, outside, width) = Geometry.Parts.Of(size);
        return $"{name}, {shaft:0} × {outside:0} × {width:0} mm";
    }

    static FrameworkElement List(BracketSession session, SettingsForm form) => form.Picker("Selected bracket", () => session.Project.Brackets.Select(b => b.Name).ToList(), () => session.Document.Selected, session.Select);
    /// <summary>Begins a panel that belongs to the selected bracket.</summary>
    public static Expander Picker(BracketSession session, SettingsForm form) => form.Card("Selected bracket", List(session, form));

    Button SetButton(string text, string tip, bool isAdded) => PresetMenu.Button(text, tip, BracketSets.All.Select(set => new PresetChoice(set.Name, set.Description, () => Picture(set), () => session.Execute(new UseSet(set, isAdded)), set.Group)));

    IReadOnlyList<PaintedMesh> Picture(BracketSet set) => PreviewArea.Paint(PreviewScene.Create(session.Models.Build(ProjectLimits.Apply(new() { Brackets = new[] { set.Create() } }), CancellationToken.None), PreviewMode.Use, null), -1).ToList();

    public StackPanel View { get; }
    Bracket It => session.Document.SelectedBracket;
    void Set(Bracket bracket) => session.Execute(new ChangeBracket(bracket));
    Printer Printer => session.Project.Printer;
    void Set(Printer printer) => session.Execute(new ChangePrinter(printer));
}

/// <summary>What holds the selected bracket.</summary>
sealed class MountingPane
{
    readonly BracketSession session;

    public MountingPane(BracketSession session, SettingsForm form)
    {
        this.session = session;
        ExtraMounting Extra(string name, Fixing fixing) => new(name, () => It.Fixing == fixing, () => Set(It with { Fixing = fixing }), () => Conflicts.Mounting(It, fixing));
        View = Sections.Pane(
            HolderPane.Picker(session, form),
            HookFields.Section(form, () => It.Hooks, v => Set(It with { Fixing = Fixing.Wall, Hooks = v }), v => Conflicts.Mounting(It, v),
                new[]
                {
                    Extra("Screws through the plate", Fixing.Screws), Extra("DIN rail of 35 mm, clip", Fixing.DinRail), Extra("Aluminum profile with slots, screws", Fixing.SlotRail),
                    Extra("Edge of a table, clamp with a bolt", Fixing.EdgeClamp), Extra("Pole, cable ties or hose clamps", Fixing.Ties)
                },
                form.When(() => Is(Fixing.Wall) && It.Hooks.Kind == HookKind.None, form.Status("The back is flat, for glue or strong adhesive tape.")),
                form.When(() => Is(Fixing.SlotRail),
                    form.Choice("Slot", () => It.Profile, v => Set(It with { Profile = v }), (SlotSize.Slot6, "6 mm, profiles 20 × 20"), (SlotSize.Slot8, "8 mm, profiles 30 × 30 and 40 × 40"), (SlotSize.Slot10, "10 mm, profiles 45 × 45")),
                    form.Choice("The profile runs", () => It.IsProfileLevel, v => Set(It with { IsProfileLevel = v }), (false, "Up and down"), (true, "From left to right"))),
                form.When(() => Is(Fixing.EdgeClamp),
                    form.Row(form.Length("Thickness of the edge", () => It.Edge, v => Set(It with { Edge = v }), tip: "Of the table top or the shelf. The bolt adjusts it by some millimeters."), form.Length("Depth of the jaws", () => It.ClampDepth, v => Set(It with { ClampDepth = v }))),
                    form.Length("Bolt (M)", () => It.ClampBolt, v => Set(It with { ClampBolt = v }), tip: "6 for M6")),
                form.When(() => Is(Fixing.Ties), form.Row(form.Count("Ties", () => It.Screws, v => Set(It with { Screws = v })), form.Length("Width of the ties", () => It.TieWidth, v => Set(It with { TieWidth = v }), .5)))),
            form.When(() => !It.HasPlate || Is(Fixing.Screws, Fixing.SlotRail) || It.Kind is HolderKind.Channel or HolderKind.Offset || It.Kind == HolderKind.Angle && It.Leg == LegUse.Screws, form.Section("Screws",
                form.Row(form.Length("Screw diameter", () => It.Screw, v => Set(It with { Screw = v }), .5, "4 mm for common wood screws, 5 mm for M5"), form.Count("Screws", () => It.Screws, v => Set(It with { Screws = v }), "In the plate, or in each arm or side")),
                form.Choice("Heads", () => It.Head, v => Set(It with { Head = v }), (ScrewHead.Countersunk, "Countersunk, flush with the plate"), (ScrewHead.Flat, "Flat below, or with washers")),
                form.When(() => It.HasPlate && Is(Fixing.Screws), form.Choice("Place", () => It.ScrewsAt, v => Set(It with { ScrewsAt = v }), v => Conflicts.Screws(It, v),
                    (ScrewPlace.Auto, "Where they fit best"), (ScrewPlace.AboveAndBelow, "Above and below the holder"), (ScrewPlace.Above, "At one end"), (ScrewPlace.Sides, "At both sides"))),
                form.Length("Slots to adjust", () => It.SlotLength, v => Set(It with { SlotLength = v }), tip: "How far the screws can be moved. 0 for round holes."),
                form.Caption("The same screws go into the second leg of an angle, and into flat plates, corners and saddles."))));
    }

    public StackPanel View { get; }
    Bracket It => session.Document.SelectedBracket;
    bool Is(params Fixing[] fixings) => It.HasPlate && fixings.Contains(It.Fixing);
    void Set(Bracket bracket) => session.Execute(new ChangeBracket(bracket));
}
