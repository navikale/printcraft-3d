using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.Geometry;
using PrintCraft3D.TiltBins.Editing;
using PrintCraft3D.TiltBins.Features;
using PrintCraft3D.TiltBins.Features.Presets;
using PrintCraft3D.TiltBins.Geometry;

namespace PrintCraft3D.TiltBins.Views;

/// <summary>The units of the project, the size, look and place of the selected cabinet, and what all share.</summary>
sealed class UnitPane
{
    readonly TiltSession session;

    public UnitPane(TiltSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            form.Card("Units", List(session, form),
                Ui.ToolRow(Ui.RowTool(Icons.Add, "Add a copy of this unit", () => session.Execute(new AddUnit())), Ui.RowTool(Icons.Left, "Move to the left or down", () => session.Execute(new MoveUnit(-1))), Ui.RowTool(Icons.Right, "Move to the right or up", () => session.Execute(new MoveUnit(1))), Ui.RowTool(Icons.Delete, "Delete unit", () => session.Execute(new DeleteUnit()), isDangerous: true))),
            form.Top(SetButton().Spaced(0, 0, 0, PropertyRow.Gap)),
            form.Section("Size",
                form.Text("Name", () => Unit.Name, v => Set(Unit with { Name = v })),
                form.Row(form.Length("Width", () => Unit.Width, v => Set(Unit with { Width = v })), form.Length("Depth", () => Unit.Depth, v => Set(Unit with { Depth = v }))),
                form.Length("Height", () => Unit.Height, v => Set(Unit with { Height = v }), tip: "Heights add up exactly: two units of 55 mm on each other are as high as one of 110 mm."),
                form.Row(form.Length("Wall", () => Unit.Wall, v => Set(Unit with { Wall = v }), .1, "Of the cabinet. The slots of the bin and the sunken pattern are cut into it."), form.Length("Floor", () => Unit.Floor, v => Set(Unit with { Floor = v }), .1))),
            form.When(() => session.Document.Selected > 0, form.Section("Arrangement",
                form.Choice("Stands", () => Unit.IsOnTop, v => Set(Unit with { IsOnTop = v }), (false, "Beside the units before it"), (true, "On the units before it")),
                form.Length("Moved to the right", () => Unit.Offset, v => Set(Unit with { Offset = v }), tip: "From the left side of the stack. Next to another unit on the same stack, it moves to where the joint fits."))),
            form.Section(JointNames.Stacked,
                form.Choice("Units on each other", () => Joints.Stacked, v => Set(Joints with { Stacked = v }), v => Conflicts.Stacked(session.Project, v),
                    (StackJoint.Loose, JointNames.Loose), (StackJoint.Rail, JointNames.Rail), (StackJoint.RailClick, JointNames.RailClick), (StackJoint.Keys, JointNames.Keys), (StackJoint.Magnets, JointNames.Magnets),
                    (StackJoint.Snap, JointNames.Snap), (StackJoint.SpringArm, JointNames.SpringArm), (StackJoint.SwingLever, JointNames.Lever), (StackJoint.Pin, JointNames.Pin)),
                form.When(() => Joints.Stacked == StackJoint.Loose, form.Caption("Ridges on each unit stand in grooves of the next one, so it cannot shift. Lift it off at any time.")),
                form.When(() => Joints.Stacked is StackJoint.Rail or StackJoint.RailClick, form.Caption("Units slide onto each other from behind, until their fronts are flush.")),
                form.When(() => Joints.Stacked == StackJoint.RailClick, form.Caption(JointFields.RailClickNote)),
                form.When(() => Joints.Stacked == StackJoint.Keys, form.Caption("Put the units on each other and push the keys between them from the front.")),
                form.When(() => Joints.Stacked == StackJoint.SpringArm, form.Caption("Latches at the back click over the unit above. Pull their tabs outwards to release it.")),
                form.When(() => Joints.Stacked == StackJoint.Magnets, JointFields.Magnets(form, () => (Joints.StackLink.MagnetDiameter, Joints.StackLink.MagnetThickness), (d, t) => Set(Joints with { StackLink = Joints.StackLink with { MagnetDiameter = d, MagnetThickness = t } }))),
                form.Length("Clearance", () => Joints.StackLink.Play, v => Set(Joints with { StackLink = Joints.StackLink with { Play = v } }), .05, "Gap in the joint. Use more if printed parts stick."),
                form.Caption("The same for all units.")),
            JointFields.SideBySide(form, () => (Joints.Sides, Joints.SideLink), (sides, link) => Set(Joints with { Sides = sides, SideLink = link }), "The same for all units. Neighbors join from behind, at heights that both have. Left and right are the ends of the whole row.", kind => Conflicts.Sides(session.Project, kind), () => Conflicts.FlatWall(session.Project),
                form.Check("Plain ends", () => Joints.HasPlainEnds, on => Set(Joints with { HasPlainEnds = on }), "Only the units of this project are joined, and nothing stands out at the left and right end of the row")),
            Pattern("Pattern on the sides", () => Unit.Sides, v => Set(Unit with { Sides = v }), "It stands in a sunken panel, so it stays clear of neighbors. A thicker wall lets it be deeper."),
            form.When(() => !IsCovered, form.Section("Top of the cabinet", LidFields.Top(form, () => Unit.Top, v => Set(Unit with { Top = v })))),
            HookFields.Section(form, () => Unit.Hooks, v => Set(Unit with { Hooks = v }), v => Conflicts.Hooks(session.Project, session.Document.Selected, v)),
            form.Section("Printer",
                form.Row(form.Length("Bed width", () => Printer.Width, v => Set(Printer with { Width = v })), form.Length("Depth", () => Printer.Depth, v => Set(Printer with { Depth = v }))),
                form.Length("Print height", () => Printer.Height, v => Set(Printer with { Height = v })),
                form.Caption("Parts that do not fit are reported above the preview.")));

        UIElement Pattern(string title, Func<WallPattern> read, Action<WallPattern> write, string caption) => PatternSection(form, title, read, write, caption);
    }

    /// <summary>The pattern of one flat side.</summary>
    public static UIElement PatternSection(SettingsForm form, string title, Func<WallPattern> read, Action<WallPattern> write, string caption) => form.Section(title,
        form.Choice("Pattern", () => read().Kind, v => write(read() with { Kind = v, Size = Patterns.SizeFor(v, read()) }), PatternFields.Reliefs),
        form.When(() => read().Kind != PatternKind.None,
            form.Row(form.Length("Pattern size", () => read().Size, v => write(read() with { Size = v }), .5), form.Length("Pattern depth", () => read().Depth, v => write(read() with { Depth = v }), .1)),
            form.Row(form.Length("Plain below", () => read().Bottom, v => write(read() with { Bottom = v })), form.Length("Plain above", () => read().Top, v => write(read() with { Top = v }))), form.Caption(caption)));

    static FrameworkElement List(TiltSession session, SettingsForm form) => form.Picker("Selected unit", () => session.Project.Units.Select(u => u.Name).ToList(), () => session.Document.Selected, session.Select);

    /// <summary>Begins a panel that belongs to the selected unit.</summary>
    public static Expander Picker(TiltSession session, SettingsForm form) => form.Card("Selected unit", List(session, form));

    Button SetButton() => PresetMenu.Button("Start from a ready-made set…", "Replace all units", TiltSets.All.Select(set => new PresetChoice(set.Name, set.Description, () => Picture(set), () => session.Execute(new UseSet(set)))));

    IReadOnlyList<PaintedMesh> Picture(TiltSet set) => PreviewArea.Paint(PreviewScene.Create(session.Models.Build(ProjectLimits.Apply(set.Create()), CancellationToken.None), PreviewMode.Open, null), -1).ToList();

    public StackPanel View { get; }
    TiltUnit Unit => session.Document.SelectedUnit;
    void Set(TiltUnit unit) => session.Execute(new ChangeUnit(unit));
    bool IsCovered => CabinetJoints.Contacts(session.Project).Any(c => c.Lower == session.Document.Selected);
    TiltJoints Joints => session.Project.Joints;
    void Set(TiltJoints joints) => session.Execute(new ChangeJoints(joints));
    Printer Printer => session.Project.Printer;
    void Set(Printer printer) => session.Execute(new ChangePrinter(printer));
}

/// <summary>The bin of the selected unit: what it turns on, what keeps it closed, and its front.</summary>
sealed class BinPane
{
    const DrawerKnob Grip = (DrawerKnob)(-1);
    /// <summary>Latches of other tools that do not go with these bins.</summary>
    const TiltLatch SpringArm = (TiltLatch)(-1), Lever = (TiltLatch)(-2);
    readonly TiltSession session;

    public BinPane(TiltSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            UnitPane.Picker(session, form),
            form.Section("Inside",
                form.Count("Compartments", () => Unit.Compartments, v => Set(Unit with { Compartments = v }), "Side by side"),
                form.Row(form.Length("Scoop radius", () => Unit.Scoop, v => Set(Unit with { Scoop = v }), tip: "Between the floor and the front. Small parts slide out over it."), form.Length("Bin wall", () => Unit.BinWall, v => Set(Unit with { BinWall = v }), .1)),
                form.Check("Woven pattern on the inside of the back", () => Unit.HasWovenBack, on => Set(Unit with { HasWovenBack = on }))),
            form.Section("Hinge and latch",
                form.Choice("The bin turns on", () => Unit.Pivot, v => Set(Unit with { Pivot = v }), (TiltPivot.Slots, "Studs that hook into slots"), (TiltPivot.Pins, "Printed pins, or M3 screws")),
                form.Count("Opening angle (°)", () => (int)Math.Round(Unit.Angle), v => Set(Unit with { Angle = v }), "10 to 60. The bin stops there at the lintel, and earlier if it would fall out."),
                form.Choice("Kept closed by", () => Unit.Latch, v => Set(Unit with { Latch = v }), v => v == SpringArm || v == Lever ? "It needs an edge to hook over, and the bin is flush with its cabinet." : Conflicts.Latch(session.Project, Unit, v),
                    (TiltLatch.None, LidFields.NameOf(LidLatchKind.None)), (TiltLatch.Snap, LidFields.NameOf(LidLatchKind.Snap)), (SpringArm, LidFields.NameOf(LidLatchKind.SpringArm)), (Lever, LidFields.NameOf(LidLatchKind.Lever)), (TiltLatch.Magnets, LidFields.NameOf(LidLatchKind.Magnets)), (TiltLatch.TurnLock, "Turning lock in the front")),
                form.When(() => Unit.Latch == TiltLatch.Magnets, form.Row(form.Length("Magnet diameter", () => Unit.MagnetDiameter, v => Set(Unit with { MagnetDiameter = v }), .5), form.Length("Magnet thickness", () => Unit.MagnetThickness, v => Set(Unit with { MagnetThickness = v }), .5))),
                form.Caption("With slots, slide the bin in until it drops into place. Closed and lifted a little, it comes out again. Pins are pushed in from the sides, below the surface, and hold it for good. A quarter turn of the lock moves a cam behind the lintel.")),
            form.Section("Knob",
                KnobFields.Kind(form, () => Unit.HasGrip ? Grip : Unit.Knob, v => Set(v == Grip ? Unit with { HasGrip = true } : Unit with { HasGrip = false, Knob = v }), _ => null, (Grip, "Grip with studs and ribs")),
                form.When(() => !Unit.HasGrip && KnobFields.HasSize(Unit.Knob), form.Length("Knob size", () => Unit.KnobSize, v => Set(Unit with { KnobSize = v }), tip: KnobFields.SizeTip)),
                form.When(() => Unit.HasGrip || KnobFields.HasWidth(Unit.Knob), form.Length("Knob width", () => Unit.HandleWidth, v => Set(Unit with { HandleWidth = v }), tip: "0 for one that goes with the width of the bin")),
                form.When(() => Unit.HasGrip, form.Check("Separate part", () => Unit.HasLooseHandle, on => Set(Unit with { HasLooseHandle = on }), "For another color. It is glued on with two printed pegs."))),
            UnitPane.PatternSection(form, "Pattern on the front", () => Unit.Front, v => Set(Unit with { Front = v }), "It leaves room for the knob, the lock and the label. The bin sits as much further back as the pattern stands out."),
            form.Section("Label",
                form.Choice("Style", () => Unit.LabelStyle, v => Set(Unit with { LabelStyle = v }), (LabelStyle.None, "None"), (LabelStyle.Insert, "Printed insert in a holder"), (LabelStyle.Raised, "Raised text on the front")),
                form.When(() => Unit.LabelStyle != LabelStyle.None,
                    form.Text("Text", () => Unit.Label, v => Set(Unit with { Label = v }), "Empty to show the name of the unit"),
                    form.Row(form.Length("Label width", () => Unit.LabelWidth, v => Set(Unit with { LabelWidth = v })), form.Length("Label height", () => Unit.LabelHeight, v => Set(Unit with { LabelHeight = v }))),
                    form.When(() => Unit.LabelStyle == LabelStyle.Raised, form.Check("Print the letters separately", () => Unit.HasLooseLetters, on => Set(Unit with { HasLooseLetters = on }), "A part of its own to glue on, so it needs no change of filament")))));
    }

    public StackPanel View { get; }
    TiltUnit Unit => session.Document.SelectedUnit;
    void Set(TiltUnit unit) => session.Execute(new ChangeUnit(unit));
}
