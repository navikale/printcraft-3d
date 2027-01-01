using PrintCraft3D.HingedBoxes.Features.Presets;

namespace PrintCraft3D.HingedBoxes.Tests;

/// <summary>
/// The project files in docs/samples are ready-made sets, saved as files. Set PRINTCRAFT3D_WRITE_SAMPLES=1 to write them again after a set has changed.
/// </summary>
public class SampleFileTests
{
    public static IEnumerable<object[]> Samples => new[] { ("hinged-box", "Hinged box"), ("small-hinged-box", "Small box with strong hinges"), ("battery-cases", "Battery cases") }.Select(s => new object[] { s.Item1, s.Item2 });

    static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "docs", "samples"));

    [Theory]
    [MemberData(nameof(Samples))]
    public void Sample_files_hold_the_ready_made_sets(string file, string set)
    {
        string path = Path.Combine(Folder(), file + ".scbox");
        var expected = ProjectLimits.Apply(BoxSets.All.Single(s => s.Name == set).Create() with { Name = file });
        if (Environment.GetEnvironmentVariable("PRINTCRAFT3D_WRITE_SAMPLES") == "1")
        {
            Directory.CreateDirectory(Folder());
            File.WriteAllText(path, HingedJson.Serialize(expected, indented: true).ReplaceLineEndings("\n"));
        }
        Assert.Equal(HingedJson.Serialize(expected), HingedJson.Serialize(HingedJson.Deserialize(File.ReadAllText(path))));
    }
}
