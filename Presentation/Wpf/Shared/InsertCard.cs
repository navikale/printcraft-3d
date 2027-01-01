using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ToolViews;

/// <summary>The settings of a loose insert, which are the same in all tools.</summary>
static class InsertCard
{
    /// <summary>The choice of what is inside, and the settings that belong to it.</summary>
    /// <param name="conflict">Tells what is in the way of a block.</param>
    /// <param name="container">What the block goes into, which can be made larger for it.</param>
    /// <param name="inside">The choice between a block, dividers and nothing.</param>
    /// <param name="pick">What is picked in the 3D view, of the containers.</param>
    /// <param name="containerIndex">Which of them the settings are for.</param>
    /// <param name="others">What else can be inside without a block. It is hidden while there is one.</param>
    public static UIElement Create(SettingsForm form, Func<InsertDesign> read, Action<InsertDesign> write, Func<string?> conflict, Func<InsertContainer?> container, InsideChoice inside, InsidePick pick, Func<int> containerIndex, params UIElement[] others)
    {
        var presets = PresetMenu.Button("Start from a layout…", "Replace the cells of the block", InsertPresets.All.Select(p => new PresetChoice(p.Name, p.Description, () => Picture(p), () => write(p.ApplyTo(read())), p.Group)));
        var selected = new System.Runtime.CompilerServices.StrongBox<int>();
        pick.Changed += () =>
        {
            if (pick.Id is not { Section: >= 0 and var section } || section == selected.Value) return;
            selected.Value = section;
            form.Refresh();
        };
        Button owner = null!;
        void Add(IReadOnlyList<InsertSection> added)
        {
            var design = read();
            var target = container();
            (double Width, double Depth)? size = null;
            bool isChanged = false;
            foreach (var section in added.Take(InsertDesign.MostSections - (design.IsUsed ? design.Sections.Count : 0)))
            {
                var changed = design.Adding(section, design.IsUsed ? selected.Value + 1 : design.Sections.Count);
                int at = Math.Max(0, changed.Sections.ToList().FindLastIndex(s => ReferenceEquals(s.Shape, section.Shape) || s.Equals(section)));
                if (section.Shape is not null && target is not null)
                {
                    if (MakeRoom(design, changed, at, target, ref size, Window.GetWindow(owner)) is not { } fitted) continue;
                    changed = fitted;
                }
                (design, selected.Value, isChanged) = (changed, at, true);
            }
            if (!isChanged) return;
            if (size is null) write(design);
            else target!.Apply(design, size);
        }
        // Without a block, what is in the way of one is in the way of a shape too.
        string? Obstacle() => read().IsUsed ? read().Sections.Count < InsertDesign.MostSections ? null : "The block has as many groups of cells as it can hold." : conflict();
        var obstacle = Ui.Text("", "Caption").Spaced(0, 0, 0, PropertyRow.Gap);
        form.OnRefresh(() => (obstacle.Text, obstacle.Visibility) = Obstacle() is { } reason ? ($"No shape can be loaded now. {reason}", Visibility.Visible) : ("", Visibility.Collapsed));
        Button library = null!;
        library = Ui.Button("From the shape library  ▾", () =>
        {
            var menu = new ContextMenu { PlacementTarget = library, Placement = PlacementMode.Bottom };
            foreach (var entry in LibraryEntries(s => Add(new[] { s }), () => Window.GetWindow(library))) menu.Items.Add(entry);
            menu.IsOpen = true;
        }, null, "Shapes that the Shape Tracer added to its library").Spaced(0, 0, 0, PropertyRow.Gap);
        System.Windows.Automation.AutomationProperties.SetName(library, "From the shape library");
        Button file = null!;
        file = Ui.Button("Load from a file…", () => LoadFiles(Add, Window.GetWindow(file)), null, "Cutouts that the Shape Tracer saved, as .sccut or .sctrace files").Spaced(0, 0, 0, PropertyRow.Gap);
        System.Windows.Automation.AutomationProperties.SetName(file, "Load from a file");
        owner = file;
        return Ui.Stack(
            form.Card("Traced tools", form.Blocked(file, Obstacle), form.Blocked(library, Obstacle), obstacle),
            form.Section("Inside",
                inside.Fields(form),
                form.When(() => read().IsUsed, presets.Spaced(0, 0, 0, PropertyRow.Gap),
                    form.Row(form.Length("Block height", () => read().Height, v => write(read() with { Height = v }), tip: "0 for as high as there is room"), form.Length("Wall between cells", () => read().Web, v => write(read() with { Web = v }), .2)))),
            form.When(() => read().IsUsed, Cells(form, read, write, selected, s => Add(new[] { s }), i => pick.Set(InsideId.Cells(containerIndex(), i)))),
            form.When(() => !read().IsUsed, others));
    }

    /// <summary>Asks what to do if a new shape has no room: make the container larger, or cut the shape off.</summary>
    /// <param name="size">Of the container, if it was changed. Gets the new one.</param>
    /// <returns>Null if the shape is not wanted then.</returns>
    static InsertDesign? MakeRoom(InsertDesign before, InsertDesign design, int section, InsertContainer container, ref (double Width, double Depth)? size, Window? window)
    {
        var now = size ?? container.Size();
        var room = container.Room(now.Width, now.Depth);
        int lacking = before.IsUsed && room is { Count: >= 3 } ? InsertBlock.Lacking(before, room).Count : 0;
        if (InsertFit.Fits(design, section, room, lacking)) return design;
        (double Width, double Depth)? larger = null;
        (InsertDesign Design, double Left)? trimmed = null;
        var pointer = System.Windows.Input.Mouse.OverrideCursor;
        System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
        try { (larger, trimmed) = (InsertFit.Enlarged(design, section, container, now, lacking), InsertFit.Trimmed(design, section, room, lacking)); }
        finally { System.Windows.Input.Mouse.OverrideCursor = pointer; }
        var units = CraftPreferences.Shared;
        string Measures(double width, double depth) => $"{units.Format(width)} × {units.Format(depth)} {units.Label()}";
        var s = design.Sections[section];
        var ways = new List<(string Name, string Description)>();
        if (larger is { } l) ways.Add(($"Make the {container.Name} larger", $"From {Measures(now.Width, now.Depth)} to {Measures(l.Width, l.Depth)}, so everything has room.{container.Remark}"));
        if (trimmed is { } t) ways.Add(("Trim the cutout", $"Cuts it off where there is no room, which leaves {t.Left:0%} of it. The tool itself may not fit any more."));
        var needs = InsetShape.Of(s.Shape!, s.Turn).Bounds;
        string text = $"\"{s.Shape!.Name}\" needs {Measures(needs.Width, needs.Height)}, which is more than the {container.Name} has free.";
        if (ways.Count == 0)
        {
            ThemedDialog.Show(window, $"{text} The {container.Name} cannot be made large enough, and too little of the cutout would be left if it was trimmed.", "There is no room for the cutout");
            return null;
        }
        int picked = ThemedDialog.Choose(window, text, "There is no room for the cutout", ways);
        if (picked < 0) return null;
        if (ways[picked].Name.StartsWith("Trim", StringComparison.Ordinal)) return trimmed!.Value.Design;
        size = larger;
        return design;
    }

    /// <summary>The groups of cells in a list, and the settings of the selected one.</summary>
    static UIElement Cells(SettingsForm form, Func<InsertDesign> read, Action<InsertDesign> write, System.Runtime.CompilerServices.StrongBox<int> selected, Action<InsertSection> add, Action<int> show)
    {
        int Selected() => selected.Value = Math.Clamp(selected.Value, 0, Math.Max(0, read().Sections.Count - 1));
        InsertSection Section() => read().Sections.Count > 0 ? read().Sections[Selected()] : new();
        void Set(InsertSection changed) => write(read() with { Sections = read().Sections.Select((s, i) => i == selected.Value ? changed : s).ToArray() });
        void Change(Action<List<InsertSection>> change)
        {
            var sections = read().Sections.ToList();
            change(sections);
            write(read() with { Sections = sections });
        }
        void Move(int by)
        {
            int from = Selected(), to = from + by;
            if (to >= 0 && to < read().Sections.Count) Change(sections => ((sections[from], sections[to]), selected.Value) = ((sections[to], sections[from]), to));
        }
        bool Is(InsertCell kind) => Section().Kind == kind;
        FrameworkElement Size(string name, Func<double> value, Func<double, InsertSection> change, string? tip = null) => form.Length(name, value, v => Set(change(v)), .1, tip);
        // Counted cells begin with as many as are common for their size.
        UIElement Count(string what) => Ui.Stack(
            form.Check("As many as fit", () => Section().Count == 0, on => Set(Section() with { Count = on ? 0 : 4 })),
            form.When(() => Section().Count > 0, form.Count(what, () => Section().Count, v => Set(Section() with { Count = Math.Max(1, v) }))));

        return Ui.Stack(
            form.Section("Cells, from the left to the right",
                form.Entries("Group of cells", InsertDesign.MostSections, () => read().Sections.Select(s => (s.IsBelow ? "      ↳  " : "") + Describe(s)).ToList(), Selected, i =>
                {
                    selected.Value = i;
                    show(i);
                    form.Refresh();
                }),
                Ui.ToolRow(
                    AddButton(add, form, () => read().Sections.Count < InsertDesign.MostSections),
                    form.Enabled(Ui.RowTool(Icons.Copy, "Duplicate these cells", () => add(Section())), () => read().Sections.Count < InsertDesign.MostSections),
                    form.Enabled(Ui.RowTool(Icons.Up, "Move these cells up in the list", () => Move(-1)), () => Selected() > 0),
                    form.Enabled(Ui.RowTool(Icons.Down, "Move these cells down in the list", () => Move(1)), () => Selected() + 1 < read().Sections.Count),
                    form.Enabled(Ui.RowTool(Icons.Delete, "Delete these cells", () => Change(sections => sections.RemoveAt(Selected())), isDangerous: true), () => read().Sections.Count > 1))),
            form.When(() => read().HasPlaces, form.Button("Arrange side by side again", () => write(read().WithoutPlaces()))),
            form.Section("Selected cells",
                form.When(() => Is(InsertCell.Holes), Size("Hole diameter", () => Section().Diameter, v => Section() with { Diameter = v }, "About half a millimeter more than what goes in"), Count("Number of holes")),
                form.When(() => Is(InsertCell.Slots),
                    form.Row(Size("Slot width", () => Section().Diameter, v => Section() with { Diameter = v }, "Diameter of the coins, or width of the cards"), Size("Slot thickness", () => Section().Thickness, v => Section() with { Thickness = v })), Count("Number of slots")),
                form.When(() => Is(InsertCell.Compartments), form.Row(form.Count("Cells across", () => Section().Columns, v => Set(Section() with { Columns = v })), form.Count("Cells deep", () => Section().Rows, v => Set(Section() with { Rows = v })))),
                form.When(() => Is(InsertCell.Traced), Traced(form, () => Section(), Set, Count("Number of copies"))),
                form.More("More options",
                    form.When(() => Selected() > 0, form.Choice("Place", () => Section().IsBelow, v => Set(Section() with { IsBelow = v }), (false, "Beside the cells before them"), (true, "In front of the cells before them"))),
                    form.Text("Caption", () => Section().Text, v => Set(Section() with { Text = v }), "Raised letters behind the cells"),
                    form.Row(form.Length("Width of the group", () => Section().Width, v => Set(Section() with { Width = v }), tip: "0 for what the cells need, or for a share of what is free"), form.Length("Cell depth", () => Section().Depth, v => Set(Section() with { Depth = v }), tip: "0 for the whole height, or for slots and traced shapes as deep as they need")))));
    }

    /// <summary>The settings of pockets that were traced from a photo.</summary>
    static UIElement Traced(SettingsForm form, Func<InsertSection> read, Action<InsertSection> set, UIElement count)
    {
        var none = new TracedInset();
        TracedInset Shape() => read().Shape ?? none;
        void Set(TracedInset changed) => set(read() with { Shape = changed });
        return Ui.Stack(count,
            form.Row(form.Count("Turn, in degrees", () => (int)Math.Round(read().Turn), v => set(read() with { Turn = v }), "To the left"), form.Button("Turn by 90°", () => set(read() with { Turn = read().Turn + 90 }))),
            form.Button("Mirror", () => Set(Shape().Mirrored())),
            form.Length("Clearance", () => Shape().Pockets.Count > 0 ? Shape().Pockets[0].Clearance : 0, v => Set(Shape() with { Pockets = Shape().Pockets.Select(p => p with { Clearance = v }).ToArray() }), .1, "Room around the tools on every side"),
            form.Check("Finger grabs", () => Shape().HasGrabs, on => Set(Shape().WithGrabs(on)), "Room for thumb and finger beside the tools"),
            form.Caption("Trace more tools from photos with the Shape Tracer, and add them to its library."));
    }

    /// <summary>The shapes in the library, and those in files. Looked up when the menu opens, since the Shape Tracer adds to them.</summary>
    static IReadOnlyList<Control> LibraryEntries(Action<InsertSection> add, Func<Window?> owner)
    {
        var entries = InsetLibrary.Shared.Entries().Select(e => (Control)MenuEntry.Create(e.Name.Replace("_", "__"), () => { if (Load(e.Path, owner()) is { } s) add(s); })).ToList();
        if (entries.Count == 0) entries.Add(new MenuItem { Header = "The Shape Tracer adds shapes here", IsEnabled = false });
        return entries;
    }

    static MenuItem TracedShapes(Action<InsertSection> add, Func<Window?> owner)
    {
        var entries = LibraryEntries(add, owner).ToList();
        entries.Add(new Separator());
        entries.Add(MenuEntry.Create("From a file…", () => LoadFiles(loaded => { foreach (var s in loaded) add(s); }, owner())));
        return MenuEntry.Group("Traced shapes", entries);
    }

    static InsertSection? Load(string path, Window? owner)
    {
        try { return InsertSection.Of(InsetLibrary.Read(path)); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException or NotSupportedException)
        {
            ThemedDialog.Show(owner, $"{System.IO.Path.GetFileName(path)}: {ex.Message}", "Could not load the shape", image: MessageBoxImage.Error);
            return null;
        }
    }

    /// <summary>Asks for files with traced shapes, of which several can be loaded at once.</summary>
    static void LoadFiles(Action<IReadOnlyList<InsertSection>> add, Window? owner)
    {
        var dialog = new OpenFileDialog { Filter = $"Traced shapes (*.{InsetLibrary.Extension}, *.sctrace)|*.{InsetLibrary.Extension};*.sctrace|All files|*.*", Title = "Load traced shapes", Multiselect = true };
        if (dialog.ShowDialog(owner) != true) return;
        var loaded = dialog.FileNames.Select(f => Load(f, owner)).OfType<InsertSection>().ToList();
        if (loaded.Count > 0) add(loaded);
    }

    /// <summary>Opens a menu with common sizes, and with plain cells to size freely.</summary>
    static Button AddButton(Action<InsertSection> add, SettingsForm form, Func<bool> isEnabled)
    {
        var menu = new ContextMenu();
        foreach (var group in InsertPresets.Sizes.GroupBy(s => s.Group)) menu.Items.Add(MenuEntry.Group(group.Key, group.Select(s => MenuEntry.Create(s.Name, () => add(s.Section)))));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry.Create("Round holes", () => add(new() { Diameter = 10, Count = 4 })));
        menu.Items.Add(MenuEntry.Create("Slots", () => add(new() { Kind = InsertCell.Slots, Diameter = 20, Count = 4 })));
        menu.Items.Add(MenuEntry.Create("Compartments", () => add(new() { Kind = InsertCell.Compartments, Columns = 1, Rows = 2 })));
        Button button = null!;
        MenuItem? traced = null;
        button = Ui.RowTool(Icons.Add, "Add cells", () =>
        {
            if (traced is not null) menu.Items.Remove(traced);
            menu.Items.Insert(0, traced = TracedShapes(add, () => Window.GetWindow(button)));
            (menu.PlacementTarget, menu.Placement, menu.IsOpen) = (button, PlacementMode.Bottom, true);
        });
        return form.Enabled(button, isEnabled);
    }

    static string Describe(InsertSection s)
    {
        string size = $"{CraftPreferences.Shared.Format(s.Diameter)}", unit = CraftPreferences.Shared.Label();
        string what = s.Kind switch
        {
            InsertCell.Holes => $"{Many("hole")}, {size} {unit}",
            InsertCell.Slots => $"{Many("slot")}, {size} × {CraftPreferences.Shared.Format(s.Thickness)} {unit}",
            InsertCell.Traced => s.Count == 1 ? s.Shape?.Name ?? "" : s.Count == 0 ? $"{s.Shape?.Name}, as many as fit" : $"{s.Count} × {s.Shape?.Name}",
            _ => s.Columns * s.Rows == 1 ? "1 compartment" : $"{s.Columns} × {s.Rows} compartments"
        };
        return s.Text.Length > 0 ? $"{s.Text}  ·  {what}" : what;

        string Many(string cell) => s.Count == 0 ? $"All {cell}s that fit" : s.Count == 1 ? $"1 {cell}" : $"{s.Count} {cell}s";
    }

    /// <summary>A block of a common size with the layout.</summary>
    static IReadOnlyList<PaintedMesh> Picture(InsertPreset preset)
    {
        if (InsertBlock.Build(preset.ApplyTo(new()), Polygons.RoundPolygon(Outlines.Rectangle(new(0, 0, 150, 100)), 8), 0, 28, new WpfTextOutlines(), new()) is not { } block) return Array.Empty<PaintedMesh>();
        var parts = new List<PaintedMesh> { new(SmoothMesh.Convert(block.Mesh, 0, block.TextStart), Color.FromRgb(206, 212, 218), default, 0) };
        if (block.TextStart < block.Mesh.Vertices.Count) parts.Add(new(SmoothMesh.Convert(block.Mesh, block.TextStart, block.Mesh.Vertices.Count), Color.FromRgb(40, 46, 54), default, 0));
        return parts;
    }
}
