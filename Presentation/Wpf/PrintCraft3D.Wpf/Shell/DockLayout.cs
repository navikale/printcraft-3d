using System.IO;
using System.Text.Json;

namespace PrintCraft3D.Shell;

public enum DockSide { Left, Right }
public enum PaneMode { Docked, AutoHide, Closed }

public sealed class PaneLayout
{
    public DockSide Side { get; set; }
    public PaneMode Mode { get; set; }
    /// <summary>In front of the other panels at its side.</summary>
    public bool IsSelected { get; set; }
}

/// <summary>Where the panels of all tools are. Panels that were never moved are not listed.</summary>
public sealed class DockLayout
{
    public const double DefaultWidth = 280, MinWidth = 220, MaxWidth = 700;

    public Dictionary<string, PaneLayout> Panes { get; set; } = new();
    public double LeftWidth { get; set; } = DefaultWidth;
    public double RightWidth { get; set; } = DefaultWidth;

    public double WidthOf(DockSide side) => side == DockSide.Left ? LeftWidth : RightWidth;

    public void SetWidth(DockSide side, double width)
    {
        width = double.IsFinite(width) ? Math.Clamp(width, MinWidth, MaxWidth) : DefaultWidth;
        if (side == DockSide.Left) LeftWidth = width;
        else RightWidth = width;
    }

    public static DockLayout Load(string path)
    {
        try
        {
            if (!File.Exists(path) || JsonSerializer.Deserialize<DockLayout>(File.ReadAllText(path)) is not { Panes: not null } saved) return new();
            foreach (var broken in saved.Panes.Where(p => p.Value is null || !Enum.IsDefined(p.Value.Side) || !Enum.IsDefined(p.Value.Mode)).Select(p => p.Key).ToList()) saved.Panes.Remove(broken);
            saved.SetWidth(DockSide.Left, saved.LeftWidth);
            saved.SetWidth(DockSide.Right, saved.RightWidth);
            return saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
