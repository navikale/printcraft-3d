using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.Geometry;
using PrintCraft3D.HoseAdapters.Editing;
using PrintCraft3D.HoseAdapters.Features;
using PrintCraft3D.HoseAdapters.Features.Presets;

namespace PrintCraft3D.HoseAdapters.Views;

/// <summary>The adapters of the project, and what is between the ends of the selected one.</summary>
sealed class AdapterPane
{
    readonly AdapterSession session;

    public AdapterPane(AdapterSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            form.Card("Adapters", List(session, form),
                Ui.ToolRow(Ui.RowTool(Icons.Add, "Add a copy of this adapter", () => session.Execute(new AddAdapter())), Ui.RowTool(Icons.Left, "Move to the left", () => session.Execute(new MoveAdapter(-1))), Ui.RowTool(Icons.Right, "Move to the right", () => session.Execute(new MoveAdapter(1))), Ui.RowTool(Icons.Delete, "Delete adapter", () => session.Execute(new DeleteAdapter()), isDangerous: true))),
            form.Top(SetButton("Use a ready-made adapter…", "Replace the selected adapter", false).Spaced(0, 0, 0, PropertyRow.Gap), SetButton("Add a ready-made adapter…", "Add one beside the selected adapter", true).Spaced(0, 0, 0, PropertyRow.Gap)),
            form.Section("Adapter",
                form.Text("Name", () => It.Name, v => Set(It with { Name = v })),
                form.Count("Copies", () => It.Copies, v => Set(It with { Copies = v }), "How many of it are printed"),
                form.Length("Walls", () => It.Wall, v => Set(It with { Wall = v }), .2),
                form.Button("Swap the ends", () => Set(It with { Below = It.Above, Above = It.Below }))),
            form.Section("Between the ends",
                form.Length("Length", () => It.Middle, v => Set(It with { Middle = v }), tip: "From one end to the other. It is longer if a slope of 45° needs it."),
                form.Count("Bend (°)", () => (int)Math.Round(It.Bend), v => Set(It with { Bend = v }), "0 to 90. Up to 45, it prints without supports."),
                form.When(() => It.Bend > 0, form.Length("Radius of the bend", () => It.BendRadius, v => Set(It with { BendRadius = v }), tip: "Of the middle of the pipe"))),
            form.Section("Printer",
                form.Row(form.Length("Bed width", () => Printer.Width, v => Set(Printer with { Width = v })), form.Length("Depth", () => Printer.Depth, v => Set(Printer with { Depth = v }))),
                form.Length("Print height", () => Printer.Height, v => Set(Printer with { Height = v })),
                form.Caption("Parts that do not fit are reported above the preview.")));
    }

    static FrameworkElement List(AdapterSession session, SettingsForm form) => form.Picker("Selected adapter", () => session.Project.Adapters.Select(b => b.Name).ToList(), () => session.Document.Selected, session.Select);
    /// <summary>Begins a panel that belongs to the selected adapter.</summary>
    public static Expander Picker(AdapterSession session, SettingsForm form) => form.Card("Selected adapter", List(session, form));

    Button SetButton(string text, string tip, bool isAdded) => PresetMenu.Button(text, tip, AdapterSets.All.Select(set => new PresetChoice(set.Name, set.Description, () => Picture(set), () => session.Execute(new UseSet(set, isAdded)), set.Group)));
    IReadOnlyList<PaintedMesh> Picture(AdapterSet set) => PreviewArea.Paint(PreviewScene.Create(session.Models.Build(ProjectLimits.Apply(new() { Adapters = new[] { set.Create() } }), CancellationToken.None), PreviewMode.Adapter, null), -1).ToList();

    public StackPanel View { get; }
    Adapter It => session.Document.SelectedAdapter;
    void Set(Adapter adapter) => session.Execute(new ChangeAdapter(adapter));
    Printer Printer => session.Project.Printer;
    void Set(Printer printer) => session.Execute(new ChangePrinter(printer));
}

/// <summary>One end of the selected adapter.</summary>
sealed class EndPane
{
    static readonly (EndKind, string)[] Kinds =
    {
        (EndKind.Over, "Sleeve, goes over a pipe"), (EndKind.Into, "Tube, goes into a hose or a pipe"), (EndKind.Barb, "Barbs, for a soft hose"), (EndKind.ThreadOutside, "Thread, outside"), (EndKind.ThreadInside, "Thread, inside"), (EndKind.Flange, "Flange with screws"), (EndKind.Open, "Open, such as a nozzle or a funnel")
    };
    static readonly (ThreadSize, string)[] Sizes =
    {
        (ThreadSize.Pipe14, "G 1/4, pipe"), (ThreadSize.Pipe38, "G 3/8, pipe"), (ThreadSize.Pipe12, "G 1/2, pipe and shower"), (ThreadSize.Pipe34, "G 3/4, pipe and faucet"), (ThreadSize.Pipe1, "G 1, pipe"),
        (ThreadSize.Garden, "3/4 in garden hose, North America"), (ThreadSize.Bottle, "Bottle for soft drinks, PCO 1881"), (ThreadSize.Custom, "Other measures")
    };

    readonly AdapterSession session;
    readonly bool isAbove;

    public EndPane(AdapterSession session, SettingsForm form, bool isAbove)
    {
        (this.session, this.isAbove) = (session, isAbove);
        View = Sections.Pane(
            AdapterPane.Picker(session, form),
            form.Section(isAbove ? "Upper end" : "Lower end",
                form.Choice("Type", () => It.Kind, v => Set(It with { Kind = v }), Kinds),
                When(e => e.IsThread,
                    form.Choice("Thread", () => It.Thread, v => Set(It with { Thread = v }), Sizes),
                    When(e => e.Thread == ThreadSize.Custom,
                        Length("Thread diameter", e => e.Size, (e, v) => e with { Size = v }, .1, "Over the crests of the outside thread"),
                        form.Row(Length("Pitch", e => e.Pitch, (e, v) => e with { Pitch = v }, .1, "From one turn to the next, divided by the starts"), Length("Thread depth", e => e.ThreadDepth, (e, v) => e with { ThreadDepth = v }, .1)),
                        form.Count("Starts", () => It.Starts, v => Set(It with { Starts = v }), "1 to 6. More starts need fewer turns."))),
                When(e => !e.IsThread, form.Choice("Shape", () => It.Form, v => Set(It with { Shape = v }), v => Conflicts.Shape(It, v), (EndShape.Round, "Round"), (EndShape.Oval, "Oval"), (EndShape.Rectangle, "Rectangle"))),
                When(e => !e.IsThread && e.Form == EndShape.Round,
                    When(e => e.Kind == EndKind.Over, Length("Outside of the pipe", e => e.Size, (e, v) => e with { Size = v }, .1, "Measure the pipe or the nozzle that goes into this end")),
                    When(e => e.Kind is EndKind.Into or EndKind.Barb, Length("Inside of the hose", e => e.Size, (e, v) => e with { Size = v }, .1, "Measure the opening that this end goes into")),
                    When(e => e.Kind is EndKind.Flange or EndKind.Open, Length("Opening", e => e.Size, (e, v) => e with { Size = v }, .5, "Diameter of the opening"))),
                When(e => e.Form != EndShape.Round,
                    form.Row(Length("Width", e => e.Size, (e, v) => e with { Size = v }, .5, "Of the pipe for a sleeve, and of the opening otherwise"), Length("Depth", e => e.Depth, (e, v) => e with { Depth = v }, .5)),
                    When(e => e.Form == EndShape.Rectangle, Length("Corner radius", e => e.CornerRadius, (e, v) => e with { CornerRadius = v }, .5))),
                Length("Length of the end", e => e.Length, (e, v) => e with { Length = v }, 1, "How far it reaches over or into the other part")),
            When(e => e.Kind is EndKind.Over or EndKind.Into or EndKind.ThreadInside or EndKind.ThreadOutside, form.Section("Fit",
                Length("Clearance", e => e.Play, (e, v) => e with { Play = v }, .05, "Gap all around. Less holds tighter."),
                When(e => !e.IsThread,
                    Length("Taper", e => e.Taper, (e, v) => e with { Taper = v }, .1, "How much the diameter changes up to the tip, so that the end jams. Vacuum cleaners have about 0.6 mm."),
                    form.Count("Steps", () => It.Steps, v => Set(It with { Steps = v }), "Up to 6 sizes in one end"),
                    When(e => e.Steps > 1, Length("Size of a step", e => e.Step, (e, v) => e with { Step = v }, .5, "The diameter changes by this much with each step: a tube gets smaller to its tip, and a sleeve wider."))),
                form.Caption("Measure both parts with calipers, and print a short ring first: make the length 5 mm."))),
            When(e => e.Kind == EndKind.Barb, form.Section("Barbs", form.Count("Barbs", () => It.Barbs, v => Set(It with { Barbs = v }), "1 to 10"), form.Caption("They press into the hose by some tenths of a millimeter. A hose clamp behind the first one holds it."))),
            When(e => e.Kind == EndKind.ThreadInside, form.Section("Grip",
                form.Choice("Grip at the side", () => It.Grip, v => Set(It with { Grip = v }), LidFields.Grips),
                When(e => e.Grip != LidGrip.Smooth, form.Count("Repeats", () => It.GripCount, v => Set(It with { GripCount = v }), "All around")))),
            When(e => e.Kind == EndKind.Flange, form.Section("Flange",
                form.Check("Square", () => It.IsPlateSquare, on => Set(It with { IsPlateSquare = on }), "As on fans. Otherwise it is round."),
                form.Row(Length("Flange size", e => e.PlateSize, (e, v) => e with { PlateSize = v }, 1, "Diameter or width"), Length("Flange thickness", e => e.Plate, (e, v) => e with { Plate = v }, .5)),
                form.Row(form.Count("Screws", () => It.Screws, v => Set(It with { Screws = v }), "Square flanges have 4 or none"), Length("Screw size (M)", e => e.Screw, (e, v) => e with { Screw = v }, .5)),
                Length("Screws apart", e => e.Spacing, (e, v) => e with { Spacing = v }, .5, "Diameter of the circle they are on, or the distance between neighbors on a square flange"),
                form.Caption("Fans of 40, 60, 80, 92, 120 and 140 mm have screws 32, 50, 71.5, 82.5, 105 and 124.5 mm apart."))));

        UIElement When(Func<End, bool> condition, params UIElement[] content) => form.When(() => condition(It), content);
        FrameworkElement Length(string name, Func<End, double> read, Func<End, double, End> write, double step, string? tip = null) => form.Length(name, () => read(It), v => Set(write(It, v)), step, tip);
    }

    public StackPanel View { get; }
    Adapter Adapter => session.Document.SelectedAdapter;
    End It => isAbove ? Adapter.Above : Adapter.Below;
    void Set(End end) => session.Execute(new ChangeAdapter(isAbove ? Adapter with { Above = end } : Adapter with { Below = end }));
}
