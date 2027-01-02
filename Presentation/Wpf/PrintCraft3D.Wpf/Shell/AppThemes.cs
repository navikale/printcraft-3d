using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace PrintCraft3D.Shell;

/// <param name="Id">Name of the file in <c>Themes/</c> with the colors, and shapes if it has its own.</param>
public sealed record AppTheme(string Id, string Name, bool IsDark)
{
    /// <summary>Keys that show the accent in this theme only, besides those of <see cref="Accents"/>.</summary>
    public IReadOnlyList<string> Tinted { get; init; } = Array.Empty<string>();
}

/// <summary>Colors the app and all tools. The choice is remembered for the next start.</summary>
public sealed class AppThemes
{
    /// <summary>The choice to be light or dark like the apps of Windows.</summary>
    public const string FollowWindows = "Windows";

    public static readonly IReadOnlyList<AppTheme> All = new AppTheme[] { new("Midnight", "Midnight", true), new("Gothic", "Gothic", true) { Tinted = new[] { "CanvasSurface", "MeasureLine", "WindowEdge", "WindowSurface" } }, new("Dark", "Dark", true), new("Light", "Light", false) };

    readonly Application app;
    readonly string path;
    /// <summary>The colors in use, which are replaced as a whole.</summary>
    ResourceDictionary colors;
    /// <summary>The accent that the current theme comes with.</summary>
    Color? own;

    /// <param name="path">File that keeps the choice.</param>
    public AppThemes(Application app, string path)
    {
        (this.app, this.path) = (app, path);
        // The last one, so that a theme can replace shapes of Theme.xaml.
        colors = app.Resources.MergedDictionaries[^1];
        (Choice, AccentChoice) = Load();
        Apply();
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        app.Exit += (_, _) => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
    }

    /// <summary>ID of the chosen theme, or <see cref="FollowWindows"/>.</summary>
    public string Choice { get; private set; }
    /// <summary>ID of the chosen accent, <see cref="Accents.OfTheme"/> or <see cref="Accents.FollowWindows"/>. It goes with every theme.</summary>
    public string AccentChoice { get; private set; }
    /// <summary>The accent in use. Null for that of the theme.</summary>
    public Accent? Accent { get; private set; }
    public AppTheme Current { get; private set; } = All[0];
    public event Action? Changed;

    /// <summary>How an accent looks in the current theme.</summary>
    public Color? SampleOf(string accent)
    {
        if (own is not { } color) return null;
        return Accents.Of(accent) is { } found ? Accents.Turned(color, found, Accents.LeastChroma) : accent == Accents.OfTheme ? color : null;
    }

    public void Choose(string id)
    {
        Choice = id;
        Save();
        Apply();
        Changed?.Invoke();
    }

    public void ChooseAccent(string id)
    {
        AccentChoice = id;
        Save();
        Apply();
        Changed?.Invoke();
    }

    /// <summary>Returns false if the colors stay as they are.</summary>
    bool Apply()
    {
        var theme = All.FirstOrDefault(t => t.Id == Choice) ?? All.First(t => t.Id == (WindowsIsLight() ? "Light" : "Dark"));
        var accent = Accents.Of(AccentChoice);
        if (theme == Current && accent == Accent && colors.Source is not null && colors.Source.OriginalString.EndsWith($"{theme.Id}.xaml")) return false;
        (Current, Accent) = (theme, accent);
        var next = new ResourceDictionary { Source = new($"/PrintCraft-3D;component/Themes/{theme.Id}.xaml", UriKind.Relative) };
        own = (next["Accent"] as SolidColorBrush)?.Color;
        if (accent is not null) Accents.Apply(next, accent, theme.Tinted);
        app.Resources.MergedDictionaries[app.Resources.MergedDictionaries.IndexOf(colors)] = next;
        colors = next;
        return true;
    }

    static bool WindowsIsLight() => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is not 0;

    void OnPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color)) return;
        app.Dispatcher.BeginInvoke(() =>
        {
            if (Apply()) Changed?.Invoke();
        });
    }

    sealed record Choices(string? Theme, string? Accent);

    (string Theme, string Accent) Load()
    {
        try
        {
            string json = File.ReadAllText(path);
            // Earlier versions kept only the name of the theme.
            var saved = json.TrimStart().StartsWith('"') ? new(JsonSerializer.Deserialize<string>(json), null) : JsonSerializer.Deserialize<Choices>(json);
            return (saved?.Theme is { } id && (id == FollowWindows || All.Any(t => t.Id == id)) ? id : All[0].Id, Accents.IsKnown(saved?.Accent) ? saved!.Accent! : Accents.OfTheme);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return (All[0].Id, Accents.OfTheme); }
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new Choices(Choice, AccentChoice)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
