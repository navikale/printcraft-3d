using PrintCraft3D.HoseAdapters.Features.Presets;

namespace PrintCraft3D.HoseAdapters.Tests;

/// <summary>
/// The project files in docs/samples hold ready-made adapters. Set PRINTCRAFT3D_WRITE_SAMPLES=1 to write them again after one has changed.
/// </summary>
public class SampleFileTests
{
    public static IEnumerable<object[]> Samples => AdapterSets.All.Select(s => s.Group).Distinct().Select(s => new object[] { s });

    static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "docs", "samples"));

    [Theory]
    [MemberData(nameof(Samples))]
    public void Sample_files_hold_the_ready_made_adapters(string group)
    {
        string file = "adapters-" + group.ToLowerInvariant().Replace(" and ", " ").Replace(' ', '-');
        string path = Path.Combine(Folder(), file + ".scadapter");
        var expected = ProjectLimits.Apply(new() { Name = file, Adapters = AdapterSets.All.Where(s => s.Group == group).Select(s => s.Create()).ToArray() });
        if (Environment.GetEnvironmentVariable("PRINTCRAFT3D_WRITE_SAMPLES") == "1") File.WriteAllText(path, AdapterJson.Serialize(expected, indented: true).ReplaceLineEndings("\n"));
        Assert.Equal(AdapterJson.Serialize(expected), AdapterJson.Serialize(AdapterJson.Deserialize(File.ReadAllText(path))));
    }
}
