using System.Reflection;
using System.Runtime.Loader;

namespace PrintCraft3D.Plugins;

sealed class PluginLoadContext : AssemblyLoadContext
{
    readonly AssemblyDependencyResolver resolver;
    readonly string folder;
    readonly IReadOnlySet<string> shared;

    /// <param name="shared">Assemblies that must come from the host, so both sides use the same contract types.</param>
    public PluginLoadContext(string pluginPath, IReadOnlySet<string> shared) : base(Path.GetFileNameWithoutExtension(pluginPath), isCollectible: true)
    {
        resolver = new(pluginPath);
        folder = Path.GetDirectoryName(Path.GetFullPath(pluginPath))!;
        this.shared = shared;
    }

    /// <summary>Loads from memory so the DLL is never locked and can be replaced or deleted while running.</summary>
    public Assembly LoadFromFile(string path)
    {
        using var image = new MemoryStream(File.ReadAllBytes(path));
        var symbols = Path.ChangeExtension(path, ".pdb");
        if (!File.Exists(symbols)) return LoadFromStream(image);
        using var pdb = new MemoryStream(File.ReadAllBytes(symbols));
        return LoadFromStream(image, pdb);
    }

    protected override Assembly? Load(AssemblyName name)
    {
        if (name.Name is null || shared.Contains(name.Name)) return null;
        var path = resolver.ResolveAssemblyToPath(name);
        if (path is null && Path.Combine(folder, name.Name + ".dll") is var beside && File.Exists(beside)) path = beside;
        return path is null ? null : LoadFromFile(path);
    }
}
