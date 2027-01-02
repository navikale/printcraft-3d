using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using PrintCraft3D.Plugins;
using PrintCraft3D.Updates;

namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Looking up, downloading and installing a new version of the app.</summary>
public sealed class UpdateTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("printcraft-3d-update-").FullName;
    string App => Path.Combine(root, "app");
    public void Dispose() => Directory.Delete(root, true);

    sealed class Server : HttpMessageHandler
    {
        readonly Func<HttpRequestMessage, HttpResponseMessage> answer;
        public Server(Func<HttpRequestMessage, HttpResponseMessage> answer) => this.answer = answer;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) => Task.FromResult(answer(request));
    }

    [Theory]
    [InlineData("v1.0.1", "1.0.0", 1)]
    [InlineData("v1.10.0", "1.9.3", 1)]
    [InlineData("1.0.0", "1.0.0+abcdef", 0)]
    [InlineData("1.1.0-beta.2", "1.1.0", -1)]
    [InlineData("1.1.0-beta.10", "1.1.0-beta.2", 1)]
    [InlineData("1.1.0-beta", "1.0.9", 1)]
    public void Versions_are_compared(string one, string other, int order) => Assert.Equal(order, Math.Sign(AppVersion.Parse(one)!.CompareTo(AppVersion.Parse(other))));

    [Theory, InlineData(""), InlineData("latest"), InlineData("1"), InlineData(null)]
    public void Other_text_is_no_version(string? text) => Assert.Null(AppVersion.Parse(text));

    static string Json(string digest, string address = "https://github.com/navikale/printcraft-3d/releases/download/v1.2.0/PrintCraft-3D-win-x64.zip", long size = 3) =>
        $$"""{"tag_name":"v1.2.0","body":"- New","published_at":"2027-01-01T00:15:19Z","assets":[{"name":"PrintCraft-3D-SDK.zip"},{"name":"PrintCraft-3D-Tool-TiltBins.zip","browser_download_url":"{{address}}","size":{{size}},"digest":"{{digest}}"},{"name":"PrintCraft-3D-Tool-..x.zip","browser_download_url":"{{address}}","size":{{size}},"digest":"{{digest}}"},{"name":"PrintCraft-3D-win-x64.zip","browser_download_url":"{{address}}","size":{{size}},"digest":"{{digest}}"}]}""";

    [Fact]
    public async Task The_latest_release_is_found()
    {
        string digest = "sha256:" + new string('a', 64);
        var release = await new ReleaseFeed(new Server(_ => new(HttpStatusCode.OK) { Content = new StringContent(Json(digest)) })).Latest();
        Assert.Equal(("1.2.0", "- New", 3L), (release!.Version.ToString(), release.Notes, release.Download!.Size));
        // What cannot be checked, or is from elsewhere, is not offered.
        Assert.Null(ReleaseFeed.Read(Json("")).Download);
        Assert.Null(ReleaseFeed.Read(Json(digest, "https://example.com/PrintCraft-3D-win-x64.zip")).Download);
        Assert.Null(ReleaseFeed.Read(Json(digest, size: 0)).Download);
        Assert.Null(await new ReleaseFeed(new Server(_ => new(HttpStatusCode.NotFound))).Latest());
        foreach (var answer in new Func<HttpRequestMessage, HttpResponseMessage>[] { _ => new(HttpStatusCode.Forbidden), _ => new(HttpStatusCode.BadGateway), _ => new(HttpStatusCode.OK) { Content = new StringContent("<html>") }, _ => new(HttpStatusCode.OK) { Content = new StringContent("[]") }, _ => throw new HttpRequestException("offline") })
            await Assert.ThrowsAsync<UpdateException>(() => new ReleaseFeed(new Server(answer)).Latest());
    }

    static string Tools(string tag, string tool, string label, string more = "") =>
        $$"""{"tag_name":"{{tag}}",{{more}}"assets":[{"name":"PrintCraft-3D-Tool-{{tool}}.zip","label":"{{label}}","browser_download_url":"https://github.com/navikale/printcraft-3d/releases/download/{{tag}}/PrintCraft-3D-Tool-{{tool}}.zip","size":3,"digest":"sha256:{{new string('a', 64)}}"}]}""";

    [Fact]
    public async Task Tools_have_versions_of_their_own()
    {
        string json = "[" + string.Join(",", Tools("hose-adapters-v1.2.0", "HoseAdapters", "Hose Adapters 1.2.0, needs PrintCraft-3D 1.4.0 or later"), Tools("hose-adapters-v1.1.0", "HoseAdapters", "Hose Adapters 1.1.0, needs PrintCraft-3D 1.2.0 or later"),
            Tools("v1.2.0", "HoseAdapters", "Hose Adapters 1.0.0, needs PrintCraft-3D 1.2.0 or later"), Tools("v1.2.0", "Canisters", "Canisters & Trays 1.2.0, needs PrintCraft-3D 1.2.0 or later"), Tools("jigs-v1.0.0", "Jigs", "Jigs 1.0.0, needs PrintCraft-3D 1.4.0 or later"),
            // Neither previews and drafts, nor files without a label or with a name that is no plain one
            Tools("frames-v9.0.0", "Frames", "Frames 9.0.0, needs PrintCraft-3D 1.2.0 or later", "\"prerelease\":true,"), Tools("frames-v9.0.1", "Frames", "Frames 9.0.1, needs PrintCraft-3D 1.2.0 or later", "\"draft\":true,"), Tools("v1.1.0", "Brackets", ""), Tools("v1.2.0", "..x", "X 1.0.0, needs PrintCraft-3D 1.2.0 or later")) + "]";
        var all = await new ReleaseFeed(new Server(_ => new(HttpStatusCode.OK) { Content = new StringContent(json) })).Tools();
        AppVersion V(string text) => AppVersion.Parse(text)!;
        Assert.Equal(new[] { "Canisters & Trays 1.2.0 True", "Hose Adapters 1.1.0 True", "Jigs 1.0.0 False" }, ReleaseTool.Best(all, V("1.2.0")).Select(t => $"{t.Name} {t.Version} {t.RunsIn(V("1.2.0"))}"));
        string? Upgrade(string installed, string app) => ReleaseTool.Upgrade(all, "C:/Plugins/PrintCraft3D.HoseAdapters.dll", V(installed), V(app))?.Version.ToString();
        Assert.Equal(("1.1.0", "1.2.0", "1.2.0", null), (Upgrade("1.0.0", "1.3.0"), Upgrade("1.1.0", "1.3.0"), Upgrade("1.0.0", "1.4.0"), Upgrade("1.2.0", "1.4.0")));
        Assert.Empty(await new ReleaseFeed(new Server(_ => new(HttpStatusCode.NotFound))).Tools());
        await Assert.ThrowsAsync<UpdateException>(() => new ReleaseFeed(new Server(_ => new(HttpStatusCode.OK) { Content = new StringContent("{}") })).Tools());
    }

    [Fact]
    public async Task Tools_are_read_from_all_pages()
    {
        string Page(string query) => query.EndsWith("page=1") ? "[" + string.Join(",", Enumerable.Repeat("{}", 100)) + "]" : "[" + Tools("v1.2.0", "Frames", "Frames 1.2.0, needs PrintCraft-3D 1.2.0 or later") + "]";
        Assert.Single(await new ReleaseFeed(new Server(r => new(HttpStatusCode.OK) { Content = new StringContent(Page(r.RequestUri!.Query)) })).Tools());
    }

    /// <summary>A small DLL with a version, and with the oldest version of the app that it runs in.</summary>
    static void Dll(string path, string version, string minimumApp)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var source = $$"""
            [assembly: System.Reflection.AssemblyInformationalVersion("{{version}}")]
            [assembly: System.Reflection.AssemblyMetadata("PrintCraft3D.MinimumApp", "{{minimumApp}}")]
            public sealed class Tool : PrintCraft3D.StackableBins.Tests.UpdateTests.ITestTool { public string Id => "some.tool"; public string Name => "Some tool"; public string Version => "{{version}}"; }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(f => MetadataReference.CreateFromFile(f));
        var compilation = CSharpCompilation.Create(Path.GetFileNameWithoutExtension(path), new[] { CSharpSyntaxTree.ParseText(source) }, references, new(OutputKind.DynamicallyLinkedLibrary));
        using var resources = compilation.CreateDefaultWin32Resources(versionResource: true, noManifest: true, null, null);
        using var file = File.Create(path);
        var result = compilation.Emit(file, win32Resources: resources);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics));
    }

    static string Written(string path) => System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductVersion ?? "";

    /// <summary>Tools can come out after the app, so the ones in an update of it can be older.</summary>
    [Fact]
    public void An_update_of_the_app_keeps_newer_tools()
    {
        Put("PrintCraft-3D.exe", "old");
        foreach (var (name, here, update) in new[] { ("A", "1.3.0", "1.2.0"), ("A.Core", "1.3.0", "1.2.0"), ("B", "1.0.0", "1.1.0"), ("C", "1.0.0-beta", "1.0.0") })
        {
            Dll(Path.Combine(App, "Plugins", $"{name}.dll"), here, "1.0.0");
            Dll(Path.Combine(root, "next", "Plugins", $"{name}.dll"), update, "1.0.0");
        }
        File.WriteAllText(Path.Combine(root, "next", "PrintCraft-3D.exe"), "new");
        string zip = Path.Combine(root, "next.zip");
        ZipFile.CreateFromDirectory(Path.Combine(root, "next"), zip);
        UpdateInstaller.Install(zip, App);
        Assert.Equal(new[] { "1.3.0", "1.3.0", "1.1.0", "1.0.0" }, new[] { "A", "A.Core", "B", "C" }.Select(n => Written(Path.Combine(App, "Plugins", $"{n}.dll"))));
        Assert.Equal("new", Text("PrintCraft-3D.exe"));
    }

    [Fact]
    public void A_tool_that_needs_a_newer_app_is_refused_and_the_one_there_stays()
    {
        string folder = Path.Combine(root, "plugins"), file = Path.Combine(folder, "Some.Tool.dll"), next = Path.Combine(root, "new", "Some.Tool.dll");
        Dll(file, "1.0.0", "1.0.0");
        var catalog = new PluginCatalog<ITestTool>(folder, new Store());
        catalog.Discover();
        Assert.Equal("1.0.0", Assert.Single(catalog.Tools, t => t.IsLoaded).Version);
        Dll(next, "2.0.0", "99.0.0");
        Assert.Contains("needs PrintCraft-3D 99.0.0 or later", Assert.Throws<UpdateException>(() => catalog.Install(next)).Message);
        Assert.Equal("1.0.0", Assert.Single(catalog.Tools, t => t.IsLoaded).Version);
        Dll(next, "1.1.0", "1.0.0");
        catalog.Install(next);
        Assert.Equal("1.1.0", Assert.Single(catalog.Tools, t => t.IsLoaded).Version);
        // One that was put into the folder by hand says why it does not run.
        Dll(file, "2.0.0", "99.0.0");
        var found = new PluginCatalog<ITestTool>(folder, new Store());
        found.Discover();
        Assert.Contains("99.0.0", Assert.Single(found.Tools).Error);
    }
    [Fact]
    public async Task Only_a_complete_and_unchanged_download_is_kept()
    {
        byte[] data = Enumerable.Range(0, 400000).Select(i => (byte)(i * 7)).ToArray();
        var feed = new ReleaseFeed(new Server(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) }));
        string path = Path.Combine(root, "new.zip"), sum = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        await feed.Download(new(ReleaseFeed.Home, data.Length, sum), path);
        Assert.Equal(data, File.ReadAllBytes(path));
        foreach (var wrong in new ReleaseDownload[] { new(ReleaseFeed.Home, data.Length, new('0', 64)), new(ReleaseFeed.Home, data.Length + 1, sum), new(ReleaseFeed.Home, data.Length - 1, sum) })
        {
            await Assert.ThrowsAsync<UpdateException>(() => feed.Download(wrong, path));
            Assert.False(File.Exists(path));
        }
    }

    string Zip(params (string Name, string Text)[] files)
    {
        string path = Path.Combine(root, $"{Guid.NewGuid():N}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in files)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(text);
        }
        return path;
    }

    void Put(string name, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(App, name))!);
        File.WriteAllText(Path.Combine(App, name), text);
    }
    string Text(string name) => File.ReadAllText(Path.Combine(App, name));
    int Count => Directory.GetFileSystemEntries(App, "*", SearchOption.AllDirectories).Length;

    [Fact]
    public void A_new_version_takes_the_place_of_the_one_in_use()
    {
        Put("PrintCraft-3D.exe", "old");
        Put("Plugins/A.dll", "old");
        Put("Plugins/Own.dll", "own");
        // Like a program that runs, it can be renamed but not written or deleted.
        using (new FileStream(Path.Combine(App, "PrintCraft-3D.exe"), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            for (int k = 0; k < 2; k++) UpdateInstaller.Install(Zip(("PrintCraft-3D.exe", $"new{k}"), ("LICENSE", "text"), ("Plugins/A.dll", "new"), ("Plugins/B.dll", "new")), App);
        Assert.Equal(("new1", "new", "new", "own", "text"), (Text("PrintCraft-3D.exe"), Text("Plugins/A.dll"), Text("Plugins/B.dll"), Text("Plugins/Own.dll"), Text("LICENSE")));
        UpdateInstaller.CleanUp(App);
        Assert.Equal(6, Count);
    }

    /// <summary>Releases have everything in one folder.</summary>
    [Fact]
    public void A_folder_around_the_files_is_left_out_and_so_are_uninstalled_tools()
    {
        Put("PrintCraft-3D.exe", "old");
        UpdateInstaller.Install(Zip(("PrintCraft-3D/PrintCraft-3D.exe", "new"), ("PrintCraft-3D/Plugins/A.dll", "new"), ("PrintCraft-3D/Plugins/B.dll", "new"), ("PrintCraft-3D/Plugins/B.Core.dll", "new")), App, file => file.StartsWith("B."));
        Assert.Equal(("new", "new"), (Text("PrintCraft-3D.exe"), Text("Plugins/A.dll")));
        UpdateInstaller.CleanUp(App);
        Assert.Equal(3, Count);
    }

    sealed class Store : IRemovedToolStore
    {
        public List<RemovedTool> Saved = new();
        public List<RemovedTool> Load() => Saved.ToList();
        public void Save(IReadOnlyList<RemovedTool> tools) => Saved = tools.ToList();
    }

    /// <summary>A tool in this DLL, whose contract is then that of the tests.</summary>
    public interface ITestTool : IToolDescriptor { }

    [Fact]
    public void Uninstalled_tools_are_remembered_until_their_file_is_back()
    {
        var store = new Store();
        string folder = Path.Combine(root, "plugins"), file = Path.Combine(folder, "Some.Tool.dll");
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, "");
        store.Saved.Add(new(file, "some.tool", "Some tool", "1.0.0", "Does something"));
        var catalog = new PluginCatalog<ITestTool>(folder, store);
        catalog.Discover();
        Assert.False(Assert.Single(catalog.Tools).IsLoaded);
        Assert.Empty(catalog.Uninstalled);
        catalog.Delete(file);
        Assert.False(File.Exists(file));
        Assert.Empty(catalog.Tools);
        Assert.Equal("Some tool", Assert.Single(catalog.Uninstalled).Name);
        Assert.True(Assert.Single(store.Saved).IsUninstalled);
        Assert.Single(new PluginCatalog<ITestTool>(folder, store).Uninstalled);
    }

    [Fact]
    public void A_failed_update_changes_nothing()
    {
        Put("PrintCraft-3D.exe", "old");
        Put("Plugins/A.dll", "old");
        Put("Plugins/Z.dll", "old");
        var whole = Zip(("PrintCraft-3D.exe", "new"), ("Plugins/A.dll", "new"), ("Plugins/Z.dll", "new"));
        using (new FileStream(Path.Combine(App, "Plugins", "Z.dll"), FileMode.Open, FileAccess.Read, FileShare.None)) Assert.Throws<UpdateException>(() => UpdateInstaller.Install(whole, App));
        Assert.Throws<UpdateException>(() => UpdateInstaller.Install(Zip(("Other.exe", "new")), App));
        Assert.Throws<UpdateException>(() => UpdateInstaller.Install(Zip(("PrintCraft-3D.exe", "new"), ("Plugins/A.dll", "new"), ("../outside.txt", "new")), App));
        string broken = Path.Combine(root, "broken.zip");
        File.WriteAllText(broken, "no zip");
        Assert.Throws<UpdateException>(() => UpdateInstaller.Install(broken, App));
        Assert.Equal(("old", "old", "old"), (Text("PrintCraft-3D.exe"), Text("Plugins/A.dll"), Text("Plugins/Z.dll")));
        Assert.Equal(4, Count);
        Assert.False(File.Exists(Path.Combine(root, "outside.txt")));
        Assert.Null(UpdateInstaller.Obstacle(App));
        Assert.NotNull(UpdateInstaller.Obstacle(Path.Combine(root, "missing")));
    }
}
