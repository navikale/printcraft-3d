using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace PrintCraft3D.Shell;

/// <param name="Id">Name of the file in <c>Themes/</c> with the colors, and shapes if it has its own.</param>
public sealed record AppTheme(string Id, string Name, bool IsDark);

/// <summary>Colors the app and all tools. The choice is remembered for the next start.</summary>
public sealed class AppThemes
{
    /// <summary>The choice to be light or dark like the apps of Windows.</summary>
    public const string FollowWindows = "Windows";

    public static readonly IReadOnlyList<AppTheme> All = new AppTheme[] { new("Midnight", "Midnight", true), new("Gothic", "Gothic", true), new("Dark", "Dark", true), new("Light", "Light", false) };

    readonly Application app;
    readonly string path;
    /// <summary>The colors in use, which are replaced as a whole.</summary>
    ResourceDictionary colors;

    /// <param name="path">File that keeps the choice.</param>
    public AppThemes(Application app, string path)
    {
        (this.app, this.path) = (app, path);
        // The last one, so that a theme can replace shapes of Theme.xaml.
        colors = app.Resources.MergedDictionaries[^1];
        Choice = Load();
        Apply();
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        app.Exit += (_, _) => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
    }

    /// <summary>ID of the chosen theme, or <see cref="FollowWindows"/>.</summary>
    public string Choice { get; private set; }
    public AppTheme Current { get; private set; } = All[0];
    public event Action? Changed;

    public void Choose(string id)
    {
        Choice = id;
        Save();
        Apply();
        Changed?.Invoke();
    }

    void Apply()
    {
        var theme = All.FirstOrDefault(t => t.Id == Choice) ?? All.First(t => t.Id == (WindowsIsLight() ? "Light" : "Dark"));
        if (theme == Current && colors.Source is not null && colors.Source.OriginalString.EndsWith($"{theme.Id}.xaml")) return;
        Current = theme;
        var next = new ResourceDictionary { Source = new($"/PrintCraft-3D;component/Themes/{theme.Id}.xaml", UriKind.Relative) };
        app.Resources.MergedDictionaries[app.Resources.MergedDictionaries.IndexOf(colors)] = next;
        colors = next;
    }

    static bool WindowsIsLight() => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is not 0;

    void OnPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General) return;
        app.Dispatcher.BeginInvoke(() =>
        {
            var before = Current;
            Apply();
            if (Current != before) Changed?.Invoke();
        });
    }

    string Load()
    {
        try { return JsonSerializer.Deserialize<string>(File.ReadAllText(path)) is { } id && (id == FollowWindows || All.Any(t => t.Id == id)) ? id : All[0].Id; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return All[0].Id; }
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(Choice));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
