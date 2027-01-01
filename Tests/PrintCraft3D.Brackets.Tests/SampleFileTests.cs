using PrintCraft3D.Brackets.Features.Presets;

namespace PrintCraft3D.Brackets.Tests;

/// <summary>
/// The project files in docs/samples hold ready-made brackets. Set PRINTCRAFT3D_WRITE_SAMPLES=1 to write them again after one has changed.
/// </summary>
public class SampleFileTests
{
    public static IEnumerable<object[]> Samples => new[] { "Boards and shelves", "Pipes, rods and tools", "Cables and electronics", "Cabinets and furniture", "Machines", "Pegboards" }.Select(s => new object[] { s });

    static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "docs", "samples"));

    [Theory]
    [MemberData(nameof(Samples))]
    public void Sample_files_hold_the_ready_made_brackets(string group)
    {
        string file = "brackets-" + group.ToLowerInvariant().Replace(",", "").Replace(" and ", " ").Replace(' ', '-');
        string path = Path.Combine(Folder(), file + ".scbracket");
        var expected = ProjectLimits.Apply(new() { Name = file, Brackets = BracketSets.All.Where(s => s.Group == group).Select(s => s.Create()).ToArray() });
        if (Environment.GetEnvironmentVariable("PRINTCRAFT3D_WRITE_SAMPLES") == "1") File.WriteAllText(path, BracketJson.Serialize(expected, indented: true).ReplaceLineEndings("\n"));
        Assert.Equal(BracketJson.Serialize(expected), BracketJson.Serialize(BracketJson.Deserialize(File.ReadAllText(path))));
    }
}
