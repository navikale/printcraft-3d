namespace PrintCraft3D;

/// <summary>What identifies a tool, whichever user interface it is made for.</summary>
public interface IToolDescriptor
{
    string Id { get; }
    string Name { get; }
    string Version { get; }
    string Description => "";
    /// <summary>Path data of a line drawing in a 24 by 24 square, in the syntax that XAML and SVG share. Empty for a general icon.</summary>
    string Icon => "";
    /// <summary>File extensions the tool opens, without the dot. Only used if it has documents.</summary>
    IReadOnlyList<string> FileExtensions => Array.Empty<string>();
}
