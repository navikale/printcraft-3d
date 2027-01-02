using PrintCraft3D.ElectronicsCases.Features.Presets;

namespace PrintCraft3D.ElectronicsCases.Tests;

/// <summary>
/// The project files in docs/samples hold ready-made cases. Set PRINTCRAFT3D_WRITE_SAMPLES=1 to write them again after one has changed.
/// </summary>
public class SampleFileTests
{
    public static IEnumerable<object[]> Samples => EnclosureSets.All.Select(s => s.Group).Distinct().Select(s => new object[] { s });

    static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "docs", "samples"));

    [Theory]
    [MemberData(nameof(Samples))]
    public void Sample_files_hold_the_ready_made_enclosures(string group)
    {
        string file = "cases-" + group.ToLowerInvariant().Replace(" and ", " ").Replace(' ', '-');
        string path = Path.Combine(Folder(), file + ".sccase");
        var expected = ProjectLimits.Apply(new() { Name = file, Enclosures = EnclosureSets.All.Where(s => s.Group == group).Select(s => s.Create()).ToArray() });
        if (Environment.GetEnvironmentVariable("PRINTCRAFT3D_WRITE_SAMPLES") == "1") File.WriteAllText(path, EnclosureJson.Serialize(expected, indented: true).ReplaceLineEndings("\n"));
        Assert.Equal(EnclosureJson.Serialize(expected), EnclosureJson.Serialize(EnclosureJson.Deserialize(File.ReadAllText(path))));
    }
}
