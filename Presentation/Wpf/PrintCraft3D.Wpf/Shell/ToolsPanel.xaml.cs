using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using PrintCraft3D.Plugins;
using PrintCraft3D.Updates;

namespace PrintCraft3D.Shell;

/// <summary>The panel for adding, opening and removing tools.</summary>
public partial class ToolsPanel : UserControl
{
    readonly ReleaseFeed feed = new();
    ToolHost host = null!;
    Action updateApp = null!;
    /// <summary>The latest release, once the user has asked for it.</summary>
    AppRelease? release;
    bool isBusy;

    public ToolsPanel()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        Scrim.MouseLeftButtonDown += (_, _) => Close();
        ReleaseButton.Click += async (_, _) => await ShowRelease();
        InstallButton.Click += (_, _) => InstallFromFile();
        OpenFolderButton.Click += (_, _) => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{host.Folder}\"") { UseShellExecute = true });
    }

    /// <summary>Raised after the panel was opened or closed.</summary>
    public event Action? Toggled;

    /// <param name="updateApp">Offers the latest version of the app.</param>
    public void Attach(ToolHost tools, Action updateApp)
    {
        (host, this.updateApp) = (tools, updateApp);
        host.StartFailed += message =>
        {
            if (Visibility != Visibility.Visible) Open();
            ShowMessage(message, error: true);
        };
    }

    public void Open()
    {
        Try(host.Discover);
        RefreshCards();
        Visibility = Visibility.Visible;
        Toggled?.Invoke();
        var duration = (Duration)FindResource("PanelMotion");
        var ease = (IEasingFunction)FindResource("Ease");
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        ((TranslateTransform)Card.RenderTransform).BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-24, 0, duration) { EasingFunction = ease });
        Card.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    public void Close()
    {
        Visibility = Visibility.Collapsed;
        Toggled?.Invoke();
    }

    /// <summary>Runs a change to the installed tools and shows why it failed, if it did.</summary>
    public bool Try(Action change)
    {
        MessageText.Visibility = Visibility.Collapsed;
        try
        {
            change();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RefreshCards();
            ShowMessage(ex.Message, error: true);
            return false;
        }
    }

    void Change(Action change, Func<(string Text, bool IsError)> describe)
    {
        bool succeeded = Try(change);
        host.OpenAny();
        RefreshCards();
        if (!succeeded) return;
        var (text, isError) = describe();
        ShowMessage(text, isError);
    }

    void Remove(ToolEntry<IToolPlugin> tool) => Change(() => host.Remove(tool), () => ($"{tool.Name} is off. Turn it on again any time.", false));

    void Add(ToolEntry<IToolPlugin> tool)
    {
        bool loaded = false;
        Change(() => loaded = host.Enable(tool), () => loaded ? ($"{tool.Name} is on.", false) : ($"{tool.Name} could not be loaded.", true));
    }

    void Delete(ToolEntry<IToolPlugin> tool)
    {
        var file = Path.GetFileName(tool.AssemblyPath);
        var answer = ThemedDialog.Show(Window.GetWindow(this), $"Delete {file} from the Plugins folder? Your project files stay. To use the tool again, install it from GitHub or from its file.", $"Uninstall {tool.Name}", MessageBoxButton.YesNo);
        if (answer == MessageBoxResult.Yes) Change(() => host.Delete(tool), () => ($"{tool.Name} was uninstalled.", false));
    }

    void InstallFromFile()
    {
        var dialog = new OpenFileDialog { Filter = "PrintCraft-3D tool (*.dll)|*.dll", Multiselect = true, Title = "Add tool" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        IReadOnlyList<string> added = Array.Empty<string>();
        Change(() => added = host.Install(dialog.FileNames), () => (added.Count > 0 ? $"Added {string.Join(", ", added)}." : "No new PrintCraft-3D tool was found in the selected files.", false));
    }

    // ---- Tools on GitHub

    async Task ShowRelease()
    {
        await Work("Looking for the latest release…", async () =>
        {
            release = await feed.Latest();
            return release is null ? ("There is no release yet.", false) : (null, false);
        });
    }

    async Task Install(ReleaseTool tool)
    {
        await Work($"Downloading {tool.Name}…", async () =>
        {
            string work = Directory.CreateTempSubdirectory("printcraft-3d-tool-").FullName;
            try
            {
                string zip = Path.Combine(work, "tool.zip"), files = Path.Combine(work, "files");
                await feed.Download(tool.Download, zip);
                string folder = await Task.Run(() => UpdateInstaller.Unpack(zip, files, tool.File)) ?? throw new UpdateException($"The download has no {tool.File} in it.");
                bool wasOpen = InstalledOf(tool) is { } old && host.IsActive(old);
                host.Install(new[] { Path.Combine(folder, tool.File) });
                if (InstalledOf(tool) is not { IsLoaded: true } added) return ($"{tool.Name} could not be loaded.", true);
                if (wasOpen) host.Open(added);
                return ($"{added.Name} {added.Version} is installed.", false);
            }
            finally
            {
                try { Directory.Delete(work, true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        });
    }

    /// <summary>Runs something that takes a while, and shows what came of it.</summary>
    async Task Work(string text, Func<Task<(string? Text, bool IsError)>> action)
    {
        if (isBusy) return;
        ShowMessage(text, error: false);
        // Nothing else may change the tools meanwhile.
        (isBusy, Cards.IsEnabled, ReleaseButton.IsEnabled, InstallButton.IsEnabled) = (true, false, false, false);
        (string? Text, bool IsError) result;
        try { result = await action(); }
        catch (Exception ex) when (ex is UpdateException or IOException or UnauthorizedAccessException or InvalidDataException) { result = (ex.Message, true); }
        (isBusy, Cards.IsEnabled, ReleaseButton.IsEnabled, InstallButton.IsEnabled) = (false, true, true, true);
        host.OpenAny();
        RefreshCards();
        if (result.Text is { } message) ShowMessage(message, result.IsError);
        else MessageText.Visibility = Visibility.Collapsed;
    }

    ToolEntry<IToolPlugin>? InstalledOf(ReleaseTool tool) => host.Tools.FirstOrDefault(t => PluginFile.Same(t.AssemblyPath, tool.File));

    /// <summary>Tools share the parts of the app they come with, so those of a newer release need its app.</summary>
    /// <summary>The app is newer than the release, such as one built from the source code. Older tools may call for parts that it no longer has.</summary>
    bool IsAhead => release!.Version.CompareTo(AboutDialog.Version) < 0;
    bool NeedsApp => release!.Version.CompareTo(AboutDialog.Version) > 0;

    void ShowMessage(string text, bool error)
    {
        MessageText.Text = text;
        Colored(MessageText, error ? "DangerText" : "Accent");
        MessageText.Visibility = Visibility.Visible;
    }

    static T Colored<T>(T element, string brush) where T : FrameworkElement
    {
        element.SetResourceReference(TextElement.ForegroundProperty, brush);
        return element;
    }

    Style StyleOf(string key) => (Style)FindResource(key);

    void RefreshCards()
    {
        Cards.Children.Clear();
        if (release is not null)
        {
            ReleaseButton.Content = "Look again";
            Cards.Children.Add(new TextBlock { Text = $"Release {release.Version} on GitHub", Style = StyleOf("SectionHeading") });
            var others = release.Tools.Where(t => InstalledOf(t) is null).ToList();
            foreach (var tool in others) Cards.Children.Add(CreateCard(tool));
            if (others.Count == 0) Cards.Children.Add(new TextBlock { Text = release.Tools.Count > 0 ? "All tools of this release are installed." : "This release has no separate tools.", Style = StyleOf("Caption"), Margin = new Thickness(0, 0, 0, 14) });
            Cards.Children.Add(new TextBlock { Text = "Installed", Style = StyleOf("SectionHeading"), Margin = new Thickness(0, 4, 0, 8) });
        }
        foreach (var tool in host.Tools) Cards.Children.Add(CreateCard(tool));
        if (host.Tools.Count == 0) Cards.Children.Add(new TextBlock { Text = "No tools are installed. Get them from GitHub, or add one from a DLL.", Style = StyleOf("Caption"), Margin = new Thickness(0, 0, 0, 14) });
    }

    Border CreateCard(ToolEntry<IToolPlugin> tool)
    {
        bool active = host.IsActive(tool);
        var (state, stateBrush) = tool.Error is not null ? ("Failed", "DangerText") : active ? ("Open", "Accent") : tool.IsLoaded ? ("Installed", "Accent") : ("Off", "MutedText");
        var newest = release?.Tools.FirstOrDefault(t => PluginFile.Same(t.File, tool.AssemblyPath));
        bool isOld = newest is not null && AppVersion.Parse(tool.Version) is { } own && own.CompareTo(release!.Version) < 0 && !IsAhead;
        var (card, buttons, line) = CardOf(tool.Name, state, stateBrush, ToolIcon.Of(tool.Instance, 16));
        if (tool.IsLoaded && !active) Add(buttons, "Open", tool.Name, "PrimaryButton", () => { if (host.Open(tool)) Close(); });
        if (!tool.IsLoaded) Add(buttons, tool.Error is null ? "Turn on" : "Try again", tool.Name, "PrimaryButton", () => Add(tool));
        if (isOld) Add(buttons, NeedsApp ? "Upgrade with the app…" : "Upgrade", tool.Name, null, () => { if (NeedsApp) updateApp(); else _ = Install(newest!); });
        if (tool.IsLoaded) Add(buttons, "Turn off", tool.Name, null, () => Remove(tool));
        Colored(Add(buttons, "Uninstall", tool.Name, "GhostButton", () => Delete(tool)), "DangerText");
        if (tool.Description.Length > 0) line(tool.Description, "MutedText");
        if (tool.Error is not null) line(tool.Error, "DangerText");
        var file = Path.GetFileName(tool.AssemblyPath);
        line((tool.Version.Length > 0 ? $"Version {tool.Version}" : "") + (newest is null ? "" : isOld ? $" · {release!.Version} is available" : IsAhead ? "" : " · up to date") + (tool.Version.Length > 0 ? $" · {file}" : file), isOld ? "Accent" : "MutedText");
        return card;
    }

    /// <summary>A tool that can be installed.</summary>
    Border CreateCard(ReleaseTool tool)
    {
        // One that was here before has its name and description.
        var known = host.Uninstalled.FirstOrDefault(t => PluginFile.Same(t.File, tool.File));
        var (card, buttons, line) = CardOf(known?.Name ?? tool.Name, "Not installed", "MutedText", ToolIcon.Of(null, 16));
        var install = Add(buttons, NeedsApp ? "Update the app first…" : "Install", tool.Name, "PrimaryButton", () => { if (NeedsApp) updateApp(); else _ = Install(tool); });
        install.IsEnabled = !IsAhead;
        if (known is { Description.Length: > 0 }) line(known.Description, "MutedText");
        line($"Version {release!.Version} · {tool.Download.Size / 1024.0:0} KB", "MutedText");
        if (IsAhead) line($"Made for version {release.Version} of the app. You have {AboutDialog.Version}, which is newer.", "MutedText");
        return card;
    }

    Button Add(Panel buttons, string label, string name, string? style, Action action)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 8, 0) };
        AutomationProperties.SetName(button, $"{label} {name}");
        if (style is not null) button.Style = StyleOf(style);
        button.Click += (_, _) => action();
        buttons.Children.Add(button);
        return button;
    }

    /// <returns>The card, the row for its buttons, and what adds a line above them.</returns>
    (Border Card, Panel Buttons, Action<string, string> Line) CardOf(string name, string state, string stateBrush, FrameworkElement icon)
    {
        var status = Colored(new TextBlock { Text = state, FontSize = 11, VerticalAlignment = VerticalAlignment.Center }, stateBrush);
        DockPanel.SetDock(status, Dock.Right);
        var heading = new DockPanel();
        heading.Children.Add(status);
        icon.Margin = new Thickness(0, 0, 8, 0);
        heading.Children.Add(icon);
        heading.Children.Add(new TextBlock { Text = name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var stack = new StackPanel();
        stack.Children.Add(heading);
        stack.Children.Add(buttons);
        return (new Border { Style = StyleOf("Card"), Child = stack }, buttons, (text, brush) => stack.Children.Insert(stack.Children.Count - 1, Colored(new TextBlock { Text = text, Style = StyleOf("Caption"), Margin = new Thickness(0, 4, 0, 0) }, brush)));
    }
}
