namespace PrintCraft3D;

/// <summary>An open file, or work that has none yet. The app shows a tab for each.</summary>
public interface IToolDocument
{
    string Title { get; }
    /// <summary>Empty until it is saved to a file.</summary>
    string Path { get; }
    /// <summary>True if there are changes that are not in the file, for tools that keep track of it.</summary>
    bool IsChanged => false;
}
