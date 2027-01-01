using PrintCraft3D.Geometry;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PrintCraft3D.StackableBins.Editing;
using PrintCraft3D.StackableBins.Features.Bins;
using PrintCraft3D.StackableBins.Features.Frame;
using PrintCraft3D.StackableBins.Features.Presets;
using PrintCraft3D.StackableBins.Geometry;

namespace PrintCraft3D.StackableBins.Views;

/// <summary>The bins of the stack, and everything that can be set for the selected one.</summary>
sealed class BinPane
{
    static readonly (Walls, string)[] WallNames = { (Walls.Front, "Front"), (Walls.Back, "Back"), (Walls.Left, "Left"), (Walls.Right, "Right") };
    static readonly (OpeningShape, string)[] ShapeNames =
    {
        (OpeningShape.Notch, "Open notch"), (OpeningShape.SlopedNotch, "Sloped notch"), (OpeningShape.FingerNotch, "Finger notch"),
        (OpeningShape.Window, "Window"), (OpeningShape.HandHold, "Hand hold"), (OpeningShape.Circle, "Round hole")
    };

    readonly StackSession session;
    readonly SettingsForm form;
    int opening;

    public BinPane(StackSession session, SettingsForm form)
    {
        (this.session, this.form) = (session, form);
        bool IsBin() => session.Project.Kind == StackKind.Bins;
        View = Sections.Pane(Stack(), Size(), form.When(IsBin, FrontSection(), KnobSection(), Fronts(), Openings(), Holes(), Raised(), Ribs(), Ramp(), Hooks()), LabelSection());
    }

    public StackPanel View { get; }

    BinDesign Bin => session.Document.SelectedBin;
    StackFrame Frame => SteppedStack.FrameOf(session.Project, session.Document.Selected);
    void Set(BinDesign bin) => session.Execute(new ChangeBin(bin));

    /// <summary>The list reads like the stack stands: the top bin comes first.</summary>
    static FrameworkElement List(StackSession session, SettingsForm form)
    {
        int Flip(int index) => session.Project.Bins.Count - 1 - index;
        return form.Picker("Selected bin", () => session.Project.Bins.Reverse().Select(b => $"{b.Name}  ·  {CraftPreferences.Shared.Format(b.Height)} {CraftPreferences.Shared.Label()} high").ToList(), () => Flip(session.Document.Selected), i => session.Select(Flip(i)));
    }

    /// <summary>Begins a panel that belongs to the selected bin or drawer.</summary>
    public static UIElement Picker(StackSession session, SettingsForm form) => Named(session, form, isDrawer => form.Card(isDrawer ? "Selected drawer" : "Selected bin", List(session, form)));

    /// <summary>The same content twice, for bins and for drawers, of which one is shown.</summary>
    static UIElement Named(StackSession session, SettingsForm form, Func<bool, UIElement> create) =>
        Ui.Stack(form.When(() => session.Project.Kind != StackKind.Drawers, create(false)), form.When(() => session.Project.Kind == StackKind.Drawers, create(true)));

    // ---- The stack

    UIElement Stack() => Named(session, form, isDrawer =>
    {
        string one = isDrawer ? "drawer" : "bin";
        var add = StackPane.PresetButton(session, Ui.Icon(Icons.Add), $"Add a {one} above", preset => session.Execute(new AddBin(preset)), isDrawer ? StackKind.Drawers : StackKind.Bins).Styled("ActionButton");
        return form.Card(isDrawer ? "Drawers, from the top down" : "Bins, from the top down",
            List(session, form),
            Ui.ToolRow(form.Blocked(add, () => Conflicts.Add(session.Project)), form.Blocked(Ui.RowTool(Icons.Copy, $"Duplicate {one}", () => session.Execute(new DuplicateBin())), () => Conflicts.Add(session.Project)), Ui.RowTool(Icons.Up, "Move up in the stack", () => session.Execute(new MoveBin(1))), Ui.RowTool(Icons.Down, "Move down in the stack", () => session.Execute(new MoveBin(-1))), form.Blocked(Ui.RowTool(Icons.Delete, $"Delete {one}", () => session.Execute(new DeleteBin()), isDangerous: true), () => Conflicts.Delete(session.Project))));
    });

    Expander Size() => form.Section("Size",
        form.Text("Name", () => Bin.Name, v => Set(Bin with { Name = v })),
        form.Length("Height", () => Bin.Height, v => Set(Bin with { Height = v }), tip: "Outside. A bin is measured from the bottom of its foot to the rim, a drawer with its sleeve."),
        form.Caption("Width and depth are the same for all, and set under Stack."));

    Expander FrontSection()
    {
        void Change(ExtendedFront front) => Set(Bin with { Front = front });
        return form.Section("Front",
            form.Choice("Front", () => Bin.FrontKind, v => session.Execute(new SetFront(session.Document.Selected, v)), v => Conflicts.Front(session.Project, session.Document.Selected, v), FrontNames),
            form.When(() => Bin.Front.IsUsed,
                form.Row(form.Length("Front height", () => Bin.Front.Height, v => Change(Bin.Front with { Height = v }), tip: "Height of the front wall above the bottom of the bin"),
                    form.Length("Reaches back", () => Bin.Front.Reach, v => Change(Bin.Front with { Reach = v }), tip: "How far the side walls are cut away at the rim")),
                form.Length("Stands out", () => Bin.Front.Extension, v => Change(Bin.Front with { Extension = v }), tip: "How far the front leans beyond the bin above. 0 for an upright front.")),
            form.When(() => Bin.FrontKind == FrontKind.Hinged, form.Caption("The lid turns on pins in the side walls and opens even with other bins on top. Its look is set under Lid.")));
    }

    Expander KnobSection()
    {
        void Change(BinKnob knob) => Set(Bin with { Knob = knob });
        return form.Section("Knob",
            KnobFields.Kind(form, () => Bin.Knob.Kind, v => Change(Bin.Knob with { Kind = v }), v => Conflicts.Knob(session.Project, session.Document.Selected, v)),
            form.When(() => Bin.Knob.Kind != DrawerKnob.None,
                form.When(() => KnobFields.HasSize(Bin.Knob.Kind), form.Length("Knob size", () => Bin.Knob.Size, v => Change(Bin.Knob with { Size = v }), tip: KnobFields.SizeTip)),
                form.When(() => KnobFields.HasWidth(Bin.Knob.Kind), form.Length("Knob width", () => Bin.Knob.Width, v => Change(Bin.Knob with { Width = v }))),
                form.Length("Height of its middle", () => Bin.Knob.Middle, v => Change(Bin.Knob with { Middle = v }), tip: "Above the bottom of the bin. 0 for the middle of the free wall."),
                form.Button("Use this knob on all bins", () => session.Execute(new UseKnob(Bin.Knob))),
                form.Caption("On a closed front. It moves out of the way of labels, openings and latches. Glue separate knobs into their holes.")));
    }

    static readonly (FrontKind, string)[] FrontNames = { (FrontKind.Closed, "Closed wall"), (FrontKind.Open, "Open over the full width"), (FrontKind.Hinged, "Open, with a hinged lid") };

    /// <summary>The front of every bin at a glance, each with its own choice.</summary>
    Expander Fronts()
    {
        var rows = new StackPanel();
        var boxes = new List<ComboBox>();
        bool isShowing = false;
        string names = "";
        form.OnRefresh(() =>
        {
            var bins = session.Project.Bins;
            isShowing = true;
            if (string.Join("\n", bins.Select(b => b.Name)) is var now && now != names)
            {
                names = now;
                rows.Children.Clear();
                boxes.Clear();
                for (int i = 0; i < bins.Count; i++)
                {
                    int bin = i;
                    var box = new ComboBox { ItemsSource = FrontNames.Select(f => new Option(f.Item2)).ToList(), ItemContainerStyle = Option.Style() };
                    System.Windows.Automation.AutomationProperties.SetName(box, $"Front of {bins[i].Name}");
                    box.SelectionChanged += (_, _) => { if (!isShowing && box.SelectedIndex >= 0) session.Execute(new SetFront(bin, FrontNames[box.SelectedIndex].Item1)); };
                    boxes.Add(box);
                    // The top bin comes first.
                    rows.Children.Insert(0, new PropertyRow(Ui.Text(bins[i].Name, "FieldLabel"), box));
                }
            }
            for (int i = 0; i < bins.Count; i++)
            {
                for (int k = 0; k < FrontNames.Length; k++) ((Option)boxes[i].Items[k]!).Conflict = FrontNames[k].Item1 == bins[i].FrontKind ? null : Conflicts.Front(session.Project, i, FrontNames[k].Item1);
                boxes[i].SelectedIndex = Array.FindIndex(FrontNames, f => f.Item1 == bins[i].FrontKind);
            }
            isShowing = false;
        });
        return form.Section("Fronts of all bins, from the top down", rows,
            form.When(() => session.Project.Bins.Any(b => !b.Lid.IsHinged), form.Blocked(Ui.Button("Hinged lids on all bins", () => session.Execute(new HingeLids(true, AllBins: true))), () => Conflicts.Front(session.Project, session.Project.Bins.Count - 1, FrontKind.Hinged)).Spaced(0, 0, 0, PropertyRow.Gap)),
            form.When(() => session.Project.Bins.All(b => b.Lid.IsHinged), Ui.Button("Remove all hinged lids", () => session.Execute(new HingeLids(false, AllBins: true))).Spaced(0, 0, 0, PropertyRow.Gap)));
    }

    // ---- Openings

    Expander Openings()
    {
        Opening Current() => opening < Bin.Openings.Count ? Bin.Openings[opening] : new();
        void Change(Opening o) => Set(Bin with { Openings = Bin.Openings.Select((old, i) => i == opening ? o : old).ToArray() });
        return form.Section("Openings",
            form.Button("Add opening", () =>
            {
                // Take the first wall that is still closed.
                var wall = WallNames.Select(w => w.Item1).FirstOrDefault(w => Bin.Openings.All(o => o.Wall != w));
                if (wall == Walls.None) wall = Walls.Front;
                double length = wall is Walls.Front or Walls.Back ? Frame.Width : Frame.Depth;
                opening = Bin.Openings.Count;
                Set(Bin with { Openings = Bin.Openings.Append(new() { Wall = wall, Width = Math.Round(length * .5), Bottom = Math.Round(Bin.Height * .5) }).ToArray() });
            }),
            form.When(() => Bin.Openings.Count > 0,
                form.Picker("Opening", () => Bin.Openings.Select((o, i) => $"{i + 1}  ·  {o.Wall}  ·  {ShapeNames.First(s => s.Item1 == o.Shape).Item2}").ToList(),
                    () => opening = Math.Clamp(opening, 0, Math.Max(0, Bin.Openings.Count - 1)), i =>
                    {
                        opening = i;
                        form.Refresh();
                    }),
                form.Row(form.Choice("Wall", () => Current().Wall, v => Change(Current() with { Wall = v }), WallNames), form.Choice("Shape", () => Current().Shape, v => Change(Current() with { Shape = v }), ShapeNames)),
                form.Row(form.Length("Width", () => Current().Width, v => Change(Current() with { Width = v })), form.Length("Lower edge", () => Current().Bottom, v => Change(Current() with { Bottom = v }), tip: "Height above the bottom of the bin")),
                form.When(() => Current().Shape is OpeningShape.Window or OpeningShape.HandHold, form.Length("Height", () => Current().Height, v => Change(Current() with { Height = v }))),
                form.Length("Shift", () => Current().Offset, v => Change(Current() with { Offset = v }), tip: "From the middle to the right, as seen from outside. Use a negative value for the left."),
                form.Button("Delete opening", () => Set(Bin with { Openings = Bin.Openings.Where((_, i) => i != opening).ToArray() }), isDangerous: true)));
    }

    // ---- Holes

    Expander Holes()
    {
        var walls = new UniformGrid { Columns = 2 };
        foreach (var (wall, name) in WallNames)
            walls.Children.Add(form.Check($"{name} wall", () => Bin.Perforation.Walls.HasFlag(wall), on => Set(Bin with { Perforation = Bin.Perforation with { Walls = on ? Bin.Perforation.Walls | wall : Bin.Perforation.Walls & ~wall } })));
        return form.Section("Holes in the walls", walls,
            form.Check("Floor", () => Bin.Perforation.Floor, on => Set(Bin with { Perforation = Bin.Perforation with { Floor = on } })),
            form.When(() => Bin.Perforation.IsUsed || Bin.Lid is { IsVented: true, Style: not LidStyle.None } or { IsHinged: true, IsHingedVented: true },
                form.Choice("Pattern", () => Bin.Perforation.Pattern, v => Set(Bin with { Perforation = Bin.Perforation with { Pattern = v } }),
                    (HolePattern.Round, "Round"), (HolePattern.Hexagon, "Honeycomb"), (HolePattern.Diamond, "Diamond"), (HolePattern.Slot, "Slots")),
                form.Row(form.Length("Hole size", () => Bin.Perforation.Size, v => Set(Bin with { Perforation = Bin.Perforation with { Size = v } }), .5), form.Length("Web between", () => Bin.Perforation.Web, v => Set(Bin with { Perforation = Bin.Perforation with { Web = v } }), .2))));
    }

    // ---- Raised pattern

    UIElement Raised() => PatternFields.Raised(form, () => Bin.Pattern, v => Set(Bin with { Pattern = v }), "It leaves room for latches, labels and openings. Walls with holes stay plain, and so do sides that are joined to neighbors.");

    // ---- Label

    Expander LabelSection() => form.Section("Label",
        form.Choice("Style", () => Bin.Label.Style, v => Set(Bin with { Label = Bin.Label with { Style = v } }), (LabelStyle.None, "None"), (LabelStyle.Insert, "Printed insert in a holder"), (LabelStyle.RaisedText, "Raised text on the wall")),
        form.When(() => session.Project.Drawers.IsUsed, form.Caption("Drawers have their label on the front, above the knob.")),
        form.When(() => Bin.Label.Style != LabelStyle.None,
            form.Row(form.Text("Text", () => Bin.Label.Text, v => Set(Bin with { Label = Bin.Label with { Text = v } }), "Leave empty to print the name"), form.Choice("Wall", () => session.Project.Kind == StackKind.Bins ? Bin.Label.Wall : Walls.Front, v => Set(Bin with { Label = Bin.Label with { Wall = v } }), v => Conflicts.LabelWall(session.Project, session.Document.Selected, v), WallNames)),
            form.Row(form.Length("Label width", () => Bin.Label.Width, v => Set(Bin with { Label = Bin.Label with { Width = v } })), form.Length("Label height", () => Bin.Label.Height, v => Set(Bin with { Label = Bin.Label with { Height = v } }))),
            form.When(() => session.Project.Kind == StackKind.Bins, form.Check("Straight label", () => Bin.Label.IsStraight, on => Set(Bin with { Label = Bin.Label with { IsStraight = on } }), "Stays on the flat part of the wall. Otherwise a wide label goes around the corners, and its plate is printed standing.")),
            form.When(() => Bin.Label.Style == LabelStyle.RaisedText, form.Check("Print the letters separately", () => Bin.Label.HasLooseLetters, on => Set(Bin with { Label = Bin.Label with { HasLooseLetters = on } }), "A part of its own to glue on, so it needs no supports and no change of filament")),
            form.Caption("Without a text, the label shows the name.")));

    // ---- Ribs, ramp

    Expander Hooks() => HookFields.Section(form, () => Bin.Hooks, v => Set(Bin with { Hooks = v }), v => Conflicts.Hooks(With(Bin with { Hooks = v }), session.Document.Selected));
    StackProject With(BinDesign bin) => session.Project with { Bins = session.Project.Bins.Select((b, i) => i == session.Document.Selected ? bin : b).ToArray() };

    Expander Ribs() => form.Section("Ribs",
        form.Count("Ribs per wall", () => Bin.Ribs.PerWall, v => Set(Bin with { Ribs = Bin.Ribs with { PerWall = v } }), "Upright ribs that support the walls from outside"),
        form.When(() => Bin.Ribs.PerWall > 0,
            form.Row(form.Length("Rib width", () => Bin.Ribs.Width, v => Set(Bin with { Ribs = Bin.Ribs with { Width = v } }), .5), form.Length("Rib depth", () => Bin.Ribs.Depth, v => Set(Bin with { Ribs = Bin.Ribs with { Depth = v } }), .2))));

    Expander Ramp() => form.Section("Ramp and supports",
        form.Blocked(() => Conflicts.Ramp(Bin), () => Bin.ScoopRadius > 0, form.Length("Ramp radius", () => Bin.ScoopRadius, v => Set(Bin with { ScoopRadius = v }), tip: "Lets small parts slide out over the front. 0 for none.")),
        form.Check("Print supports in openings", () => Bin.HasPrintSupports, on => Set(Bin with { HasPrintSupports = on }), "Thin fins that hold the upper edge of windows and hand holds while printing. Break them out afterwards."));
}

/// <summary>The lids of the selected bin.</summary>
sealed class LidPane
{
    readonly StackSession session;

    public LidPane(StackSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            BinPane.Picker(session, form),
            form.When(() => session.Project.Kind == StackKind.Drawers, form.Section("Lid", form.Caption("Drawers are closed by their sleeves and have no lids."))),
            form.When(() => IsToolbox && session.Document.Selected == 0, form.Section("Lid", form.Caption("The base of a toolbox is closed by its trays. Select a tray to give it a lid."))),
            form.When(() => IsToolbox && session.Document.Selected > 0,
                form.Section("Lid",
                    form.Check("With a lid", () => Lid.Style != LidStyle.None, on => Set(Lid with { Style = on ? LidStyle.Flat : LidStyle.None }), "Rests on the rim and moves with the tray"),
                    form.When(() => Lid.Style != LidStyle.None, Thickness(form),
                        form.Choice("Hinge", () => Lid.Hinge, v => Set(Lid with { Hinge = v }), TrayHinge, (HingeSide.None, "None, the lid comes off"), (HingeSide.Front, "At the outer side"), (HingeSide.Back, "At the inner side"), (HingeSide.Left, "At the left"), (HingeSide.Right, "At the right")),
                        form.When(() => Lid.Hinge != HingeSide.None, form.Caption(LidFields.HingeCaption),
                            form.Choice("Latch opposite the hinge", () => FoldOut.LidHold == TrayLidHold.Levers ? TrayLidHold.Latches : FoldOut.LidHold, v => session.Execute(new ChangeFoldOut(FoldOut with { LidHold = v })), (TrayLidHold.Loose, "None, held by its weight"), (TrayLidHold.Snap, "Snap on, with hidden ridges"), (TrayLidHold.Latches, "Latch, spring arms in the inner wall")),
                            form.Caption("For the lids of both trays. Nothing can stand out at the inner side, because the other tray is there.")),
                        form.Caption("What keeps it on the tray is set by Joint - lid in the Stack panel."))),
                form.When(() => Lid.Style != LidStyle.None, LidFields.Cards(form, () => Lid.Finish, Set, "How far the lid stands out from the tray, except where the trays meet"))),
            form.When(() => session.Project.Kind == StackKind.Bins,
                form.Section("Lid",
                    form.Choice("Lid on top", () => Lid.Style, v => Set(Lid with { Style = v, Finish = FlipDesign.Labelled(Lid.Finish, v == LidStyle.Flip) }), v => Conflicts.Lid(session.Project, session.Document.Selected, v), (LidStyle.None, "None"), (LidStyle.Flat, "Flat"), (LidStyle.Stackable, "Stackable, with a rim"), (LidStyle.Flip, "Flip lid, on two pins between the walls")),
                    form.When(() => Lid.Style != LidStyle.None, Thickness(form),
                        form.When(() => Lid.Style == LidStyle.Flip, LidFields.Flip(form, () => Lid.Flip, v => Set(Lid with { Flip = v }))),
                        form.When(() => Lid.Style != LidStyle.Flip, LidFields.Hinge(form, () => Lid.Hinge, v => Set(Lid with { Hinge = v }), v => Conflicts.Hinge(session.Project, session.Document.Selected, v))),
                        form.When(() => Lid.Style != LidStyle.Flip && Lid.Hinge != HingeSide.None, LidFields.Latch(form, () => Lid.Latch, v => Set(Lid with { Latch = v }), v => Conflicts.Latch(session.Project, session.Document.Selected, v))),
                        form.When(() => IsTop && Bin.Front.IsUsed && !Lid.IsHinged && Lid.Style == LidStyle.Flat, form.Check("Close the extended front too", () => Lid.CoversFront, on => Set(Lid with { CoversFront = on }), "Adds a sloped cover to the lid that reaches down to the front wall. Otherwise the lid ends behind the opening.")),
                        form.When(() => Bin.Front.IsUsed && Lid.IsHinged && Lid.Style == LidStyle.Flat, form.Caption("The lid ends behind the front, which has its own hinged lid."))),
                    form.When(() => Frame.Latches != LatchSides.None && Lid.Style != LidStyle.Flip, form.Check("Latch the lid or bin above", () => Bin.HasLatchArms, on => Set(Bin with { HasLatchArms = on }))),
                    form.When(() => Frame.Latches == LatchSides.None, form.Caption("Lids and bins are loose. Choose one by Joint - stacked in the Stack panel to lock them."))),
                form.When(() => Lid.Style != LidStyle.None, LidFields.Cards(form, () => Lid.Finish, Set, "How far the lid stands out from the walls. Latches can leave less room for it.", "A groove in the foot of the lid, with a ring to print in TPU",
                    isVented: () => Lid.IsVented, writeVented: (v, isVented) => Set(Lid with { Finish = v, IsVented = isVented }), hasEdge: () => Lid.Style == LidStyle.Flat, sealConflict: () => Conflicts.Seal(session.Project, session.Document.Selected))),
                form.Section("Hinged front lid",
                    form.Check("Hinged lid at the front", () => Bin.FrontKind == FrontKind.Hinged, on => session.Execute(new SetFront(session.Document.Selected, on ? FrontKind.Hinged : FrontKind.Open)), "Opens the front of the bin and closes it with a lid of its own", () => Conflicts.Front(session.Project, session.Document.Selected, FrontKind.Hinged)),
                    form.When(() => Bin.FrontKind == FrontKind.Hinged,
                        form.Length("Hinged lid thickness", () => Lid.HingedThickness ?? Lid.Thickness, v => Set(Lid with { HingedThickness = v }), .2, "1.2 to 3 mm"),
                        LidFields.Top(form, () => Lid.HingedFinish, v => Set(Lid with { HingedFinish = v }), () => Lid.IsHingedVented ?? Lid.IsVented, (v, isVented) => Set(Lid with { HingedFinish = v, IsHingedVented = isVented }))))));
    }

    FrameworkElement Thickness(SettingsForm form) => form.Length("Lid thickness", () => Lid.Thickness, v => Set(Lid with { Thickness = v }), .2);

    public StackPanel View { get; }
    bool IsTop => session.Document.Selected == session.Project.Bins.Count - 1;
    string? TrayHinge(HingeSide side) => side switch
    {
        HingeSide.None => null, HingeSide.Back => "The other tray is at this side.", HingeSide.Front => Conflicts.Hinge(session.Project, session.Document.Selected, side), _ => "The links of the trays are at this side."
    };
    FoldOutStyle FoldOut => session.Project.FoldOut;
    bool IsToolbox => session.Project.FoldOut.IsUsed;
    StackFrame Frame => session.Project.Frame;
    BinDesign Bin => session.Document.SelectedBin;
    Lid Lid => Bin.Lid;
    void Set(BinDesign bin) => session.Execute(new ChangeBin(bin));
    void Set(Lid lid) => Set(Bin with { Lid = lid });
    void Set(LidFinish finish) => Set(Lid with { Finish = finish });
}

/// <summary>What is inside of the selected bin.</summary>
sealed class InsertPane
{
    readonly StackSession session;
    readonly SettingsForm form;
    int partition;

    public InsertPane(StackSession session, SettingsForm form)
    {
        (this.session, this.form) = (session, form);
        View = Sections.Pane(BinPane.Picker(session, form), InsertCard.Create(form, () => Bin.Insert, v => Set(Bin with { Insert = v }), () => Conflicts.Block(session.Project, Bin), () => session.Container,
            new(() => SetInside.Of(session.Project, Bin), v => session.Execute(new SetInside(v)), v => Conflicts.Inside(session.Project, Bin, v), new[] { InsideKind.Empty, InsideKind.Fixed, InsideKind.Adjustable, InsideKind.Block },
                form.When(() => SetInside.Of(session.Project, Bin) == InsideKind.Fixed, Partitions()), form.When(() => SetInside.Of(session.Project, Bin) == InsideKind.Adjustable, Slots())), session.Inside, () => session.Document.Selected));
        session.Inside.Changed += () =>
        {
            if (session.Inside.Id is not { Part: InsidePart.Divider, Group: 0, Index: var i } || i == partition) return;
            partition = i;
            form.Refresh();
        };
    }

    public StackPanel View { get; }
    BinDesign Bin => session.Document.SelectedBin;
    StackFrame Frame => SteppedStack.FrameOf(session.Project, session.Document.Selected);
    void Set(BinDesign bin) => session.Execute(new ChangeBin(bin));

    UIElement[] Partitions()
    {
        int Cells(Run run) => 1 + Bin.Partitions.Count(p => p.Run == run);
        void ChangeAll(Func<Partition, Partition> change) => Set(Bin with { Partitions = Bin.Partitions.Select(change).ToArray() });
        Partition Current() => partition < Bin.Partitions.Count ? Bin.Partitions[partition] : new();
        void Change(Partition p) => Set(Bin with { Partitions = Bin.Partitions.Select((old, i) => i == partition ? p : old).ToArray() });
        void Add(Run run)
        {
            partition = Bin.Partitions.Count;
            Set(Bin with { Partitions = Bin.Partitions.Append(new() { Run = run, Thickness = Frame.Wall, Position = WidestGap(run) }).ToArray() });
        }
        return new[]
        {
            DividerFields.Grid(form, () => (Cells(Run.FrontToBack), Cells(Run.LeftToRight)), (columns, rows) => session.Execute(new DividePartitions(columns, rows)),
                form.Length("Thickness", () => Bin.Partitions.FirstOrDefault()?.Thickness ?? 0, v => ChangeAll(p => p with { Thickness = v }), .1),
                form.Length("Height", () => Bin.Partitions.FirstOrDefault()?.Height ?? 0, v => ChangeAll(p => p with { Height = v }), tip: "Above the floor. 0 for the full height.")),
            form.More("Single dividers",
                form.Row(form.Button("Add front-back", () => Add(Run.FrontToBack)), form.Button("Add left-right", () => Add(Run.LeftToRight))),
                form.Picker("Divider", () => Bin.Partitions.Select((p, i) => $"{i + 1}  ·  {(p.Run == Run.FrontToBack ? "Front to back" : "Left to right")}  ·  {CraftPreferences.Shared.Format(p.Position)}").ToList(),
                    () => partition = Math.Clamp(partition, 0, Math.Max(0, Bin.Partitions.Count - 1)), i =>
                    {
                        partition = i;
                        session.Inside.Set(new(session.Document.Selected, InsidePart.Divider, 0, Current().Run == Run.LeftToRight, i));
                        form.Refresh();
                    }),
                form.Length("Position", () => Current().Position, v => Change(Current() with { Position = v }), tip: "From the inside of the left or front wall"),
                form.Row(form.Length("Own height", () => Current().Height, v => Change(Current() with { Height = v }), tip: "Above the floor. 0 for the full height."), form.Length("Own thickness", () => Current().Thickness, v => Change(Current() with { Thickness = v }), .1)),
                form.Button("Delete divider", () => Set(Bin with { Partitions = Bin.Partitions.Where((_, i) => i != partition).ToArray() }), isDangerous: true))
        };
    }

    /// <summary>The middle of the largest free space between partitions.</summary>
    double WidestGap(Run run)
    {
        double length = (run == Run.FrontToBack ? Frame.Width : Frame.Depth) - 2 * Frame.Wall;
        var edges = Bin.Partitions.Where(p => p.Run == run).Select(p => p.Position).Append(0).Append(length).OrderBy(p => p).ToList();
        return edges.Zip(edges.Skip(1)).MaxBy(gap => gap.Second - gap.First) is var (from, to) ? (from + to) / 2 : length / 2;
    }

    UIElement[] Slots() => new[]
    {
        form.Choice("Direction", () => Bin.Slots.Layout, v => Set(Bin with { Slots = Bin.Slots with { Layout = v } }), v => Conflicts.Slots(Bin, v), (SlotLayout.LeftToRight, "Left to right"), (SlotLayout.FrontToBack, "Front to back"), (SlotLayout.Both, "Both, crossing")),
        form.Row(form.Count("Dividers", () => Bin.Slots.Dividers, v => Set(Bin with { Slots = Bin.Slots with { Dividers = v } }), "To print for each direction. They slide into any slot."),
            form.Length("Slot spacing", () => Bin.Slots.Pitch, v => Set(Bin with { Slots = Bin.Slots with { Pitch = v } }))),
        form.Row(form.Length("Thickness", () => Bin.Slots.DividerThickness, v => Set(Bin with { Slots = Bin.Slots with { DividerThickness = v } }), .1),
            form.Length("Height", () => Bin.Slots.DividerHeight, v => Set(Bin with { Slots = Bin.Slots with { DividerHeight = v } }), tip: "0 for the full height")),
        // Older projects can have both.
        form.When(() => Bin.Partitions.Count > 0, form.Button("Remove the fixed dividers", () => Set(Bin with { Partitions = Array.Empty<Partition>() })))
    };
}
