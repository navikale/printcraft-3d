using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.WoodworkingJigs.Editing;
using PrintCraft3D.WoodworkingJigs.Features;
using PrintCraft3D.WoodworkingJigs.Features.Presets;

namespace PrintCraft3D.WoodworkingJigs.Views;

/// <summary>The jigs of the project, and what the selected one is for.</summary>
sealed class JigPane
{
    readonly JigSession session;

    public JigPane(JigSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            form.Card("Jigs", List(session, form),
                Ui.ToolRow(Ui.RowTool(Icons.Add, "Add a copy of this jig", () => session.Execute(new AddJig())), Ui.RowTool(Icons.Left, "Move to the left", () => session.Execute(new MoveJig(-1))), Ui.RowTool(Icons.Right, "Move to the right", () => session.Execute(new MoveJig(1))), Ui.RowTool(Icons.Delete, "Delete jig", () => session.Execute(new DeleteJig()), isDangerous: true))),
            form.Top(SetButton("Use a ready-made jig…", "Replace the selected jig", false).Spaced(0, 0, 0, PropertyRow.Gap), SetButton("Add a ready-made jig…", "Add one beside the selected jig", true).Spaced(0, 0, 0, PropertyRow.Gap)),
            form.Section("Name and copies",
                form.Text("Name", () => It.Name, v => Set(It with { Name = v })),
                form.Count("Copies", () => It.Copies, v => Set(It with { Copies = v }), "How many of it are printed")),

            When(j => j.Kind == JigKind.Dowels, form.Section("Joint",
                form.Choice("Boards meet", () => It.Joint, v => Set(It with { Joint = v }), (DowelJoint.Edge, "Edge to edge, as a panel"), (DowelJoint.Corner, "At a corner"), (DowelJoint.Tee, "As a T, such as a shelf in a side")),
                Length("Board thickness", j => j.Board, (j, v) => j with { Board = v }, .1, "Measure it. Plywood is often thinner than its name."),
                Length("From the outer face", j => j.DowelOffset, (j, v) => j with { DowelOffset = v }, .5, "To the middle of the dowels. 0 for the middle of the board."),
                form.Caption("The guide for the end goes over the board, and the one for the face on its neighbor. Put both against the same side edge, with the outer face to the back of the end guide."))),

            When(j => j.Kind == JigKind.Hardware, form.Section("Hardware",
                form.Choice("For", () => It.Hardware.Kind, v => Set(It.Hardware with { Kind = v }), (HardwareKind.Knob, "Knob, one hole"), (HardwareKind.Handle, "Handle, two holes"), (HardwareKind.HingeCup, "Hinge cup"), (HardwareKind.MountingPlate, "Mounting plate of a hinge")),
                When(j => j.Hardware.Kind == HardwareKind.Handle,
                    Hard("Between the screws", h => h.Spacing, (h, v) => h with { Spacing = v }, 1, "Such as 96, 128 or 160 mm"),
                    form.Check("Upright", () => It.Hardware.IsUpright, on => Set(It.Hardware with { IsUpright = on }), "Along the side edge instead of the front edge")),
                When(j => j.Hardware.Kind == HardwareKind.HingeCup,
                    form.Row(Hard("Cup diameter", h => h.Cup, (h, v) => h with { Cup = v }, 1), Hard("From the edge", h => h.CupEdge, (h, v) => h with { CupEdge = v }, .5, "From the edge of the door to the cup, 3 to 6 mm for most hinges")),
                    form.Row(Hard("Between the screws", h => h.CupScrews, (h, v) => h with { CupScrews = v }, .5), Hard("Screws further back", h => h.CupScrewsBack, (h, v) => h with { CupScrewsBack = v }, .5, "Than the middle of the cup")),
                    form.Caption("The jig marks the middle of the cup for the point of the bit. Drill the cup itself without the jig, at a drill press if you can.")),
                When(j => j.Hardware.Kind == HardwareKind.MountingPlate, form.Caption("The screws are 32 mm apart, as in the 32 mm system. Most plates are 37 mm from the front.")))),

            When(j => j.Kind == JigKind.Router, form.Section("What is cut",
                form.Choice("Shape", () => It.Router.Shape, v => Set(It.Router with { Shape = v }), (RouterShape.Rectangle, "Rectangle"), (RouterShape.Circle, "Circle"), (RouterShape.Slot, "Slot with round ends"), (RouterShape.Polygon, "Polygon"), (RouterShape.Corner, "Rounded corner of a board")),
                form.Choice("Router goes", () => It.Router.Use, v => Set(It.Router with { Use = v }), v => Conflicts.Use(It, v), (RouterUse.Opening, "Inside an opening"), (RouterUse.Around, "Around the template"), (RouterUse.Inlay, "Both, for an inlay")),
                When(j => j.Router.Shape is RouterShape.Rectangle or RouterShape.Slot, form.Row(Cut("Width", r => r.Width, (r, v) => r with { Width = v }, 1), Cut("Depth", r => r.Depth, (r, v) => r with { Depth = v }, 1))),
                When(j => j.Router.Shape == RouterShape.Circle, Cut("Diameter", r => r.Width, (r, v) => r with { Width = v }, 1)),
                When(j => j.Router.Shape == RouterShape.Polygon, form.Row(form.Count("Sides", () => It.Router.Sides, v => Set(It.Router with { Sides = v }), "3 to 12"), Cut("Size", r => r.Width, (r, v) => r with { Width = v }, 1, "Twice from the middle to a side"))),
                When(j => j.Router.Shape is RouterShape.Rectangle or RouterShape.Polygon or RouterShape.Corner, Cut("Corner radius", r => r.Radius, (r, v) => r with { Radius = v }, .5, "Corners on the inside have at least the radius of the bit")),
                form.Caption("Type the size of what you want in the wood. The template is worked out from it."))),
            When(j => j.Kind == JigKind.Router, form.Section("Bit and guide",
                form.Row(Cut("Bit diameter", r => r.Bit, (r, v) => r with { Bit = v }, .1), Cut("Guide diameter", r => r.Guide, (r, v) => r with { Guide = v }, .1, "Outside of the guide bushing, or the bearing of the bit. As large as the bit for flush trim bits.")),
                form.Button("Bearing as large as the bit", () => Set(It.Router with { Guide = It.Router.Bit }), () => It.Router.Guide > It.Router.Bit + .005),
                form.Caption("The guide has to be as large as the bit or larger. A bushing reaches down into the template, so the plate must be thicker than it is long."))),

            When(j => j.Kind == JigKind.Setup, form.Section("Blocks",
                form.Choice("Kind", () => It.Setup.Kind, v => Set(It.Setup with { Kind = v, Length = v == It.Setup.Kind ? It.Setup.Length : v switch { SetupKind.Stairs => 14, SetupKind.Spacers => 60, _ => 80 } }), (SetupKind.Stairs, "Stairs, for heights"), (SetupKind.Spacers, "Spacers, one for each size"), (SetupKind.Wedge, "Wedge, for an angle")),
                When(j => j.Setup.Kind != SetupKind.Wedge,
                    form.Row(Block("First size", s => s.First, (s, v) => s with { First = v }, .5), Block("Step", s => s.Step, (s, v) => s with { Step = v }, .5)),
                    form.Count("Sizes", () => It.Setup.Count, v => Set(It.Setup with { Count = v }), "1 to 24")),
                When(j => j.Setup.Kind == SetupKind.Wedge, form.Count("Angle (°)", () => (int)Math.Round(It.Setup.Angle), v => Set(It.Setup with { Angle = v }), "1 to 80")),
                form.Row(Block("Length", s => s.Length, (s, v) => s with { Length = v }, 1, "Of each step, or of the block"), Block("Width", s => s.Width, (s, v) => s with { Width = v }, 1)),
                form.Caption("Check printed blocks with calipers before you rely on them. Unplug a machine before you set it up."))),

            When(j => j.Kind == JigKind.PocketHoles, form.Section("Pocket holes",
                form.Row(Pock("Router base", p => p.Base, (p, v) => p with { Base = v }, 1, "Diameter or width of the base of the router"), Pock("Bit diameter", p => p.Bit, (p, v) => p with { Bit = v }, .1, "A straight bit, a little wider than the head of the screw")),
                Length("Board thickness", j => j.Board, (j, v) => j with { Board = v }, .1, "The screw leaves the end of the board in its middle"),
                form.Count("Angle (°)", () => (int)Math.Round(It.Pocket.Angle), v => Set(It.Pocket with { Angle = v }), "5 to 20. Flat angles make a longer jig."),
                Pock("From the end", p => p.Distance, (p, v) => p with { Distance = v }, .5, "Wood between the end of the board and the pocket"),
                form.Row(Length("Clamping rims", j => j.Margin, (j, v) => j with { Margin = v }, 1, "Room for clamps at both sides of the router"), Length("Stop height", j => j.Fence.Height, (j, v) => j with { Fence = j.Fence with { Height = v } }, 1, "How far it reaches down at the end of the board")),
                form.Check("Notches at the ends", () => It.HasMarks, on => Set(It with { HasMarks = on }), "They show the middle of the pocket"),
                form.Caption("The text above the preview says how far the bit stands out. Clamp the jig, and push the router down to the stop. It prints standing on its front."))),

            When(j => j.Kind == JigKind.Panels, form.Section("Panels",
                form.Choice("Panels meet", () => It.Holder.Joint, v => Set(It.Holder with { Joint = v }), (PanelJoint.Corner, "At a corner"), (PanelJoint.Tee, "As a T"), (PanelJoint.Cross, "As a cross")),
                form.Row(Length("Board thickness", j => j.Board, (j, v) => j with { Board = v }, .1, "Measure it. Plywood is often thinner than its name."), Hold("Play", h => h.Play, (h, v) => h with { Play = v }, .05, "More is looser")),
                form.Row(Hold("Arm length", h => h.Arm, (h, v) => h with { Arm = v }, 1, "From the corner along each panel"), Hold("Grip depth", h => h.Height, (h, v) => h with { Height = v }, 1, "How far it reaches over the panels")),
                Hold("Wall thickness", h => h.Wall, (h, v) => h with { Wall = v }, .5),
                form.Check("Window", () => It.Holder.HasWindow, on => Set(It.Holder with { HasWindow = on }), "An opening above the joint, to see it"),
                form.Check("Clamping levers", () => It.Holder.HasLever, on => Set(It.Holder with { HasLever = on }), "They press the panels to the inner walls. Each turns on an M4 screw.", () => Conflicts.Lever(It)))),

            When(j => j.Kind == JigKind.Fronts, form.Section("Fronts",
                form.Row(Clip("Gap", f => f.Gap, (f, v) => f with { Gap = v }, .5, "Between two drawer fronts"), Length("Front thickness", j => j.Board, (j, v) => j with { Board = v }, .1)),
                form.Row(Clip("Length", f => f.Length, (f, v) => f with { Length = v }, 1, "Along the side edges"), Clip("Reach", f => f.Reach, (f, v) => f with { Reach = v }, 1, "From the side edge onto the fronts")),
                form.Row(Clip("Wall thickness", f => f.Wall, (f, v) => f with { Wall = v }, .2), Clip("Play", f => f.Play, (f, v) => f with { Play = v }, .05)),
                form.Check("Wall at the back", () => It.Front.HasBack, on => Set(It.Front with { HasBack = on }), "Holds by itself, but needs room behind the fronts"))),

            When(j => j.Kind == JigKind.Clamping, form.Section("Corner",
                form.Choice("Shape", () => It.Clamp.Kind, v => Set(It.Clamp with { Kind = v }), (ClampKind.Square, "Square with an opening"), (ClampKind.Blocks, "Two blocks for one clamp")),
                form.Count("Angle (°)", () => (int)Math.Round(It.Clamp.Angle), v => Set(It.Clamp with { Angle = v }), "Between the boards, 30 to 150"),
                form.Row(Length("Side length", j => j.Clamp.Length, (j, v) => j with { Clamp = j.Clamp with { Length = v } }, 1, "Along each board"), Length("Thickness", j => j.Thickness, (j, v) => j with { Thickness = v }, 1)),
                When(j => j.Clamp.Kind == ClampKind.Square, Length("Rim", j => j.Margin, (j, v) => j with { Margin = v }, 1, "Material around the opening. Clamps have to reach over it and the board.")),
                When(j => j.Clamp.Kind == ClampKind.Blocks, Length("Board thickness", j => j.Board, (j, v) => j with { Board = v }, .5, "Only for the preview. The blocks fit boards of any thickness.")))),

            When(j => j.Kind == JigKind.RadiusGauge, form.Section("Gauge",
                form.Choice("Wings", () => It.Gauge.IsNarrow, v => Set(It.Gauge with { IsNarrow = v }), (false, "90°, radius = depth x 2.414"), (true, "60°, radius = depth")),
                Cali("Largest radius", g => g.Largest, (g, v) => g with { Largest = v }, 1, "Sets how long the wings are"),
                form.Caption("The curve has to go around by 90° or more, or by 120° for wings of 60°. Only for curves that bulge out."))),
            When(j => j.Kind == JigKind.RadiusGauge, form.Section("Caliper",
                form.Row(Cali("Beam width", g => g.Beam, (g, v) => g with { Beam = v }, .1, "Of the long bar, at the end where the depth rod comes out"), Cali("Thickness", g => g.Thickness, (g, v) => g with { Thickness = v }, .1, "Of the bar")),
                form.Row(Cali("Rod width", g => g.Rod, (g, v) => g with { Rod = v }, .1, "Of the depth rod"), Cali("Off the middle", g => g.RodOffset, (g, v) => g with { RodOffset = v }, .1, "How far the middle of the rod is to the right of the middle of the bar, seen from the side with the label. Negative for the left.")),
                form.Row(Cali("Sleeve length", g => g.Sleeve, (g, v) => g with { Sleeve = v }, 1), Cali("Play", g => g.Play, (g, v) => g with { Play = v }, .05, "More is looser")),
                form.Check("Test piece", () => It.HasTest, on => Set(It with { HasTest = on }), "A short sleeve, to try the fit first"))),

            When(j => j.Kind is JigKind.Panels or JigKind.Fronts or JigKind.Clamping, form.Section("Drill guide",
                form.Check("Holes for the joint", () => It.Holes.IsOn, on => Set(It with { Holes = It.Holes with { IsOn = on } }), "Guides a drill through one panel into the middle of the next, while the holder keeps them square", () => Conflicts.Holes(It)),
                When(j => !j.IsDrilled && j.IsGuide,
                    form.Row(form.Count("Holes", () => It.Holes.Count, v => Set(It with { Holes = It.Holes with { Count = v } }), "1 to 6"), Joint("Apart", h => h.Spacing, (h, v) => h with { Spacing = v }, 1)),
                    form.Row(Joint("From the edge", h => h.First, (h, v) => h with { First = v }, 1, "From the edges under the holder to the first hole"), Joint("Guide length", h => h.Guide, (h, v) => h with { Guide = v }, 1, "Longer guides keep the drill straighter")),
                    Bore("Depth in the next", "In the second panel. The text above the preview says where the stop on the drill goes."),
                    When(j => j.Drill.HasInsert, form.Caption("The hole for an insert goes through the first panel too. Use a bolt with a wide head or a washer there."))))),
            When(j => j.IsDrilled, form.Section("Holes",
                Bore("Hole depth", "In the wood. The text above the preview says where the stop on the drill goes."),
                When(j => j.Kind is JigKind.Drill or JigKind.ShelfPins or JigKind.Dowels, form.Row(form.Count("Holes in a row", () => It.Drill.Columns, v => Set(It.Drill with { Columns = v })), Drill("Apart", d => d.SpacingX, (d, v) => d with { SpacingX = v }, 1, "From the middle of one hole to the next"))),
                When(j => j.Kind == JigKind.Drill,
                    form.Row(form.Count("Rows", () => It.Drill.Rows, v => Set(It.Drill with { Rows = v })), Drill("Rows apart", d => d.SpacingY, (d, v) => d with { SpacingY = v }, 1)),
                    form.Count("Lean (°)", () => (int)Math.Round(It.Drill.Angle), v => Set(It.Drill with { Angle = v }), "-45 to 45. Positive angles lean away from the front edge.")),
                form.Check("Test piece", () => It.HasTest, on => Set(It with { HasTest = on }), "A small block with the same hole, to try the fit first", () => Conflicts.Test(It)),
                When(j => j.Kind == JigKind.ShelfPins, form.Caption("The index pin goes through the first hole of the jig into the last one that you drilled, to go on with the row.")))),

            form.Section("Printer",
                form.Row(form.Length("Bed width", () => Printer.Width, v => Set(Printer with { Width = v })), form.Length("Depth", () => Printer.Depth, v => Set(Printer with { Depth = v }))),
                form.Length("Print height", () => Printer.Height, v => Set(Printer with { Height = v })),
                form.Caption("Plates that are too long are cut between the holes. Parts that do not fit are reported above the preview.")));

        // The same for every jig that guides a drill.
        UIElement Bore(string depth, string tip) => Ui.Stack(
            When(j => !j.Drill.HasInsert || Conflicts.Insert(j) is not null, form.Row(Drill("Drill diameter", d => d.Bit, (d, v) => d with { Bit = v }, .1), Drill(depth, d => d.Depth, (d, v) => d with { Depth = v }, 1, tip))),
            form.Check("Metal inserts in the wood", () => It.Drill.HasInsert, on => Set(It.Drill with { HasInsert = on }), "Holes get the size for threaded inserts, or for inserts of shelf pins", () => Conflicts.Insert(It)),
            When(j => j.Drill.HasInsert && Conflicts.Insert(j) is null,
                form.Row(Drill("Hole for it", d => d.Insert, (d, v) => d with { Insert = v }, .1, "The drill that the maker of the insert names, not the outside of its thread"), Drill("Insert length", d => d.InsertLength, (d, v) => d with { InsertLength = v }, .5, "Holes are 1 mm deeper"))),
            form.Check("Metal sleeves in the jig", () => It.Drill.HasSleeve, on => Set(It.Drill with { HasSleeve = on }), "Sleeves of steel guide the drill, which does not wear them out"),
            When(j => j.Drill.HasSleeve,
                form.Row(Drill("Sleeve outside", d => d.Sleeve, (d, v) => d with { Sleeve = v }, .1, "Its inside is as wide as the drill"), Drill("Sleeve length", d => d.SleeveLength, (d, v) => d with { SleeveLength = v }, 1, "0 if it ends with the jig. The stop on the drill is worked out for a sleeve that stands out.")),
                form.When(() => Conflicts.Sleeve(It) is not null, form.Status("The sleeve has to be larger than the drill by 1 mm or more. Holes are for the drill itself."))),
            form.Length("Add to holes", () => Printer.HoleExtra, v => Set(Printer with { HoleExtra = v }), .05, "Printed holes come out small. This is added to the diameter of all holes in the project."));
        UIElement When(Func<Jig, bool> condition, params UIElement[] content) => form.When(() => condition(It), content);
        FrameworkElement Length(string name, Func<Jig, double> read, Func<Jig, double, Jig> write, double step, string? tip = null) => form.Length(name, () => read(It), v => Set(write(It, v)), step, tip);
        FrameworkElement Drill(string name, Func<Drilling, double> read, Func<Drilling, double, Drilling> write, double step, string? tip = null) => Length(name, j => read(j.Drill), (j, v) => j with { Drill = write(j.Drill, v) }, step, tip);
        FrameworkElement Hard(string name, Func<Hardware, double> read, Func<Hardware, double, Hardware> write, double step, string? tip = null) => Length(name, j => read(j.Hardware), (j, v) => j with { Hardware = write(j.Hardware, v) }, step, tip);
        FrameworkElement Cut(string name, Func<Routing, double> read, Func<Routing, double, Routing> write, double step, string? tip = null) => Length(name, j => read(j.Router), (j, v) => j with { Router = write(j.Router, v) }, step, tip);
        FrameworkElement Pock(string name, Func<Pocket, double> read, Func<Pocket, double, Pocket> write, double step, string? tip = null) => Length(name, j => read(j.Pocket), (j, v) => j with { Pocket = write(j.Pocket, v) }, step, tip);
        FrameworkElement Joint(string name, Func<JointHoles, double> read, Func<JointHoles, double, JointHoles> write, double step, string? tip = null) => Length(name, j => read(j.Holes), (j, v) => j with { Holes = write(j.Holes, v) }, step, tip);
        FrameworkElement Hold(string name, Func<Holder, double> read, Func<Holder, double, Holder> write, double step, string? tip = null) => Length(name, j => read(j.Holder), (j, v) => j with { Holder = write(j.Holder, v) }, step, tip);
        FrameworkElement Clip(string name, Func<FrontSpacer, double> read, Func<FrontSpacer, double, FrontSpacer> write, double step, string? tip = null) => Length(name, j => read(j.Front), (j, v) => j with { Front = write(j.Front, v) }, step, tip);
        FrameworkElement Cali(string name, Func<Gauge, double> read, Func<Gauge, double, Gauge> write, double step, string? tip = null) => Length(name, j => read(j.Gauge), (j, v) => j with { Gauge = write(j.Gauge, v) }, step, tip);
        FrameworkElement Block(string name, Func<Setup, double> read, Func<Setup, double, Setup> write, double step, string? tip = null) => Length(name, j => read(j.Setup), (j, v) => j with { Setup = write(j.Setup, v) }, step, tip);
    }

    static FrameworkElement List(JigSession session, SettingsForm form) => form.Picker("Selected jig", () => session.Project.Jigs.Select(b => b.Name).ToList(), () => session.Document.Selected, session.Select);
    /// <summary>Begins a panel that belongs to the selected jig.</summary>
    public static Expander Picker(JigSession session, SettingsForm form) => form.Card("Selected jig", List(session, form));

    Button SetButton(string text, string tip, bool isAdded) => PresetMenu.Button(text, tip, JigSets.All.Select(set => new PresetChoice(set.Name, set.Description, () => Picture(set), () => session.Execute(new UseSet(set, isAdded)), set.Group)));
    IReadOnlyList<PaintedMesh> Picture(JigSet set) => PreviewArea.Paint(PreviewScene.Create(session.Models.Build(ProjectLimits.Apply(new() { Jigs = new[] { set.Create() } }), CancellationToken.None), PreviewMode.Jig, null), -1).ToList();

    public StackPanel View { get; }
    Jig It => session.Document.SelectedJig;
    void Set(Jig jig) => session.Execute(new ChangeJig(jig));
    void Set(Drilling drill) => Set(It with { Drill = drill });
    void Set(Hardware hardware) => Set(It with { Hardware = hardware });
    void Set(Routing router) => Set(It with { Router = router });
    void Set(Setup setup) => Set(It with { Setup = setup });
    void Set(Pocket pocket) => Set(It with { Pocket = pocket });
    void Set(Holder holder) => Set(It with { Holder = holder });
    void Set(FrontSpacer front) => Set(It with { Front = front });
    void Set(Clamping clamp) => Set(It with { Clamp = clamp });
    void Set(Gauge gauge) => Set(It with { Gauge = gauge });
    Printer Printer => session.Project.Printer;
    void Set(Printer printer) => session.Execute(new ChangePrinter(printer));
}

/// <summary>The plate of the selected jig, how it lies on the board, and what is written on it.</summary>
sealed class PlatePane
{
    readonly JigSession session;

    public PlatePane(JigSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            JigPane.Picker(session, form),
            When(j => j.IsPlate, form.Section("Plate",
                form.Row(Length("Plate thickness", j => j.Thickness, (j, v) => j with { Thickness = v }, 1, "More guides a drill better"), Length("Margin", j => j.Margin, (j, v) => j with { Margin = v }, 1, "Material around the holes or the opening")),
                Length("Corner radius", j => j.CornerRadius, (j, v) => j with { CornerRadius = v }, .5),
                When(j => j.Kind == JigKind.Router, form.Check("Screw holes", () => It.Router.HasScrews, on => Set(It with { Router = It.Router with { HasScrews = on } }), "To screw the template to the wood"),
                    When(j => j.Router.HasScrews, Length("Screw diameter", j => j.Router.Screw, (j, v) => j with { Router = j.Router with { Screw = v } }, .5))))),
            When(j => j.IsPlate, form.Section("On the board",
                form.Choice("Stops", () => It.FenceUsed, v => Set(It.Fence with { Kind = v }), v => Conflicts.Fence(It, v), (FenceKind.None, "None, line up the notches"), (FenceKind.Front, "At the front edge"), (FenceKind.Corner, "At the front and the side edge")),
                When(j => j.FenceUsed != FenceKind.None && j.Kind != JigKind.Dowels && !IsCup(j), Stop("From the front edge", f => f.Front, (f, v) => f with { Front = v }, .5, "To the middle of the first row, or to the shape that is cut")),
                When(j => j.FenceUsed == FenceKind.Corner,
                    Stop("From the side edge", f => f.Side, (f, v) => f with { Side = v }, .5, "To the middle of the first hole, or to the shape that is cut"),
                    form.Check("Mirrored", () => It.Fence.IsMirrored, on => Set(It.Fence with { IsMirrored = on }), "For the other side of a door or a cabinet")),
                When(j => j.FenceUsed != FenceKind.None || j.Router.Shape == RouterShape.Corner, form.Row(Stop("Stop height", f => f.Height, (f, v) => f with { Height = v }, 1, "How far it reaches down at the edge"), Stop("Stop thickness", f => f.Thickness, (f, v) => f with { Thickness = v }, 1))),
                When(j => j.Kind != JigKind.Dowels, Length("Board thickness", j => j.Board, (j, v) => j with { Board = v }, .5)),
                form.Check("Notches at the edges", () => It.HasMarks, on => Set(It with { HasMarks = on }), "They show the middle of each hole or opening, to line it up with a pencil mark"))),
            form.Section("Label",
                form.Check("Sizes on the jig", () => It.HasLabel, on => Set(It with { HasLabel = on }), "Cut 0.6 mm into the surface"),
                When(j => j.HasLabel && j.Kind != JigKind.Setup, form.Text("Text", () => It.Label, v => Set(It with { Label = v }), "Empty for the sizes of the jig")),
                form.Check("In inches", () => It.IsInch, on => Set(It with { IsInch = on }), "As fractions, such as 23/32"),
                form.Caption("This changes what is written on the jig. The unit of the fields is under View in the menu.")),
            When(j => j.IsPlate, form.Section("Pieces",
                form.Status("Plates that are longer than the printer are cut between the holes."),
                JointFields.Pieces(form, () => (It.Split.IsGlued, It.Split.Link, It.Split.Joints), (isGlued, link, count) => Set(It with { Split = new() { IsGlued = isGlued, Link = link, Joints = count } })))));

        static bool IsCup(Jig j) => j.Kind == JigKind.Hardware && j.Hardware.Kind == HardwareKind.HingeCup;
        UIElement When(Func<Jig, bool> condition, params UIElement[] content) => form.When(() => condition(It), content);
        FrameworkElement Length(string name, Func<Jig, double> read, Func<Jig, double, Jig> write, double step, string? tip = null) => form.Length(name, () => read(It), v => Set(write(It, v)), step, tip);
        FrameworkElement Stop(string name, Func<Fence, double> read, Func<Fence, double, Fence> write, double step, string? tip = null) => Length(name, j => read(j.Fence), (j, v) => j with { Fence = write(j.Fence, v) }, step, tip);
    }

    public StackPanel View { get; }
    Jig It => session.Document.SelectedJig;
    void Set(Jig jig) => session.Execute(new ChangeJig(jig));
    void Set(Fence fence) => Set(It with { Fence = fence });
}
