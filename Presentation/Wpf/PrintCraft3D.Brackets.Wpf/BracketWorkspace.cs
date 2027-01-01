using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.Brackets.Editing;
using PrintCraft3D.Brackets.Views;

namespace PrintCraft3D.Brackets;

/// <summary>The WPF user interface of the tool. Connects the views to a <see cref="BracketSession"/>; everything the tool does is in there.</summary>
public sealed class BracketWorkspace : IDocumentWorkspace, IDockedWorkspace
{
    const string Guide = "Holder says what the bracket holds and how large it is. Mounting says what holds the bracket itself. Both panels work on the selected bracket; a project can hold several, which stand side by side. The button \"Add a ready-made bracket\" has thirty of them, sorted by what they are for. Sections of a panel open with a click on their title. The sign at the right of a title explains the section. Drag the name of a number to the left or right to change it.\n\n" +
        "Most holders go with most mountings. A choice that does not is greyed out, and its tooltip says why. The reason is mostly how the part has to be printed: every bracket is designed so that one way to lay it on the printer needs no supports. The view Print layout shows it.\n\n" +
        "The plate grows by itself if the holder or the screws need more room, and a note above the 3D view says so. The line above the 3D view also lists what to buy, such as screws, nuts, magnets and bearings. The print kit has the same list.\n\n" +
        "Drag the knobs in the 3D view to change the selected bracket. Esc cancels.\n\n" +
        "Printed brackets are weaker than metal ones, above all where layers are pulled apart. Use 4 or more walls, test a bracket with more than it has to carry, and do not trust one with anything that could hurt somebody if it fell. PETG and ASA keep their shape in the warmth of a power supply or the sun, and bend further in clips; PLA does not.";

    readonly IUnitPreferences units = CraftPreferences.Shared;
    readonly BracketSession session;
    readonly SettingsForm form;
    readonly PreviewArea preview;
    readonly Grid view = new() { Focusable = true, FocusVisualStyle = null };
    readonly ProjectFiles files;

    public BracketWorkspace()
    {
        var user = new WpfUserInteraction(() => Window.GetWindow(view));
        var module = new BracketsModule(new(user, CraftPreferences.DataFolder));
        session = module.Session;
        form = new(units);
        preview = new(session, units);
        files = new(session, module.Exporters, form.Commit);

        view.Children.Add(preview.View);
        Panes = new ToolPane[] { new("holder", "Holder", new HolderPane(session, form).View), new("mounting", "Mounting", new MountingPane(session, form).View) };
        const string undoIcon = "M4,9 H14 A5.5,5.5 0 0 1 14,20 H9 M8,4.5 L3.5,9 8,13.5", redoIcon = "M20,9 H10 A5.5,5.5 0 0 0 10,20 H15 M16,4.5 L20.5,9 16,13.5";
        HeaderContent = Ui.Across(
            Ui.Tool("M4,4 H16 L20,8 V20 H4 Z M8,4 V9 H15 V4 M7,20 V13 H17 V20", "Save (Ctrl+S)", files.Save), Ui.ToolSeparator(),
            Ui.Tool(undoIcon, "Undo (Ctrl+Z)", Undo), Ui.Tool(redoIcon, "Redo (Ctrl+Y)", Redo), Ui.ToolSeparator(), preview.Toolbar);
        Menus = new(files.MenuEntries,
            new[] { MenuEntry.Create("_Undo", Undo, "Ctrl+Z", undoIcon), MenuEntry.Create("_Redo", Redo, "Ctrl+Y", redoIcon) },
            preview.MenuEntries,
            new[] { MenuEntry.Create("Brackets and Holders _guide", () => user.Inform("Brackets and Holders guide", Guide)) });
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
        session.Activate((BracketDocument)document);
    }

    public bool Close(IToolDocument document)
    {
        form.Commit();
        return session.Close((BracketDocument)document);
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
