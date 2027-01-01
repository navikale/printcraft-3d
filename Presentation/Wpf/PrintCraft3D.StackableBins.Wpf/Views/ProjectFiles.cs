using System.Windows.Controls;
using Microsoft.Win32;
using PrintCraft3D.StackableBins.Editing;
using PrintCraft3D.StackableBins.Features.Export;

namespace PrintCraft3D.StackableBins.Views;

/// <summary>Saving and exporting, with the dialogs that ask for a file name.</summary>
sealed class ProjectFiles
{
    const string ProjectFilter = "Stackable bins (*.scstack)|*.scstack";

    readonly StackSession session;
    /// <summary>Applies what is still being typed.</summary>
    readonly Action commit;

    public ProjectFiles(StackSession session, IReadOnlyList<IStackExporter> exporters, Action commit)
    {
        (this.session, this.commit) = (session, commit);
        MenuItem Item(string header, Action click, string? keys = null) => MenuEntry.Create(header, () =>
        {
            commit();
            click();
        }, keys);
        MenuEntries = new Control[] { Item("_Save", Save, "Ctrl+S"), Item("Save _as…", SaveAs), new Separator() }.Concat(exporters.Select(e => Item(e.Label, () => Export(e)))).ToList();
    }

    /// <summary>What the tool adds to the File menu.</summary>
    public IReadOnlyList<Control> MenuEntries { get; }

    public void Save()
    {
        commit();
        if (session.Document.Path.Length > 0) session.Save(session.Document.Path);
        else SaveAs();
    }

    void SaveAs() { if (AskName(ProjectFilter, "scstack", session.Project.Name) is { } path) session.Save(path); }

    void Export(IStackExporter exporter)
    {
        if (AskName($"{exporter.Extension.ToUpperInvariant()} file (*.{exporter.Extension})|*.{exporter.Extension}", exporter.Extension, exporter.FileName(session.Project, session.Document.Selected)) is { } path) session.Export(exporter, path);
    }

    static string? AskName(string filter, string extension, string name)
    {
        var dialog = new SaveFileDialog { Filter = filter, DefaultExt = "." + extension, AddExtension = true, OverwritePrompt = true, FileName = name };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
