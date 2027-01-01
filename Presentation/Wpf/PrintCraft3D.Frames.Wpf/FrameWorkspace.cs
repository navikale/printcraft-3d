using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PrintCraft3D.Frames.Editing;
using PrintCraft3D.Frames.Views;

namespace PrintCraft3D.Frames;

/// <summary>The WPF user interface of the tool. Connects the views to a <see cref="FrameSession"/>; everything the tool does is in there.</summary>
public sealed class FrameWorkspace : IDocumentWorkspace, IDockedWorkspace
{
    const string Guide = "Frame holds the ready-made sets, the size of what goes into the frame, the front with its profile and pattern, a text, and the pieces of large frames. Inside holds what is in the frame: a picture, the dial of a clock, a sign, cloth or a canvas, with glass, a mat with windows, the back, and a way out for a cable. Mount holds keyholes, a pocket for a nail, magnets, a stand, and the joints between neighbors. Sections of a panel open with a click on their title, and a right-click on a panel offers to open or close all of them. The sign at the right of a title explains the section. Drag the name of a number to the left or right to change it.\n\n" +
        "Drag the knobs in the 3D view to resize the selected frame. Esc cancels. Exploded shows the parts in the order in which they are put in.\n\n" +
        "Glass, movements, magnets and screws are bought. What is needed is listed above the 3D view and in the print kit, in its size.\n\n" +
        "Print all parts as they lie in the print layout; they need no supports. Try a small frame first to check the clearance.";

    readonly IUnitPreferences units = CraftPreferences.Shared;
    readonly FrameSession session;
    readonly SettingsForm form;
    readonly PreviewArea preview;
    readonly Grid view = new() { Focusable = true, FocusVisualStyle = null };
    readonly ProjectFiles files;

    public FrameWorkspace()
    {
        var user = new WpfUserInteraction(() => Window.GetWindow(view));
        var module = new FramesModule(new(user, new WpfTextOutlines(), CraftPreferences.DataFolder));
        session = module.Session;
        form = new(units);
        preview = new(session, units);
        files = new(session, module.Exporters, form.Commit);

        view.Children.Add(preview.View);
        Panes = new ToolPane[] { new("frame", "Frame", new FramePane(session, form).View), new("inside", "Inside", new ContentPane(session, form).View), new("mount", "Mount", new MountPane(session, form).View) };
        const string undoIcon = "M4,9 H14 A5.5,5.5 0 0 1 14,20 H9 M8,4.5 L3.5,9 8,13.5", redoIcon = "M20,9 H10 A5.5,5.5 0 0 0 10,20 H15 M16,4.5 L20.5,9 16,13.5";
        HeaderContent = Ui.Across(
            Ui.Tool("M4,4 H16 L20,8 V20 H4 Z M8,4 V9 H15 V4 M7,20 V13 H17 V20", "Save (Ctrl+S)", files.Save), Ui.ToolSeparator(),
            Ui.Tool(undoIcon, "Undo (Ctrl+Z)", Undo), Ui.Tool(redoIcon, "Redo (Ctrl+Y)", Redo), Ui.ToolSeparator(), preview.Toolbar);
        Menus = new(files.MenuEntries,
            new[] { MenuEntry.Create("_Undo", Undo, "Ctrl+Z", undoIcon), MenuEntry.Create("_Redo", Redo, "Ctrl+Y", redoIcon) },
            preview.MenuEntries,
            new[] { MenuEntry.Create("Frames _guide", () => user.Inform("Frames guide", Guide)) });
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
        session.Activate((FrameDocument)document);
    }

    public bool Close(IToolDocument document)
    {
        form.Commit();
        return session.Close((FrameDocument)document);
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
