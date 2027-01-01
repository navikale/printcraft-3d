using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Infrastructure;
using PrintCraft3D.DrawerOrganizer.Views;
using PrintCraft3D.DrawerOrganizer.Views.Preview;
using PrintCraft3D.DrawerOrganizer.Views.Settings;
using PrintCraft3D.DrawerOrganizer.Views.Shell;
using PrintCraft3D.ToolViews;

namespace PrintCraft3D.DrawerOrganizer;

/// <summary>The WPF user interface of the drawer organizer. Connects the views to a <see cref="DrawerSession"/>; everything the tool does is in there.</summary>
public sealed class DrawerWorkspace : IDocumentWorkspace, IDockedWorkspace
{
    const string Guide = "Drawer Organizer guide\n\nThe Drawer panel comes first. Start there from a ready-made layout or an even grid, and set the size of the drawer, the fixed gap, snapping, walls and printer. Sections of a panel open with a click on their title, and a right-click on a panel offers to open or close all of them. The sign at the right of a title explains the section. Drag the name of a number to the left or right to change it. Resize behavior is in the toolbar. Select bins in the Bins panel; Ctrl-click adds or removes selection, then choose Merge selected bins. Both the drawer and every bin can have their own outline under Shape: a preset, custom points dragged in the top view, or an imported SVG or DXF file. Blocked areas in Drawer keep bins away from screws and posts. Drag a bin in the top view, or its Move handle, to reposition it, and drag its edges or corners to resize it. Edges line up with other bins and walls; hold Ctrl to turn that off for a moment, and press Esc to cancel a drag. Double-click an edge to expand the bin up to the next boundary. Lid and Insert belong to the selected bins: a loose lid that lies on the rim, and dividers or a loose block with holes, slots and compartments, which can start from a layout. The Drawer panel also has base rings, and joints that hold neighboring bins together: rails and slots, loose keys, magnets, screws or clips. Choose project units in the toolbar; saved geometry remains in millimeters. Export STL, 3MF, or a print kit.";

    [Part] Grid WorkspaceGrid = null!;
    [Part] StackPanel HeaderPart = null!, DrawerPane = null!, BinsPane = null!;
    [Part] ContentControl DrawerShapeHost = null!, BinShapeHost = null!;
    [Part] Button SaveButton = null!, UndoButton = null!, RedoButton = null!;

    readonly JsonPreferences preferences = CraftPreferences.Shared;
    readonly DrawerSession session;
    readonly SettingsPanel[] panels;
    readonly BinPanel bins;
    readonly NudgeKeys nudge;
    readonly PreviewArea preview;
    readonly ProjectFileDialogs files;

    public DrawerWorkspace()
    {
        var root = ViewParts.Load("DrawerWorkspace.xaml");
        ViewParts.Bind(this, root);
        // The host places these parts separately.
        ((Grid)root).Children.Clear();

        var user = new WpfUserInteraction(() => Window.GetWindow(WorkspaceGrid));
        var module = new DrawerOrganizerModule(new(user, new WpfRegionOperations(), new WpfTextOutlines(), preferences, preferences, CraftPreferences.DataFolder));
        session = module.Session;

        preview = new PreviewArea(root, session, preferences, module);
        files = new ProjectFileDialogs(session, user);
        var (drawerShape, binShape) = (ViewParts.Load("ShapeEditor.xaml"), ViewParts.Load("ShapeEditor.xaml"));
        foreach (var part in new FrameworkElement[] { DrawerPane, BinsPane, drawerShape, binShape }) Sections.Adopt(part);
        var drawer = new DrawerPanel(root, session, preferences, module.Meshes);
        bins = new BinPanel(root, session, preferences, preview.Focus, () => files.ExportSelectedBin(module.Meshes));
        (DrawerShapeHost.Content, BinShapeHost.Content) = (drawerShape, binShape);
        var (lid, insert) = (new LidPanel(root, session, preferences), new InsertPanel(root, session, preferences));
        panels = new SettingsPanel[] { drawer, bins, new DrawerShapePanel(drawerShape, session, preferences, files.PickOutline), new BinShapePanel(binShape, session, preferences, files.PickOutline), new BlockedAreasPanel(root, session, preferences), new LipPanel(root, session, preferences), new LabelPanel(root, session, preferences), insert, lid, new JointPanel(root, session, preferences) };
        Panes = new ToolPane[]
        {
            new("drawer", "Drawer", Sections.Pane(DrawerPane)), new("bins", "Bins", Sections.Pane(BinsPane), bins.Focus),
            new("lid", "Lid", lid.View), new("insert", "Insert", insert.View)
        };
        Menus = new(
            FileMenu.Create(files, preview.ImageExporters.Concat(module.Exporters).ToList()),
            new[] { MenuEntry.Create("_Undo", session.Undo, "Ctrl+Z", "M4,9 H14 A5.5,5.5 0 0 1 14,20 H9 M8,4.5 L3.5,9 8,13.5"), MenuEntry.Create("_Redo", session.Redo, "Ctrl+Y", "M20,9 H10 A5.5,5.5 0 0 0 10,20 H15 M16,4.5 L20.5,9 16,13.5") },
            preview.MenuEntries,
            new[] { MenuEntry.Create("Drawer Organizer _guide", () => user.Inform("PrintCraft-3D Guide", Guide)) });
        SaveButton.Click += (_, _) => files.Save();
        UndoButton.Click += (_, _) => session.Undo();
        RedoButton.Click += (_, _) => session.Redo();
        nudge = new(session, preferences);

        session.Changed += Refresh;
        session.DocumentsChanged += () => DocumentsChanged?.Invoke();
        session.StatusChanged += message =>
        {
            Status = message;
            StatusChanged?.Invoke();
        };
        preferences.UnitSystemChanged += OnUnitSystemChanged;
        WorkspaceGrid.Loaded += (_, _) => WorkspaceGrid.Focus();
        OnUnitSystemChanged(preferences.CurrentUnit);
    }

    public FrameworkElement View => WorkspaceGrid;
    public FrameworkElement? HeaderContent => HeaderPart;
    public FrameworkElement? RailContent => null;
    public IReadOnlyList<ToolPane> Panes { get; }
    public WorkspaceMenus Menus { get; }
    public string Status { get; private set; } = "";
    public event Action? StatusChanged;
    public string Title { get; private set; } = "";
    public event Action<string>? TitleChanged;

    public IReadOnlyList<IToolDocument> Documents => session.Documents;
    public IToolDocument? ActiveDocument => session.Active;
    public event Action? DocumentsChanged;

    public void New() => session.New();

    public void Open(string path) => files.Open(path);

    public void Activate(IToolDocument document)
    {
        bins.CommitPendingSize();
        session.Activate((OrganizerDocument)document);
    }

    public bool Close(IToolDocument document)
    {
        session.Close((OrganizerDocument)document);
        return !session.Documents.Contains(document);
    }

    public void OnThemeChanged() => preview.Refresh();

    public void HandleKey(KeyEventArgs e)
    {
        // A box with text that is not entered yet undoes its own changes first.
        bool isTyping = Keyboard.FocusedElement is TextBox { CanUndo: true };
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S) files.Save();
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z && !isTyping) session.Undo();
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Y && !isTyping) session.Redo();
        else if (e.Key == Key.Escape && session.Gesture is not null) session.CancelGesture();
        else
        {
            nudge.Handle(e);
            return;
        }
        e.Handled = true;
    }

    void Refresh()
    {
        var name = session.Active.Project.Name;
        Title = string.IsNullOrWhiteSpace(name) ? OrganizerProject.DefaultName : name.Trim();
        TitleChanged?.Invoke(Title);
        DocumentsChanged?.Invoke();
        foreach (var panel in panels) panel.Refresh();
        preview.Refresh();
    }

    void OnUnitSystemChanged(UnitSystem unit)
    {
        if (!WorkspaceGrid.Dispatcher.CheckAccess())
        {
            WorkspaceGrid.Dispatcher.Invoke(() => OnUnitSystemChanged(unit));
            return;
        }
        foreach (var panel in panels) panel.Refresh(force: true);
        Refresh();
    }

    public void Close()
    {
        // Commit a size typed just before closing, then stop everything that could outlive the view.
        bins.CommitPendingSize();
        preferences.UnitSystemChanged -= OnUnitSystemChanged;
        session.SaveWorkspace();
    }
}
