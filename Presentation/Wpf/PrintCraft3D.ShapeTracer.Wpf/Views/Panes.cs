using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Features;
using PrintCraft3D.ShapeTracer.Geometry;

namespace PrintCraft3D.ShapeTracer.Views;

/// <summary>The photo, the paper in it, and how things on it are found.</summary>
sealed class PhotoPane
{
    readonly TraceSession session;

    public PhotoPane(TraceSession session, SettingsForm form, Stage stage, ProjectFiles files)
    {
        this.session = session;
        var open = Ui.Button("Open a photo…", files.OpenPhoto, "PrimaryButton").Spaced(0, 0, 0, PropertyRow.Gap);
        View = Sections.Pane(
            form.Card("Photo", open, form.Button("Find the paper again", () => Run(new FindPaper()), () => session.Document.Photo is not null),
                form.Caption("Lay tools on white paper, on a darker table, and take the photo from above with all four corners in view.")),
            form.Section("Paper",
                form.Choice("Paper size", () => Paper.Size, v => Set(Trace with { Paper = Paper with { Size = v } }), (PaperSize.Letter, "US Letter, 8.5 × 11 in"), (PaperSize.A4, "A4, 210 × 297 mm"), (PaperSize.A3, "A3, 297 × 420 mm"), (PaperSize.A5, "A5, 148 × 210 mm"), (PaperSize.Legal, "Legal, 8.5 × 14 in"), (PaperSize.Tabloid, "Tabloid, 11 × 17 in"), (PaperSize.Custom, "Another size")),
                form.When(() => Paper.Size == PaperSize.Custom, form.Row(form.Length("Short side", () => Paper.Short, v => Set(Trace with { Paper = Paper with { CustomWidth = v, CustomHeight = Paper.Long } })), form.Length("Long side", () => Paper.Long, v => Set(Trace with { Paper = Paper with { CustomWidth = Paper.Short, CustomHeight = v } })))),
                form.Choice("Lies", () => Paper.IsUpright, v => Set(Trace with { Paper = Paper with { IsUpright = v } }), (true, "Upright"), (false, "On its side")),
                form.Button("Move the corners by hand", () => stage.Show(StageMode.Photo), () => session.Document.Photo is not null),
                form.Length("Camera height", () => Trace.CameraHeight, v => Set(Trace with { CameraHeight = v }), 10, "From the paper to the lens. 0 to work it out from the photo"),
                form.Caption("Thick tools look larger than they are, because they are closer to the camera. With the height of the camera, this is taken out. Tools are taken to be as high as the box.")),
            form.Section("What is found",
                form.Count("Sensitivity", () => (int)Trace.Sensitivity, v => Set(Trace with { Sensitivity = v }), "0 to 100. Higher finds shiny and bright tools, lower leaves out stains and folds. The arrow keys change it too"),
                form.Check("Leave out shadows", () => Trace.RemovesShadows, on => Set(Trace with { RemovesShadows = on })),
                form.Check("Keep holes in tools", () => Trace.KeepsHoles, on => Set(Trace with { KeepsHoles = on }), "Such as the eye of a wrench. A peg stands in each"),
                form.Length("Smallest tool", () => Trace.LeastSize, v => Set(Trace with { LeastSize = v }), tip: "What is smaller is left out"),
                form.Button("Undo all painting", () => Run(new ClearStrokes()), () => Trace.Strokes.Count > 0),
                form.Caption("Add and Erase above the traced sheet correct what was found.")));
    }

    TraceSettings Trace => session.Project.Trace;
    Paper Paper => Trace.Paper;
    void Run(PrintCraft3D.Commands.ICommand command) => Waiting.For(() => session.Execute(command));
    void Set(TraceSettings changed) => Run(new ChangeTrace(changed));
    public FrameworkElement View { get; }
}

/// <summary>The traced tools, and the shape, fit and finger grabs of the selected one.</summary>
sealed class ToolPaneView
{
    readonly TraceSession session;
    readonly Stage stage;

    public ToolPaneView(TraceSession session, SettingsForm form, Stage stage)
    {
        (this.session, this.stage) = (session, stage);
        bool Has() => session.Document.SelectedItem is not null;
        bool HasGrab() => Item.Grabs.Count > 0;
        stage.Canvas.GrabChanged += form.Refresh;
        var overlaps = Ui.Text("", "Caption");
        form.OnRefresh(() => overlaps.Text = Overlaps());
        View = Sections.Pane(
            form.Card("Tools", form.Entries("Tool", TracedInset.MostPockets, () => session.Project.Items.Select(i => i.IsUsed ? i.Name : $"{i.Name}  ·  left out").ToList(), () => session.Document.Selected, i =>
                {
                    stage.Canvas.SelectGrab(0);
                    session.Select(i);
                }),
                form.When(() => session.Project.Items.Count == 0, form.Caption("Tools that are found in a photo are listed here. Pockets can also be added by hand.")),
                ShapeMenu.Button(session, stage.Place).Spaced(0, 0, 0, PropertyRow.Gap),
                Ui.ToolRow(
                    form.Enabled(Ui.RowTool(Icons.Copy, "Duplicate this tool", () => session.Execute(new DuplicateItem())), Has),
                    form.Enabled(Ui.RowTool(Icons.Delete, "Leave this tool out, or delete a pocket that was added", () => session.Execute(new DeleteItem()), isDangerous: true), Has))),
            form.When(Has,
                form.Section("Shape",
                    form.Text("Name", () => Item.Name, v => Set(Item with { Name = v })),
                    form.Check("Use it in the box", () => Item.IsUsed, on => Set(Item with { IsUsed = on })),
                    form.When(() => Item.IsUsed,
                        form.Choice("Its area is", () => Item.Use, v => Waiting.For(() => Set(Item with { Use = v })), v => v == AreaUse.FilledCutout && Item.Clearance <= 0 ? "It has no clearance, so its cutout is as large as the shape itself." : null, (AreaUse.Cutout, "Cut out"), (AreaUse.FilledShape, "Filled, as large as the shape"), (AreaUse.FilledCutout, "Filled, with the tool clearance")),
                        form.When(() => Item.IsFilled, form.Caption("The material stays here in every cutout that it lies over. It goes along with that cutout, and can be moved by itself."))),
                    form.When(() => Item.IsDrawn && Item.Style == ShapeStyle.Traced, form.Row(form.Length("Width", () => Size.Width, v => Resize(v, Size.Height)), form.Length("Length", () => Size.Height, v => Resize(Size.Width, v)))),
                    form.When(() => Item is { IsDrawn: false, IsEdited: true },
                        form.Caption("Its edge was changed by hand, and stays so when the photo is traced again."),
                        form.Button("Take the edge from the photo again", () => Waiting.For(() => session.Execute(new TraceAgain())), () => session.Document.Photo is not null)),
                    form.When(() => Item is { IsDrawn: false, IsEdited: false },
                        form.When(() => Item.StraightLines.Count > 0 || Item.Straight != 0, form.Button("Undo all straight lines", () => Waiting.For(() => session.Execute(new DeleteStraightLine())))),
                        form.Choice("Outline", () => Item.Style, v => Set(Item with { Style = v }), (ShapeStyle.Clean, "Straight lines and smooth curves"), (ShapeStyle.Traced, "Close to the photo"), (ShapeStyle.Hull, "Simple, without notches"), (ShapeStyle.Rectangle, "Rectangle"), (ShapeStyle.Circle, "Circle")),
                        form.When(() => Item.Style is ShapeStyle.Clean or ShapeStyle.Traced or ShapeStyle.Hull,
                            form.Check("Both halves alike", () => Item.IsSymmetric, on => Set(Item with { IsSymmetric = on }), "For tools that are the same on both sides, such as screwdrivers"),
                            form.Row(form.Length("Smoothing", () => Item.Smoothing, v => Set(Item with { Smoothing = v }), .2, "Takes away unevenness of this size"), form.Length("Close gaps up to", () => Item.GapWidth, v => Set(Item with { GapWidth = v }), .5, "Narrow notches would leave walls that break"))))),
                form.When(() => !Item.IsFilled, form.Section("Depth",
                    form.Length("Pocket depth", () => Item.PocketDepth, v => Set(Item with { Depth = Math.Max(1, v) }), tip: "How deep the cutout is"),
                    form.Button("Use this depth for all", () => session.Execute(new UseForAll()), () => session.Project.Items.Count > 1))),
                form.When(() => !Item.IsFilled, form.Section("Finger grabs",
                    form.Entries("Finger grab", TracedInset.MostGrabs, () => Item.Grabs.Select(Describe).ToList(), () => Index, stage.Canvas.SelectGrab),
                    Ui.ToolRow(
                        Ui.RowTool("M7,8 H17 A4,4 0 0 1 17,16 H7 A4,4 0 0 1 7,8 Z", "Add a bar across the tool, for thumb and finger", () => Add(GrabKind.Bar)),
                        Ui.RowTool("M12,5 A7,7 0 1 0 12.01,5 Z", "Add a round grab at the side", () => Add(GrabKind.Round)),
                        Ui.RowTool("M4,8 H20 M5,8 A7,8 0 0 0 19,8", "Add a scoop at the side, which gets shallow towards its edge", () => Add(GrabKind.Scoop)),
                        form.Enabled(Ui.RowTool(Icons.Delete, "Delete this finger grab", () => Set(Item with { Grabs = Item.Grabs.Where((_, i) => i != Index).ToArray() }), isDangerous: true), HasGrab)),
                    form.When(HasGrab,
                        form.Choice("Form", () => Grab.Kind, v => Set(Grab with { Kind = v }), (GrabKind.Bar, "Bar with round ends"), (GrabKind.Round, "Round"), (GrabKind.Scoop, "Scoop")),
                        form.Row(form.Length("Width", () => Grab.Width, v => Set(Grab with { Width = v })), form.Length("Depth", () => Grab.Depth, v => Set(Grab with { Depth = v }), tip: "0 for as deep as the pocket")),
                        form.When(() => Grab.Kind == GrabKind.Bar, form.Row(form.Length("Length", () => Grab.Length, v => Set(Grab with { Length = v })), form.Count("Angle", () => (int)Math.Round(Grab.Angle), v => Set(Grab with { Angle = v })))),
                        form.When(() => !Item.IsDrawn, form.Caption("Drag the orange shapes on the traced sheet to move them."))))),
                form.When(() => Item.IsUsed, form.Section("Place in the block",
                    form.Row(form.Length("Right", () => Item.X, v => Set(Item with { X = v }), tip: "From the middle of the block"), form.Length("Up", () => Item.Y, v => Set(Item with { Y = v }), tip: "From the middle of the block")),
                    form.Count("Turn", () => (int)Math.Round(Item.Turn), v => Set(Item with { Turn = v }), "In degrees, to the left"),
                    form.Check("Mirror", () => Item.IsMirrored, on => Set(Item with { IsMirrored = on }), "For the other side of a tool"),
                    form.Button("Show the layout", () => stage.Show(StageMode.Layout)), overlaps.Spaced(0, 0, 0, PropertyRow.Gap),
                    form.Button("Merge with a neighbor…", () => Waiting.For(() => session.Merge()), () => !Item.IsFilled && session.Project.Items.Count(i => i is { IsUsed: true, IsFilled: false }) > 1),
                    form.Button("Decide again about overlaps…", () => Waiting.For(() => session.Execute(new Separate())))))));
    }

    /// <summary>What was decided where the selected tool overlaps others.</summary>
    string Overlaps()
    {
        string Names(Func<TracedItem, bool> which) => string.Join(", ", session.Project.Items.Where(i => i.Id != Item.Id && i.Joins is null && !i.IsFilled && which(i)).Select(i => i.Name));
        if (Item.IsFilled) return Names(i => i.IsJoinedWith(Item)) is { Length: > 0 } below ? $"Fills a part of {below}." : "It lies over no cutout.";
        var parts = new[] { ("One cutout with ", Names(i => i.IsJoinedWith(Item))), ("Cut back for ", Names(i => Item.YieldsTo.Contains(i.Id))), ("Stays whole beside ", Names(i => i.YieldsTo.Contains(Item.Id))) };
        string text = string.Join(" ", parts.Where(p => p.Item2.Length > 0).Select(p => $"{p.Item1}{p.Item2}."));
        return text.Length > 0 ? text : "Shift and click another cutout in the layout to make both one tool. Drag a cutout over another to merge them, or to cut one back.";
    }

    static readonly TracedItem NoItem = new();
    static readonly FingerGrab NoGrab = new();
    TracedItem Item => session.Document.SelectedItem ?? NoItem;
    int Index => Math.Clamp(stage.Canvas.Grab, 0, Math.Max(0, Item.Grabs.Count - 1));
    FingerGrab Grab => Item.Grabs.Count > 0 ? Item.Grabs[Index] : NoGrab;
    Rect2 Size => PocketForms.SizeOf(Item);

    void Set(TracedItem changed) => session.Execute(new ChangeItem(changed));
    void Set(FingerGrab changed) => Set(Item with { Grabs = Item.Grabs.Select((g, i) => i == Index ? changed : g).ToArray() });

    void Add(GrabKind kind)
    {
        session.Execute(new AddGrab(kind));
        stage.Canvas.SelectGrab(Item.Grabs.Count - 1);
    }

    /// <summary>Stretches a pocket that was added.</summary>
    void Resize(double width, double length)
    {
        if (width >= PocketForms.LeastSize && length >= PocketForms.LeastSize) Set(PocketForms.Sized(Item, width, length));
    }

    static string Describe(FingerGrab g)
    {
        var units = CraftPreferences.Shared;
        return g.Kind == GrabKind.Bar ? $"Bar, {units.Format(g.Length)} × {units.Format(g.Width)} {units.Label()}" : $"{(g.Kind == GrabKind.Round ? "Round" : "Scoop")}, {units.Format(g.Width)} {units.Label()}";
    }

    public FrameworkElement View { get; }
}

/// <summary>The block around the pockets, and the way of the pockets into other tools.</summary>
sealed class BlockPane
{
    readonly TraceSession session;
    readonly Stage stage;

    public BlockPane(TraceSession session, SettingsForm form, Stage stage, ProjectFiles files)
    {
        (this.session, this.stage) = (session, stage);
        string? name = null;
        int shape = 0;
        IReadOnlyList<InsetEntry> entries = Array.Empty<InsetEntry>();
        form.OnRefresh(() => entries = session.Library.Entries());
        session.DocumentChanged += () => name = null;
        bool Has() => session.Project.Items.Any(i => i is { IsUsed: true, IsFilled: false });
        bool IsSet() => Bin.IsSet(Block);
        void Resize(double width, double depth) => Waiting.For(() => Set(Block with { Width = width, Depth = depth }));
        Rect2 Area() => stage.Area;
        double Floor() => Block.Height > 0 ? Math.Max(0, Math.Round(Block.Height - TraceModelBuilder.Deepest(session.Project), 2)) : Block.Floor;
        View = Sections.Pane(
            form.Card("Box",
                form.Choice("Size", IsSet, on => Resize(on ? Math.Max(15, Area().Width) : 0, on ? Math.Max(15, Area().Height) : 0), (false, "As large as the cutouts need"), (true, "Set by me")),
                form.When(IsSet,
                    form.Row(form.Length("Width", () => Block.Width, v => Resize(v, Block.Depth), tip: "0 for what the cutouts need"), form.Length("Depth", () => Block.Depth, v => Resize(Block.Width, v), tip: "0 for what the cutouts need")),
                    form.Caption("The outside of the insert. For a loose fit, take about half a millimeter less than the inside of the bin or box it goes into. It can also be dragged under Layout or 3D.")),
                form.Row(form.Length("Floor", Floor, v => Waiting.For(() => Set(Block with { Floor = v, Height = 0 })), .2, "Thickness below the deepest pocket"), form.Length("Height", () => Block.Height, v => Waiting.For(() => Set(Block with { Height = v })), tip: "Of the whole box. 0 for the deepest pocket and the floor")),
                form.When(() => Block.Height > 0, form.Caption("With a height of its own, the floor is what is left below the deepest pocket. Change the floor, and the height follows from it again.")),
                form.Length("Box corners", () => Block.CornerRadius, v => Set(Block with { CornerRadius = v }), tip: "Radius of the four outer corners of the box")),
            form.Card("All cutouts",
                form.Length("Wall", () => Block.Wall, v => Waiting.For(() => Set(Block with { Wall = v })), .5, "What stays between cutouts, to the edge of the box, and where a cutout is cut back"),
                form.Length("Tool clearance", () => Block.Clearance ?? TraceBlock.UsualClearance, v => Waiting.For(() => Set(Block with { Clearance = v })), .1, "Room between each tool and its cutout, on every side"),
                form.Length("Corner radius", () => Block.PocketRadius, v => Waiting.For(() => Set(Block with { PocketRadius = v })), .5, "Of the corners of every cutout. 0 leaves them as they are. A large one takes room from tools with sharp corners"),
                form.Length("Top bevel", () => Block.Bevel, v => Set(Block with { Bevel = v }), .2, "Slope at the upper edge of every cutout, which leads the tools in. 0 for none"),
                form.Caption("The wall is the same everywhere: between cutouts, to the edge of the box, and where one cutout is cut back for another. Cutouts snap to it. Pockets that you draw are cut as large as they are drawn, without tool clearance.")),
            form.Card("Caption",
                form.Text("Text", () => Block.Text, v => Set(Block with { Text = v }), "Letters on the upper side, beside the cutouts"),
                form.When(() => Block.Text.Length > 0,
                    form.Choice("Letters", () => Block.CaptionStyle, v => Set(Block with { CaptionStyle = v }), (CaptionStyle.Raised, "Raised"), (CaptionStyle.Cut, "Notched into the block")),
                    form.Choice("Edge", () => Block.CaptionSide, v => Waiting.For(() => Set(Block with { CaptionSide = v })), (CaptionSide.Back, "Back"), (CaptionSide.Front, "Front"), (CaptionSide.Left, "Left"), (CaptionSide.Right, "Right")),
                    form.Row(form.Length("From the middle", () => Block.CaptionAt, v => Set(Block with { CaptionAt = v }), tip: "To the right, or up"), form.Length("Letter height", () => Block.CaptionSize, v => Waiting.For(() => Set(Block with { CaptionSize = v })), .5)),
                    form.Caption("Drag the caption along the edges under Layout or 3D."))),
            form.Section("Pieces",
                form.Choice("Print in", () => Split.Mode, v => Cut(Split with { Mode = v }), (SplitMode.AsNeeded, "As many pieces as needed"), (SplitMode.OnePiece, "One piece"), (SplitMode.EachTool, "A piece for each tool"), (SplitMode.Own, "Where I cut it")),
                form.When(() => Split.Mode != SplitMode.OnePiece,
                    JointFields.Pieces(form, () => (Split.IsGlued, Split.Link, Split.Joints), (isGlued, link, count) => Cut(Split with { IsGlued = isGlued, Link = link, Joints = count })),
                    form.When(() => !Split.IsGlued, form.Caption("Pieces apart in 3D shows the joints. Shallow material, such as the floor below a cutout, has room for rails and keys, but not for magnets, and rails do not click there."))),
                form.When(() => Split.Mode == SplitMode.AsNeeded, form.Caption("A box that is too large for the printer is cut between the tools, and through one only if there is no other way.")),
                form.When(() => Split.Mode == SplitMode.EachTool, form.Caption("Straight cuts between all tools. Tools that are merged stay on one piece. A piece that is still too large is cut again.")),
                form.When(() => Split.Mode != SplitMode.OnePiece,
                    form.Actions("Add a cut",
                        form.Enabled(Ui.Button("Vertical", () => Add(true), null, "From the back to the front, with a piece at its left and one at its right"), Has),
                        form.Enabled(Ui.Button("Horizontal", () => Add(false), null, "From the left to the right, with a piece behind it and one in front"), Has))),
                form.When(() => Split.Mode == SplitMode.Own && Split.Cuts.Count > 0,
                    form.Entries("Cut", 60, () => Split.Cuts.Select(Describe).ToList(), () => cut = Math.Clamp(cut, 0, Math.Max(0, Split.Cuts.Count - 1)), i =>
                    {
                        cut = i;
                        form.Refresh();
                    }),
                    form.Length("Place", () => Selected is { } c ? Math.Round(c.At - (c.IsUpright ? Area().X : Area().Y), 2) : 0, v => { if (Selected is { } c) Change(c with { At = v + (c.IsUpright ? Area().X : Area().Y) }); }, tip: "From the left edge of the box, or from its front edge"),
                    form.Choice("Cuts through", () => Selected?.Beside is null, on => { if (Selected is { } c) Change(c with { Beside = on ? null : c.IsUpright ? Area().Y + Area().Height / 2 : Area().X + Area().Width / 2 }); }, (true, "The whole box"), (false, "Only one piece")),
                    form.When(() => Selected?.Beside is not null, form.Length("At the piece", () => Selected is { Beside: { } b } c ? Math.Round(b - (c.IsUpright ? Area().Y : Area().X), 2) : 0, v => { if (Selected is { } c) Change(c with { Beside = v + (c.IsUpright ? Area().Y : Area().X) }); }, tip: "Any place in the piece that is cut, from the front or the left edge of the box")),
                    form.Button("Delete this cut", () => Cut(Split with { Cuts = Split.Cuts.Where((_, i) => i != cut).ToArray() }), isDangerous: true)),
                form.When(() => stage.Split is { } s && s.Lines.Any(s.IsThin),
                    form.Button("Make room for the walls", () => Waiting.For(() => session.Execute(new MakeRoomForCuts()))),
                    form.Caption("A cut leaves less wall beside a tool than there is to the edge of the box. This moves the tools there apart, and the box grows by as much.")),
                form.When(() => Split.Mode != SplitMode.OnePiece, form.Caption("The dashed lines under Layout and 3D are the cuts. Drag them. They turn red where a wall is too thin."))),
            form.Section("Printer",
                form.Row(form.Length("Bed width", () => Printer.Width, v => Set(Printer with { Width = v })), form.Length("Depth", () => Printer.Depth, v => Set(Printer with { Depth = v }))),
                form.Length("Print height", () => Printer.Height, v => Set(Printer with { Height = v })),
                form.Caption("Parts that do not fit are reported above the preview.")),
            form.Section("Save for other tools",
                form.Text("Name", () => name ?? session.Project.Name, v => name = v),
                form.Actions("All as one",
                    form.Enabled(Ui.Button("To library", () => Keep(name, false), null, "Add all cutouts to the shape library, as one insert"), Has),
                    form.Enabled(Ui.Button("To a file…", files.SaveInset, null, "Save all cutouts as one insert"), Has)),
                form.Actions("Each by itself",
                    form.Enabled(Ui.Button("To library", () => Keep(null, true), null, "Add each cutout to the shape library"), Has),
                    form.Enabled(Ui.Button("To files…", files.SaveEach, null, "Save each cutout as its own file"), Has)),
                form.Caption("In any other tool, open Insert. Under Traced tools, load a file or pick a shape from the library. It goes beside holes, slots and compartments. To print this box by itself, export it from the File menu.")),
            form.When(() => entries.Count > 0, form.Section("Shape library",
                form.Entries("Shape", 60, () => entries.Select(e => e.Name).ToList(), () => shape = Math.Clamp(shape, 0, Math.Max(0, entries.Count - 1)), i =>
                {
                    shape = i;
                    form.Refresh();
                }),
                form.Button("Delete from the library", () =>
                {
                    if (shape < entries.Count) session.RemoveFromLibrary(entries[shape].Name);
                    form.Refresh();
                }, isDangerous: true),
                form.Caption("Projects that use a shape keep their own copy."))));

        // The scene is built in the background, and tells where the cuts are.
        stage.Built += form.Refresh;
        stage.Canvas.CutPicked += i =>
        {
            cut = i;
            form.Refresh();
        };

        void Keep(string? wanted, bool isEach)
        {
            session.AddToLibrary(wanted ?? "", isEach);
            form.Refresh();
        }
    }

    int cut;
    SplitDesign Split => session.Project.Split;
    Printer Printer => session.Project.Printer;
    BoxCut? Selected => cut >= 0 && cut < Split.Cuts.Count ? Split.Cuts[cut] : null;
    void Cut(SplitDesign changed) => Waiting.For(() => session.Execute(new ChangeSplit(changed)));
    void Set(Printer changed) => Waiting.For(() => session.Execute(new ChangePrinter(changed)));
    void Change(BoxCut changed) => Cut(Split with { Cuts = Split.Cuts.Select((c, i) => i == cut ? changed : c).ToArray() });

    void Add(bool isUpright)
    {
        Waiting.For(() => session.Execute(new AddCut(isUpright)));
        cut = Split.Cuts.Count - 1;
        if (stage.IsPlain) stage.Show(StageMode.Layout);
    }

    string Describe(BoxCut c)
    {
        var units = CraftPreferences.Shared;
        var area = stage.Area;
        return $"{(c.IsUpright ? "Vertical" : "Horizontal")}, {units.Format(Math.Round(c.At - (c.IsUpright ? area.X : area.Y), 1))} {units.Label()} from the {(c.IsUpright ? "left" : "front")}{(c.Beside is null ? "" : ", one piece")}";
    }

    TraceBlock Block => session.Project.Block;
    void Set(TraceBlock changed) => session.Execute(new ChangeBlock(changed));
    public FrameworkElement View { get; }
}
