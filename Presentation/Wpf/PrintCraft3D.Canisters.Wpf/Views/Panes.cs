using PrintCraft3D.Geometry;
using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.Canisters.Editing;
using PrintCraft3D.Canisters.Features;
using PrintCraft3D.Canisters.Features.Presets;
using PrintCraft3D.Canisters.Geometry;

namespace PrintCraft3D.Canisters.Views;

/// <summary>What all canisters share, and the ready-made sets.</summary>
sealed class BodyPane
{
    enum Use { Stack, Separate, Open }

    readonly CanisterSession session;

    public BodyPane(CanisterSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            form.Top( SetButton().Spaced(0, 0, 0, PropertyRow.Gap)),
            form.Section("Arrangement",
                form.Choice("Use", () => Frame.IsOpen ? Use.Open : Frame.IsStack ? Use.Stack : Use.Separate, v => Set(Frame with { IsOpen = v == Use.Open, IsStack = v == Use.Open ? Frame.IsStack : v == Use.Stack }), (Use.Stack, "Stack on each other"), (Use.Separate, "Separate jars, each with a lid"), (Use.Open, "Open containers and trays")),
                form.When(() => Frame.IsOpen, form.Caption("They have no neck, and a lid lies on the rim or turns on a hinge. Set the slope of the rim and feet under Canisters, and dividers and inner bins under Insert."))),
            form.Section("Size and shape",
                form.When(() => !IsLong, form.Length("Width", () => Frame.Size, v => Set(Frame with { Size = v }), tip: "Diameter, or the width across flat sides")),
                form.When(() => IsLong, form.Row(form.Length("Width", () => Frame.Length, v => Set(Frame with { Length = v }), tip: "From left to right"), form.Length("Depth", () => Frame.Size, v => Set(Frame with { Size = v }), tip: "From front to back"))),
                form.Caption("The height is set for each canister."),
                form.Choice("Outline", () => Frame.Shape, SetShape, (BodyShape.Round, "Round"), (BodyShape.Rectangle, "Rectangle"), (BodyShape.Polygon, "Square, hexagon, …"), (BodyShape.Fluted, "Fluted"), (BodyShape.Oval, "Oval")),
                form.When(() => Frame.Shape == BodyShape.Rectangle, form.Length("Corner radius", () => Frame.CornerRadius, v => Set(Frame with { CornerRadius = v }), tip: "Half the depth makes the ends fully round")),
                form.When(() => Frame.Shape == BodyShape.Polygon, form.Row(form.Count("Sides", () => Frame.Sides, v => Set(Frame with { Sides = v }), "3 to 12"), form.Length("Corner radius", () => Frame.CornerRadius, v => Set(Frame with { CornerRadius = v })))),
                form.When(() => Frame.Shape == BodyShape.Fluted, form.Row(form.Count("Flutes", () => Frame.Flutes, v => Set(Frame with { Flutes = v })), form.Length("Flute depth", () => Frame.FluteDepth, v => Set(Frame with { FluteDepth = v }), .2))),
                form.Blocked(() => Conflicts.EdgeRadius(session.Project), () => Frame.EdgeRadius > 0, form.Length("Rounded bottom edge", () => Frame.EdgeRadius, v => Set(Frame with { EdgeRadius = v }), tip: "Height of a soft edge around the bottom, and around the top of deep lids. 0 for a small bevel.")),
                form.Row(form.Length("Wall", () => Frame.Wall, v => Set(Frame with { Wall = v }), .1), form.Length("Floor", () => Frame.Floor, v => Set(Frame with { Floor = v }), .1)),
                form.When(() => !Frame.IsOpen, form.Check("Inside as narrow as the neck", () => Frame.IsStraightInside, on => Set(Frame with { IsStraightInside = on }), "Easier to empty and to clean, but holds less")),
                form.When(() => Frame.Stacks, form.Check("Separate floor disc", () => Frame.HasSeparateFloor, on => Set(Frame with { HasSeparateFloor = on }), "For canisters that stand in others. Without it, their floor needs supports while printing."))),
            form.When(() => !Frame.IsOpen, form.Section("Neck",
                form.When(() => Body.CanShapeNeck(Frame.Shape),
                    form.Choice("Neck, opening and inside of the lid", () => Frame.HasShapedNeck, v => Set(Frame with { HasShapedNeck = v, Joint = v && Joint.Turns(Frame.Joint) ? JointKind.Snap : Frame.Joint }), (false, "Round"), (true, "Same outline as the body")),
                    form.When(() => !Frame.HasShapedNeck, form.Caption("The outline of the body needs a joint that does not turn, so a thread or twist-lock becomes a snap joint."))),
                form.Check("As wide as the body allows", () => Frame.NeckWidth == 0, on => Set(Frame with { NeckWidth = on ? 0 : 2 * Joint.WidestNeck(Frame) })),
                form.When(() => Frame.NeckWidth > 0, form.Length("Neck width", () => Frame.NeckWidth, v => Set(Frame with { NeckWidth = Math.Max(1, v) }), tip: "Outside, where the neck is narrowest")),
                form.Length("Neck height", () => Frame.NeckHeight, v => Set(Frame with { NeckHeight = v })))),
            form.When(() => !Frame.IsOpen, form.Section(JointNames.Stacked,
                form.Choice("Lids and canisters", () => Frame.Joint, v => Set(Frame with { Joint = v }), v => Conflicts.JointOf(Frame, v), (JointKind.Thread, "Screw on, with a thread"), (JointKind.TwistLock, "Twist-lock"), (JointKind.Snap, "Snap on"), (JointKind.Slip, "Slide on, loose")),
                form.When(() => Frame.Joint == JointKind.Thread,
                    form.Row(form.Length("Pitch", () => Frame.Pitch, v => Set(Frame with { Pitch = v }), .2, "Distance between neighboring ridges"), form.Count("Thread starts", () => Frame.Starts, v => Set(Frame with { Starts = v }), "More starts close with less turning"))),
                form.When(() => Frame.Joint == JointKind.TwistLock,
                    form.Row(form.Count("Lugs", () => Frame.Lugs, v => Set(Frame with { Lugs = v }), "2 to 6"), form.Count("Turn (°)", () => Frame.Turn, v => Set(Frame with { Turn = v }), "How far to turn until it clicks"))),
                form.Row(form.Length("Joint depth", () => Frame.Depth, v => Set(Frame with { Depth = v }), .1, "How far threads or lugs stand out"), form.Length("Clearance", () => Frame.Clearance, v => Set(Frame with { Clearance = v }), .05, "Gap on every side. Use more if printed parts stick.")))),
            form.Section("Base ring",
                form.Check("Ring around the bottom", () => Frame.HasBaseRing, on => Set(Frame with { HasBaseRing = on }), "A separate part, for a second color or a soft foot", () => Conflicts.BaseRing(session.Project)),
                form.When(() => Frame.HasBaseRing, form.Length("Ring height", () => Frame.BaseRingHeight, v => Set(Frame with { BaseRingHeight = v })),
                    form.When(() => Frame.IsOpen, form.Caption("For containers without feet, with walls that do not lean. The floor gets as thick as the ring needs.")))),
            JointFields.SideBySide(form, () => (Frame.SideJoint, Frame.SideLink), (sides, link) => Set(Frame with { SideJoint = sides, SideLink = link }), "Walls must be straight and upright. Lift a whole stack out before you unscrew it.", _ => Conflicts.SideJoint(session.Project), () => Conflicts.FlatWall(session.Project)),
            form.Section("Printer",
                form.Row(form.Length("Bed width", () => Printer.Width, v => session.Execute(new ChangePrinter(Printer with { Width = v }))), form.Length("Depth", () => Printer.Depth, v => session.Execute(new ChangePrinter(Printer with { Depth = v })))),
                form.Length("Print height", () => Printer.Height, v => session.Execute(new ChangePrinter(Printer with { Height = v })))));
    }

    public StackPanel View { get; }
    CanisterFrame Frame => session.Project.Frame;
    Printer Printer => session.Project.Printer;
    bool IsLong => Frame.Shape is BodyShape.Oval or BodyShape.Rectangle;
    void Set(CanisterFrame frame) => session.Execute(new ChangeFrame(frame));

    Button SetButton() => PresetMenu.Button("Start from a ready-made set…", "Replaces body, canisters and lid", CanisterSets.All.Select(set => new PresetChoice(set.Name, set.Description, () => Picture(set), () => session.Execute(new UseSet(set)), set.Group)));

    /// <summary>Pulled apart if an insert would be hidden.</summary>
    IReadOnlyList<PaintedMesh> Picture(CanisterSet set)
    {
        var model = session.Models.Build(ProjectLimits.Apply(set.Create()), CancellationToken.None);
        return PreviewArea.Paint(PreviewScene.Create(model, model.Parts.Any(p => p.Kind == PartKind.Insert) && model.Parts.Any(p => p.Kind == PartKind.Lid) ? PreviewMode.Exploded : PreviewMode.Stack, null), -1).ToList();
    }

    /// <summary>Rectangles start with a rectangular opening, since a round one would waste most of a long box.</summary>
    void SetShape(BodyShape shape) => Set(shape == BodyShape.Rectangle ? Frame with { Shape = shape, HasShapedNeck = true, Joint = Joint.Turns(Frame.Joint) ? JointKind.Snap : Frame.Joint } : Frame with { Shape = shape });
}

/// <summary>The list of canisters, and the design of the selected one.</summary>
sealed class CanisterPane
{
    static readonly (PatternKind, string)[] Patterns =
    {
        (PatternKind.None, "None"), (PatternKind.Diamonds, "Diamond knurl"), (PatternKind.Ribs, "Upright ribs"), (PatternKind.Reeds, "Round reeds"), (PatternKind.Planks, "Planks, or broad flutes"), (PatternKind.Spiral, "Spiral ribs"), (PatternKind.Rings, "Rings"),
        (PatternKind.Waves, "Waves"), (PatternKind.Honeycomb, "Honeycomb"), (PatternKind.Bumps, "Bumps"), (PatternKind.Bricks, "Bricks"), (PatternKind.Weave, "Basket weave"), (PatternKind.Chevrons, "Chevrons"), (PatternKind.Scales, "Scales"), (PatternKind.Tripods, "Interlocking Y shapes"), (PatternKind.Leather, "Leather grain"), (PatternKind.Slashes, "Slanted bars"),
        (PatternKind.CircleHoles, "Holes, round"), (PatternKind.HexHoles, "Holes, hexagonal")
    };

    readonly CanisterSession session;

    public CanisterPane(CanisterSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            form.Card("Canisters, from the top down",
                List(session, form),
                Ui.ToolRow(Ui.RowTool(Icons.Add, "Add a copy", () => session.Execute(new AddCanister())), Ui.RowTool(Icons.Up, "Move up", () => session.Execute(new MoveCanister(1))), Ui.RowTool(Icons.Down, "Move down", () => session.Execute(new MoveCanister(-1))), Ui.RowTool(Icons.Delete, "Delete canister", () => session.Execute(new DeleteCanister()), isDangerous: true))),
            form.Section("Size",
                form.Text("Name", () => Canister.Name, v => Set(Canister with { Name = v })),
                form.Length("Height", () => Canister.Height, v => Set(Canister with { Height = v }), tip: "Without the neck"),
                form.Caption("Width and depth are the same for all, and set under Body.")),
            form.Section("Shape",
                form.Choice("Form", () => Canister.Form, v => Set(Canister with { Form = v }), v => Conflicts.Form(session.Project.Frame, Canister, v), (BodyForm.Straight, "Straight"), (BodyForm.Barrel, "Barrel, wider in the middle"), (BodyForm.Waisted, "Waisted, narrower in the middle")),
                form.When(() => Canister.Form != BodyForm.Straight, form.Length("Change in the middle", () => Canister.FormAmount, v => Set(Canister with { FormAmount = v }))),
                form.When(() => session.Project.Frame is { Shape: not BodyShape.Round } and ({ HasShapedNeck: false } or { IsOpen: true }), form.Blocked(() => Conflicts.Twist(session.Project.Frame, Canister), () => Canister.Twist != 0, form.Count("Twist of the body (°)", () => Canister.Twist, v => Set(Canister with { Twist = v }), "Turns the shape from the bottom to the top")))),
            form.When(() => IsOpen, form.Section("Rim and walls",
                form.Blocked(() => Conflicts.Slope(Canister), () => Canister.FrontHeight > 0, form.Length("Front height", () => Canister.FrontHeight > 0 ? Canister.FrontHeight : Canister.Height, v => Set(Canister with { FrontHeight = v }), tip: "Lower than the height for a rim that slopes down to the front")),
                form.Blocked(() => Conflicts.Lean(session.Project.Frame, Canister), () => Canister.Lean > 0, form.Length("Lean forward", () => Canister.Lean, v => Set(Canister with { Lean = v }), tip: "How far the walls curve to the front at the top. 0 for upright walls.")),
                form.When(() => Canister.FrontHeight > 0 && Canister.Lean == 0, form.Length("Level at both ends", () => Canister.RimLevel, v => Set(Canister with { RimLevel = v }), tip: "How far the rim stays level at the front and the back before it slopes")))),
            HookFields.Section(form, () => Mounting, v => Set(Mounted(v)), v => Conflicts.Hooks(session.Project with { Canisters = session.Project.Canisters.Select((c, i) => i == session.Document.Selected ? Mounted(v) : c).ToArray() }, session.Document.Selected),
                new[] { new ExtraMounting("Tab, such as under a mattress", () => Canister.TabLength > 0, () => Set(Canister with { TabLength = 110, ScrewHoles = 0, Hooks = Canister.Hooks with { Kind = HookKind.None } }), () => !IsOpen || session.Project.Frame.Shape != BodyShape.Rectangle ? "Only rectangular open containers can have a tab." : Conflicts.Mounting(session.Project.Frame, Canister, false)) },
                form.When(() => Canister.TabLength > 0,
                    form.Row(form.Length("Tab length", () => Canister.TabLength, v => Set(Canister with { TabLength = v }), tip: "How far it reaches back from the upper edge"), form.Length("Tab thickness", () => Canister.TabThickness, v => Set(Canister with { TabThickness = v }), .2)))),
            form.When(() => IsOpen, form.Section("Feet",
                form.Blocked(() => Conflicts.Feet(session.Project.Frame), () => Feet.Count > 0, form.Row(form.Count("Number of feet", () => Feet.Count, v => Set(Feet with { Count = v is 1 or 2 ? 4 : v }), "0 for none, up to 8. Rectangles have 4, 6 or 8."), form.Length("Foot height", () => Feet.Height, v => Set(Feet with { Height = v })))),
                form.When(() => Feet.Count > 0,
                    form.Row(form.Length("Foot width", () => Feet.Width, v => Set(Feet with { Width = v })), form.Length("From the edge", () => Feet.Inset, v => Set(Feet with { Inset = v }), .5, "Distance between the feet and the edge of the container")),
                    form.Length("Narrower at the bottom", () => Feet.Taper, v => Set(Feet with { Taper = v }), .5, "On every side. 0 for straight feet."),
                    form.Choice("Held by", () => Feet.Mount, v => Set(Feet with { Mount = v }), (FootMount.Peg, "A peg in the floor, without screws"), (FootMount.Screw, "Screws from the inside"), (FootMount.Bought, "Screws, for feet you have")),
                    form.Caption("Feet are separate parts, so they can have another color. The floor gets as thick as they need.")))),
            form.Section("Wall pattern",
                form.Choice("Pattern", () => Pattern.Kind, v => Set(Pattern with { Kind = v, Size = PrintCraft3D.Geometry.Patterns.SizeFor(v, Pattern, small: 4) }), v => Conflicts.Pattern(Canister, v), Patterns),
                form.When(() => IsRelief, form.Row(form.Length("Pattern size", () => Pattern.Size, v => Set(Pattern with { Size = v }), .5), form.Length("Pattern depth", () => Pattern.Depth, v => Set(Pattern with { Depth = v }), .1))),
                form.When(() => HasHoles, form.Row(form.Length("Hole size", () => Pattern.Size, v => Set(Pattern with { Size = v }), .5, "Diameter, or the width across flat sides"), form.Length("Wall between", () => Pattern.Gap, v => Set(Pattern with { Gap = v }), .2, "At least this much is left between holes"))),
                form.When(() => Pattern.Kind != PatternKind.None,
                    form.Row(form.Length("Plain below", () => Pattern.Bottom, v => Set(Pattern with { Bottom = v })), form.Length("Plain above", () => Pattern.Top, v => Set(Pattern with { Top = v })))),
                form.When(() => IsRelief, form.Check("Raised from the wall", () => Pattern.IsRaised, on => Set(Pattern with { IsRaised = on }), "Otherwise it is cut in, and the wall gets thicker on the inside")),
                form.When(() => Pattern.Kind != PatternKind.None, form.Choice("Pattern on", () => Pattern.Faces, v => Set(Pattern with { Faces = v }), (PatternFaces.Around, "All around"), (PatternFaces.FrontAndBack, "Front and back, with smooth sides"))),
                form.Button("Same pattern on all", () => session.Execute(new SharePattern()), () => session.Project.Canisters.Count > 1)),
            form.Section("Label",
                form.Choice("Style", () => Canister.HasLabel ? Canister.LabelStyle : (LabelStyle)(-1), SetLabel, v => Conflicts.Label(session.Project.Frame, Canister, v), ((LabelStyle)(-1), "None"), (LabelStyle.Insert, "Printed insert in a holder"), (LabelStyle.Raised, "Raised text on the wall"), (LabelStyle.Engraved, "Text cut into the wall"), (LabelStyle.Block, "Block letters over the whole front")),
                form.When(() => Canister.HasLabel,
                    form.Text("Text", () => Canister.Label, v => Set(Canister with { Label = v }), "An insert without a text shows the name of the canister"),
                    form.When(() => Canister.LabelStyle == LabelStyle.Insert,
                        form.Row(form.Length("Label width", () => Canister.IsLabelUpright ? Canister.LabelHeight : Canister.LabelWidth, v => Set(Canister.IsLabelUpright ? Canister with { LabelHeight = v } : Canister with { LabelWidth = v })), form.Length("Label height", () => Canister.IsLabelUpright ? Canister.LabelWidth : Canister.LabelHeight, v => Set(Canister.IsLabelUpright ? Canister with { LabelWidth = v } : Canister with { LabelHeight = v })))),
                    form.When(() => Canister.LabelStyle != LabelStyle.Insert,
                        form.Row(form.Length("Label height", () => Canister.LabelHeight, v => Set(Canister with { LabelHeight = v })), form.Length("Letter depth", () => Canister.LabelDepth, v => Set(Canister with { LabelDepth = v }), .1))),
                    form.When(() => Canister.LabelStyle != LabelStyle.Block, form.Check("Straight label", () => Canister.IsLabelStraight, on => Set(Canister with { IsLabelStraight = on }), "Flat, instead of following the shape of the wall. A flat plate is printed lying, a curved one standing.")),
                    form.When(() => Canister.LabelStyle is LabelStyle.Raised or LabelStyle.Block, form.Check("Print the letters separately", () => Canister.HasLooseLetters, on => Set(Canister with { HasLooseLetters = on }), "A part of its own to glue on, so it needs no supports and no change of filament")),
                    form.When(() => Canister.LabelStyle != LabelStyle.Block, form.More("More options",
                        form.Row(form.Length("Move to the right", () => Canister.LabelAcross, v => Set(Canister with { LabelAcross = v })), form.Length("Move up", () => Canister.LabelUp, v => Set(Canister with { LabelUp = v }))),
                        form.Check("Read from the bottom up", () => Canister.IsLabelUpright, on => Set(Canister with { IsLabelUpright = on })))))));
    }

    /// <summary>The list reads like the stack stands: the top one comes first.</summary>
    static FrameworkElement List(CanisterSession session, SettingsForm form)
    {
        int Flip(int index) => session.Project.Canisters.Count - 1 - index;
        return form.Picker("Selected canister", () => session.Project.Canisters.Reverse().Select(c => $"{c.Name}  ·  {CraftPreferences.Shared.Format(c.Height)} {CraftPreferences.Shared.Label()} high").ToList(), () => Flip(session.Document.Selected), i => session.Select(Flip(i)));
    }

    /// <summary>Begins a panel that belongs to the selected canister.</summary>
    public static Expander Picker(CanisterSession session, SettingsForm form) => form.Card("Selected canister", List(session, form));

    void SetLabel(LabelStyle style)
    {
        if (style < 0) Set(Canister with { Label = "", LabelStyle = LabelStyle.Raised });
        // Letters need a text, while an insert shows the name without one.
        else Set(Canister with
        {
            LabelStyle = style, Label = style != LabelStyle.Insert && Canister.Label.Length == 0 ? Canister.Name : Canister.Label,
            LabelDepth = style == LabelStyle.Block ? 8 : style == Canister.LabelStyle ? Canister.LabelDepth : .8, LabelHeight = style == LabelStyle.Insert ? Math.Max(14, Canister.LabelHeight) : Canister.LabelHeight
        });
    }

    public StackPanel View { get; }
    bool IsOpen => session.Project.Frame.IsOpen;
    /// <summary>The plate above the back of open containers has its own values.</summary>
    HookDesign Mounting => IsOpen && Canister.ScrewHoles > 0 ? Canister.Hooks with { Kind = HookKind.PlateAbove, Count = Canister.ScrewHoles, Screw = Canister.ScrewDiameter, Thickness = Canister.TabThickness } : Canister.Hooks;
    CanisterDesign Mounted(HookDesign v) => Canister with { Hooks = v, TabLength = 0, ScrewHoles = 0 };
    FootDesign Feet => Canister.Feet;
    void Set(FootDesign feet) => Set(Canister with { Feet = feet });
    CanisterDesign Canister => session.Document.SelectedCanister;
    WallPattern Pattern => Canister.Pattern;
    bool HasHoles => Pattern.Kind is PatternKind.CircleHoles or PatternKind.HexHoles;
    bool IsRelief => Pattern.Kind != PatternKind.None && !HasHoles;
    void Set(CanisterDesign canister) => session.Execute(new ChangeCanister(canister));
    void Set(WallPattern pattern) => Set(Canister with { Pattern = pattern });
}

/// <summary>The lid of the selected canister, or that of the inner bin of an open container.</summary>
sealed class LidPane
{
    readonly CanisterSession session;

    public LidPane(CanisterSession session, SettingsForm form)
    {
        this.session = session;
        bool IsOpen() => session.Project.Frame.IsOpen;
        View = Sections.Pane(
            CanisterPane.Picker(session, form),
            form.When(() => IsCovered, form.Section("Lid",
                form.Caption("Another canister stands on this one, which closes it. The lid of the stack is on the top canister."),
                form.Button("Select the top canister", () => session.Select(session.Project.Canisters.Count - 1)))),
            form.When(() => !IsOpen() && !IsCovered, form.Section("Lid",
                    form.Check("With a lid", () => Lid.IsUsed, on => Set(Lid with { IsUsed = on })),
                    form.When(() => Lid.IsUsed,
                        LidFields.Hinge(form, () => Lid.Hinge, v => Set(Lid with { Hinge = v, Flip = Lid.Flip with { IsUsed = false }, Text = FlipDesign.Labelled(Finish, false).Text }), v => Conflicts.Hinge(session.Project, session.Document.Selected, v),
                            () => Lid.Flip, v => Set(Lid with { Flip = v, Text = FlipDesign.Labelled(Finish, v.IsUsed).Text }), () => Conflicts.Flip(session.Project, session.Document.Selected)),
                        form.When(() => Lid.Hinge != HingeSide.None, LidFields.Latch(form, () => Lid.Latch, v => Set(Lid with { Latch = v }), v => Conflicts.Latch(session.Project, session.Document.Selected, v)),
                            form.Length("Space in the lid", () => Lid.Depth, v => Set(Lid with { Depth = v }), tip: "Height of a deep lid, whose walls and pattern go on from those below. 0 for a flat lid."),
                            form.Caption("With a hinge, the canister has a level rim instead of a neck, and the lid ends with the body.")),
                        form.When(() => HasNeck, form.Choice("Outline", () => Lid.Shape, v => Set(Lid with { Shape = v }), (LidShape.SameAsBody, "Same as the body"), (LidShape.Round, "Round"), (LidShape.Polygon, "Square, hexagon, …"), (LidShape.Fluted, "Fluted")),
                        form.When(() => Lid.Shape == LidShape.Polygon, form.Count("Sides of the lid", () => Lid.Sides, v => Set(Lid with { Sides = v }), "3 to 12"))),
                        form.Length("Lid thickness", () => Lid.Thickness, v => Set(Lid with { Thickness = v }), .2),
                        form.When(() => HasNeck, form.Caption("It closes with the joint that is set under Body, so that every lid fits every canister.")))),
                form.When(() => Lid.IsUsed, LidFields.Cards(form, () => Finish, Set, "How far it stands out from the body", "Adds a ring to print in TPU", hasOwnGrip: true, hasEdge: () => HasNeck)),
                form.When(() => !session.Project.Frame.IsStack && session.Project.Canisters.Count > 1, form.Section("All canisters", form.Button("Same lid on all canisters", () => session.Execute(new ChangeLid(Lid, AllCanisters: true)))))),
            form.When(IsOpen,
                form.Section("Lid",
                    form.Check("With a lid", () => Rim.IsUsed, on => Set(Rim with { IsUsed = on }), "Lies on the rim. Its opening is a hole for the finger.", () => Conflicts.RimLid(Canister)),
                    form.When(() => Rim.IsUsed, form.Row(form.Length("Lid thickness", () => Rim.Thickness, v => Set(Rim with { Thickness = v }), .2), form.Length("Space in the lid", () => Rim.Depth, v => Set(Rim with { Depth = v, Flip = v > 0 ? Rim.Flip with { IsUsed = false } : Rim.Flip }), tip: "Height of a deep lid, whose walls and pattern go on from those below. 0 for a flat lid.")),
                        LidFields.Hinge(form, () => Rim.Hinge, v => Set(Rim with { Hinge = v, Flip = Rim.Flip with { IsUsed = false }, Finish = FlipDesign.Labelled(Rim.Finish, false) }), v => Conflicts.Hinge(session.Project.Frame, Canister, v),
                            () => Rim.Flip, v => Set(Rim with { Flip = v, Finish = FlipDesign.Labelled(Rim.Finish, v.IsUsed) }), () => Conflicts.Flip(session.Project.Frame, Canister)),
                        form.When(() => Rim.Hinge != HingeSide.None, LidFields.Latch(form, () => Rim.Latch, v => Set(Rim with { Latch = v }), v => Conflicts.Latch(session.Project.Frame, Canister, v))))),
                form.When(() => Rim.IsUsed, LidFields.Cards(form, () => Rim.Finish, v => Set(Rim with { Finish = v }))),
                form.When(() => CanHaveLid, form.Section("Lid of the inner bin",
                    form.When(() => CanHaveLid, form.Check("Inner bin with a lid", () => Inner.HasLid, on => Set(Inner with { HasLid = on }), "Rests on the rim. Its opening is a hole for the finger."),
                        form.When(() => Inner.HasLid, form.Length("Lid thickness", () => Inner.LidThickness, v => Set(Inner with { LidThickness = v }), .2),
                            LidFields.Hinge(form, () => Inner.Hinge, v => Set(Inner with { Hinge = v }), v => Conflicts.InnerHinge(session.Project.Frame, Canister, v)),
                            form.When(() => Inner.Hinge != HingeSide.None, LidFields.Latch(form, () => Inner.Latch, v => Set(Inner with { Latch = v }), v => Conflicts.InnerLatch(session.Project.Frame, Canister, v))))))),
                form.When(() => CanHaveLid && Inner.HasLid, LidFields.Cards(form, () => Inner.LidFinish, v => Set(Inner with { LidFinish = v })))));
    }

    public StackPanel View { get; }
    LidDesign Lid => session.Project.LidOf(session.Document.Selected);
    bool HasNeck => Lid.Hinge == HingeSide.None && !Lid.Flip.IsUsed;
    /// <summary>True for all of a stack but the top canister.</summary>
    bool IsCovered => session.Project.Frame.Stacks && session.Document.Selected < session.Project.Canisters.Count - 1;
    CanisterDesign Canister => session.Document.SelectedCanister;
    InnerBin Inner => Canister.Inner;
    RimLid Rim => Canister.RimLid;
    void Set(RimLid lid) => session.Execute(new ChangeCanister(Canister with { RimLid = lid }));
    bool CanHaveLid => Canister.CanHoldBin(session.Project.Frame) && Inner is { Side: not InnerSide.None, IsLevel: true };
    void Set(InnerBin bin) => session.Execute(new ChangeCanister(Canister with { Inner = bin }));
    void Set(LidDesign lid) => session.Execute(new ChangeLid(lid));

    /// <summary>The settings that lids have in all tools.</summary>
    LidFinish Finish => new() { Top = Lid.Top, Text = Lid.Text, HasHoles = Lid.HasHoles, HoleSize = Lid.HoleSize, OpeningLength = Lid.OpeningLength, OpeningWidth = Lid.OpeningWidth, Overhang = Lid.Overhang, Grip = Lid.Grip, GripCount = Lid.GripCount, GripDepth = Lid.GripDepth, HasSeal = Lid.HasSeal };
    void Set(LidFinish f) => Set(Lid with { Top = f.Top, Text = f.Text, HasHoles = f.HasHoles, HoleSize = f.HoleSize, OpeningLength = f.OpeningLength, OpeningWidth = f.OpeningWidth, Overhang = f.Overhang, Grip = f.Grip, GripCount = f.GripCount, GripDepth = f.GripDepth, HasSeal = f.HasSeal });
}

/// <summary>What is inside of the selected canister.</summary>
sealed class InsertPane
{
    readonly CanisterSession session;

    public InsertPane(CanisterSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            CanisterPane.Picker(session, form),
            InsertCard.Create(form, () => Canister.Insert, v => Set(Canister with { Insert = v }), () => Conflicts.Block(session.Project.Frame, Canister), () => session.Container,
                new(() => Canister.Inside(session.Project.Frame), v => Set(Canister.With(v)), v => Conflicts.Inside(session.Project.Frame, Canister, v), new[] { InsideKind.Empty, InsideKind.Fixed, InsideKind.Loose, InsideKind.Block },
                    Grid(form, () => Canister.Dividers, v => Set(Canister with { Dividers = v }))), session.Inside, () => session.Document.Selected,
                form.When(() => Canister.CanHoldBin(session.Project.Frame), form.Section("Inner bin",
                    form.Choice("Smaller bin inside", () => Inner.Side, v => Set(Inner with { Side = v }), v => v == InnerSide.None ? null : Conflicts.Inner(Canister), (InnerSide.None, "None"), (InnerSide.Left, "At the left"), (InnerSide.Right, "At the right")),
                    form.When(() => Inner.Side != InnerSide.None,
                        form.Length("Width of the inner bin", () => Inner.Width, v => Set(Inner with { Width = v })),
                        form.Check("Level, as high as the back", () => Inner.IsLevel, on => Set(Inner with { IsLevel = on }), "Otherwise it follows the slope of the rim"),
                        Grid(form, () => Inner.Dividers, v => Set(Inner with { Dividers = v }), "Inner "),
                        form.When(() => Inner.Dividers.IsUsed, form.Check("Loose dividers in the inner bin", () => Inner.Dividers.IsSeparate, on => Set(Inner with { Dividers = Inner.Dividers with { IsSeparate = on } }), "One part to take out, which can have another color")),
                        form.When(() => Inner.IsLevel, form.Caption("It can have a lid, which is set under Lid."))))),
                form.Section("Round insert",
                    form.Blocked(() => Conflicts.RoundInsert(session.Project.Frame, Canister), () => Canister.Compartments >= 2, form.Row(form.Count("Compartments", () => Canister.Compartments, v => Set(Canister with { Compartments = v }), "Around the middle. 0 for none, up to 12."), form.Length("Middle tube", () => Canister.CoreWidth, v => Set(Canister with { CoreWidth = v }), tip: "Outer width of a round compartment in the middle. 0 for none."))),
                    form.Caption("A separate part with walls like the spokes of a wheel."))));
    }

    /// <summary>The fields for dividers.</summary>
    static UIElement Grid(SettingsForm form, Func<DividerGrid> read, Action<DividerGrid> write, string prefix = "")
    {
        string Name(string name) => DividerFields.Name(prefix, name);
        return DividerFields.Grid(form, () => (read().Columns, read().Rows), (columns, rows) => write(read() with { Columns = columns, Rows = rows, ColumnsAt = columns == read().Columns ? read().ColumnsAt : null, RowsAt = rows == read().Rows ? read().RowsAt : null }),
            form.Length(Name("Thickness"), () => read().Thickness, v => write(read() with { Thickness = v }), .2), form.Length(Name("Below the rim"), () => read().Drop, v => write(read() with { Drop = v })), prefix);
    }

    public StackPanel View { get; }
    CanisterDesign Canister => session.Document.SelectedCanister;
    InnerBin Inner => Canister.Inner;
    void Set(InnerBin bin) => Set(Canister with { Inner = bin });
    void Set(CanisterDesign canister) => session.Execute(new ChangeCanister(canister));
}
