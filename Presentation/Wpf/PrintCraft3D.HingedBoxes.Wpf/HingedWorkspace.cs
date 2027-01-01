using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.HingedBoxes.Editing;
using PrintCraft3D.HingedBoxes.Views;

namespace PrintCraft3D.HingedBoxes;

/// <summary>The WPF user interface of the tool. Connects the views to a <see cref="HingedSession"/>; everything the tool does is in there.</summary>
public sealed class HingedWorkspace : IDocumentWorkspace, IDockedWorkspace
{
    const string Guide = "Box holds the ready-made sets, the inside size, the walls, the ribs, the hinges and latches with their screws, the joints that hold neighbors together, and a label, whose plate goes around the corners if it is wide. Lid holds the look of the lid and the gasket. Insert divides the base: with dividers that are printed with it, or with a loose block. Start the block from a layout, or add holes, slots and compartments of any size and number to its list of cells. Sections of a panel open with a click on their title, and a right-click on a panel offers to open or close all of them. The sign at the right of a title explains the section. Drag the name of a number to the left or right to change it.\n\n" +
        "Drag the knobs in the 3D view to resize the selected box. The closed view has a knob for the height of the lid too. Esc cancels.\n\n" +
        "Hinges and latches turn on screws, which you buy. The list of what is needed is above the 3D view and in the print kit. Every screw bites into the last part it goes through. Leave it a little loose.\n\n" +
        "Print the gasket in a soft material, such as TPU, or lay a foam or rubber cord into the groove. Without a soft ring, the box keeps out dust but not water.\n\n" +
        "Print the base and the lid as they lie in the print layout; they need no supports. PETG lasts longer than PLA for latches and hinges.";

    readonly IUnitPreferences units = CraftPreferences.Shared;
    readonly HingedSession session;
    readonly SettingsForm form;
    readonly PreviewArea preview;
    readonly Grid view = new() { Focusable = true, FocusVisualStyle = null };
    readonly ProjectFiles files;

    public HingedWorkspace()
    {
        var user = new WpfUserInteraction(() => Window.GetWindow(view));
        var module = new HingedBoxesModule(new(user, new WpfTextOutlines(), CraftPreferences.DataFolder));
        session = module.Session;
        form = new(units);
        preview = new(session, units);
        files = new(session, module.Exporters, form.Commit);

        view.Children.Add(preview.View);
        Panes = new ToolPane[] { new("box", "Box", new BoxPane(session, form).View), new("lid", "Lid", new LidPane(session, form).View), new("insert", "Insert", new InsertPane(session, form).View) };
        const string undoIcon = "M4,9 H14 A5.5,5.5 0 0 1 14,20 H9 M8,4.5 L3.5,9 8,13.5", redoIcon = "M20,9 H10 A5.5,5.5 0 0 0 10,20 H15 M16,4.5 L20.5,9 16,13.5";
        HeaderContent = Ui.Across(
            Ui.Tool("M4,4 H16 L20,8 V20 H4 Z M8,4 V9 H15 V4 M7,20 V13 H17 V20", "Save (Ctrl+S)", files.Save), Ui.ToolSeparator(),
            Ui.Tool(undoIcon, "Undo (Ctrl+Z)", Undo), Ui.Tool(redoIcon, "Redo (Ctrl+Y)", Redo), Ui.ToolSeparator(), preview.Toolbar);
        Menus = new(files.MenuEntries,
            new[] { MenuEntry.Create("_Undo", Undo, "Ctrl+Z", undoIcon), MenuEntry.Create("_Redo", Redo, "Ctrl+Y", redoIcon) },
            preview.MenuEntries,
            new[] { MenuEntry.Create("Hinged Boxes _guide", () => user.Inform("Hinged Boxes guide", Guide)) });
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
        session.Activate((HingedDocument)document);
    }

    public bool Close(IToolDocument document)
    {
        form.Commit();
        return session.Close((HingedDocument)document);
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
        // A box with text that is not entered yet undoes its own changes first.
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
