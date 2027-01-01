using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Features;
using Microsoft.Win32;

namespace PrintCraft3D.ShapeTracer.Views;

/// <summary>Cutouts to add beside the traced ones: simple forms, and finished shapes from the library or a file.</summary>
static class ShapeMenu
{
    static readonly (PocketForm Form, string Name, double Width, double Length, string Icon)[] Forms =
    {
        (PocketForm.Rectangle, "Rectangle", 40, 60, "M4,6 H20 V18 H4 Z"), (PocketForm.Round, "Circle", 30, 30, "M12,4 A8,8 0 1 0 12.01,4 Z"), (PocketForm.Slot, "Slot with round ends", 20, 60, "M7,8 H17 A4,4 0 0 1 17,16 H7 A4,4 0 0 1 7,8 Z"),
        (PocketForm.Hexagon, "Hexagon", 30, 34.64, "M12,3 L20,7.5 V16.5 L12,21 4,16.5 V7.5 Z"), (PocketForm.Triangle, "Triangle", 40, 35, "M12,4 L21,20 H3 Z"), (PocketForm.Corner, "L-shape", 50, 50, "M5,4 H11 V14 H20 V20 H5 Z")
    };

    /// <param name="place">Lets the user draw where it goes.</param>
    public static Button Button(TraceSession session, Action<Placement> place)
    {
        Button button = null!;
        button = Ui.Button("Add a shape  ▾", () =>
        {
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            foreach (var f in Forms) menu.Items.Add(MenuEntry.Create(f.Name, () => place(new(f.Form, f.Width, f.Length)), icon: f.Icon));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuEntry.Group("Filled area, where the material stays", Forms.Select(f => (Control)MenuEntry.Create(f.Name, () => place(new(f.Form, f.Width, f.Length, IsFilled: true)), icon: f.Icon)).ToList()));
            // Looked up when the menu opens, since shapes are added to the library in between.
            var saved = session.Library.Entries().Select(e => (Control)MenuEntry.Create(e.Name.Replace("_", "__"), () => Finished(e.Path))).ToList();
            if (saved.Count == 0) saved.Add(new MenuItem { Header = "The library is empty", IsEnabled = false });
            menu.Items.Add(MenuEntry.Group("From the shape library", saved));
            menu.Items.Add(MenuEntry.Create("From a file…", () =>
            {
                var dialog = new OpenFileDialog { Filter = $"Traced shapes (*.{InsetLibrary.Extension}, *.sctrace)|*.{InsetLibrary.Extension};*.sctrace|All files|*.*", Title = "Add a finished shape" };
                if (dialog.ShowDialog(Window.GetWindow(button)) == true) Finished(dialog.FileName);
            }));
            menu.IsOpen = true;
        }, tip: "Pick a form and draw it on the block, or put a finished shape there. Over others, the app asks whether to merge them or to cut one back");
        System.Windows.Automation.AutomationProperties.SetName(button, "Add a shape");
        return button;

        void Finished(string path)
        {
            if (session.Load(path) is not { } inset) return;
            var size = InsetShape.Of(inset).Bounds;
            place(new(default, size.Width, size.Height, inset));
        }
    }
}
