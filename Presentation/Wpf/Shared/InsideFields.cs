using System.Windows;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ToolViews;

/// <summary>The one choice of what is inside, with the settings of dividers right below it.</summary>
/// <param name="Conflict">Why something cannot be inside. It may take the place of what is there now.</param>
/// <param name="Kinds">What the tool offers.</param>
/// <param name="Dividers">The settings of dividers, for the kinds that are some.</param>
sealed record InsideChoice(Func<InsideKind> Read, Action<InsideKind> Write, Func<InsideKind, string?> Conflict, InsideKind[] Kinds, params UIElement[] Dividers)
{
    static string NameOf(InsideKind kind) => kind switch
    {
        InsideKind.Fixed => "Fixed dividers",
        InsideKind.Adjustable => "Adjustable dividers",
        InsideKind.Loose => "Loose dividers",
        InsideKind.Block => "Loose block: holes, slots, tools, …",
        _ => "Empty"
    };

    public UIElement Fields(SettingsForm form) => Ui.Stack(
        form.Choice("What is inside", Read, Write, Conflict, Kinds.Select(k => (k, NameOf(k))).ToArray()),
        form.When(() => Read() is InsideKind.Fixed or InsideKind.Adjustable or InsideKind.Loose, Dividers));
}

/// <summary>Fields for dividers in columns and rows, which are the same in all tools.</summary>
static class DividerFields
{
    public static UIElement Grid(SettingsForm form, Func<(int Columns, int Rows)> read, Action<int, int> write, FrameworkElement thickness, FrameworkElement height, string prefix = "") => Ui.Stack(
        form.Row(form.Count(Name(prefix, "Columns"), () => read().Columns, v => write(Math.Clamp(v, 1, 20), read().Rows), "Compartments from left to right"),
            form.Count(Name(prefix, "Rows"), () => read().Rows, v => write(read().Columns, Math.Clamp(v, 1, 20)), "Compartments from front to back")),
        form.When(() => read() is not (1, 1), form.Row(thickness, height)));

    public static string Name(string prefix, string name) => prefix.Length == 0 ? name : prefix + name.ToLowerInvariant();
}
