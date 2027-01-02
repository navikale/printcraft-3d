using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.WoodworkingJigs.Editing;
using PrintCraft3D.WoodworkingJigs.Views;

namespace PrintCraft3D.WoodworkingJigs;

/// <summary>The WPF user interface of the tool. Connects the views to a <see cref="JigSession"/>; everything the tool does is in there.</summary>
public sealed class JigWorkspace : IDocumentWorkspace, IDockedWorkspace
{
    const string Guide = "Pick what the jig is for under Type: each kind begins with measures that are usual for it. All panels work on the selected jig; a project can hold several, which stand side by side. Sections of a panel open with a click on their title. The sign at the right of a title explains the section. Drag the name of a number to the left or right to change it.\n\n" +
        "Distances are measured from the edges of the board. Stops lie against those edges, and notches in the plate show the middle of each hole, to line it up with a pencil mark. Turn on Mirrored for the other side of a door.\n\n" +
        "Holes: type the size of the drill, or of the metal sleeve. Printed holes come out small, so Add to holes makes them wider. Print the test piece first. The text above the preview says where the stop on the drill goes.\n\n" +
        "Dowels: one guide goes over the end of a board, and the other on the face of its neighbor. Use both from the same side edge, with the same face outside.\n\n" +
        "Router templates: type the size that you want to cut, your bit, and the outside of the guide bushing or the bearing. The template gets larger or smaller by half of the difference. Cut in steps of a few millimeters.\n\n" +
        "Pocket holes: the router slides down a slope to the stop, so the pocket ends where the screw goes. Holders, spacers and clamping blocks keep boards in place while glue sets. The radius gauge goes on the end of a caliper: push it on until it stops, and move the depth rod to the curve.\n\n" +
        "Jigs that are too long for the printer are cut between the holes and joined. They print with the upper side down, without supports. Paper templates in the File menu have the true size: print them at 100 %, and check the line of 50 mm.\n\n" +
        "Try every jig on scrap wood. Clamp the jig and the wood, keep hands away from the cutter, unplug machines to set them up, and wear eye protection. Plastic wears and melts: use sleeves for many holes, drill slowly, and replace worn jigs.";

    readonly IUnitPreferences units = CraftPreferences.Shared;
    readonly JigSession session;
    readonly SettingsForm form;
    readonly PreviewArea preview;
    readonly Grid view = new() { Focusable = true, FocusVisualStyle = null };
    readonly ProjectFiles files;

    public JigWorkspace()
    {
        var user = new WpfUserInteraction(() => Window.GetWindow(view));
        var module = new WoodworkingJigsModule(new(user, new WpfTextOutlines(), CraftPreferences.DataFolder));
        session = module.Session;
        form = new(units);
        preview = new(session, units);
        files = new(session, module.Exporters, form.Commit);

        view.Children.Add(preview.View);
        Panes = new ToolPane[] { new("jig", "Jig", new JigPane(session, form).View), new("plate", "Plate", new PlatePane(session, form).View) };
        const string undoIcon = "M4,9 H14 A5.5,5.5 0 0 1 14,20 H9 M8,4.5 L3.5,9 8,13.5", redoIcon = "M20,9 H10 A5.5,5.5 0 0 0 10,20 H15 M16,4.5 L20.5,9 16,13.5";
        HeaderContent = Ui.Across(
            Ui.Tool("M4,4 H16 L20,8 V20 H4 Z M8,4 V9 H15 V4 M7,20 V13 H17 V20", "Save (Ctrl+S)", files.Save), Ui.ToolSeparator(),
            Ui.Tool(undoIcon, "Undo (Ctrl+Z)", Undo), Ui.Tool(redoIcon, "Redo (Ctrl+Y)", Redo), Ui.ToolSeparator(), preview.Toolbar);
        Menus = new(files.MenuEntries,
            new[] { MenuEntry.Create("_Undo", Undo, "Ctrl+Z", undoIcon), MenuEntry.Create("_Redo", Redo, "Ctrl+Y", redoIcon) },
            preview.MenuEntries,
            new[] { MenuEntry.Create("Woodworking Jigs _guide", () => user.Inform("Woodworking Jigs guide", Guide)) });
        session.StatusChanged += ShowStatus;
        preview.Failed += ShowStatus;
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
        session.Open(path);
    }

    public void Activate(IToolDocument document)
    {
        form.Commit();
        session.Activate((JigDocument)document);
    }

    public bool Close(IToolDocument document)
    {
        form.Commit();
        return session.Close((JigDocument)document);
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

    public void OnThemeChanged() => preview.Redraw();

    public void HandleKey(KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        // A unit with text that is not entered yet undoes its own changes first.
        bool isTyping = Keyboard.FocusedElement is TextBox { CanUndo: true };
        if (e.Key == Key.S) files.Save();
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
        preview.Refresh();
    }

    void OnUnitSystemChanged(UnitSystem unit) => view.Dispatcher.Invoke(Refresh);

    public void Close()
    {
        form.Commit();
        preview.Close();
        units.UnitSystemChanged -= OnUnitSystemChanged;
        session.Close();
    }
}
