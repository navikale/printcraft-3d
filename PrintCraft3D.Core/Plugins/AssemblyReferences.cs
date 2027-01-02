using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace PrintCraft3D.Plugins;

/// <summary>Reads what a DLL refers to from its metadata, without loading any code.</summary>
static class AssemblyReferences
{
    public static IReadOnlySet<string> Of(string dll)
    {
        try
        {
            using var pe = new PEReader(File.OpenRead(dll));
            if (!pe.HasMetadata) return new HashSet<string>();
            var metadata = pe.GetMetadataReader();
            return metadata.AssemblyReferences.Select(h => metadata.GetString(metadata.GetAssemblyReference(h).Name)).ToHashSet();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException) { return new HashSet<string>(); }
    }

    /// <summary>The oldest version of the app that a tool runs in, as its assembly metadata says. Null if it says nothing.</summary>
    public static Updates.AppVersion? MinimumApp(string dll)
    {
        try
        {
            using var pe = new PEReader(File.OpenRead(dll));
            if (!pe.HasMetadata) return null;
            var metadata = pe.GetMetadataReader();
            foreach (var attribute in metadata.GetAssemblyDefinition().GetCustomAttributes().Select(metadata.GetCustomAttribute))
            {
                if (attribute.Constructor.Kind != HandleKind.MemberReference || metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent is not { Kind: HandleKind.TypeReference } type
                    || metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)type).Name) != nameof(System.Reflection.AssemblyMetadataAttribute)) continue;
                // Two strings after the prolog of two bytes
                var value = metadata.GetBlobReader(attribute.Value);
                value.ReadUInt16();
                if (value.ReadSerializedString() == "PrintCraft3D.MinimumApp") return Updates.AppVersion.Parse(value.ReadSerializedString());
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException) { return null; }
    }

    /// <summary>The DLLs in the same folder that this one needs, directly or through each other.</summary>
    public static IReadOnlyList<string> FilesBeside(string dll, IReadOnlySet<string> except)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(dll))!;
        var found = new List<string>();
        var pending = new Queue<string>(new[] { dll });
        while (pending.TryDequeue(out var next))
            foreach (var name in Of(next).Where(n => !except.Contains(n)))
            {
                var path = Path.Combine(folder, name + ".dll");
                if (!File.Exists(path) || PluginFile.Same(path, dll) || found.Any(f => PluginFile.Same(f, path))) continue;
                found.Add(path);
                pending.Enqueue(path);
            }
        return found;
    }
}

public static class PluginFile
{
    // Compared by file name: everything lives in one folder, and the state survives moving the app.
    public static bool Same(string a, string b) => string.Equals(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
}
