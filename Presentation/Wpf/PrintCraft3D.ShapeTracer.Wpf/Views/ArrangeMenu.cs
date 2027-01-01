using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Features;

namespace PrintCraft3D.ShapeTracer.Views;

/// <summary>Puts all cutouts in order at once.</summary>
static class ArrangeMenu
{
    public static Button Button(TraceSession session)
    {
        Button button = null!;
        button = Ui.Button("Arrange  ▾", () =>
        {
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            foreach (var (name, isAsOnPaper) in new[] { ("In rows, to save space", false), ("As they lie on the paper", true) })
            {
                var entry = MenuEntry.Create(name, () => Waiting.For(() => session.Execute(new ArrangeItems(isAsOnPaper))));
                entry.IsEnabled = session.Project.Items.Any(i => i.IsUsed);
                menu.Items.Add(entry);
            }
            menu.IsOpen = true;
        }, tip: "Moves all cutouts to new places once. Undo brings them back");
        System.Windows.Automation.AutomationProperties.SetName(button, "Arrange");
        return button;
    }
}
