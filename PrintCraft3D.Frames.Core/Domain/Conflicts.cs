using PrintCraft3D.Frames.Geometry;

namespace PrintCraft3D.Frames.Domain;

/// <summary>Tells which settings do not go with the rest of a design, and why. Everything returns null if there is no conflict.</summary>
public static class Conflicts
{
    public static string? Hold(FrameDesign f, BackHold hold) => FrameLayout.HoldObstacle(f, hold);
    public static string? Behind(FrameDesign f) => f.Hold == BackHold.Buttons ? "Turning buttons lie on the back of the frame, so nothing can be behind it. Choose snap ridges first." : null;
    public static string? Mount(FrameDesign f, MountKind kind) => FrameLayout.MountObstacle(f, kind);
    public static string? Label(FrameDesign f) => FrameLayout.LabelObstacle(f);
    public static string? LooseLetters(FrameDesign f) => f.Profile != FaceProfile.Flat ? "Letters can only be glued onto a flat front." : null;
    public static string? SideKeys(FrameProject p) => p.Frames.Count < 2 ? "Add another frame first." : p.Frames.Select(f => FrameLayout.SideKeyObstacle(f) is { } reason ? $"{f.Name}: {reason}" : null).FirstOrDefault(r => r is not null);
}
