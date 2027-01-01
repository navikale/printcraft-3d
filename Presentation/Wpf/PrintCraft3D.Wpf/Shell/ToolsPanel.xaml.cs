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

namespace PrintCraft3D.Shell;

/// <summary>The panel for adding, opening and removing tools.</summary>
public partial class ToolsPanel : UserControl
{
    ToolHost host = null!;

    public ToolsPanel()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        Scrim.MouseLeftButtonDown += (_, _) => Close();
        InstallButton.Click += (_, _) => InstallFromFile();
        OpenFolderButton.Click += (_, _) => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{host.Folder}\"") { UseShellExecute = true });
    }

    /// <summary>Raised after the panel was opened or closed.</summary>
    public event Action? Toggled;

    public void Attach(ToolHost tools)
    {
        host = tools;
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

    void Remove(ToolEntry<IToolPlugin> tool) => Change(() => host.Remove(tool), () => ($"{tool.Name} was removed. Add it back any time.", false));

    void Add(ToolEntry<IToolPlugin> tool)
    {
        bool loaded = false;
        Change(() => loaded = host.Enable(tool), () => loaded ? ($"{tool.Name} was added.", false) : ($"{tool.Name} could not be loaded.", true));
    }

    void Delete(ToolEntry<IToolPlugin> tool)
    {
        var file = Path.GetFileName(tool.AssemblyPath);
        var answer = ThemedDialog.Show(Window.GetWindow(this), $"Delete {file} from the Plugins folder? You will need the file to add this tool again.", $"Delete {tool.Name}", MessageBoxButton.YesNo);
        if (answer == MessageBoxResult.Yes) Change(() => host.Delete(tool), () => ($"{file} was deleted.", false));
    }

    void InstallFromFile()
    {
        var dialog = new OpenFileDialog { Filter = "PrintCraft-3D tool (*.dll)|*.dll", Multiselect = true, Title = "Add tool" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        IReadOnlyList<string> added = Array.Empty<string>();
        Change(() => added = host.Install(dialog.FileNames), () => (added.Count > 0 ? $"Added {string.Join(", ", added)}." : "No new PrintCraft-3D tool was found in the selected files.", false));
    }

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
        foreach (var tool in host.Tools) Cards.Children.Add(CreateCard(tool));
        if (host.Tools.Count == 0) Cards.Children.Add(new TextBlock { Text = "No tools are installed. Add one from a DLL to get started.", Style = StyleOf("Caption"), Margin = new Thickness(0, 0, 0, 14) });
    }

    Border CreateCard(ToolEntry<IToolPlugin> tool)
    {
        bool active = host.IsActive(tool);
        var (state, stateBrush) = tool.Error is not null ? ("Failed", "DangerText") : active ? ("Open", "Accent") : tool.IsLoaded ? ("Installed", "Accent") : ("Removed", "MutedText");
        var status = Colored(new TextBlock { Text = state, FontSize = 11, VerticalAlignment = VerticalAlignment.Center }, stateBrush);
        DockPanel.SetDock(status, Dock.Right);
        var heading = new DockPanel();
        heading.Children.Add(status);
        var icon = ToolIcon.Of(tool.Instance, 16);
        icon.Margin = new Thickness(0, 0, 8, 0);
        heading.Children.Add(icon);
        heading.Children.Add(new TextBlock { Text = tool.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        Button AddButton(string label, string? style, Action action)
        {
            var button = new Button { Content = label, Margin = new Thickness(0, 0, 8, 0) };
            AutomationProperties.SetName(button, $"{label} {tool.Name}");
            if (style is not null) button.Style = StyleOf(style);
            button.Click += (_, _) => action();
            buttons.Children.Add(button);
            return button;
        }
        if (tool.IsLoaded)
        {
            if (!active) AddButton("Open", "PrimaryButton", () => { if (host.Open(tool)) Close(); });
            AddButton("Remove", null, () => Remove(tool));
        }
        else
        {
            AddButton(tool.Error is null ? "Add" : "Try again", "PrimaryButton", () => Add(tool));
            Colored(AddButton("Delete file", "GhostButton", () => Delete(tool)), "DangerText");
        }

        var stack = new StackPanel();
        stack.Children.Add(heading);
        void Line(string text, string brush) => stack.Children.Add(Colored(new TextBlock { Text = text, Style = StyleOf("Caption"), Margin = new Thickness(0, 4, 0, 0) }, brush));
        if (tool.Description.Length > 0) Line(tool.Description, "MutedText");
        if (tool.Error is not null) Line(tool.Error, "DangerText");
        var file = Path.GetFileName(tool.AssemblyPath);
        Line(tool.Version.Length > 0 ? $"Version {tool.Version} · {file}" : file, "MutedText");
        stack.Children.Add(buttons);
        return new Border { Style = StyleOf("Card"), Child = stack };
    }
}
