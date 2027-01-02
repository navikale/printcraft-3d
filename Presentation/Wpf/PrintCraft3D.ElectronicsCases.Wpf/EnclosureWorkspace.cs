using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.ElectronicsCases.Editing;
using PrintCraft3D.ElectronicsCases.Views;

namespace PrintCraft3D.ElectronicsCases;

/// <summary>The WPF user interface of the tool. Connects the views to a <see cref="EnclosureSession"/>; everything the tool does is in there.</summary>
public sealed class EnclosureWorkspace : IDocumentWorkspace, IDockedWorkspace
{
    const string Guide = "Board says what goes into the case: choose a known board, or type the size and the holes of your own. Openings has the connectors, Case the walls and the lid, and Mounting what holds the case. All panels work on the selected case; a project can hold several, which stand side by side. Sections of a panel open with a click on their title. The sign at the right of a title explains the section. Drag the name of a number to the left or right to change it.\n\n" +
        "Places are measured from the left front corner of the board, seen from above. Known boards follow the drawings of their makers where there are any, but boards differ, above all those of other makers. Measure yours, and print a first case fast and thin.\n\n" +
        "The case leaves room for connectors that stand out, so the board goes in from above. The lid lies on the walls and reaches into the case with a ring. Snap-on ridges, latches, magnets or screws close it, with or without a hinge.\n\n" +
        "The view Open shows the board in its place. It is not a part, and is not exported. Drag the knobs in the 3D view to change the size of the board, or to move the selected opening. Esc cancels.\n\n" +
        "A choice that does not go with the rest is greyed out, and its tooltip says why. What had to be left out is listed above the 3D view, and so is what to buy, such as screws, inserts, magnets and fans. All parts print without supports unless a note says so.\n\n" +
        "Only for low voltage, such as from USB, a battery or a small power supply. Do not put mains voltage into a printed case: plastic for printers burns, softens in the heat, and has gaps between its layers. Use PETG or ASA for boards that get warm.";

    readonly IUnitPreferences units = CraftPreferences.Shared;
    readonly EnclosureSession session;
    readonly SettingsForm form;
    readonly Selection selection;
    readonly PreviewArea preview;
    readonly Grid view = new() { Focusable = true, FocusVisualStyle = null };
    readonly ProjectFiles files;

    public EnclosureWorkspace()
    {
        var user = new WpfUserInteraction(() => Window.GetWindow(view));
        var module = new ElectronicsCasesModule(new(user, new WpfTextOutlines(), CraftPreferences.DataFolder));
        session = module.Session;
        form = new(units);
        selection = new(session);
        preview = new(session, selection, units);
        files = new(session, module.Exporters, form.Commit);

        view.Children.Add(preview.View);
        Panes = new ToolPane[] { new("board", "Board", new BoardPane(session, selection, form).View), new("openings", "Openings", new PortsPane(session, selection, form).View), new("case", "Case", new CasePane(session, selection, form).View), new("mounting", "Mounting", new MountingPane(session, selection, form).View) };
        selection.Changed += Refresh;
        const string undoIcon = "M4,9 H14 A5.5,5.5 0 0 1 14,20 H9 M8,4.5 L3.5,9 8,13.5", redoIcon = "M20,9 H10 A5.5,5.5 0 0 0 10,20 H15 M16,4.5 L20.5,9 16,13.5";
        HeaderContent = Ui.Across(
            Ui.Tool("M4,4 H16 L20,8 V20 H4 Z M8,4 V9 H15 V4 M7,20 V13 H17 V20", "Save (Ctrl+S)", files.Save), Ui.ToolSeparator(),
            Ui.Tool(undoIcon, "Undo (Ctrl+Z)", Undo), Ui.Tool(redoIcon, "Redo (Ctrl+Y)", Redo), Ui.ToolSeparator(), preview.Toolbar);
        Menus = new(files.MenuEntries,
            new[] { MenuEntry.Create("_Undo", Undo, "Ctrl+Z", undoIcon), MenuEntry.Create("_Redo", Redo, "Ctrl+Y", redoIcon) },
            preview.MenuEntries,
            new[] { MenuEntry.Create("Electronics Cases _guide", () => user.Inform("Electronics Cases guide", Guide)) });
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
        session.Activate((EnclosureDocument)document);
    }

    public bool Close(IToolDocument document)
    {
        form.Commit();
        return session.Close((EnclosureDocument)document);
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
