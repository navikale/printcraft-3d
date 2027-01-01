using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Views;

namespace PrintCraft3D.ShapeTracer;

/// <summary>The WPF user interface of the tool. Connects the views to a <see cref="TraceSession"/>; everything the tool does is in there.</summary>
public sealed class ShapeTracerWorkspace : IDocumentWorkspace, IDockedWorkspace
{
    const string Guide = "Lay your tools on a white sheet of US Letter or A4 paper, on something darker, and take a photo from above with all four corners in view. The app finds the paper, takes out the tilt of the camera, and traces the tools in their true size.\n\n" +
        "Photo shows the picture. If the corners are not on those of the paper, drag them there. Set the size of the paper under Photo. Rotate in the toolbar turns the photo, the box with all tools, or only the selected tool by 90°.\n\n" +
        "Trace shows the paper from above. Use Paint and Erase where a tool was not found completely; hold Shift for a straight line. Erasing across a cutout puts a wall there, or splits a tool in the photo that was not changed by hand yet. With Edit edge, drag its straight edges, corners and curves; Shift and a drag make a new corner, and Delete takes one away. With Straighten, red dots mark small steps, bumps and round corners: click one to make it even or sharp, or Even out all edges for all steps and bumps. Also, red lines show every place where an edge can go straight: click one to choose it. Or drag a line along a part of an edge to make that part straight; it snaps to level and upright. A line may end beside the tool, at an orange dot: drag the next one from there, and they meet in a square corner. A click beside a tool does so for the whole side, with square corners. Dashed lines square to it show what its ends are level with, and turn orange where they meet an edge. Click a line or side again to undo it. Orange shapes are finger grabs: drag them, or their ends. Outlines are drawn with straight lines and smooth curves; other forms are under Tool, in the section Shape.\n\n" +
        "Under Tool, set how deep each pocket is, for one tool or for all. A thick tool is closer to the camera and looks larger, which is taken out: tools are taken to be as high as the box.\n\n" +
        "Layout shows the pockets in their places in the block, and 3D the finished block with the tools in it. All tools above the view work in both just as under Trace. With Select, drag cutouts to move them. The orange band around the others shows the space to keep, cutouts snap to it, and the wall between them is written there. Double-click an edge of a cutout to move it outwards, until the usual wall is left to the next cutout or to the edge of the box. Arrange puts all cutouts in order at once. Add a shape lets you draw a simple form where it should be, or put a finished shape there. A filled area is the opposite of a cutout: the material stays there in every cutout that it lies over. Any shape can be filled under Tool, Shape. The dashed line around tools under Trace is their clearance. It is set once for all tools under Box, like the corner radius of the cutouts and the one wall that stays between them, to the edge of the box, and where one is cut back. The caption, raised or notched into the block, can be dragged along all edges. Drag the white squares around an added pocket to resize it, and those of the bin to set its size. Edges snap to others nearby, unless Ctrl is held. Show on the photo puts the layout over the photo in true size, so the bin can be dragged to lines that were drawn on the paper. If sizes are wrong, check the paper size under Photo, or pick Measure under Trace, drag along something whose length is known, and enter that length. Drag a cutout over another, and the app asks whether to merge them, or to cut one back with a wall between them. Hold Shift and click another cutout to make both one tool, with or without the wall between them.\n\n" +
        "Set the size of your printer under Box. A box that is too large for it is cut into pieces between the tools. Under Pieces, choose one for each tool instead, or add vertical and horizontal cuts, and drag the dashed lines in the layout. Make room for the walls moves tools apart where a cut leaves too little beside them. Pieces are just cut, with flat faces, or held by rails, keys or magnets. Pieces apart in the 3D view shows them.\n\n" +
        "To use the cutouts in drawers, bins, canisters and boxes, add them to the shape library under Box. The Insert panel of every tool has them under Traced tools. It can also load a project of this tool, or a file with cutouts.\n\n" +
        "Before a long print, print the thin test piece from the File menu and try your tools in it.";

    readonly IUnitPreferences units = CraftPreferences.Shared;
    readonly TraceSession session;
    readonly SettingsForm form;
    readonly Stage stage;
    readonly Grid view = new() { Focusable = true, FocusVisualStyle = null };
    readonly ProjectFiles files;

    public ShapeTracerWorkspace()
    {
        var user = new WpfUserInteraction(() => Window.GetWindow(view));
        var module = new ShapeTracerModule(new(user, new WpfTextOutlines(), new PhotoCodec(), CraftPreferences.DataFolder, InsetLibrary.Shared));
        session = module.Session;
        form = new(units);
        files = new(session, module.Exporters, form.Commit);
        stage = new(session, units, files, files.OpenPhoto, () => { if (!files.PastePhoto()) ShowStatus("There is no picture to paste."); });

        view.Children.Add(stage.View);
        Panes = new ToolPane[] { new("photo", "Photo", new PhotoPane(session, form, stage, files).View), new("block", "Box", new BlockPane(session, form, stage, files).View), new("tool", "Tool", new ToolPaneView(session, form, stage).View) };
        const string undoIcon = "M4,9 H14 A5.5,5.5 0 0 1 14,20 H9 M8,4.5 L3.5,9 8,13.5", redoIcon = "M20,9 H10 A5.5,5.5 0 0 0 10,20 H15 M16,4.5 L20.5,9 16,13.5";
        HeaderContent = Ui.Across(
            Ui.Tool("M4,4 H16 L20,8 V20 H4 Z M8,4 V9 H15 V4 M7,20 V13 H17 V20", "Save (Ctrl+S)", files.Save), Ui.ToolSeparator(),
            Ui.Tool(undoIcon, "Undo (Ctrl+Z)", Undo), Ui.Tool(redoIcon, "Redo (Ctrl+Y)", Redo), Ui.ToolSeparator(), stage.Toolbar);
        Menus = new(files.MenuEntries,
            new[] { MenuEntry.Create("_Undo", Undo, "Ctrl+Z", undoIcon), MenuEntry.Create("_Redo", Redo, "Ctrl+Y", redoIcon) },
            stage.MenuEntries,
            new[] { MenuEntry.Create("Shape Tracer _guide", () => user.Inform("Shape Tracer guide", Guide)) });
        session.StatusChanged += ShowStatus;
        stage.Failed += ShowStatus;
        view.Loaded += (_, _) => view.Focus();
        session.Changed += Refresh;
        session.DocumentsChanged += () => DocumentsChanged?.Invoke();
        units.UnitSystemChanged += OnUnitSystemChanged;
        Refresh();
    }

    public FrameworkElement View => view;
    public FrameworkElement? HeaderContent { get; }
    public FrameworkElement? RailContent => null;
    public IReadOnlyList<ToolPane> Panes { get; }
    public WorkspaceMenus Menus { get; }
    public string Status { get; private set; } = "";
    public event Action? StatusChanged;
    public string Title { get; private set; } = "";
    public event Action<string>? TitleChanged;

    public IReadOnlyList<IToolDocument> Documents => session.Documents;
    public IToolDocument? ActiveDocument => session.Document;
    public event Action? DocumentsChanged;

    public void New()
    {
        form.Commit();
        session.New();
    }

    public void Open(string path)
    {
        form.Commit();
        Waiting.For(() => session.Open(path));
    }

    public void Activate(IToolDocument document)
    {
        form.Commit();
        session.Activate((TraceDocument)document);
    }

    public bool Close(IToolDocument document)
    {
        form.Commit();
        return session.Close((TraceDocument)document);
    }

    void Undo()
    {
        form.Commit();
        session.Undo();
    }

    void Redo()
    {
        form.Commit();
        session.Redo();
    }

    void ShowStatus(string text)
    {
        Status = text;
        StatusChanged?.Invoke();
    }

    public void OnThemeChanged() => stage.Redraw();

    public void HandleKey(KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        // A box with text that is not entered yet undoes its own changes first.
        bool isTyping = Keyboard.FocusedElement is TextBox { CanUndo: true };
        if (e.Key == Key.S) files.Save();
        else if (e.Key == Key.V && Keyboard.FocusedElement is not TextBox) { if (!files.PastePhoto()) return; }
        else if (e.Key == Key.Z && !isTyping) Undo();
        else if (e.Key == Key.Y && !isTyping) Redo();
        else return;
        e.Handled = true;
    }

    void Refresh()
    {
        Title = session.Project.Name;
        TitleChanged?.Invoke(Title);
        DocumentsChanged?.Invoke();
        form.Refresh();
        stage.Refresh();
    }

    void OnUnitSystemChanged(UnitSystem unit) => view.Dispatcher.Invoke(Refresh);

    public void Close()
    {
        form.Commit();
        stage.Close();
        units.UnitSystemChanged -= OnUnitSystemChanged;
        session.Close();
    }
}
