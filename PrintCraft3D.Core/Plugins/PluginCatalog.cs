using System.Reflection;
using PrintCraft3D.Updates;

namespace PrintCraft3D.Plugins;

/// <summary>A tool found in the Plugins folder. <see cref="Instance"/> is null while it is removed or failed to load.</summary>
public sealed class ToolEntry<TPlugin> where TPlugin : class, IToolDescriptor
{
    public required string AssemblyPath { get; init; }
    public string Id { get; init; } = "";
    public required string Name { get; init; }
    public string Version { get; init; } = "";
    public string Description { get; init; } = "";
    public string? Error { get; init; }
    public TPlugin? Instance { get; internal set; }
    public bool IsLoaded => Instance is not null;
    internal PluginLoadContext? Context { get; set; }
}

/// <summary>
/// Finds, loads and unloads tool plugins while the app runs. <typeparamref name="TPlugin"/> is the contract of one user
/// interface; only DLLs that refer to its assembly are treated as tools.
/// </summary>
public sealed class PluginCatalog<TPlugin> where TPlugin : class, IToolDescriptor
{
    static readonly string ContractAssembly = typeof(TPlugin).Assembly.GetName().Name!;
    static readonly IReadOnlySet<string> HostAssemblies = new HashSet<string> { ContractAssembly, typeof(IToolDescriptor).Assembly.GetName().Name! };

    /// <summary>The version of the app, which is that of the core.</summary>
    static readonly AppVersion? App = AppVersion.Parse(AppVersion.Of(typeof(IToolDescriptor).Assembly));

    readonly List<ToolEntry<TPlugin>> tools = new();
    readonly IRemovedToolStore store;
    readonly List<RemovedTool> removed;

    public string Folder { get; }
    public IReadOnlyList<ToolEntry<TPlugin>> Tools => tools;

    /// <summary>Tools whose files were deleted. An update of the app leaves them out.</summary>
    public IReadOnlyList<RemovedTool> Uninstalled => removed.Where(r => r.IsUninstalled).ToList();

    public PluginCatalog(string folder, IRemovedToolStore store)
    {
        Folder = folder;
        this.store = store;
        removed = store.Load();
    }

    /// <summary>Picks up DLLs that appeared in the folder. Loaded tools are left alone.</summary>
    public void Discover()
    {
        Directory.CreateDirectory(Folder);
        tools.RemoveAll(t => !t.IsLoaded);
        foreach (var dll in Directory.GetFiles(Folder, "*.dll"))
        {
            if (tools.Any(t => PluginFile.Same(t.AssemblyPath, dll))) continue;
            var off = removed.Where(r => !r.IsUninstalled && PluginFile.Same(r.File, dll)).ToList();
            if (off.Count > 0)
                tools.AddRange(off.Select(r => new ToolEntry<TPlugin> { AssemblyPath = dll, Id = r.Id, Name = r.Name, Version = r.Version, Description = r.Description }));
            else if (AssemblyReferences.Of(dll).Contains(ContractAssembly))
            {
                if (removed.RemoveAll(r => PluginFile.Same(r.File, dll)) > 0) store.Save(removed);
                Load(dll);
            }
        }
        tools.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Copies a plugin DLL, and the DLLs beside it that it needs, into the folder and loads it. The caller must first close views of a tool it replaces.</summary>
    public void Install(string source)
    {
        Directory.CreateDirectory(Folder);
        var target = Path.Combine(Folder, Path.GetFileName(source));
        if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) 
        {
            // The one that is there stays if this one cannot run.
            if (Misfit(source) is { } reason) throw new UpdateException($"{Path.GetFileName(source)} was not added. {reason}");
            Unload(target);
            foreach (var file in AssemblyReferences.FilesBeside(source, HostAssemblies).Append(source)) File.Copy(file, Path.Combine(Folder, Path.GetFileName(file)), true);
        }
        Enable(target);
    }

    /// <summary>Why a tool does not run in this version of the app. Null if it does.</summary>
    static string? Misfit(string dll) => AssemblyReferences.MinimumApp(dll) is { } least && App is not null && App.CompareTo(least) < 0 ? $"It needs PrintCraft-3D {least} or later, and this is {App}. Update the app under Help > Check for updates." : null;

    public void Enable(string assemblyPath)
    {
        if (removed.RemoveAll(r => PluginFile.Same(r.File, assemblyPath)) > 0) store.Save(removed);
        Discover();
    }

    /// <summary>Unloads every tool in the DLL and keeps it off across restarts. The DLL stays so it can be added back.</summary>
    public void Remove(string assemblyPath)
    {
        foreach (var t in tools.Where(t => t.IsLoaded && PluginFile.Same(t.AssemblyPath, assemblyPath)))
            removed.Add(new(t.AssemblyPath, t.Id, t.Name, t.Version, t.Description));
        store.Save(removed);
        Unload(assemblyPath);
        Discover();
    }

    /// <summary>Unloads every tool in the DLL and deletes it, with the DLLs that only it needs.</summary>
    public void Delete(string assemblyPath)
    {
        var gone = tools.Where(t => t.Id.Length > 0 && PluginFile.Same(t.AssemblyPath, assemblyPath)).Select(t => new RemovedTool(t.AssemblyPath, t.Id, t.Name, t.Version, t.Description) { IsUninstalled = true }).ToList();
        Unload(assemblyPath);
        var dependencies = AssemblyReferences.FilesBeside(assemblyPath, HostAssemblies);
        File.Delete(assemblyPath);
        DeleteUnused(dependencies);
        removed.RemoveAll(r => PluginFile.Same(r.File, assemblyPath));
        removed.AddRange(gone);
        store.Save(removed);
        Discover();
    }

    /// <summary>Deletes a removed tool's own DLLs, but keeps tools and whatever another tool still needs.</summary>
    void DeleteUnused(IEnumerable<string> files)
    {
        var toolFiles = Directory.GetFiles(Folder, "*.dll").Where(dll => AssemblyReferences.Of(dll).Contains(ContractAssembly)).ToList();
        var needed = toolFiles.Concat(toolFiles.SelectMany(tool => AssemblyReferences.FilesBeside(tool, HostAssemblies))).ToList();
        foreach (var file in files.Where(file => !needed.Any(n => PluginFile.Same(n, file)))) File.Delete(file);
    }

    /// <summary>Drops the tool and its load context. WPF itself caches assembly references, so the code may stay in memory until exit.</summary>
    void Unload(string assemblyPath)
    {
        foreach (var t in tools.Where(t => PluginFile.Same(t.AssemblyPath, assemblyPath)).ToList())
        {
            t.Context?.Unload();
            t.Instance = null; t.Context = null; tools.Remove(t);
        }
    }

    void Load(string dll)
    {
        if (Misfit(dll) is { } misfit)
        {
            tools.Add(new ToolEntry<TPlugin> { AssemblyPath = dll, Name = Path.GetFileNameWithoutExtension(dll), Error = misfit });
            return;
        }
        var context = new PluginLoadContext(dll, HostAssemblies);
        try
        {
            var found = new List<ToolEntry<TPlugin>>();
            foreach (var type in context.LoadFromFile(dll).GetTypes().Where(t => !t.IsAbstract && typeof(TPlugin).IsAssignableFrom(t)))
            {
                var tool = (TPlugin)Activator.CreateInstance(type)!;
                bool duplicate = tools.Concat(found).Any(t => t.IsLoaded && t.Id == tool.Id);
                found.Add(new ToolEntry<TPlugin>
                {
                    AssemblyPath = dll, Id = tool.Id, Name = tool.Name, Version = tool.Version, Description = tool.Description,
                    Error = duplicate ? "Another loaded tool has the same ID." : null,
                    Instance = duplicate ? null : tool, Context = duplicate ? null : context
                });
            }
            tools.AddRange(found);
            if (!found.Any(t => t.IsLoaded)) context.Unload();
        }
        catch (Exception ex)
        {
            // Plugin code can throw anything; a bad plugin must not take the host down.
            context.Unload();
            var reason = ex is ReflectionTypeLoadException { LoaderExceptions: [{ } first, ..] } ? first.Message : (ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message;
            tools.Add(new ToolEntry<TPlugin> { AssemblyPath = dll, Name = Path.GetFileNameWithoutExtension(dll), Error = reason });
        }
    }
}
