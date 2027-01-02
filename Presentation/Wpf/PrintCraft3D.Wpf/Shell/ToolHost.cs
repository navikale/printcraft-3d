using System.Diagnostics;
using PrintCraft3D.Plugins;

namespace PrintCraft3D.Shell;

/// <summary>A tool that was opened.</summary>
public sealed record RunningTool(ToolEntry<IToolPlugin> Tool, IToolWorkspace Workspace);

/// <param name="Document">Null for a tool that has no documents. It has a single tab.</param>
public sealed record OpenTab(RunningTool Running, IToolDocument? Document)
{
    public string Title => Document?.Title ?? Running.Tool.Name;
}

/// <summary>Installs tools and runs them. Tools stay running in the background when another is opened, so switching never loses work.</summary>
public sealed class ToolHost
{
    readonly PluginCatalog<IToolPlugin> catalog;
    readonly IUnitPreferences units;
    readonly OpenToolStore store;
    readonly List<RunningTool> running = new();
    readonly List<OpenTab> tabs = new();

    public ToolHost(PluginCatalog<IToolPlugin> catalog, IUnitPreferences units, OpenToolStore store) => (this.catalog, this.units, this.store) = (catalog, units, store);

    public string Folder => catalog.Folder;
    public IReadOnlyList<ToolEntry<IToolPlugin>> Tools => catalog.Tools;
    public IReadOnlyList<RemovedTool> Uninstalled => catalog.Uninstalled;
    public ToolEntry<IToolPlugin>? Active { get; private set; }
    public IToolWorkspace? ActiveWorkspace => Find(Active)?.Workspace;
    /// <summary>The documents of all running tools, in the order they were opened.</summary>
    public IReadOnlyList<OpenTab> Tabs => tabs;
    public OpenTab? ActiveTab => Find(Active) is { } shown ? new(shown, (shown.Workspace as IDocumentWorkspace)?.ActiveDocument) : null;

    /// <summary>Another tool is open, or none.</summary>
    public event Action? ActiveChanged;
    public event Action<string>? TitleChanged;
    /// <summary>A tab was opened, closed, selected or renamed.</summary>
    public event Action? TabsChanged;
    /// <summary>Tools were added or removed.</summary>
    public event Action? ToolsChanged;
    /// <summary>A tool failed to start. Carries a message for the user.</summary>
    public event Action<string>? StartFailed;

    public bool IsActive(ToolEntry<IToolPlugin> tool) => tool.IsLoaded && tool.Id == Active?.Id;

    RunningTool? Find(ToolEntry<IToolPlugin>? tool) => tool is null ? null : running.FirstOrDefault(r => r.Tool.Id == tool.Id);

    /// <summary>Shows a tool, and starts it if needed.</summary>
    public bool Open(ToolEntry<IToolPlugin> tool)
    {
        if (Find(tool) is null && !Start(tool)) return false;
        if (IsActive(tool)) return true;
        Active = tool;
        ActiveChanged?.Invoke();
        Remember();
        return true;
    }

    bool Start(ToolEntry<IToolPlugin> tool)
    {
        try
        {
            var workspace = tool.Instance is IWorkspaceToolPlugin full ? full.CreateWorkspace() : new SimpleWorkspace(tool.Instance!, units);
            var id = tool.Id;
            workspace.TitleChanged += title => { if (Active?.Id == id) TitleChanged?.Invoke(title); };
            if (workspace is IDocumentWorkspace documents) documents.DocumentsChanged += SyncTabs;
            running.Add(new(tool, workspace));
        }
        catch (Exception ex)
        {
            StartFailed?.Invoke($"{tool.Name} could not start: {ex.Message}");
            return false;
        }
        SyncTabs();
        return true;
    }

    void Remember() => store.Save(new(running.Select(r => r.Tool.Id).ToList(), Active?.Id));

    /// <summary>Opens the tools that were open last time.</summary>
    public void Restore()
    {
        if (store.Load() is not { } saved)
        {
            OpenAny();
            return;
        }
        foreach (var tool in saved.Open.Distinct().Select(id => Tools.FirstOrDefault(t => t.IsLoaded && t.Id == id)).ToList()) if (tool is not null) Start(tool);
        if ((running.FirstOrDefault(r => r.Tool.Id == saved.Active) ?? running.FirstOrDefault()) is { } shown) Open(shown.Tool);
    }

    // ---- Tabs and files

    void SyncTabs()
    {
        var current = running.SelectMany(r => r.Workspace is IDocumentWorkspace documents ? documents.Documents.Select(d => new OpenTab(r, d)) : new[] { new OpenTab(r, null) }).ToList();
        tabs.RemoveAll(tab => !current.Contains(tab));
        tabs.AddRange(current.Except(tabs).ToList());
        TabsChanged?.Invoke();
    }

    public void Show(OpenTab tab)
    {
        if (tab.Document is { } document && tab.Running.Workspace is IDocumentWorkspace workspace && workspace.ActiveDocument != document) workspace.Activate(document);
        Open(tab.Running.Tool);
    }

    /// <summary>Shows the next tab, or the one before.</summary>
    public void Step(int by)
    {
        if (tabs.Count > 1 && ActiveTab is { } shown) Show(tabs[(tabs.IndexOf(shown) + by + tabs.Count) % tabs.Count]);
    }

    /// <summary>Closes a tab. A tool closes with its last one.</summary>
    public void Close(OpenTab tab)
    {
        if (tab is { Document: { } document, Running.Workspace: IDocumentWorkspace workspace })
        {
            bool isLast = workspace.Documents.Count == 1;
            if (!workspace.Close(document) || !isLast) return;
        }
        CloseTool(tab.Running);
    }

    /// <summary>Starts a new document. A tool that was not open shows what it had open before, if anything.</summary>
    public void New(ToolEntry<IToolPlugin> tool)
    {
        bool wasRunning = Find(tool) is not null;
        if (!Open(tool) || Find(tool)?.Workspace is not IDocumentWorkspace workspace) return;
        // A tool without earlier work starts with a new document by itself.
        if (wasRunning || workspace.Documents.Any(d => d.IsChanged || d.Path.Length > 0)) workspace.New();
    }

    /// <summary>Tools that open files, with their extensions.</summary>
    public IReadOnlyList<ToolEntry<IToolPlugin>> FileTools => Tools.Where(t => t.Instance is { FileExtensions.Count: > 0 }).ToList();

    /// <summary>Opens a file with the given tool, or with the first that knows its extension.</summary>
    /// <returns>False if no installed tool opens such files.</returns>
    public bool OpenFile(string path, ToolEntry<IToolPlugin>? tool = null)
    {
        var extension = System.IO.Path.GetExtension(path).TrimStart('.');
        tool ??= FileTools.FirstOrDefault(t => t.Instance!.FileExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase));
        if (tool is null) return false;
        if (Open(tool)) (ActiveWorkspace as IDocumentWorkspace)?.Open(path);
        return true;
    }

    void CloseTool(RunningTool tool)
    {
        int index = Math.Max(0, tabs.FindIndex(t => t.Running == tool));
        running.Remove(tool);
        Close(tool.Workspace);
        SyncTabs();
        if (Active?.Id == tool.Tool.Id)
        {
            Active = null;
            if (tabs.Count > 0) Show(tabs[Math.Min(index, tabs.Count - 1)]);
            else ActiveChanged?.Invoke();
        }
        Remember();
    }

    /// <summary>Opens the first tool that starts, unless one is open.</summary>
    public void OpenAny()
    {
        if (Active is not null) return;
        foreach (var tool in Tools.Where(t => t.IsLoaded).ToList()) if (Open(tool)) return;
    }

    public void Discover()
    {
        catalog.Discover();
        ToolsChanged?.Invoke();
    }

    /// <returns>The names of the tools that were added.</returns>
    public IReadOnlyList<string> Install(IEnumerable<string> files)
    {
        var before = Tools.Where(t => t.IsLoaded).ToHashSet();
        foreach (var file in files)
        {
            CloseToolsIn(file);
            catalog.Install(file);
        }
        ToolsChanged?.Invoke();
        return Tools.Where(t => t.IsLoaded && !before.Contains(t)).Select(t => t.Name).ToList();
    }

    /// <returns>False if the tool could not be loaded.</returns>
    public bool Enable(ToolEntry<IToolPlugin> tool)
    {
        catalog.Enable(tool.AssemblyPath);
        ToolsChanged?.Invoke();
        return Tools.Any(t => t.IsLoaded && t.AssemblyPath == tool.AssemblyPath);
    }

    public void Remove(ToolEntry<IToolPlugin> tool)
    {
        CloseToolsIn(tool.AssemblyPath);
        catalog.Remove(tool.AssemblyPath);
        ToolsChanged?.Invoke();
    }

    public void Delete(ToolEntry<IToolPlugin> tool)
    {
        CloseToolsIn(tool.AssemblyPath);
        catalog.Delete(tool.AssemblyPath);
        ToolsChanged?.Invoke();
    }

    /// <summary>Closes running tools that live in the DLL, so it can be unloaded or replaced.</summary>
    void CloseToolsIn(string assemblyPath)
    {
        foreach (var tool in running.Where(r => PluginFile.Same(r.Tool.AssemblyPath, assemblyPath)).ToList()) CloseTool(tool);
    }

    /// <summary>Closes everything when the app ends. What was open comes back at the next start.</summary>
    public void CloseAll()
    {
        Remember();
        foreach (var tool in running) Close(tool.Workspace);
        running.Clear();
    }

    /// <summary>Lets the tools redraw what does not follow the theme by itself.</summary>
    public void ThemeChanged() { foreach (var workspace in running.Select(r => r.Workspace).OfType<IDockedWorkspace>()) workspace.OnThemeChanged(); }

    static void Close(IToolWorkspace workspace)
    {
        // A failing plugin must not stop the app closing or the tool being removed.
        try { workspace.Close(); }
        catch (Exception ex) { Trace.TraceError(ex.ToString()); }
    }
}
