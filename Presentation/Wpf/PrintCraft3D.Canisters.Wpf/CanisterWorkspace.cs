using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.Canisters.Editing;
using PrintCraft3D.Canisters.Views;

namespace PrintCraft3D.Canisters;

/// <summary>The WPF user interface of the tool. Connects the views to a <see cref="CanisterSession"/>; everything the tool does is in there.</summary>
public sealed class CanisterWorkspace : IDocumentWorkspace, IDockedWorkspace
{
    const string Guide = "Body comes first. It holds the ready-made sets and what all canisters share: size, shape, walls, and the joint that closes them and stacks them. Canisters holds the height, form, wall pattern and label of each. Lid holds the top, the edge and the seal of the lid on the selected canister. In a stack, only the top canister has one. Insert holds what is inside of the selected canister: dividers, an inner bin, a round insert, or a loose block with holes, slots and compartments, which can start from a layout. Sections of a panel open with a click on their title, and a right-click on a panel offers to open or close all of them. The sign at the right of a title explains the section. Drag the name of a number to the left or right to change it.\n\n" +
        "Joints: a thread screws on, a twist-lock closes with a short turn and a click, a snap joint is pushed on, and a slip joint only slides on. Turn clockwise to close. Snap and slip joints can have a neck with the outline of the body, such as a rectangle.\n\n" +
        "Open containers, such as trays, pen holders and desk organizers, are an arrangement under Body. Their rim can slope down to the front, and they can hold dividers, an inner bin, or a round insert. Under Mounting, they get hooks, keyholes, magnets, a tab that slides under a mattress, or plates that are screwed to a wall, above the back or at both sides. Feet hold on with pegs, or with screws from the inside. The ready-made sets show examples; rest the pointer on one to see a picture. Side by side, a rail and a groove join neighbors.\n\n" +
        "A label can be raised, cut in, or an insert: a separate plate that slides into a holder on the front, so it can be changed or have another color. It follows the shape of the wall, unless you choose a straight label. Raised and block letters can be printed separately, to be glued on.\n\n" +
        "Drag the knobs in the 3D view to resize the selected canister and the lid. The exploded view has knobs for the neck too. Esc cancels.\n\n" +
        "A canister that stands in another one has a socket in its bottom. Print it with supports under its floor, or choose a separate floor disc under Body, which drops in through the neck. Glue the disc in to make it tight.\n\n" +
        "Joints depend on the accuracy of your printer. Print a low canister and a lid first, and change the clearance under Body if they are too tight or loose.";

    readonly IUnitPreferences units = CraftPreferences.Shared;
    readonly CanisterSession session;
    readonly SettingsForm form;
    readonly PreviewArea preview;
    readonly Grid view = new() { Focusable = true, FocusVisualStyle = null };
    readonly ProjectFiles files;

    public CanisterWorkspace()
    {
        var user = new WpfUserInteraction(() => Window.GetWindow(view));
        var module = new CanistersModule(new(user, new WpfTextOutlines(), CraftPreferences.DataFolder));
        session = module.Session;
        form = new(units);
        preview = new(session, units);
        files = new(session, module.Exporters, form.Commit);

        view.Children.Add(preview.View);
        Panes = new ToolPane[] { new("body", "Body", new BodyPane(session, form).View), new("canisters", "Canisters", new CanisterPane(session, form).View), new("lid", "Lid", new LidPane(session, form).View), new("insert", "Insert", new InsertPane(session, form).View) };
        const string undoIcon = "M4,9 H14 A5.5,5.5 0 0 1 14,20 H9 M8,4.5 L3.5,9 8,13.5", redoIcon = "M20,9 H10 A5.5,5.5 0 0 0 10,20 H15 M16,4.5 L20.5,9 16,13.5";
        HeaderContent = Ui.Across(
            Ui.Tool("M4,4 H16 L20,8 V20 H4 Z M8,4 V9 H15 V4 M7,20 V13 H17 V20", "Save (Ctrl+S)", files.Save), Ui.ToolSeparator(),
            Ui.Tool(undoIcon, "Undo (Ctrl+Z)", Undo), Ui.Tool(redoIcon, "Redo (Ctrl+Y)", Redo), Ui.ToolSeparator(), preview.Toolbar);
        Menus = new(files.MenuEntries,
            new[] { MenuEntry.Create("_Undo", Undo, "Ctrl+Z", undoIcon), MenuEntry.Create("_Redo", Redo, "Ctrl+Y", redoIcon) },
            preview.MenuEntries,
            new[] { MenuEntry.Create("Canisters & Trays _guide", () => user.Inform("Canisters & Trays guide", Guide)) });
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
        session.Activate((CanisterDocument)document);
    }

    public bool Close(IToolDocument document)
    {
        form.Commit();
        return session.Close((CanisterDocument)document);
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
