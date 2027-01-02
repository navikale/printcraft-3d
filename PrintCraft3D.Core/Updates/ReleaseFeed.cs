using System.Security.Cryptography;
using System.Text.Json;

namespace PrintCraft3D.Updates;

/// <summary>Something that the user is told, such as that there is no connection.</summary>
public sealed class UpdateException : Exception
{
    public UpdateException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <param name="Notes">What is new, as Markdown.</param>
/// <param name="Page">Where it can be looked at in a browser.</param>
/// <param name="Download">The ZIP file with the app. Null if the release has none that can be checked.</param>
public sealed record AppRelease(AppVersion Version, DateTimeOffset? Published, string Notes, Uri Page, ReleaseDownload? Download)
{
    /// <summary>The tools that can be added one by one.</summary>
    public IReadOnlyList<ReleaseTool> Tools { get; init; } = Array.Empty<ReleaseTool>();
}

/// <param name="File">Name of the DLL of the tool, which is in the ZIP file with the DLLs that it needs.</param>
public sealed record ReleaseTool(string Name, string File, ReleaseDownload Download);

/// <param name="Sha256">The checksum that GitHub gives for it, in hexadecimal digits.</param>
public sealed record ReleaseDownload(Uri Address, long Size, string Sha256);

/// <summary>Looks up and downloads the latest release on GitHub. Nothing is sent but the request itself, and only when the user asks for it.</summary>
public sealed class ReleaseFeed
{
    public const string Repository = "navikale/printcraft-3d", FileName = "PrintCraft-3D-win-x64.zip";
    public static readonly Uri Releases = new($"https://github.com/{Repository}/releases"), Issues = new($"https://github.com/{Repository}/issues"), Home = new($"https://github.com/{Repository}");
    const string ToolStart = "PrintCraft-3D-Tool-", ToolEnd = ".zip";
    const long Most = 500L << 20;

    readonly HttpClient http;

    public ReleaseFeed(HttpMessageHandler? handler = null)
    {
        http = handler is null ? new() : new(handler);
        // For all but the download, which has as long as it needs
        http.Timeout = Timeout.InfiniteTimeSpan;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PrintCraft-3D");
    }

    /// <summary>The latest release. Null if there is none yet. Previews do not count.</summary>
    public async Task<AppRelease?> Latest(CancellationToken cancel = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await http.SendAsync(request, limit.Token).ConfigureAwait(false);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
            if (response.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests) throw new UpdateException("GitHub does not answer more requests from here for now. Try again in an hour.");
            if (!response.IsSuccessStatusCode) throw new UpdateException($"GitHub answered with error {(int)response.StatusCode}. Try again later.");
            return Read(await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false));
        }
        catch (HttpRequestException ex) { throw new UpdateException("GitHub could not be reached. Check the connection to the internet.", ex); }
        catch (OperationCanceledException ex) when (!cancel.IsCancellationRequested) { throw new UpdateException("GitHub did not answer in time. Try again later.", ex); }
    }

    public static AppRelease Read(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            string? Text(JsonElement of, string name) => of.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            var version = AppVersion.Parse(Text(root, "tag_name")) ?? throw new UpdateException("The latest release has no version that the app can read.");
            ReleaseDownload? download = null;
            var tools = new List<ReleaseTool>();
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                foreach (var asset in assets.EnumerateArray())
                {
                    string name = Text(asset, "name") ?? "";
                    if (Uri.TryCreate(Text(asset, "browser_download_url"), UriKind.Absolute, out var address) && address.AbsoluteUri.StartsWith($"{Releases}/download/", StringComparison.OrdinalIgnoreCase)
                        && Text(asset, "digest") is { } digest && digest.StartsWith("sha256:") && digest.Length == 71 && asset.TryGetProperty("size", out var size) && size.TryGetInt64(out long bytes) && bytes is > 0 and <= Most)
                    {
                        var found = new ReleaseDownload(address, bytes, digest[7..]);
                        if (name == FileName) download = found;
                        // The name becomes one of a file, so it has to be plain.
                        else if (name.StartsWith(ToolStart) && name.EndsWith(ToolEnd) && name[ToolStart.Length..^ToolEnd.Length] is { Length: > 0 } tool && tool.All(char.IsAsciiLetterOrDigit)) tools.Add(new(Spaced(tool), $"PrintCraft3D.{tool}.dll", found));
                    }
                }
            return new(version, DateTimeOffset.TryParse(Text(root, "published_at"), System.Globalization.CultureInfo.InvariantCulture, out var date) ? date : null, Text(root, "body")?.Trim() ?? "", new($"{Releases}/tag/v{version}"), download) { Tools = tools };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { throw new UpdateException("GitHub gave an answer that the app cannot read.", ex); }
    }

    static string Spaced(string name) => string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) && !char.IsUpper(name[i - 1]) ? $" {c}" : c.ToString()));

    /// <summary>Downloads a release into a file, and keeps it only if it is exactly what GitHub has.</summary>
    /// <param name="progress">The share that is there, from 0 to 1.</param>
    public async Task Download(ReleaseDownload download, string path, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        bool isComplete = false;
        try
        {
            using var response = await http.GetAsync(download.Address, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new UpdateException($"The download failed with error {(int)response.StatusCode}. Try again later.");
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var source = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false))
            await using (var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[1 << 17];
                long total = 0;
                while (true)
                {
                    // A connection that is silent for so long is broken.
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                    limit.CancelAfter(TimeSpan.FromSeconds(60));
                    int count = await source.ReadAsync(buffer, limit.Token).ConfigureAwait(false);
                    if (count == 0) break;
                    if ((total += count) > download.Size) break;
                    hash.AppendData(buffer, 0, count);
                    await target.WriteAsync(buffer.AsMemory(0, count), cancel).ConfigureAwait(false);
                    progress?.Report((double)total / download.Size);
                }
                if (total != download.Size) throw new UpdateException("The download is not complete. Try again.");
            }
            if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(download.Sha256, StringComparison.OrdinalIgnoreCase)) throw new UpdateException("The download does not match its checksum, so it was not installed.");
            isComplete = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException) { throw new UpdateException($"The download failed. {ex.Message}", ex); }
        catch (OperationCanceledException ex) when (!cancel.IsCancellationRequested) { throw new UpdateException("The download stopped. Check the connection to the internet.", ex); }
        finally { if (!isComplete) UpdateInstaller.TryDelete(path); }
    }
}
