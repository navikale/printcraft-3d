using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using PrintCraft3D.Plugins;
using PrintCraft3D.Shell;

namespace PrintCraft3D;

/// <summary>The shell: title bar with menus and tabs, toolbar, tool icons, docked panels and status bar. What is in them comes from the open tool.</summary>
public partial class MainWindow : Window
{
    readonly IUnitPreferences units = CraftPreferences.Shared;
    readonly ToolHost tools;
    readonly MainMenu menu;
    IDockedWorkspace? shown;

    /// <param name="files">Files to open at the start.</param>
    public MainWindow(AppThemes themes, IReadOnlyList<string>? files = null)
    {
        InitializeComponent();
        var removed = new JsonRemovedToolStore(Path.Combine(CraftPreferences.DataFolder, "removed-tools.json"));
        tools = new(new PluginCatalog<IToolPlugin>(Path.Combine(AppContext.BaseDirectory, "Plugins"), removed), units, new(Path.Combine(CraftPreferences.DataFolder, "open-tools.json")));
        menu = new(MenuBar, tools, Docks, units, themes, ChooseFiles, () => ToolsPanel.Open(), Close, ShowAbout);
        Docks.Load(Path.Combine(CraftPreferences.DataFolder, "panel-layout.json"));
        LeftStripHost.Content = Docks.LeftStrip;
        tools.ActiveChanged += ShowActiveTool;
        tools.TabsChanged += ShowDocumentPath;
        tools.TitleChanged += ShowTitle;
        tools.ToolsChanged += ShowToolButtons;
        units.UnitSystemChanged += ShowUnit;
        TitleBarTheme.Follow(this, themes);
        Buttons.Attach(this, Root);
        themes.Changed += () =>
        {
            menu.Refresh();
            tools.ThemeChanged();
        };
        Closing += (_, _) =>
        {
            tools.CloseAll();
            units.UnitSystemChanged -= ShowUnit;
        };

        UnitInchesButton.Click += (_, _) => units.SetUnitSystem(UnitSystem.Inches);
        UnitMillimetersButton.Click += (_, _) => units.SetUnitSystem(UnitSystem.Millimeters);
        NewButton.Click += (_, _) => { if (tools.Active is { } active) tools.New(active); };
        OpenButton.Click += (_, _) => ChooseFiles();
        ToolsButton.Click += (_, _) => { if (ToolsPanel.IsVisible) ToolsPanel.Close(); else ToolsPanel.Open(); };
        EmptyToolsButton.Click += (_, _) => ToolsPanel.Open();
        EmptyOpenButton.Click += (_, _) => ChooseFiles();
        ToolsPanel.Attach(tools, () => ShowAbout(true));
        Tabs.Attach(tools, ChooseFiles);
        ToolsPanel.Toggled += () =>
        {
            ToolsButton.Tag = ToolsPanel.Visibility == Visibility.Visible ? "Active" : null;
            if (ToolsPanel.Visibility != Visibility.Visible) (WorkspaceHost.Content as UIElement)?.Focus();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && ToolsPanel.IsVisible) ToolsPanel.Close();
            else if (e.Key == Key.Tab && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) tools.Step(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.O) ChooseFiles();
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.N && tools.Active is { } active) tools.New(active);
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.W && tools.ActiveTab is { } tab) tools.Close(tab);
            else
            {
                if (!ToolsPanel.IsVisible) shown?.HandleKey(e);
                return;
            }
            e.Handled = true;
        };
        DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] dropped) OpenFiles(dropped); };

        ShowUnit(units.CurrentUnit);
        ShowActiveTool();
        ToolsPanel.Try(tools.Discover);
        tools.Restore();
        // Messages about files need a window that is on the screen.
        if (files is { Count: > 0 }) Loaded += (_, _) => OpenFiles(files);
    }

    void ShowAbout(bool checksForUpdates)
    {
        if (!AboutDialog.Show(this, tools, checksForUpdates)) return;
        // The open designs are kept as they are when the app closes.
        string app = Environment.ProcessPath!;
        Application.Current.Exit += (_, _) => Process.Start(new ProcessStartInfo(app) { UseShellExecute = false });
        Close();
    }

    /// <summary>One icon per installed tool.</summary>
    void ShowToolButtons()
    {
        ToolButtons.Children.Clear();
        foreach (var tool in tools.Tools.Where(t => t.IsLoaded))
        {
            var button = new Button { Content = ToolIcon.Of(tool.Instance, 18), ToolTip = tool.Name, Tag = tools.IsActive(tool) ? "Active" : null, Style = (Style)FindResource("RailIconButton") };
            AutomationProperties.SetName(button, tool.Name);
            button.Click += (_, _) => { if (tools.Open(tool) && ToolsPanel.IsVisible) ToolsPanel.Close(); };
            ToolButtons.Children.Add(button);
        }
        menu.Refresh();
    }

    // ---- Files

    void ChooseFiles()
    {
        var able = tools.FileTools;
        if (able.Count == 0)
        {
            ToolsPanel.Open();
            return;
        }
        string Patterns(IEnumerable<ToolEntry<IToolPlugin>> of) => string.Join(";", of.SelectMany(t => t.Instance!.FileExtensions).Distinct().Select(e => $"*.{e}"));
        var filters = able.Select(t => $"{t.Name} ({Patterns(new[] { t })})|{Patterns(new[] { t })}").Prepend($"All PrintCraft-3D files|{Patterns(able)}");
        var dialog = new OpenFileDialog { Title = "Open files", Filter = string.Join("|", filters), CheckFileExists = true, Multiselect = true };
        if (dialog.ShowDialog(this) == true) OpenFiles(dialog.FileNames, dialog.FilterIndex >= 2 ? able[dialog.FilterIndex - 2] : null);
    }

    /// <param name="tool">The tool to use, or null to go by the extension of each file.</param>
    void OpenFiles(IEnumerable<string> files, ToolEntry<IToolPlugin>? tool = null)
    {
        var unknown = files.Where(file => !tools.OpenFile(file, tool)).Select(Path.GetFileName).ToList();
        if (unknown.Count > 0) ThemedDialog.Show(this, $"No installed tool opens {string.Join(", ", unknown)}.", "Could not open the file", image: MessageBoxImage.Error);
    }

    void ShowActiveTool()
    {
        var workspace = tools.ActiveWorkspace;
        if (workspace is null) Keyboard.ClearFocus();
        HeaderHost.Content = workspace?.HeaderContent;
        RailHost.Content = workspace?.RailContent;
        WorkspaceHost.Content = workspace?.View;
        if (shown is not null) shown.StatusChanged -= ShowStatus;
        shown = workspace as IDockedWorkspace;
        if (shown is not null) shown.StatusChanged += ShowStatus;
        Docks.Show(tools.Active?.Id ?? "", shown?.Panes ?? Array.Empty<ToolPane>());
        NewButton.IsEnabled = workspace is IDocumentWorkspace;
        ShowStatus();
        ShowDocumentPath();
        ShowToolButtons();
        EmptyState.Visibility = workspace is null ? Visibility.Visible : Visibility.Collapsed;
        ShowTitle(workspace?.Title ?? "");
    }

    void ShowTitle(string title) => Title = string.IsNullOrWhiteSpace(title) ? "PrintCraft-3D" : $"PrintCraft-3D - {title}";

    void ShowStatus() => StatusText.Text = shown?.Status is { Length: > 0 } status ? status : "Ready";

    void ShowDocumentPath() => DocumentPathText.Text = tools.ActiveTab?.Document is { } document ? document.Path.Length > 0 ? document.Path : "Not saved to a file yet" : "";

    void ShowUnit(UnitSystem unit)
    {
        menu.Refresh();
        UnitInchesButton.Tag = unit == UnitSystem.Inches ? "Active" : null;
        UnitMillimetersButton.Tag = unit == UnitSystem.Millimeters ? "Active" : null;
    }
}
