using System.Windows;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ToolViews;

/// <summary>The knobs of drawers and bins. All tools list the same shapes in the same order.</summary>
static class KnobFields
{
    public const string SizeTip = "Diameter, also of a hole for a finger, or height of what is printed with the front";

    public static bool HasSize(DrawerKnob kind) => kind is not (DrawerKnob.None or DrawerKnob.Notch or DrawerKnob.Screw);
    public static bool HasWidth(DrawerKnob kind) => kind is DrawerKnob.Bar or DrawerKnob.Cup or DrawerKnob.Handle;

    /// <param name="own">What only this tool has, listed first.</param>
    public static FrameworkElement Kind(SettingsForm form, Func<DrawerKnob> read, Action<DrawerKnob> write, Func<DrawerKnob, string?> conflict, params (DrawerKnob, string)[] own) => form.Choice("Knob", read, write, conflict, own.Concat(new[]
    {
        (DrawerKnob.None, "None"), (DrawerKnob.Ball, "Ball"), (DrawerKnob.Mushroom, "Mushroom, with a flat top"), (DrawerKnob.Button, "Round button"), (DrawerKnob.Bar, "Bar"),
        (DrawerKnob.Cup, "Cup to reach into"), (DrawerKnob.Handle, "Handle to reach through"), (DrawerKnob.Screw, "Hole for a bought knob, M4"), (DrawerKnob.Notch, "Notch for a finger, at the top"), (DrawerKnob.FingerHole, "Hole for a finger, in the middle")
    }).ToArray());
}
