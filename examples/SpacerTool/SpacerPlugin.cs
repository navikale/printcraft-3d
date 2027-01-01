using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PrintCraft3D;
using PrintCraft3D.Export;

namespace Example.Spacer;

/// <summary>The smallest useful tool: it asks for three numbers and saves a spacer as an STL file.</summary>
public sealed class SpacerPlugin : IToolPlugin
{
    public string Id => "example.spacer";
    public string Name => "Spacer";
    public string Version => "1.0.0";
    public string Description => "A round spacer with a hole.";
    // Path data in a square of 24 by 24
    public string Icon => "M12,4 A8,8 0 1 0 12,20 A8,8 0 1 0 12,4 M12,9 A3,3 0 1 0 12,15 A3,3 0 1 0 12,9";

    public FrameworkElement CreateView()
    {
        var (outside, hole, height) = (Field("12"), Field("4.3"), Field("8"));
        var message = new TextBlock { Margin = new(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap };
        var save = new Button { Content = "Save as STL…", Margin = new(0, 12, 0, 0) };
        // Named styles come from the theme of the app.
        save.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
        save.Click += (_, _) =>
        {
            if (!double.TryParse(outside.Text, out double d) || !double.TryParse(hole.Text, out double h) || !double.TryParse(height.Text, out double z) || !(h > 0 && d > h + 1 && z > 0))
            {
                message.Text = "The outside must be more than 1 mm larger than the hole.";
                return;
            }
            var dialog = new SaveFileDialog { Filter = "STL|*.stl", FileName = "spacer.stl" };
            if (dialog.ShowDialog() != true) return;
            using (var file = File.Create(dialog.FileName)) StlWriter.Write(file, "Spacer", new[] { new MeshPart("Spacer", SpacerMesh.Build(d, h, z), 0, 0) });
            message.Text = $"Saved to {dialog.FileName}.";
        };

        var panel = new StackPanel { Width = 280, Margin = new(24), HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var element in new UIElement[] { Label("Outside diameter (mm)"), outside, Label("Hole (mm)"), hole, Label("Height (mm)"), height, save, message }) panel.Children.Add(element);
        return panel;
    }

    static TextBox Field(string text) => new() { Text = text };
    static TextBlock Label(string text) => new() { Text = text, Margin = new(0, 8, 0, 2) };
}
