namespace PrintCraft3D.DrawerOrganizer.Features.Export;

/// <summary>Where a format is offered. Views decide what that looks like.</summary>
public enum ExportGroup { Model, Drawing, Bundle }

/// <param name="MenuLabel">Name of the format in a list of formats.</param>
/// <param name="FileType">Name of the format in a file dialog.</param>
/// <param name="Extension">Without the dot.</param>
/// <param name="Done">Message after a successful export.</param>
public sealed record ExportFormat(ExportGroup Group, string MenuLabel, string FileType, string Extension, string FileName, string Done);

/// <summary>Writes a project in one file format. Register an implementation and every user interface offers it.</summary>
public interface IProjectExporter
{
    ExportFormat Format { get; }
    void Write(Stream stream, OrganizerProject project);
}
