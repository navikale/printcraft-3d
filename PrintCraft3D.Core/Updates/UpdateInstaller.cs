using System.IO.Compression;

namespace PrintCraft3D.Updates;

/// <summary>
/// Puts a new version over the one that runs. Windows does not let go of files in use but lets them be renamed, so the old ones
/// are set aside and deleted at the next start. If anything fails, they are put back.
/// </summary>
public static class UpdateInstaller
{
    public const string Program = "PrintCraft-3D.exe";
    const string Aside = ".replaced";

    /// <summary>Why the app cannot be replaced in its folder. Null if it can.</summary>
    public static string? Obstacle(string folder)
    {
        string trial = Path.Combine(folder, $"update-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(trial, Array.Empty<byte>());
            File.Delete(trial);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "The app may not write into its own folder. Download the new version and unpack it there yourself."; }
    }

    /// <summary>Replaces the files of the app with those in a ZIP file. Other files in the folder stay, such as tools of other people, and so do tools that are newer than those in the ZIP file.</summary>
    /// <param name="without">Names of files in the ZIP file to leave out, such as those of tools that were uninstalled.</param>
    public static void Install(string zip, string folder, Func<string, bool>? without = null)
    {
        // Beside the app, so that files only have to be renamed in the end.
        string staged = Path.Combine(folder, $"update-{Guid.NewGuid():N}");
        var done = new List<(string Target, bool WasThere)>();
        try
        {
            string source = Unpack(zip, staged, Program) is { } place && Directory.Exists(Path.Combine(place, "Plugins")) ? place : throw new UpdateException("The download is not a version of PrintCraft-3D.");
            var newer = Directory.GetFiles(Path.Combine(source, "Plugins"), "*.dll").Where(f => VersionOf(Path.Combine(folder, "Plugins", Path.GetFileName(f))) is { } own && own.CompareTo(VersionOf(f)) > 0).Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories).Where(f => without?.Invoke(Path.GetFileName(f)) != true && !(newer.Contains(Path.GetFileName(f)) && Path.GetFileName(Path.GetDirectoryName(f)) == "Plugins")))
            {
                string target = Path.Combine(folder, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                bool wasThere = File.Exists(target);
                if (wasThere)
                {
                    // One of an update before that is still in use
                    if (File.Exists(target + Aside)) File.Move(target + Aside, $"{target}.{Guid.NewGuid():N}{Aside}");
                    File.Move(target, target + Aside);
                }
                done.Add((target, wasThere));
                File.Move(file, target);
            }
        }
        catch (Exception ex)
        {
            foreach (var (target, wasThere) in Enumerable.Reverse(done))
            {
                TryDelete(target);
                if (!wasThere) continue;
                try { File.Move(target + Aside, target, true); }
                catch (Exception failed) when (failed is IOException or UnauthorizedAccessException) { throw new UpdateException($"The update failed, and {Path.GetFileName(target)} could not be put back. Download the app again and unpack it into its folder.", ex); }
            }
            if (ex is UpdateException) throw;
            if (ex is IOException or UnauthorizedAccessException or InvalidDataException) throw new UpdateException($"The update could not be installed, and the app stays as it was. {ex.Message}", ex);
            throw;
        }
        finally
        {
            try { if (Directory.Exists(staged)) Directory.Delete(staged, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        // Most can go at once. What is still in use waits for the next start.
        CleanUp(folder);
    }

    /// <summary>The version of a DLL. Null if it has none or is not there.</summary>
    static AppVersion? VersionOf(string file) => File.Exists(file) ? AppVersion.Parse(System.Diagnostics.FileVersionInfo.GetVersionInfo(file).ProductVersion) : null;

    /// <summary>Unpacks a ZIP file.</summary>
    /// <returns>The folder with a file in it: where it was unpacked, or the only folder in there. Null if the file is not there.</returns>
    public static string? Unpack(string zip, string folder, string file)
    {
        ZipFile.ExtractToDirectory(zip, folder);
        return Directory.GetDirectories(folder).Take(2).ToList() is [var only] && !File.Exists(Path.Combine(folder, file)) ? File.Exists(Path.Combine(only, file)) ? only : null
            : File.Exists(Path.Combine(folder, file)) ? folder : null;
    }

    /// <summary>Deletes what the last update has set aside. What is still in use waits for the next start.</summary>
    public static void CleanUp(string folder)
    {
        try
        {
            // Left over if the app was ended during an update
            foreach (string rest in Directory.GetDirectories(folder, "update-*").Where(d => Guid.TryParseExact(Path.GetFileName(d)["update-".Length..], "N", out _))) Directory.Delete(rest, true);
            foreach (string place in new[] { folder, Path.Combine(folder, "Plugins") }.Where(Directory.Exists))
                foreach (string file in Directory.GetFiles(place, $"*{Aside}"))
                    // Only beside the file that took its place
                    if (new[] { ".exe", ".dll", "" }.Contains(Path.GetExtension(file[..^Aside.Length])) || Guid.TryParseExact(Path.GetExtension(file[..^Aside.Length]).TrimStart('.'), "N", out _)) TryDelete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
