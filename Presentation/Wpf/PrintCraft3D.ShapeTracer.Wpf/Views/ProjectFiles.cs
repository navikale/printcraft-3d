using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Features;

namespace PrintCraft3D.ShapeTracer.Views;

/// <summary>Photos, saving and exporting, with the dialogs that ask for a file name.</summary>
sealed class ProjectFiles
{
    readonly TraceSession session;
    /// <summary>Applies what is still being typed.</summary>
    readonly Action commit;

    public ProjectFiles(TraceSession session, IReadOnlyList<ITraceExporter> exporters, Action commit)
    {
        (this.session, this.commit) = (session, commit);
        MenuItem Item(string header, Action click, string? keys = null) => MenuEntry.Create(header, () =>
        {
            commit();
            click();
        }, keys);
        MenuEntries = new Control[] { Item("Use another _photo…", OpenPhoto), Item("_Paste a picture", () => PastePhoto(), "Ctrl+V"), new Separator(), Item("_Save", Save, "Ctrl+S"), Item("Save _as…", SaveAs), Item("Save the _cutouts for other tools…", SaveInset), Item("Save _each tool as its own file…", SaveEach), new Separator() }.Concat(exporters.Select(e => Item(e.Label, () => Export(e)))).ToList();
    }

    /// <summary>What the tool adds to the File menu.</summary>
    public IReadOnlyList<Control> MenuEntries { get; }

    public void OpenPhoto()
    {
        var dialog = new OpenFileDialog { Filter = "Photos|*.jpg;*.jpeg;*.png;*.bmp;*.heic;*.heif;*.webp;*.tif;*.tiff|All files|*.*", Title = "Open a photo" };
        if (dialog.ShowDialog() != true) return;
        commit();
        Waiting.For(() => session.UsePhoto(dialog.FileName));
    }

    /// <returns>False if there is no picture to paste.</returns>
    public bool PastePhoto()
    {
        try
        {
            if (Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList() is { Count: > 0 } files && files[0] is { } path) Waiting.For(() => session.UsePhoto(path));
            else if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } picture)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(picture));
                using var file = new MemoryStream();
                encoder.Save(file);
                Waiting.For(() => session.UsePhoto(file.ToArray()));
            }
            else return false;
            return true;
        }
        // Another app can hold the clipboard.
        catch (System.Runtime.InteropServices.ExternalException) { return false; }
    }

    public void Save()
    {
        commit();
        if (session.Document.Path.Length > 0) session.Save(session.Document.Path);
        else SaveAs();
    }

    void SaveAs() { if (AskName($"Traced shapes (*.{TraceSession.ProjectExtension})|*.{TraceSession.ProjectExtension}", TraceSession.ProjectExtension, session.Project.Name) is { } path) session.Save(path); }

    public void SaveInset()
    {
        commit();
        if (AskName($"Cutouts (*.{InsetLibrary.Extension})|*.{InsetLibrary.Extension}", InsetLibrary.Extension, session.Project.Name) is { } path) session.SaveInset(path);
    }

    /// <summary>Asks for a folder, and saves every tool there as a file of its own.</summary>
    public void SaveEach()
    {
        commit();
        var dialog = new OpenFolderDialog { Title = "Save each tool as its own file in this folder" };
        if (dialog.ShowDialog() == true) session.SaveEach(dialog.FolderName);
    }

    void Export(ITraceExporter exporter)
    {
        if (AskName($"{exporter.Extension.ToUpperInvariant()} file (*.{exporter.Extension})|*.{exporter.Extension}", exporter.Extension, session.Project.Name + exporter.Suffix) is { } path) session.Export(exporter, path);
    }

    static string? AskName(string filter, string extension, string name)
    {
        var dialog = new SaveFileDialog { Filter = filter, DefaultExt = "." + extension, AddExtension = true, OverwritePrompt = true, FileName = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
