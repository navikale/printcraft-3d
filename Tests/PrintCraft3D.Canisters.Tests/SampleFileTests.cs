using PrintCraft3D.Canisters.Features.Presets;

namespace PrintCraft3D.Canisters.Tests;

/// <summary>
/// The project files in docs/samples are ready-made sets, saved as files. Set PRINTCRAFT3D_WRITE_SAMPLES=1 to write them again after a set has changed.
/// </summary>
public class SampleFileTests
{
    public static IEnumerable<object[]> Samples => new[]
    {
        ("leaning-pen-holder", "Leaning pen holder"), ("desk-organizer-dividers", "Desk organizer with dividers"), ("desk-organizer-lidded-bin", "Desk organizer with lidded bin"), ("desk-organizer-parts-bin", "Desk organizer with parts bin"), ("name-cup", "Name cup with insert"),
        ("pencil-case", "Pencil case with name"), ("name-pen-box", "Name pen box"), ("mounted-container", "Mounted container"), ("tissue-box", "Tissue box"), ("footed-tray", "Footed tray")
    }.Select(s => new object[] { s.Item1, s.Item2 });

    static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "docs", "samples"));

    [Theory]
    [MemberData(nameof(Samples))]
    public void Sample_files_hold_the_ready_made_sets(string file, string set)
    {
        string path = Path.Combine(Folder(), file + ".sccan");
        var expected = ProjectLimits.Apply(CanisterSets.All.Single(s => s.Name == set).Create() with { Name = file });
        if (Environment.GetEnvironmentVariable("PRINTCRAFT3D_WRITE_SAMPLES") == "1")
        {
            Directory.CreateDirectory(Folder());
            File.WriteAllText(path, CanisterJson.Serialize(expected, indented: true).ReplaceLineEndings("\n"));
        }
        Assert.Equal(CanisterJson.Serialize(expected), CanisterJson.Serialize(CanisterJson.Deserialize(File.ReadAllText(path))));
    }
}
