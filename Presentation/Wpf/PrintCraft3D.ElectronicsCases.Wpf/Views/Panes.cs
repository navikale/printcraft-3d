using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.ElectronicsCases.Editing;
using PrintCraft3D.ElectronicsCases.Features;
using PrintCraft3D.ElectronicsCases.Features.Presets;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ElectronicsCases.Views;

/// <summary>What all panels share: the selected case, and the opening and the hole that are edited.</summary>
sealed class Selection
{
    readonly EnclosureSession session;
    int port, hole;

    public Selection(EnclosureSession session) => this.session = session;

    public Enclosure Case => session.Document.SelectedEnclosure;
    public void Set(Enclosure e) => session.Execute(new ChangeEnclosure(e));

    public int Port { get => Math.Clamp(port, 0, Math.Max(0, Case.Ports.Count - 1)); set { if (port == value) return; port = value; Changed?.Invoke(); } }
    public Port? SelectedPort => Case.Ports.Count > 0 ? Case.Ports[Port] : null;
    public void Set(Port changed) => Set(Case with { Ports = Case.Ports.Select((q, i) => i == Port ? changed : q).ToArray() });
    public void Add(Port added)
    {
        port = Case.Ports.Count;
        Set(Case with { Ports = Case.Ports.Append(added).ToArray() });
    }
    public void DeletePort() => Set(Case with { Ports = Case.Ports.Where((_, i) => i != Port).ToArray() });

    public int Hole { get => Math.Clamp(hole, 0, Math.Max(0, Case.Holes.Count - 1)); set { if (hole == value) return; hole = value; Changed?.Invoke(); } }
    public BoardHole SelectedHole => Case.Holes.Count > 0 ? Case.Holes[Hole] : new(0, 0);
    public void Set(BoardHole changed) => Set(Case with { Holes = Case.Holes.Select((h, i) => i == Hole ? changed : h).ToArray() });

    /// <summary>Another opening or hole is edited.</summary>
    public event Action? Changed;
}

/// <summary>The cases of the project, and the board in the selected one.</summary>
sealed class BoardPane
{
    readonly EnclosureSession session;
    readonly Selection selection;

    public BoardPane(EnclosureSession session, Selection selection, SettingsForm form)
    {
        (this.session, this.selection) = (session, selection);
        View = Sections.Pane(
            form.Card("Cases", List(session, form),
                Ui.ToolRow(Ui.RowTool(Icons.Add, "Add a copy of this case", () => session.Execute(new AddEnclosure())), Ui.RowTool(Icons.Left, "Move to the left", () => session.Execute(new MoveEnclosure(-1))), Ui.RowTool(Icons.Right, "Move to the right", () => session.Execute(new MoveEnclosure(1))), Ui.RowTool(Icons.Delete, "Delete case", () => session.Execute(new DeleteEnclosure()), isDangerous: true))),
            form.Top(SetButton("Use a ready-made case…", "Replace the selected case", false).Spaced(0, 0, 0, PropertyRow.Gap), SetButton("Add a ready-made case…", "Add one beside the selected case", true).Spaced(0, 0, 0, PropertyRow.Gap)),
            form.Section("Board",
                form.Text("Case name", () => It.Name, v => Set(It with { Name = v })),
                form.Count("Copies", () => It.Copies, v => Set(It with { Copies = v }), "How many of it are printed"),
                PresetMenu.Button("Choose a board…", "Gives the case the size, the holes and the openings of a board. Walls, lid and mounting stay as they are.",
                    Boards.All.Select(b => new PresetChoice(b.Name, b.Description, () => Picture(session, b.ApplyTo(new() { Name = b.Name })), () => session.Execute(new UseBoard(b)), b.Group))).Spaced(0, 0, 0, PropertyRow.Gap),
                form.Row(Length("Board width", e => e.BoardWidth, (e, v) => e with { BoardWidth = v }, .5, "From left to right, seen from above"), Length("Board depth", e => e.BoardDepth, (e, v) => e with { BoardDepth = v }, .5, "From front to back")),
                form.Row(Length("Board thickness", e => e.BoardThickness, (e, v) => e with { BoardThickness = v }, .1), Length("Height above it", e => e.Above, (e, v) => e with { Above = v }, 1, "What the highest part on the board needs, with plugs on pins")),
                form.Caption("Known boards are about as their makers draw them. Measure yours before you print, above all copies of other makers.")),
            form.Section("What holds the board",
                form.Choice("Hold", () => It.Hold, v => Set(It with { Hold = v }), v => Conflicts.Hold(It, v), (BoardHold.Screws, "Posts with screws"), (BoardHold.Pins, "Posts with pins through its holes"), (BoardHold.Clips, "Clips at its longer sides, for boards without holes")),
                form.Row(Length("Height of the posts", e => e.Standoff, (e, v) => e with { Standoff = v }, .5, "Room below the board. Pins that point down need about 10 mm."), form.When(() => It.Hold != BoardHold.Clips, Length("Hole diameter", e => e.HoleDiameter, (e, v) => e with { HoleDiameter = v }, .1, "Of the holes in the board"))  as FrameworkElement ?? new Grid()),
                form.When(() => It.Hold == BoardHold.Screws, Length("Screw size (M)", e => e.Bolt, (e, v) => e with { Bolt = v }, .5, "2.5 for M2.5")),
                form.When(() => It.Hold != BoardHold.Clips,
                    form.Entries("Hole", ProjectLimits.MostHoles, () => It.Holes.Select((h, i) => $"Hole {i + 1}:  {h.X:0.##} × {h.Y:0.##} mm").ToList(), () => selection.Hole, i => selection.Hole = i),
                    form.When(() => It.Holes.Count > 0, form.Row(form.Length("From the left", () => selection.SelectedHole.X, v => selection.Set(selection.SelectedHole with { X = v }), .1, "From the left end of the board to the middle of the hole"), form.Length("From the front", () => selection.SelectedHole.Y, v => selection.Set(selection.SelectedHole with { Y = v }), .1))),
                    form.Actions("Holes", form.Button("Add a hole", AddHole, () => It.Holes.Count < ProjectLimits.MostHoles), form.Button("Delete hole", () => Set(It with { Holes = It.Holes.Where((_, i) => i != selection.Hole).ToArray() }), () => It.Holes.Count > 0, isDangerous: true)))),
            form.Section("Printer",
                form.Row(form.Length("Bed width", () => Printer.Width, v => Set(Printer with { Width = v })), form.Length("Depth", () => Printer.Depth, v => Set(Printer with { Depth = v }))),
                form.Length("Print height", () => Printer.Height, v => Set(Printer with { Height = v })),
                form.Caption("Parts that do not fit are reported above the preview.")));

        FrameworkElement Length(string name, Func<Enclosure, double> read, Func<Enclosure, double, Enclosure> write, double step = 1, string? tip = null) => form.Length(name, () => read(It), v => Set(write(It, v)), step, tip);
    }

    void AddHole()
    {
        // At a corner that has none yet
        var corners = new BoardHole[] { new(3.5, 3.5), new(It.BoardWidth - 3.5, 3.5), new(It.BoardWidth - 3.5, It.BoardDepth - 3.5), new(3.5, It.BoardDepth - 3.5) };
        var added = corners.FirstOrDefault(c => It.Holes.All(h => Math.Abs(h.X - c.X) + Math.Abs(h.Y - c.Y) > 8)) ?? new(It.BoardWidth / 2, It.BoardDepth / 2);
        Set(It with { Holes = It.Holes.Append(added).ToArray() });
        selection.Hole = It.Holes.Count - 1;
    }

    static FrameworkElement List(EnclosureSession session, SettingsForm form) => form.Picker("Selected case", () => session.Project.Enclosures.Select(b => b.Name).ToList(), () => session.Document.Selected, session.Select);
    /// <summary>Begins a panel that belongs to the selected case.</summary>
    public static Expander Picker(EnclosureSession session, SettingsForm form) => form.Card("Selected case", List(session, form));

    Button SetButton(string text, string tip, bool isAdded) => PresetMenu.Button(text, tip, EnclosureSets.All.Select(set => new PresetChoice(set.Name, set.Description, () => Picture(session, set.Create()), () => session.Execute(new UseSet(set, isAdded)), set.Group)));
    static IReadOnlyList<PaintedMesh> Picture(EnclosureSession session, Enclosure e) => PreviewArea.Paint(PreviewScene.Create(session.Models.Build(ProjectLimits.Apply(new() { Enclosures = new[] { e } }), CancellationToken.None), PreviewMode.Exploded, null), -1).ToList();

    public StackPanel View { get; }
    Enclosure It => selection.Case;
    void Set(Enclosure e) => selection.Set(e);
    Printer Printer => session.Project.Printer;
    void Set(Printer printer) => session.Execute(new ChangePrinter(printer));
}

/// <summary>The openings of the selected case.</summary>
sealed class PortsPane
{
    static readonly (PortSide Side, string Name)[] Sides = { (PortSide.Front, "Front"), (PortSide.Back, "Back"), (PortSide.Left, "Left"), (PortSide.Right, "Right"), (PortSide.Lid, "Lid") };
    readonly Selection selection;

    public PortsPane(EnclosureSession session, Selection selection, SettingsForm form)
    {
        this.selection = selection;
        // A list that adds what is chosen. It always shows its first entry.
        var add = new ComboBox { ItemsSource = PortKinds.All.Select(k => k.Name).Prepend("Add an opening…").ToList(), SelectedIndex = 0, ToolTip = "Adds an opening at the front, with room for the plug" }.Spaced(0, 0, 0, PropertyRow.Gap);
        System.Windows.Automation.AutomationProperties.SetName(add, "Add an opening");
        add.SelectionChanged += (_, _) =>
        {
            if (add.SelectedIndex <= 0) return;
            var kind = PortKinds.All[add.SelectedIndex - 1];
            add.SelectedIndex = 0;
            var side = Port?.Side ?? PortSide.Front;
            double along = side is PortSide.Left or PortSide.Right ? It.BoardDepth : It.BoardWidth;
            selection.Add(kind.At(side, along / 2, up: side == PortSide.Lid ? It.BoardDepth / 2 : null));
        };
        form.OnRefresh(() => add.IsEnabled = It.Ports.Count < ProjectLimits.MostPorts);

        View = Sections.Pane(
            BoardPane.Picker(session, form),
            form.Section("Openings",
                add,
                form.Entries("Opening", ProjectLimits.MostPorts, () => It.Ports.Select(q => $"{q.Name}  ·  {NameOf(q.Side).ToLowerInvariant()}").ToList(), () => selection.Port, i => selection.Port = i),
                form.When(() => Port is null, form.Status("The case has no openings yet.")),
                form.When(() => Port is not null,
                    form.Actions("Opening", form.Button("Copy", () => selection.Add(The with { Along = The.Along + The.Width + 3 }), () => It.Ports.Count < ProjectLimits.MostPorts), form.Button("Delete", selection.DeletePort, isDangerous: true)),
                    form.Text("Name of the opening", () => The.Name, v => selection.Set(The with { Name = v })),
                    form.Choice("Side", () => The.Side, v => selection.Set(Moved(The, v)), Sides),
                    form.Row(Length("Along the board", q => q.Along, (q, v) => q with { Along = v }, .5, "To the middle of the opening, from the left end of the board, or from its front for the left and the right side"), form.Length("Up", () => The.Up, v => selection.Set(The with { Up = v }), .5, "To the middle of the opening, from the upper side of the board. In the lid, from the front of the board.")),
                    form.Check("Round", () => The.IsRound, on => selection.Set(The with { IsRound = on })),
                    form.Row(Length("Width", q => q.Width, (q, v) => q with { Width = v }, .5, "With room for the plug. The diameter of a round opening."), form.When(() => !The.IsRound, Length("Height", q => q.Height, (q, v) => q with { Height = v }, .5)) as FrameworkElement ?? new Grid()),
                    form.When(() => The.Side != PortSide.Lid, Length("Stands out from the board", q => q.Overhang, (q, v) => q with { Overhang = v }, .1, "How far the connector stands out from the edge. The case leaves room for it, so the board goes in from above."))),
                form.Caption("Drag the knobs in the 3D view to move the selected opening. Openings that are closer than 0.8 mm become one.")));

        FrameworkElement Length(string name, Func<Port, double> read, Func<Port, double, Port> write, double step, string? tip = null) => form.Length(name, () => read(The), v => selection.Set(write(The, v)), step, tip);
    }

    /// <summary>In the lid, the height is a distance from the front.</summary>
    Port Moved(Port q, PortSide side) => (q.Side == PortSide.Lid) == (side == PortSide.Lid) ? q with { Side = side } : q with { Side = side, Up = side == PortSide.Lid ? It.BoardDepth / 2 : Math.Min(8, It.Above / 2), Overhang = side == PortSide.Lid ? 0 : q.Overhang };
    public static string NameOf(PortSide side) => Sides.First(s => s.Side == side).Name;

    public StackPanel View { get; }
    Enclosure It => selection.Case;
    Port? Port => selection.SelectedPort;
    Port The => Port ?? new();
}

/// <summary>The walls and the lid of the selected case.</summary>
sealed class CasePane
{
    readonly Selection selection;

    public CasePane(EnclosureSession session, Selection selection, SettingsForm form)
    {
        this.selection = selection;
        View = Sections.Pane(
            BoardPane.Picker(session, form),
            form.Section("Room",
                Length("Around the board", e => e.Room, (e, v) => e with { Room = v }, .1, "Gap between the board and the walls. It is larger at sides with connectors that stand out."),
                form.Row(Length("More at the left", e => e.ExtraLeft, (e, v) => e with { ExtraLeft = v }), Length("At the right", e => e.ExtraRight, (e, v) => e with { ExtraRight = v })),
                form.Row(Length("More at the front", e => e.ExtraFront, (e, v) => e with { ExtraFront = v }), Length("At the back", e => e.ExtraBack, (e, v) => e with { ExtraBack = v })),
                form.Caption("Room for cables, a battery, a relay or a second board.")),
            form.Section("Walls",
                form.Row(Length("Walls", e => e.Wall, (e, v) => e with { Wall = v }, .2), Length("Floor", e => e.Floor, (e, v) => e with { Floor = v }, .2)),
                Length("Corner radius", e => e.CornerRadius, (e, v) => e with { CornerRadius = v }, .5, "Openings need the flat part of a wall, which begins after the corner.")),
            PatternFields.Raised(form, () => It.Pattern, v => Set(It with { Pattern = v }), "Patterns leave room for openings, hinges, latches and the mounting. Holes let warm air out.", hasHoles: true),
            form.Section("Lid",
                Length("Lid thickness", e => e.LidThickness, (e, v) => e with { LidThickness = v }, .2),
                LidFields.Hinge(form, () => It.Hinge, v => Set(It with { Hinge = v }), v => Conflicts.Hinge(It, v)),
                LidFields.Latch(form, () => It.Latch, v => Set(It with { Latch = v, IsLidScrewed = false }), v => Conflicts.Latch(It, v), name: "What closes the lid", extra: new("Screws in the corners", () => It.IsLidScrewed, () => Set(It with { IsLidScrewed = true }), () => null)),
                form.When(() => It.IsLidScrewed, Length("Screws of the lid (M)", e => e.LidBolt, (e, v) => e with { LidBolt = v }, .5, "3 for M3. They are outside of the walls, so they take no room from the board.")),
                form.When(() => It.Hinge == HingeSide.None && !It.IsLidScrewed && It.Latch.Kind != LidLatchKind.None, form.Caption("Without a hinge, there are latches at the front and the back, or at the left and the right if something is in the way."))),
            form.Section("Air",
                form.Choice("Fan on the lid", () => It.Fan, v => Set(It with { Fan = v }), v => Conflicts.Fan(It, v), ProjectLimits.Fans.Select(f => (f, f == 0 ? "None" : $"{f:0} mm")).ToArray()),
                form.Check("Holes in the floor", () => It.IsFloorVented, on => Set(It with { IsFloorVented = on }), "As large as the holes in the walls, or 4 mm"),
                form.Caption("Holes in the lid are under Top of the lid, and holes in the walls under Wall pattern.")),
            LidFields.Cards(form, () => It.Lid, v => Set(It with { Lid = v }), isVented: () => It.IsLidVented, writeVented: (v, on) => Set(It with { Lid = v, IsLidVented = on })),
            form.When(() => Conflicts.LidTop(It) is not null, form.Top(form.Caption("The openings or the fan in the lid take the place of a text, a pattern or an opening in the middle. Holes of the wall pattern go around them."))),
            form.When(() => It.Hold == BoardHold.Screws || It.IsLidScrewed, form.Section("Threads", form.Check("Threaded inserts", () => It.HasInserts, on => Set(It with { HasInserts = on }), "Holes for brass inserts that are pressed in hot, for the board and the lid. Otherwise screws cut their thread into the plastic."))));

        FrameworkElement Length(string name, Func<Enclosure, double> read, Func<Enclosure, double, Enclosure> write, double step = 1, string? tip = null) => form.Length(name, () => read(It), v => Set(write(It, v)), step, tip);
    }

    public StackPanel View { get; }
    Enclosure It => selection.Case;
    void Set(Enclosure e) => selection.Set(e);
}

/// <summary>What holds the selected case.</summary>
sealed class MountingPane
{
    readonly Selection selection;

    public MountingPane(EnclosureSession session, Selection selection, SettingsForm form)
    {
        this.selection = selection;
        ExtraMounting Extra(string name, Fixing fixing) => new(name, () => It.Fixing == fixing, () => Set(It with { Fixing = fixing }), () => Conflicts.Mounting(It, fixing));
        View = Sections.Pane(
            BoardPane.Picker(session, form),
            HookFields.Section(form, () => It.Hooks, v => Set(It with { Fixing = Fixing.Wall, Hooks = v }), v => Conflicts.Mounting(It, v),
                new[] { Extra("DIN rail of 35 mm, clip", Fixing.DinRail), Extra("Ears at the floor, for screws", Fixing.Ears), Extra("Keyholes in the floor", Fixing.FloorKeyholes) },
                form.When(() => It.Fixing is Fixing.Ears or Fixing.FloorKeyholes, form.Length("Screw diameter", () => It.Screw, v => Set(It with { Screw = v }), .5, "4 mm for common wood screws")),
                form.Caption("Hooks, pegs and the rail clip are at the back of the case. Ears and keyholes in the floor let it lie flat against a wall.")));
    }

    public StackPanel View { get; }
    Enclosure It => selection.Case;
    void Set(Enclosure e) => selection.Set(e);
}
