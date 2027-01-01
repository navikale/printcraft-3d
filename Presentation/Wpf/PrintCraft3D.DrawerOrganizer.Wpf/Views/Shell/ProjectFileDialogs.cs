using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Export;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Infrastructure;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.DrawerOrganizer.Views.Shell;

/// <summary>Asks for file names and passes them on to the session.</summary>
sealed class ProjectFileDialogs
{
    readonly DrawerSession session;
    readonly IUserInteraction user;
    public ProjectFileDialogs(DrawerSession session, IUserInteraction user) => (this.session, this.user) = (session, user);

    public void Open()
    {
        var dialog = new OpenFileDialog { Filter = "PrintCraft-3D project (*.scproj;*.json)|*.scproj;*.json", CheckFileExists = true, Multiselect = true };
        if (dialog.ShowDialog() == true) Open(dialog.FileNames);
    }

    public void Open(params string[] paths) => Try("Could not open the project", () => session.Open(paths));

    public void Save()
    {
        if (string.IsNullOrWhiteSpace(session.Active.Path)) SaveAs();
        else Try("Could not save the project", () => session.Save(session.Active));
    }

    public void SaveAs()
    {
        if (AskName("PrintCraft-3D editable project", "scproj", $"{session.Active.Title}.scproj") is { } path)
            Try("Could not save the project", () => session.SaveAs(session.Active, path));
    }

    public void Export(IProjectExporter exporter)
    {
        var format = exporter.Format;
        if (AskName(format.FileType, format.Extension, format.FileName) is { } path) session.Export(exporter, path);
    }

    public void ExportSelectedBin(BinMeshes meshes)
    {
        if (session.Active.SelectedBin is { } bin) Export(new SelectedBinExporter(meshes, bin));
    }

    /// <summary>Reads the outline of a drawing the user chooses.</summary>
    public Outline? PickOutline()
    {
        var dialog = new OpenFileDialog { Filter = "Drawing (*.svg;*.dxf)|*.svg;*.dxf", CheckFileExists = true };
        if (dialog.ShowDialog() != true) return null;
        Outline? outline = null;
        Try("Could not import the outline", () => outline = OutlineFile.Read(dialog.FileName));
        return outline;
    }

    static string? AskName(string fileType, string extension, string name)
    {
        var dialog = new SaveFileDialog { Filter = $"{fileType} (*.{extension})|*.{extension}", DefaultExt = $".{extension}", AddExtension = true, OverwritePrompt = true, FileName = name };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    void Try(string title, Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { user.Inform(title, ex.Message, isError: true); }
    }
}
