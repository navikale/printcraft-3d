using PrintCraft3D.Geometry;
using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.HingedBoxes.Editing;
using PrintCraft3D.HingedBoxes.Features;
using PrintCraft3D.HingedBoxes.Features.Presets;

namespace PrintCraft3D.HingedBoxes.Views;

/// <summary>The boxes of the project, the size, look and joints of the selected one, and what all share.</summary>
sealed class BoxPane
{
    readonly HingedSession session;

    public BoxPane(HingedSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            form.Card("Boxes", List(session, form),
                Ui.ToolRow(Ui.RowTool(Icons.Add, "Add a copy of this box", () => session.Execute(new AddBox())), Ui.RowTool(Icons.Left, "Move to the left", () => session.Execute(new MoveBox(-1))), Ui.RowTool(Icons.Right, "Move to the right", () => session.Execute(new MoveBox(1))), Ui.RowTool(Icons.Delete, "Delete box", () => session.Execute(new DeleteBox()), isDangerous: true))),
            form.Top( SetButton().Spaced(0, 0, 0, PropertyRow.Gap)),
            form.Section("Size and shape",
                form.Text("Name", () => Box.Name, v => Set(Box with { Name = v })),
                form.Length("Base height", () => Box.BaseHeight, v => Set(Box with { BaseHeight = v }), tip: "Inside, below the seam"),
                form.Row(form.Length("Width", () => Box.Width, v => Set(Box with { Width = v })), form.Length("Depth", () => Box.Depth, v => Set(Box with { Depth = v }), tip: "From front to back")),
                form.Caption("Sizes are measured inside. The height of the lid is set under Lid."),
                form.Row(form.Length("Corner radius", () => Box.CornerRadius, v => Set(Box with { CornerRadius = v })), form.Length("Bevel", () => Box.Bevel, v => Set(Box with { Bevel = v }), .5, "Around the underside and the top")),
                form.Row(form.Length("Wall", () => Box.Wall, v => Set(Box with { Wall = v }), .1), form.Length("Floor", () => Box.Floor, v => Set(Box with { Floor = v }), .1))),
            form.Section("Ribs",
                form.Row(form.Count("Ribs on each side", () => Box.SideRibs, v => Set(Box with { SideRibs = v })), form.Length("Rib width", () => Box.RibWidth, v => Set(Box with { RibWidth = v }))),
                form.Length("Rib depth", () => Box.RibDepth, v => Set(Box with { RibDepth = v }), .2),
                form.Check("Ribs along hinges and latches", () => Box.HasBracketRibs, on => Set(Box with { HasBracketRibs = on }), "Continues their brackets over the whole height")),
            PatternFields.Raised(form, () => Box.Pattern, v => Set(Box with { Pattern = v }), "On the base and the lid. It leaves room for ribs, hinges, latches and the label, and stands out less far than the rim."),
            HookFields.Section(form, () => Box.Hooks, v => Set(Box with { Hooks = v }), v => Conflicts.Hooks(Box with { Hooks = v })),
            form.Section("Base ring",
                form.Check("Ring around the bottom", () => Box.HasBaseRing, on => Set(Box with { HasBaseRing = on }), "A separate part, for a second color or a soft foot", () => Conflicts.BaseRing(Box)),
                form.When(() => Box.HasBaseRing, form.Length("Ring height", () => Box.BaseRingHeight, v => Set(Box with { BaseRingHeight = v })),
                    form.Caption("The box stands in it. It ends below the hinges and latches."))),
            JointFields.SideBySide(form, () => (session.Project.SideJoint, session.Project.SideLink), (sides, link) => session.Execute(new ChangeSideJoint(sides, link)), "For all boxes. Joints are at the left and right side of the base, and neighbors join from above.", kind => Conflicts.SideJoint(session.Project, kind), () => null),
            form.Section("Label",
                form.Choice("Style", () => Box.HasLabel ? Box.LabelStyle : (LabelStyle)(-1), v => Set(v < 0 ? Box with { Label = "", LabelStyle = LabelStyle.Raised } : Box with { LabelStyle = v, Label = v == LabelStyle.Raised && Box.Label.Length == 0 ? Box.Name : Box.Label }), ((LabelStyle)(-1), "None"), (LabelStyle.Insert, "Printed insert in a holder"), (LabelStyle.Raised, "Raised text on the wall")),
                form.When(() => Box.HasLabel,
                    form.Text("Text", () => Box.Label, v => Set(Box with { Label = v }), "An insert without a text shows the name of the box"),
                    form.When(() => Box.LabelStyle == LabelStyle.Insert,
                        form.Row(form.Length("Label width", () => Box.LabelWidth, v => Set(Box with { LabelWidth = v })), form.Length("Label height", () => Box.LabelHeight, v => Set(Box with { LabelHeight = v }))),
                        form.Check("Straight label", () => Box.IsLabelStraight, on => Set(Box with { IsLabelStraight = on }), "Stays on the flat front. Otherwise a wide plate goes around the corners, and is printed standing.")),
                    form.When(() => Box.LabelStyle == LabelStyle.Raised,
                        form.Length("Label height", () => Box.LabelHeight, v => Set(Box with { LabelHeight = v })),
                        form.Check("Print the letters separately", () => Box.HasLooseLetters, on => Set(Box with { HasLooseLetters = on }), "A part of its own to glue on, so it needs no supports and no change of filament")),
                    form.Caption("On the front of the base, beside latches or hinges."))),
            form.Section("Printer",
                form.Row(form.Length("Bed width", () => Printer.Width, v => Set(Printer with { Width = v })), form.Length("Depth", () => Printer.Depth, v => Set(Printer with { Depth = v }))),
                form.Length("Print height", () => Printer.Height, v => Set(Printer with { Height = v })),
                form.Caption("Parts that do not fit are reported above the preview.")));
    }

    static FrameworkElement List(HingedSession session, SettingsForm form) => form.Picker("Selected box", () => session.Project.Boxes.Select(b => b.Name).ToList(), () => session.Document.Selected, session.Select);

    /// <summary>Begins a panel that belongs to the selected box.</summary>
    public static Expander Picker(HingedSession session, SettingsForm form) => form.Card("Selected box", List(session, form));

    Button SetButton() => PresetMenu.Button("Start from a ready-made set…", "Replace all boxes", BoxSets.All.Select(set => new PresetChoice(set.Name, set.Description, () => Picture(set), () => session.Execute(new UseSet(set)))));

    IReadOnlyList<PaintedMesh> Picture(BoxSet set) => PreviewArea.Paint(PreviewScene.Create(session.Models.Build(ProjectLimits.Apply(set.Create()), CancellationToken.None), PreviewMode.Open, null), -1).ToList();

    public StackPanel View { get; }
    HingedBox Box => session.Document.SelectedBox;
    void Set(HingedBox box) => session.Execute(new ChangeBox(box));
    Printer Printer => session.Project.Printer;
    void Set(Printer printer) => session.Execute(new ChangePrinter(printer));
}

/// <summary>The lid of the selected box.</summary>
sealed class LidPane
{
    readonly HingedSession session;

    public LidPane(HingedSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            BoxPane.Picker(session, form),
            form.Section("Lid",
                form.Row(form.Length("Lid height", () => Box.LidHeight, v => Set(Box with { LidHeight = v }), tip: "Inside, above the seam"), form.Length("Lid thickness", () => Box.TopThickness, v => Set(Box with { LidThickness = v }), .2))),
            form.Section(JointNames.Lid,
                Hinge(form),
                form.Row(form.Choice("Number of hinges", () => Box.Hinges, v => Set(Box with { Hinges = v }), v => Conflicts.Hinges(Box, v), (1, "One"), (2, "Two")), form.Length("Screw diameter", () => Box.Screw, v => Set(Box with { Screw = v }), .5, "Of screws or printed pins. 3 mm for M3.")),
                form.Choice("Hinges and levers turn on", () => Box.HasPrintedPins, v => Set(Box with { HasPrintedPins = v }), (false, "Screws, to buy"), (true, "Printed pins with heads")),
                Latch(form),
                form.Caption("The lengths of screws are listed above the 3D view. Printed pins are parts of the model. They last longer with a diameter of 4 mm or more.")),
            LidFields.Cards(form, () => Box.Lid, v => Set(Box with { Lid = v }), "How far the grips at the sides beside the hinges stand out from the rim. 0 for none."),
            form.Section("Seal",
                form.Check("Groove for a gasket", () => Box.HasGasket, on => Set(Box with { HasGasket = on }), "The lid gets a ridge that presses on the gasket"),
                form.When(() => Box.HasGasket, form.Length("Gasket width", () => Box.GasketWidth, v => Set(Box with { GasketWidth = v }), .2),
                    form.Caption("Print the gasket in TPU, or lay a soft cord into the groove."))));
    }

    public StackPanel View { get; }
    HingedBox Box => session.Document.SelectedBox;
    void Set(HingedBox box) => session.Execute(new ChangeBox(box));

    UIElement Hinge(SettingsForm form) => form.Choice("Hinge", () => Box.HingeSide, v => Set(Box with { HingeSide = v }), v => Conflicts.HingeSide(session.Project, Box, v), LidFields.Sides);
    UIElement Latch(SettingsForm form) => LidFields.Latch(form, () => new() { Kind = Box.LatchKind, Count = Box.Latches, Width = Box.LatchWidth, MagnetDiameter = Box.MagnetDiameter, MagnetThickness = Box.MagnetThickness },
        v => Set(Box with { LatchKind = v.Kind, Latches = v.Count, LatchWidth = v.Width, MagnetDiameter = v.MagnetDiameter, MagnetThickness = v.MagnetThickness }), v => Conflicts.Latch(Box, v),
        "A separate lever turns on a screw of the lid and snaps over a screw of the base.", v => Conflicts.Latches(Box, v));
}

/// <summary>What is in the base of the selected box.</summary>
sealed class InsertPane
{
    readonly HingedSession session;

    public InsertPane(HingedSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            BoxPane.Picker(session, form),
            InsertCard.Create(form, () => Insert.AsBlock(Depth), v => Set(Insert.With(v)), () => null, () => session.Container,
                new(() => Insert.Inside, v => Set(Insert.With(v, Depth)), _ => null, new[] { InsideKind.Empty, InsideKind.Fixed, InsideKind.Block },
                    DividerFields.Grid(form, () => (Insert.Columns, Insert.Rows), (columns, rows) => Set(Insert.Divided(columns, rows)),
                        form.Length("Thickness", () => Insert.Thickness, v => Set(Insert with { Thickness = v }), .2), form.Length("Height", () => Insert.Height, v => Set(Insert with { Height = v }), tip: "Above the floor. 0 for the full height of the base.")),
                    form.When(() => Insert.Columns > 1, form.More("More options", form.Count("Rows in the last column", () => Insert.LastRows, v => Set(Insert with { LastRows = v }), "0 for as many as in the others")))), session.Inside, () => session.Document.Selected));
    }

    public StackPanel View { get; }
    double Depth => session.Document.SelectedBox.Depth;
    Insert Insert => session.Document.SelectedBox.Insert;
    void Set(Insert insert) => session.Execute(new ChangeBox(session.Document.SelectedBox with { Insert = insert }));
}
