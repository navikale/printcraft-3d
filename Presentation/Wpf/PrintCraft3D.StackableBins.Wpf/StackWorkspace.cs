using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.StackableBins.Editing;
using PrintCraft3D.StackableBins.Views;

namespace PrintCraft3D.StackableBins;

/// <summary>The WPF user interface of the tool. Connects the views to a <see cref="StackSession"/>; everything the tool does is in there.</summary>
public sealed class StackWorkspace : IDocumentWorkspace, IDockedWorkspace
{
    const string Guide = "Stack comes first. It holds the ready-made stacks and presets, and what all bins share: their outside size, walls, stacking fit, lip and latches. Bins, Lid and Insert hold the design of each bin. Sections of a panel open with a click on their title, and a right-click on a panel offers to open or close all of them. The sign at the right of a title explains the section. Drag the name of a number to the left or right to change it.\n\n" +
        "Add bins from presets and change them: open the full front, cut openings into the walls, perforate walls and floor, add a label with a printed insert (a wide one goes around the corners, unless it is set to be straight), ribs and a front ramp. Lid has the lid on top and the hinged one at the front. Insert has fixed dividers, slots for movable ones, or a loose block with holes, slots and compartments, which can start from a layout.\n\n" +
        "Bins and lids center themselves on sloped rims. Latch arms on a bin lock the bin or lid above; pull their tabs outwards to release it.\n\n" +
        "A stack can also be made of drawers, each in a sleeve of its own, or be a toolbox whose trays fold out on links. Choose them under Stack. Joint - stacked sets what holds parts on top of each other, and Joint - sides what joins neighboring stacks.\n\nRest the pointer on a preset to see a picture of it.\n\n" +
        "Print layout shows every part as it is printed. Print a small bin first to check the clearance of your printer.";

    readonly IUnitPreferences units = CraftPreferences.Shared;
    readonly StackSession session;
    readonly SettingsForm form;
    readonly PreviewArea preview;
    readonly Grid view = new() { Focusable = true, FocusVisualStyle = null };
    readonly ProjectFiles files;

    public StackWorkspace()
    {
        var user = new WpfUserInteraction(() => Window.GetWindow(view));
        var module = new StackableBinsModule(new(user, new WpfTextOutlines(), CraftPreferences.DataFolder));
        session = module.Session;
        form = new(units);
        preview = new(session, units);
        files = new(session, module.Exporters, form.Commit);

        view.Children.Add(preview.View);
        Panes = new ToolPane[] { new("stack", "Stack", new StackPane(session, form).View), new("bins", "Bins", new BinPane(session, form).View), new("lid", "Lid", new LidPane(session, form).View), new("insert", "Insert", new InsertPane(session, form).View) };
        const string undoIcon = "M4,9 H14 A5.5,5.5 0 0 1 14,20 H9 M8,4.5 L3.5,9 8,13.5", redoIcon = "M20,9 H10 A5.5,5.5 0 0 0 10,20 H15 M16,4.5 L20.5,9 16,13.5";
        HeaderContent = Ui.Across(
            Ui.Tool("M4,4 H16 L20,8 V20 H4 Z M8,4 V9 H15 V4 M7,20 V13 H17 V20", "Save (Ctrl+S)", files.Save), Ui.ToolSeparator(),
            Ui.Tool(undoIcon, "Undo (Ctrl+Z)", Undo), Ui.Tool(redoIcon, "Redo (Ctrl+Y)", Redo), Ui.ToolSeparator(), preview.Toolbar);
        Menus = new(files.MenuEntries,
            new[] { MenuEntry.Create("_Undo", Undo, "Ctrl+Z", undoIcon), MenuEntry.Create("_Redo", Redo, "Ctrl+Y", redoIcon) },
            preview.MenuEntries,
            new[] { MenuEntry.Create("Stackable Bins _guide", () => user.Inform("Stackable Bins guide", Guide)) });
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
        session.Activate((StackDocument)document);
    }

    public bool Close(IToolDocument document)
    {
        form.Commit();
        return session.Close((StackDocument)document);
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
