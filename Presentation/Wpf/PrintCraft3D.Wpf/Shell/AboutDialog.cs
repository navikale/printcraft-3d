using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using PrintCraft3D.Plugins;
using PrintCraft3D.Updates;

namespace PrintCraft3D.Shell;

/// <summary>Shows the version of the app and its tools, and updates it to the latest release. It asks GitHub only when the user wants it to.</summary>
sealed class AboutDialog
{
    static readonly Assembly App = typeof(AboutDialog).Assembly;
    static readonly string Full = App.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
    /// <summary>The version that runs.</summary>
    public static AppVersion Version { get; } = AppVersion.Parse(Full) ?? new(App.GetName().Version!, "");
    /// <summary>Start of the commit that it was built from.</summary>
    static string Build => Full.Split('+') is { Length: > 1 } parts ? parts[1][..Math.Min(7, parts[1].Length)] : "";
    static string Folder => AppContext.BaseDirectory;

    readonly ReleaseFeed feed = new();
    readonly CancellationTokenSource closed = new();
    readonly Window dialog;
    readonly TextBlock state = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock notes = new() { TextWrapping = TextWrapping.Wrap };
    readonly ScrollViewer notesView;
    readonly ProgressBar progress = new() { Height = 6, Maximum = 1, Margin = new(0, 8, 0, 0), BorderThickness = new(0), Visibility = Visibility.Collapsed };
    readonly Button check = new() { Content = "Check for updates" }, update = new() { Content = "Update and restart", Visibility = Visibility.Collapsed }, page = new() { Content = "Open the download page", Margin = new(8, 0, 0, 0), Visibility = Visibility.Collapsed };
    readonly IReadOnlyList<string> uninstalled;
    AppRelease? latest;
    bool isInstalling, mustRestart;

    /// <returns>True if the app was updated and has to start again.</returns>
    public static bool Show(Window owner, ToolHost tools, bool checksForUpdates)
    {
        var about = new AboutDialog(owner, tools);
        if (checksForUpdates) about.dialog.Loaded += async (_, _) => await about.Check();
        about.dialog.ShowDialog();
        return about.mustRestart;
    }

    AboutDialog(Window owner, ToolHost host)
    {
        var tools = host.Tools;
        uninstalled = host.Uninstalled.Select(t => Path.GetFileNameWithoutExtension(t.File)).ToList();
        var content = new StackPanel();
        string details = string.Join(Environment.NewLine, new[] { $"Version {Version}{(Build.Length > 0 ? $", build {Build}" : "")}", $"{RuntimeInformation.FrameworkDescription}, {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}" });
        string names = string.Join(Environment.NewLine, tools.Select(t => $"{t.Name} {t.Version}{(t.Error is not null ? " (failed)" : t.IsLoaded ? "" : " (off)")}"));
        content.Children.Add(Muted(details, 6));
        content.Children.Add(Muted($"{App.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright}. Free and open source under the MIT License.", 6));

        var links = new TextBlock { Margin = new(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
        foreach (var (name, address) in new[] { ("GitHub", ReleaseFeed.Home), ("Report a problem", ReleaseFeed.Issues), ("Releases", ReleaseFeed.Releases) })
        {
            if (links.Inlines.Count > 0) links.Inlines.Add(new Run("   ·   "));
            var link = new Hyperlink(new Run(name)) { NavigateUri = address, ToolTip = address.AbsoluteUri, TextDecorations = null };
            link.SetResourceReference(TextElement.ForegroundProperty, "Accent");
            link.Click += (_, _) => Browse(address);
            links.Inlines.Add(link);
        }
        content.Children.Add(links);

        content.Children.Add(Heading("Updates"));
        state.Text = "The app looks for a new version only when you ask for it.";
        content.Children.Add(state);
        content.Children.Add(progress);
        progress.SetResourceReference(Control.ForegroundProperty, "Accent");
        progress.SetResourceReference(Control.BackgroundProperty, "FieldSurface");
        AutomationProperties.SetName(progress, "Download");
        AutomationProperties.SetLiveSetting(state, AutomationLiveSetting.Polite);
        notes.SetResourceReference(TextBlock.ForegroundProperty, "MutedText");
        content.Children.Add(notesView = new() { Content = notes, MaxHeight = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new(0, 8, 0, 0), Visibility = Visibility.Collapsed });
        update.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 10, 0, 0) };
        foreach (var button in new[] { check, update, page }) actions.Children.Add(button);
        content.Children.Add(actions);

        content.Children.Add(Heading("Tools"));
        content.Children.Add(new ScrollViewer { Content = Muted(names.Length > 0 ? names : "None", 0), MaxHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 18, 0, 0) };
        var copy = new Button { Content = "Copy details", ToolTip = "For a report about a problem" };
        var close = new Button { Content = "Close", MinWidth = 84, Margin = new(8, 0, 0, 0), IsCancel = true };
        row.Children.Add(copy);
        row.Children.Add(close);
        content.Children.Add(row);

        dialog = ThemedDialog.Frame(owner, "PrintCraft-3D", content);
        check.Click += async (_, _) => await Check();
        update.Click += async (_, _) => await Install();
        page.Click += (_, _) => Browse(latest?.Page ?? ReleaseFeed.Releases);
        close.Click += (_, _) => dialog.Close();
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText($"PrintCraft-3D{Environment.NewLine}{details}{Environment.NewLine}{names}"); copy.Content = "Copied"; }
            catch (ExternalException) { copy.Content = "The clipboard is in use"; }
        };
        // Files must not be half replaced.
        dialog.Closing += (_, e) => e.Cancel = isInstalling;
        dialog.Closed += (_, _) => closed.Cancel();
    }

    async Task Check()
    {
        (check.IsEnabled, notesView.Visibility, update.Visibility, page.Visibility) = (false, Visibility.Collapsed, Visibility.Collapsed, Visibility.Collapsed);
        Tell("Looking for the latest release…");
        try
        {
            latest = await feed.Latest(closed.Token);
            if (latest is null) Tell("There is no release yet.");
            else if (Version.CompareTo(latest.Version) is var order && order >= 0) Tell(order == 0 ? $"You have the latest release, {Version}." : $"You have {Version}, which is newer than the latest release, {latest.Version}.");
            else
            {
                string? obstacle = latest.Download is null ? "It has no download that the app can check. Get it from its page."
                    : File.Exists(Path.Combine(Folder, "PrintCraft-3D.dll")) ? "This app was built from the source code, so it does not replace itself." : UpdateInstaller.Obstacle(Folder);
                Tell($"Version {latest.Version} is available{(latest.Published is { } date ? $", from {date.LocalDateTime:d}" : "")}. {obstacle ?? $"The download has {latest.Download!.Size / 1048576.0:0} MB. Your settings and open designs are kept."}");
                notes.Text = latest.Notes.Replace("**", "").Replace("`", "");
                notesView.Visibility = notes.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                update.Visibility = obstacle is null ? Visibility.Visible : Visibility.Collapsed;
                page.Visibility = Visibility.Visible;
                check.Visibility = Visibility.Collapsed;
            }
        }
        catch (UpdateException ex) { Tell(ex.Message, true); }
        catch (OperationCanceledException) { }
        finally { check.IsEnabled = true; }
    }

    async Task Install()
    {
        if (latest?.Download is not { } download) return;
        update.IsEnabled = false;
        string zip = Path.Combine(Path.GetTempPath(), $"PrintCraft-3D-{Guid.NewGuid():N}.zip");
        try
        {
            progress.Visibility = Visibility.Visible;
            Tell($"Downloading version {latest.Version}…");
            await feed.Download(download, zip, new Progress<double>(share => progress.Value = share), closed.Token);
            Tell("Installing…");
            isInstalling = true;
            await Task.Run(() => UpdateInstaller.Install(zip, Folder, file => uninstalled.Any(tool => file.StartsWith($"{tool}.", StringComparison.OrdinalIgnoreCase))));
            isInstalling = false;
            mustRestart = true;
            dialog.Close();
        }
        catch (UpdateException ex) { Tell(ex.Message, true); }
        catch (OperationCanceledException) { }
        finally
        {
            isInstalling = false;
            (update.IsEnabled, progress.Visibility, progress.Value) = (true, Visibility.Collapsed, 0);
            try { File.Delete(zip); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    void Tell(string text, bool isError = false)
    {
        state.Text = text;
        state.SetResourceReference(TextBlock.ForegroundProperty, isError ? "DangerText" : "Text");
    }

    void Browse(Uri address)
    {
        try { Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true }); }
        catch (Win32Exception) { Tell($"No browser could be opened. The address is {address}", true); }
    }

    static TextBlock Heading(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new(0, 18, 0, 6) };

    static TextBlock Muted(string text, double above)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 18, Margin = new(0, above, 0, 0) };
        block.SetResourceReference(TextBlock.ForegroundProperty, "MutedText");
        return block;
    }
}
