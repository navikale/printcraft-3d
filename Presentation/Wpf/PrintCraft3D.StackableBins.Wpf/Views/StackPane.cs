using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.Geometry;
using PrintCraft3D.StackableBins.Editing;
using PrintCraft3D.StackableBins.Features.Bins;
using PrintCraft3D.StackableBins.Features.Frame;
using PrintCraft3D.StackableBins.Features.Presets;

namespace PrintCraft3D.StackableBins.Views;

/// <summary>Settings all bins of the stack share.</summary>
sealed class StackPane
{
    readonly StackSession session;

    readonly SettingsForm form;

    public StackPane(StackSession session, SettingsForm form)
    {
        (this.session, this.form) = (session, form);
        View = Sections.Pane(
            form.Top(
                PresetMenu.Button("Start from a ready-made stack…", "Replaces all bins and what they share", StackSets.All.Select(set => new PresetChoice(set.Name, set.Description, () => Picture(session, set.Create()), () => session.Execute(new UseStackSet(set))))).Spaced(0, 0, 0, PropertyRow.Gap),
                form.When(IsBins, PresetButton(session, "Preset for the selected bin…", "Replaces the design of the selected bin", preset => session.Execute(new UsePreset(preset))).Spaced(0, 0, 0, PropertyRow.Gap)),
                form.When(() => Drawers.IsUsed, PresetButton(session, "Preset for the selected drawer…", "Replaces the design of the selected drawer", preset => session.Execute(new UsePreset(preset)), StackKind.Drawers).Spaced(0, 0, 0, PropertyRow.Gap))),
            form.Section("Arrangement",
                form.Choice("Kind of stack", () => session.Project.Kind, v => session.Execute(new ArrangeStack(v)), v => Conflicts.Kind(session.Project, v), (StackKind.Bins, "Bins that stand on each other"), (StackKind.Drawers, "Drawers, each in a sleeve"), (StackKind.FoldOut, "Toolbox, trays fold out on links")),
                form.When(() => FoldOut.IsUsed,
                    form.Caption("The lowest bin is the base, and the next two are the trays at the front and back. Four links on each side keep the trays level. They need 16 screws M4 × 16 with lock nuts.")),
                form.When(() => Drawers.IsUsed,
                    form.Choice("Opening", () => Drawers.Opening, v => Set(Drawers with { Opening = v }), v => Conflicts.Opening(session.Project, v), (DrawerOpening.Free, "Pulls out freely"), (DrawerOpening.Extended, "All the way, and stays in")),
                    form.When(() => Drawers.Opening == DrawerOpening.Extended, form.Caption("Each drawer rides on a carriage, a part of its own. The whole inside comes out in front of the sleeve, and stops there. Half the length of each part still holds the next one, so the drawer does not tip or fall out. It takes a few millimeters from the inside.")),
                    KnobFields.Kind(form, () => Drawers.Knob, v => Set(Drawers with { Knob = v }), _ => null),
                    form.When(() => KnobFields.HasSize(Drawers.Knob), form.Length("Knob size", () => Drawers.KnobSize, v => Set(Drawers with { KnobSize = v }), tip: KnobFields.SizeTip)),
                    form.When(() => KnobFields.HasWidth(Drawers.Knob), form.Length("Knob width", () => Drawers.KnobWidth, v => Set(Drawers with { KnobWidth = v }))),
                    form.Length("Rib width", () => Drawers.RibWidth, v => Set(Drawers with { RibWidth = v }), .5, "Round ribs on the front. 0 for a smooth front."),
                    form.Length("Play of the drawers", () => Drawers.Clearance, v => Set(Drawers with { Clearance = v }), .1, "Gap on every side between a drawer and its sleeve"),
                    form.Caption("What holds the sleeves on each other is set under Joint - stacked. Glue separate knobs into their holes. Large rounded corners of the front print better with supports."))),
            form.When(() => FoldOut.IsUsed, form.Section("Handles",
                form.Check("Handles on the trays", () => FoldOut.HasHandle, on => Set(FoldOut with { HasHandle = on }), "Half a handle on each tray. Held together, they keep the box closed."),
                form.When(() => FoldOut.HasHandle,
                    form.Choice("Type of tray handle", () => FoldOut.Handle, v => Set(FoldOut with { Handle = v }), v => Conflicts.Handle(session.Project, v), (TrayHandle.Plate, "Plate with a hand hole"), (TrayHandle.Arch, "Arch, with a round top"), (TrayHandle.Twin, "Two handles, one for each hand"), (TrayHandle.Strap, "Two ears for a strap")),
                    form.Row(form.Length("Handle width", () => FoldOut.HandleWidth, v => Set(FoldOut with { HandleWidth = v }), tip: "Over all, as far as the trays have room"), form.Length("Handle height", () => FoldOut.HandleHeight, v => Set(FoldOut with { HandleHeight = v }), tip: "Above the higher tray")),
                    form.Length("Thickness of each half", () => FoldOut.HandleThickness, v => Set(FoldOut with { HandleThickness = v }), .5, "The inner walls of the trays are as thick")),
                form.Check("Handles on the sides of the base", () => FoldOut.HasSideHandles, on => Set(FoldOut with { HasSideHandles = on }), "Separate parts at the left and right side, each with two more screws M4 × 16", () => Conflicts.SideHandles(session.Project)),
                form.When(() => FoldOut.HasSideHandles,
                    form.Choice("Type of side handle", () => FoldOut.SideHandle, v => Set(FoldOut with { SideHandle = v }), (SideHandle.Bar, "Straight bar"), (SideHandle.Arch, "Arch"), (SideHandle.Fingers, "Bar with hollows for the fingers")),
                    form.Row(form.Length("Side handle length", () => FoldOut.SideHandleLength, v => Set(FoldOut with { SideHandleLength = v }), tip: "It gets shorter where there is less room beside the links"), form.Length("Stands out", () => FoldOut.SideHandleReach, v => Set(FoldOut with { SideHandleReach = v }))),
                    form.Row(form.Length("Bar thickness", () => FoldOut.SideHandleBar, v => Set(FoldOut with { SideHandleBar = v }), .5), form.Length("Bar height", () => FoldOut.SideHandleWidth, v => Set(FoldOut with { SideHandleWidth = v }), .5, "From below to above"))))),
            form.Section("Size and shape",
                form.Row(form.Length("Width", () => Frame.Width, v => Set(Frame with { Width = v })), form.Length("Depth", () => Frame.Depth, v => Set(Frame with { Depth = v }))),
                form.Caption("Outside, without the lip, latches and knobs. The height is set for each bin or drawer."),
                form.Length("Corner radius", () => Frame.CornerRadius, v => Set(Frame with { CornerRadius = v })),
                form.Row(form.Length("Wall", () => Frame.Wall, v => Set(Frame with { Wall = v }), .1), form.Length("Floor", () => Frame.Floor, v => Set(Frame with { Floor = v }), .1))),
            form.When(IsBins, form.Section("Stepped stack",
                form.Check("Set each bin back from the one below", () => session.Project.IsStepped, on => session.Execute(new StepStack(on, session.Project.Step)), "The bins get deeper from the top down, with their backs flush", () => Conflicts.Stepped(session.Project)),
                form.When(() => session.Project.IsStepped,
                    form.Length("Step", () => session.Project.Step, v => session.Execute(new StepStack(true, v)), tip: "How much of each bin stays free in front of the next one"),
                    form.Caption("0 fits the step to the lid or opening of each bin. The depth above is that of the top bin.")))),
            form.When(IsBins, form.Section("Lip",
                form.Row(form.Length("Lip width", () => Frame.LipWidth, v => Set(Frame with { LipWidth = v }), .2, "0 for no lip"), form.Length("Lip height", () => Frame.LipHeight, v => Set(Frame with { LipHeight = v }), .5)),
                form.Caption("Stiffens the rim and gives fingers a hold."))),
            form.When(() => FoldOut.IsUsed, form.Section(JointNames.Lid,
                form.Choice("Lids and trays", () => FoldOut.LidHold, v => Set(FoldOut with { LidHold = v }), (TrayLidHold.Loose, "Loose, held by their weight"), (TrayLidHold.Snap, "Snap on, with hidden ridges"), (TrayLidHold.Latches, "Latches, spring arms"), (TrayLidHold.Levers, "Latches, levers on an axle")),
                form.When(() => FoldOut.LidHold == TrayLidHold.Snap, form.Caption("Ridges on the lid click below ridges in the tray, at the front and back.")),
                form.When(() => FoldOut.LidHold is TrayLidHold.Latches or TrayLidHold.Levers,
                    form.Row(form.Count("Per lid", () => Frame.LatchesPerSide, v => Set(Frame with { LatchesPerSide = v })), form.Length("Latch width", () => Frame.LatchWidth, v => Set(Frame with { LatchWidth = v }))),
                    form.When(() => FoldOut.LidHold == TrayLidHold.Latches, form.Caption("Arms on the lid hook below a catch on the tray, at the outer and the inner side. PETG lasts longer than PLA.")),
                    form.When(() => FoldOut.LidHold == TrayLidHold.Levers, form.Caption("Separate levers at the outer side swing over the edge of the lid. Their axle is a printed pin, or a piece of 1.75 mm filament. The inner side has spring arms.")),
                    form.Caption("Latches at the inner side are set into the wall, so they are not in the way of the other tray. Fold the trays out to open them. Trays with a label have one latch at each side of it.")),
                form.Caption("The trays themselves are held by the links. Lids are switched on for each tray under Lid."))),
            form.When(() => Drawers.IsUsed, form.Section(JointNames.Stacked, Stacked("Drawers in the stack"),
                form.When(() => Drawers.Joint == StackJoint.SpringArm, form.Length("Latch width", () => Frame.LatchWidth, v => Set(Frame with { LatchWidth = v })),
                    form.Caption("Arms at the back of both sides hook over the next sleeve, and ridges keep it in place. Pull the tabs outwards to release it.")),
                form.When(() => Drawers.Joint == StackJoint.Loose, form.Caption("Ridges on each sleeve stand in grooves of the next one, so it cannot shift. Lift it off at any time.")),
                form.When(() => Drawers.Joint is StackJoint.Rail or StackJoint.RailClick, form.Caption("Sleeves slide onto each other from behind, until their fronts are flush.")),
                form.When(() => Drawers.Joint == StackJoint.RailClick, form.Caption(JointFields.RailClickNote)),
                form.When(() => Drawers.Joint == StackJoint.Keys, form.Caption("Put the sleeves on each other and push two keys between them from the front.")),
                form.When(() => Drawers.Joint == StackJoint.Magnets, JointFields.Magnets(form, () => (Drawers.Link.MagnetDiameter, Drawers.Link.MagnetThickness), (d, t) => Set(Drawers with { Link = Drawers.Link with { MagnetDiameter = d, MagnetThickness = t } })),
                    form.Caption("Four in each top and each underside, which stay flat and get as thick as the magnets need.")),
                form.Length("Clearance", () => Drawers.Link.Play, v => Set(Drawers with { Link = Drawers.Link with { Play = v } }), .05, "Gap in the joint. Use more if printed parts stick."))),
            form.When(IsBins, form.Section(JointNames.Stacked, Stacked("Lids and bins"),
                form.When(() => Frame.Latches != LatchSides.None,
                    form.Choice("Sides with latches", () => Frame.Latches, v => Set(Frame with { Latches = v }), v => Conflicts.Latches(session.Project, v), (LatchSides.LeftAndRight, "Left and right"), (LatchSides.FrontAndBack, "Front and back")),
                    form.Row(form.Count("Per side", () => Frame.LatchesPerSide, v => Set(Frame with { LatchesPerSide = v })), form.Length("Latch width", () => Frame.LatchWidth, v => Set(Frame with { LatchWidth = v }))),
                    form.When(() => Frame.LatchKind == LatchKind.SpringArm, form.Caption("Arms bend over a catch on the bin or lid above. They are printed with the bin; PETG lasts longer than PLA.")),
                    form.When(() => Frame.LatchKind == LatchKind.SwingLever, form.Caption("Separate levers swing over the catch. The axle is a printed pin, or a piece of 1.75 mm filament.")),
                    form.When(() => Frame.LatchKind == LatchKind.Pin, form.Caption("Pins go through ears on both parts. A cable tie or a small padlock fits too, with a shackle up to 3 mm.")),
                    form.When(() => Frame.LatchKind == LatchKind.Snap, form.Caption("Ridges in the rim click into a groove around the foot. Nothing stands out, but the hold is light."))),
                form.Row(form.Length("Foot height", () => Frame.FootHeight, v => Set(Frame with { FootHeight = v }), .5, "How deep a bin stands in the one below"),
                        form.Length("Clearance", () => Frame.Clearance, v => Set(Frame with { Clearance = v }), .05, "Gap on every side of the foot. Use more if printed bins stick.")),
                    form.Caption("Sloped feet and rims center the bins and print without supports."))),
            form.When(IsBins, form.Section("Base ring",
                form.Check("Ring around the bottom", () => Frame.HasBaseRing, on => Set(Frame with { HasBaseRing = on }), "A separate part, for a second color or a soft foot"),
                form.When(() => Frame.HasBaseRing, form.Caption("It fills the step around the foot of the lowest bin, so the foot height sets its height.")))),
            JointFields.SideBySide(form, () => (Frame.SideJoint, Frame.SideLink), (sides, link) => Set(Frame with { SideJoint = sides, SideLink = link }), "Neighbors join from above, and drawers from behind. Latches at the front and back let the stacks stand closer.", kind => Conflicts.SideJoint(session.Project, kind), () => Conflicts.FlatWall(session.Project)),
            form.Section("Printer",
                form.Row(form.Length("Bed width", () => Printer.Width, v => session.Execute(new ChangePrinter(Printer with { Width = v }))), form.Length("Depth", () => Printer.Depth, v => session.Execute(new ChangePrinter(Printer with { Depth = v })))),
                form.Length("Print height", () => Printer.Height, v => session.Execute(new ChangePrinter(Printer with { Height = v }))),
                form.Caption("Parts that do not fit are reported above the preview.")));
    }

    public StackPanel View { get; }

    /// <summary>What a ready-made stack looks like. Pulled apart if a lid would hide an insert.</summary>
    public static IReadOnlyList<PaintedMesh> Picture(StackSession session, StackProject project)
    {
        var model = session.Models.Build(ProjectLimits.Apply(project), CancellationToken.None);
        bool isHidden = model.Project.Kind == StackKind.Bins && model.Project.Bins.Any(b => b.Insert.IsUsed);
        return PreviewArea.Paint(PreviewScene.Create(model, isHidden ? PreviewMode.Exploded : PreviewMode.Stack, null, model.Project.Kind != StackKind.Bins), -1).ToList();
    }

    /// <summary>A menu of designs for one bin.</summary>
    public static Button PresetButton(StackSession session, object content, string tip, Action<BinPreset> choose, StackKind kind = StackKind.Bins) =>
        PresetMenu.Button(content, tip, BinPresets.For(kind).Select(preset => new PresetChoice(preset.Name, preset.Description, () => PictureOf(session, preset, kind), () => choose(preset))));

    /// <summary>A bin of the usual size, without its latches.</summary>
    static IReadOnlyList<PaintedMesh> PictureOf(StackSession session, BinPreset preset, StackKind kind)
    {
        var frame = new StackFrame { Latches = LatchSides.None };
        return Picture(session, new() { Frame = frame, Drawers = new() { IsUsed = kind == StackKind.Drawers }, Bins = new[] { preset.Create(frame) } });
    }

    void Set(FoldOutStyle style) => session.Execute(new ChangeFoldOut(style));
    bool IsBins() => session.Project.Kind == StackKind.Bins;
    FoldOutStyle FoldOut => session.Project.FoldOut;

    DrawerStyle Drawers => session.Project.Drawers;
    void Set(DrawerStyle drawers) => session.Execute(new ChangeDrawers(drawers));
    StackFrame Frame => session.Project.Frame;
    Printer Printer => session.Project.Printer;
    /// <summary>The same list for bins and drawers.</summary>
    FrameworkElement Stacked(string name) => form.Choice(name, () => session.Project.Joint, v => session.Execute(new JoinStack(v)), v => Conflicts.Stacked(session.Project, v),
        (StackJoint.Loose, JointNames.Loose), (StackJoint.Rail, JointNames.Rail), (StackJoint.RailClick, JointNames.RailClick), (StackJoint.Keys, JointNames.Keys), (StackJoint.Magnets, JointNames.Magnets),
        (StackJoint.Snap, JointNames.Snap), (StackJoint.SpringArm, JointNames.SpringArm), (StackJoint.SwingLever, JointNames.Lever), (StackJoint.Pin, JointNames.Pin));
    void Set(StackFrame frame) => session.Execute(new ChangeFrame(frame));
}
