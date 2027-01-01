using PrintCraft3D.StackableBins.Features.Presets;

namespace PrintCraft3D.StackableBins.Tests;

/// <summary>The project files in docs/samples. Set PRINTCRAFT3D_WRITE_SAMPLES=1 to write them again after a change.</summary>
public class SampleFileTests
{
    static StackProject DrawerTower => new()
    {
        Name = "drawer-tower", Frame = new() { Width = 170, Depth = 200, CornerRadius = 16, Wall = 1.8 }, Drawers = new() { IsUsed = true, RibWidth = 4, KnobSize = 22 },
        Bins = new BinDesign[] { new() { Name = "Bottom drawer", Height = 84 }, new() { Name = "Middle drawer", Height = 76 }, new() { Name = "Top drawer", Height = 70 } }
    };

    [Theory]
    [InlineData("drawer-tower")]
    [InlineData("fold-out-toolbox")]
    [InlineData("battery-and-bit-box")]
    public void Samples_are_printable(string name)
    {
        string path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "docs", "samples", $"{name}.scstack"));
        var expected = ProjectLimits.Apply(name == "drawer-tower" ? DrawerTower : StackSets.All.Single(s => s.Name.ToLowerInvariant().Replace(' ', '-') == name).Create() with { Name = name });
        if (Environment.GetEnvironmentVariable("PRINTCRAFT3D_WRITE_SAMPLES") == "1") File.WriteAllText(path, StackJson.Serialize(expected, indented: true).ReplaceLineEndings("\n"));
        var project = StackJson.Deserialize(File.ReadAllText(path));
        Assert.Equal(StackJson.Serialize(expected), StackJson.Serialize(project));
        var model = new StackModelBuilder(new BlockText()).Build(project);
        foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name);
        Assert.All(model.Bins, b => Assert.Empty(b.Notes));
    }

    static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
}
