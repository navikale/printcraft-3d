using System.Runtime.CompilerServices;
using System.Windows;
using PrintCraft3D.Plugins;

// Tools built before the core was split off look for these types here.
[assembly: TypeForwardedTo(typeof(PrintCraft3D.CraftPreferences))]
[assembly: TypeForwardedTo(typeof(PrintCraft3D.UnitSystem))]

namespace PrintCraft3D;

/// <summary>Entry point of a PrintCraft-3D tool. The host creates one instance per installed tool.</summary>
public interface IToolPlugin : IToolDescriptor
{
    FrameworkElement CreateView();
}

/// <summary>Optional contract for tools that also fill the host header and left rail, or need cleanup.</summary>
public interface IWorkspaceToolPlugin : IToolPlugin
{
    IToolWorkspace CreateWorkspace();
}

/// <summary>
/// A running tool. <see cref="Close"/> must save its state, stop its timers and drop static event subscriptions,
/// because the app keeps running after the tool is removed.
/// </summary>
public interface IToolWorkspace
{
    FrameworkElement View { get; }
    FrameworkElement? HeaderContent { get; }
    FrameworkElement? RailContent { get; }
    string Title { get; }
    event Action<string>? TitleChanged;
    void Close();
}

/// <summary>Optional contract for tools with documents. The app shows their tabs and opens files of the extensions in <see cref="IToolDescriptor.FileExtensions"/>.</summary>
public interface IDocumentWorkspace : IToolWorkspace
{
    IReadOnlyList<IToolDocument> Documents { get; }
    IToolDocument? ActiveDocument { get; }
    /// <summary>A document was opened, closed, activated, renamed, saved or changed.</summary>
    event Action? DocumentsChanged;

    void New();
    /// <summary>Opens a file, or shows it if it is open already. The tool itself tells the user if that fails.</summary>
    void Open(string path);
    void Activate(IToolDocument document);
    /// <summary>Closes a document, after asking if work would be lost.</summary>
    /// <returns>False if the user wants to keep it.</returns>
    bool Close(IToolDocument document);
}

/// <summary>Optional plugin contract for tools that react to shared measurement preference changes.</summary>
public interface IUnitPreferenceAwareTool { void OnUnitSystemChanged(UnitSystem unitSystem); }
