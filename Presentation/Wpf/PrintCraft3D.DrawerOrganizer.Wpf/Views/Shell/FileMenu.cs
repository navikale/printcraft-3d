using System.Windows.Controls;
using PrintCraft3D.DrawerOrganizer.Features.Export;

namespace PrintCraft3D.DrawerOrganizer.Views.Shell;

/// <summary>What the tool adds to the File menu. The export entries come from the exporters it is given.</summary>
static class FileMenu
{
    public static IReadOnlyList<Control> Create(ProjectFileDialogs files, IReadOnlyList<IProjectExporter> exporters)
    {
        IEnumerable<Control> Entries(ExportGroup group) => exporters.Where(e => e.Format.Group == group).Select(e => MenuEntry.Create(e.Format.MenuLabel, () => files.Export(e)));
        return new Control[] { MenuEntry.Create("_Save", files.Save, "Ctrl+S"), MenuEntry.Create("Save _as…", files.SaveAs), new Separator(), MenuEntry.Group("_Export", Entries(ExportGroup.Model).Append(new Separator()).Concat(Entries(ExportGroup.Drawing))) }
            .Concat(Entries(ExportGroup.Bundle)).ToList();
    }
}
