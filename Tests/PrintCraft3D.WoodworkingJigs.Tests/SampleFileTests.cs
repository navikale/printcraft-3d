using PrintCraft3D.WoodworkingJigs.Features.Presets;

namespace PrintCraft3D.WoodworkingJigs.Tests;

/// <summary>
/// The project files in docs/samples hold ready-made jigs. Set PRINTCRAFT3D_WRITE_SAMPLES=1 to write them again after one has changed.
/// </summary>
public class SampleFileTests
{
    public static IEnumerable<object[]> Samples => JigSets.All.Select(s => s.Group).Distinct().Select(s => new object[] { s });

    static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "docs", "samples"));

    [Theory]
    [MemberData(nameof(Samples))]
    public void Sample_files_hold_the_ready_made_jigs(string group)
    {
        string file = "jigs-" + group.ToLowerInvariant().Replace(" and ", " ").Replace(' ', '-');
        string path = Path.Combine(Folder(), file + ".scjig");
        var expected = ProjectLimits.Apply(new() { Name = file, Jigs = JigSets.All.Where(s => s.Group == group).Select(s => s.Create()).ToArray() });
        if (Environment.GetEnvironmentVariable("PRINTCRAFT3D_WRITE_SAMPLES") == "1") File.WriteAllText(path, JigJson.Serialize(expected, indented: true).ReplaceLineEndings("\n"));
        Assert.Equal(JigJson.Serialize(expected), JigJson.Serialize(JigJson.Deserialize(File.ReadAllText(path))));
    }
}
