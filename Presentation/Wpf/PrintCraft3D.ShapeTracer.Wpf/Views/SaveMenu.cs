using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PrintCraft3D.ShapeTracer.Editing;

namespace PrintCraft3D.ShapeTracer.Views;

/// <summary>The ways to pass cutouts on to other tools: all in one insert, or each by itself.</summary>
static class SaveMenu
{
    public static Button Button(TraceSession session, ProjectFiles files)
    {
        Button button = null!;
        button = Ui.Button("Save cutouts  ▾", () =>
        {
            bool has = session.Project.Items.Any(i => i.IsUsed);
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            MenuItem Entry(string header, Action click)
            {
                var entry = MenuEntry.Create(header, click);
                entry.IsEnabled = has;
                return entry;
            }
            menu.Items.Add(Entry("All as one insert: to the shape library", () => session.AddToLibrary("", isEach: false)));
            menu.Items.Add(Entry("All as one insert: to a file…", files.SaveInset));
            menu.Items.Add(new Separator());
            menu.Items.Add(Entry("Each cutout by itself: to the shape library", () => session.AddToLibrary("", isEach: true)));
            menu.Items.Add(Entry("Each cutout by itself: to files…", files.SaveEach));
            menu.IsOpen = true;
        }, tip: "Save all cutouts as one insert, or each by itself, for the Insert panel of the other tools");
        System.Windows.Automation.AutomationProperties.SetName(button, "Save cutouts");
        return button;
    }
}
