namespace PrintCraft3D.StackableBins.Tests;

public sealed class DataFoldersTests : IDisposable
{
    readonly string parent = Directory.CreateTempSubdirectory("printcraft-3d-data").FullName;
    public void Dispose() => Directory.Delete(parent, recursive: true);

    [Theory]
    [InlineData("PrintCraft", "printcraft")]
    [InlineData("Craft3D", "craft3d")]
    public void Data_of_an_earlier_name_is_brought_along_once(string name, string id)
    {
        string old = Path.Combine(parent, name), photos = Path.Combine(old, "shape-tracer-photos");
        Directory.CreateDirectory(photos);
        File.WriteAllText(Path.Combine(photos, "a.jpg"), "photo");
        string open = """{"Open":["ID.canisters"],"Active":"ID.canisters"}""".Replace("ID", id), settings = """{"LastProjectPath":"D:\\NAME.files\\a.scproj","Sections":{"NAME.ShapeTracer/Paper":true}}""".Replace("NAME", name);
        File.WriteAllText(Path.Combine(old, "open-tools.json"), open);
        File.WriteAllText(Path.Combine(old, "settings.json"), settings);
        File.WriteAllText(Path.Combine(old, "removed-tools.json"), """[{"File":"D:\\App\\Plugins\\NAME.Canisters.dll","Id":"ID.canisters"}]""".Replace("NAME", name).Replace("ID", id));

        string folder = DataFolders.In(parent);
        Assert.Equal(Path.Combine(parent, "PrintCraft-3D"), folder);
        string Read(string name) => File.ReadAllText(Path.Combine(folder, name));
        Assert.Equal("photo", Read("shape-tracer-photos/a.jpg"));
        Assert.Equal("""{"Open":["printcraft3d.canisters"],"Active":"printcraft3d.canisters"}""", Read("open-tools.json"));
        // Paths of the user's own files stay.
        Assert.Equal("""{"LastProjectPath":"D:\\NAME.files\\a.scproj","Sections":{"PrintCraft3D.ShapeTracer/Paper":true}}""".Replace("NAME", name), Read("settings.json"));
        Assert.Equal("""[{"File":"D:\\App\\Plugins\\PrintCraft3D.Canisters.dll","Id":"printcraft3d.canisters"}]""", Read("removed-tools.json"));
        Assert.Equal(open, File.ReadAllText(Path.Combine(old, "open-tools.json")));
        Assert.Equal(2, Directory.GetDirectories(parent).Length);

        File.WriteAllText(Path.Combine(folder, "settings.json"), "{}");
        DataFolders.In(parent);
        Assert.Equal("{}", Read("settings.json"));
    }

    [Fact]
    public void The_latest_of_the_earlier_names_counts()
    {
        foreach (var name in new[] { "Craft3D", "PrintCraft" })
        {
            Directory.CreateDirectory(Path.Combine(parent, name));
            File.WriteAllText(Path.Combine(parent, name, "theme.json"), name);
        }
        Assert.Equal("PrintCraft", File.ReadAllText(Path.Combine(DataFolders.In(parent), "theme.json")));
    }

    [Fact]
    public void A_new_user_gets_an_empty_start()
    {
        Assert.Equal(Path.Combine(parent, "PrintCraft-3D"), DataFolders.In(parent));
        Assert.Empty(Directory.GetDirectories(parent));
    }
}
