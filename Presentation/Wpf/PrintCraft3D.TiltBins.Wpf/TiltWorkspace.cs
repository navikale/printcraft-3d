using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.TiltBins.Editing;
using PrintCraft3D.TiltBins.Views;

namespace PrintCraft3D.TiltBins;

/// <summary>The WPF user interface of the tool. Connects the views to a <see cref="TiltSession"/>; everything the tool does is in there.</summary>
public sealed class TiltWorkspace : IDocumentWorkspace, IDockedWorkspace
{
    const string Guide = "Cabinet holds the ready-made sets, the size, the arrangement, the joints of units on each other and side by side, the pattern on the sides, the top, and mountings for a wall. Bin holds what is inside, what the bin turns on, what keeps it closed, the knob, the pattern on the front and the label. Sections of a panel open with a click on their title, and a right-click on a panel offers to open or close all of them. The sign at the right of a title explains the section. Drag the name of a number to the left or right to change it.\n\n" +
        "Add copies of a unit and choose under Arrangement if they stand beside or on the ones before. Joint - stacked holds units on each other, and Joint - sides holds neighbors together, also a high one beside several low ones. The heights of units on each other add up exactly.\n\n" +
        "Drag the knobs in the 3D view to resize the selected unit. Esc cancels.\n\n" +
        "A bin opens until its sides meet the lintel, and stops there. If a unit is high and shallow, or low and deep, the bin opens less far or leaves room behind it. A note above the 3D view tells you.\n\n" +
        "Cabinets are printed on their backs, so nothing has to be bridged. With a mounting at the back they are printed standing. Only fixed hooks need supports. The number of magnets to buy is above the 3D view and in the print kit.";

    readonly IUnitPreferences units = CraftPreferences.Shared;
    readonly TiltSession session;
    readonly SettingsForm form;
    readonly PreviewArea preview;
    readonly Grid view = new() { Focusable = true, FocusVisualStyle = null };
    readonly ProjectFiles files;

    public TiltWorkspace()
    {
        var user = new WpfUserInteraction(() => Window.GetWindow(view));
        var module = new TiltBinsModule(new(user, new WpfTextOutlines(), CraftPreferences.DataFolder));
        session = module.Session;
        form = new(units);
        preview = new(session, units);
        files = new(session, module.Exporters, form.Commit);

        view.Children.Add(preview.View);
        Panes = new ToolPane[] { new("unit", "Cabinet", new UnitPane(session, form).View), new("bin", "Bin", new BinPane(session, form).View) };
        const string undoIcon = "M4,9 H14 A5.5,5.5 0 0 1 14,20 H9 M8,4.5 L3.5,9 8,13.5", redoIcon = "M20,9 H10 A5.5,5.5 0 0 0 10,20 H15 M16,4.5 L20.5,9 16,13.5";
        HeaderContent = Ui.Across(
            Ui.Tool("M4,4 H16 L20,8 V20 H4 Z M8,4 V9 H15 V4 M7,20 V13 H17 V20", "Save (Ctrl+S)", files.Save), Ui.ToolSeparator(),
            Ui.Tool(undoIcon, "Undo (Ctrl+Z)", Undo), Ui.Tool(redoIcon, "Redo (Ctrl+Y)", Redo), Ui.ToolSeparator(), preview.Toolbar);
        Menus = new(files.MenuEntries,
            new[] { MenuEntry.Create("_Undo", Undo, "Ctrl+Z", undoIcon), MenuEntry.Create("_Redo", Redo, "Ctrl+Y", redoIcon) },
            preview.MenuEntries,
            new[] { MenuEntry.Create("Tilt-Out Bins _guide", () => user.Inform("Tilt-Out Bins guide", Guide)) });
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
        session.Activate((TiltDocument)document);
    }

    public bool Close(IToolDocument document)
    {
        form.Commit();
        return session.Close((TiltDocument)document);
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
