using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.HoseAdapters.Editing;
using PrintCraft3D.HoseAdapters.Views;

namespace PrintCraft3D.HoseAdapters;

/// <summary>The WPF user interface of the tool. Connects the views to a <see cref="AdapterSession"/>; everything the tool does is in there.</summary>
public sealed class AdapterWorkspace : IDocumentWorkspace, IDockedWorkspace
{
    const string Guide = "Every adapter has a lower and an upper end, each with its own panel, and a part between them that slopes from one to the other and can bend. All panels work on the selected adapter; a project can hold several, which stand side by side. Sections of a panel open with a click on their title. The sign at the right of a title explains the section. Drag the name of a number to the left or right to change it.\n\n" +
        "Type the size of what an end goes with, not of the adapter: the outside of a pipe for a sleeve, and the inside of a hose for a tube or barbs. Clearance and walls are added. Measure with calipers, and print a short ring of 5 mm first to try the fit. Names such as 1 1/4 in say little about the real diameter.\n\n" +
        "Steps make one end for several hoses, and a taper lets it jam, as on vacuum cleaners. Threads for pipes, garden hoses and bottles have known measures. Print them with layers of 0.2 mm or less, and seal them with a rubber washer or thread tape.\n\n" +
        "The view In use shows pieces of the pipes and hoses in the ends. They are not parts, and are not exported. Drag the knobs in the 3D view to change the selected adapter. Esc cancels.\n\n" +
        "Adapters stand as they are printed, and a flange lies on the printer. Slopes are never steeper than 45°, so nothing needs supports except bends of more than 45°.\n\n" +
        "Layers let a little water through: use 4 or more walls and PETG. Do not use printed adapters for gas, hot exhaust, drinking water or anything under pressure. Moving dust charges plastic with static electricity, so ground the hoses of a dust collector.";

    readonly IUnitPreferences units = CraftPreferences.Shared;
    readonly AdapterSession session;
    readonly SettingsForm form;
    readonly PreviewArea preview;
    readonly Grid view = new() { Focusable = true, FocusVisualStyle = null };
    readonly ProjectFiles files;

    public AdapterWorkspace()
    {
        var user = new WpfUserInteraction(() => Window.GetWindow(view));
        var module = new HoseAdaptersModule(new(user, CraftPreferences.DataFolder));
        session = module.Session;
        form = new(units);
        preview = new(session, units);
        files = new(session, module.Exporters, form.Commit);

        view.Children.Add(preview.View);
        Panes = new ToolPane[] { new("adapter", "Adapter", new AdapterPane(session, form).View), new("below", "Lower end", new EndPane(session, form, false).View), new("above", "Upper end", new EndPane(session, form, true).View) };
        const string undoIcon = "M4,9 H14 A5.5,5.5 0 0 1 14,20 H9 M8,4.5 L3.5,9 8,13.5", redoIcon = "M20,9 H10 A5.5,5.5 0 0 0 10,20 H15 M16,4.5 L20.5,9 16,13.5";
        HeaderContent = Ui.Across(
            Ui.Tool("M4,4 H16 L20,8 V20 H4 Z M8,4 V9 H15 V4 M7,20 V13 H17 V20", "Save (Ctrl+S)", files.Save), Ui.ToolSeparator(),
            Ui.Tool(undoIcon, "Undo (Ctrl+Z)", Undo), Ui.Tool(redoIcon, "Redo (Ctrl+Y)", Redo), Ui.ToolSeparator(), preview.Toolbar);
        Menus = new(files.MenuEntries,
            new[] { MenuEntry.Create("_Undo", Undo, "Ctrl+Z", undoIcon), MenuEntry.Create("_Redo", Redo, "Ctrl+Y", redoIcon) },
            preview.MenuEntries,
            new[] { MenuEntry.Create("Hose Adapters _guide", () => user.Inform("Hose Adapters guide", Guide)) });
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
        session.Activate((AdapterDocument)document);
    }

    public bool Close(IToolDocument document)
    {
        form.Commit();
        return session.Close((AdapterDocument)document);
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
