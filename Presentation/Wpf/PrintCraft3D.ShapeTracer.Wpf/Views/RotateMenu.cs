using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PrintCraft3D.ShapeTracer.Editing;

namespace PrintCraft3D.ShapeTracer.Views;

/// <summary>The one place for turning by 90°: the photo, the box with everything in it, or only the selected tool.</summary>
static class RotateMenu
{
    const string Left = "M5,4 V9 H10 M5.4,9 A7.5,7.5 0 1 1 4.5,13", Right = "M19,4 V9 H14 M18.6,9 A7.5,7.5 0 1 0 19.5,13";

    public static Button Button(TraceSession session, Stage stage)
    {
        Button button = null!;
        button = Ui.Button("Rotate  ▾", () =>
        {
            // Moving the focus applies what was typed before.
            stage.Canvas.Focus();
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            var tool = session.Document.SelectedItem is { IsUsed: true } item ? item : null;
            Add("Rotate photo", session.Document.Photo is not null, stage.RotatePhoto);
            menu.Items.Add(new Separator());
            Add("Rotate box with all tools", session.Project.Items.Any(i => i.IsUsed), stage.RotateBox);
            menu.Items.Add(new Separator());
            Add(tool is null ? "Rotate selected tool" : $"Rotate only {tool.Name.Replace("_", "__")}", tool is not null, stage.RotateTool);
            menu.IsOpen = true;

            void Add(string name, bool isEnabled, Action<bool> turn)
            {
                foreach (bool isLeft in new[] { true, false })
                {
                    var entry = MenuEntry.Create($"{name}: {(isLeft ? "left" : "right")}", () => turn(isLeft), icon: isLeft ? Left : Right);
                    entry.IsEnabled = isEnabled;
                    menu.Items.Add(entry);
                }
            }
        }, "ToolbarTextButton", "Rotate the photo, the box or the selected tool by 90°");
        System.Windows.Automation.AutomationProperties.SetName(button, "Rotate");
        return button;
    }
}
