using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Export;
using PrintCraft3D.DrawerOrganizer.Features.ResizeBins;

namespace PrintCraft3D.DrawerOrganizer.Views.Preview;

/// <summary>The preview with its header, switching between views, and zoom buttons.</summary>
sealed class PreviewArea
{
    const double ButtonZoom = 1.18;

    [Part] TextBlock PreviewSelectionText = null!, PreviewLipText = null!, DrawerSizeText = null!;
    [Part] ComboBox PreviewResizeModeBox = null!;
    [Part] CheckBox ShowLidsCheck = null!, OnlySelectedCheck = null!;
    [Part] Button View3DButton = null!, ExplodedButton = null!, TopViewButton = null!, FitViewButton = null!, ZoomInButton = null!, ZoomOutButton = null!;

    readonly DrawerSession session;
    readonly IUnitPreferences units;
    readonly PerspectiveView perspective;
    readonly TopView top;
    PreviewView current;
    int hovered = -1;
    bool refreshing;

    public PreviewArea(FrameworkElement root, DrawerSession session, IUnitPreferences units, DrawerOrganizerModule module)
    {
        ViewParts.Bind(this, root);
        (this.session, this.units) = (session, units);
        top = new TopView(root, session, units, module.Fillets);
        perspective = new PerspectiveView(root, session, units, module.Meshes);
        perspective.Hovered += bin =>
        {
            hovered = bin;
            ShowBin();
        };
        void ShowLids(object sender, RoutedEventArgs e)
        {
            perspective.HasLids = ShowLidsCheck.IsChecked == true;
            perspective.Draw();
        }
        ShowLidsCheck.Checked += ShowLids;
        ShowLidsCheck.Unchecked += ShowLids;
        void ShowOnlySelected(object sender, RoutedEventArgs e)
        {
            perspective.IsOnlySelected = OnlySelectedCheck.IsChecked == true;
            perspective.Fit();
            perspective.Draw();
        }
        OnlySelectedCheck.Checked += ShowOnlySelected;
        OnlySelectedCheck.Unchecked += ShowOnlySelected;
        var toolbar = (Panel)OnlySelectedCheck.Parent;
        perspective.SizeSwitch.Margin = OnlySelectedCheck.Margin;
        toolbar.Children.Insert(toolbar.Children.IndexOf(OnlySelectedCheck) + 1, perspective.SizeSwitch);
        current = perspective;
        ImageExporters = new IProjectExporter[] { ViewImageExporter.Png(() => current.ImageLayers), ViewImageExporter.Bmp(() => current.ImageLayers) };

        View3DButton.Click += (_, _) => Show(perspective);
        ExplodedButton.Click += (_, _) => Show(perspective, isExploded: true);
        TopViewButton.Click += (_, _) => Show(top);
        FitViewButton.Click += (_, _) => current.Fit();
        ZoomInButton.Click += (_, _) => current.Zoom(ButtonZoom);
        ZoomOutButton.Click += (_, _) => current.Zoom(1 / ButtonZoom);
        PreviewResizeModeBox.SelectionChanged += (_, _) => { if (!refreshing) session.Execute(new SetSharedDivider(PreviewResizeModeBox.SelectedIndex == 1)); };
        session.GestureMoved += () =>
        {
            ShowBin();
            current.Draw();
        };
        session.ActiveDocumentChanged += () =>
        {
            perspective.Fit();
            top.Fit();
        };
        Show(perspective);
    }

    public IReadOnlyList<IProjectExporter> ImageExporters { get; }

    /// <summary>What the preview adds to the View menu.</summary>
    public IReadOnlyList<Control> MenuEntries => new[]
    {
        MenuEntry.Create("_3D view", () => Show(perspective)), MenuEntry.Create("_Exploded", () => Show(perspective, isExploded: true)), MenuEntry.Create("_Top view", () => Show(top)), MenuEntry.Create("_Fit view", () => current.Fit())
    };

    public void Focus() => current.Focus();

    void Show(PreviewView view, bool isExploded = false)
    {
        current = view;
        bool changes = perspective.IsExploded != isExploded && view == perspective;
        if (view == perspective) perspective.IsExploded = isExploded;
        (View3DButton.Tag, ExplodedButton.Tag, TopViewButton.Tag) = (view == perspective && !isExploded ? "Active" : null, view == perspective && isExploded ? "Active" : null, view == top ? "Active" : null);
        // The top view is for editing the layout, so it always has all bins.
        OnlySelectedCheck.IsEnabled = perspective.SizeSwitch.IsEnabled = view == perspective;
        (view == perspective ? (PreviewView)top : perspective).SetShown(false);
        if (changes) perspective.Fit();
        view.SetShown(true);
    }

    public void Refresh()
    {
        var project = session.Active.Project;
        refreshing = true;
        PreviewResizeModeBox.SelectedIndex = project.SharedDivider ? 1 : 0;
        refreshing = false;
        ShowLidsCheck.Visibility = project.Bins.Any(b => b.Lid is not null) ? Visibility.Visible : Visibility.Collapsed;
        DrawerSizeText.Text = $"{(string.IsNullOrEmpty(project.Template) ? "" : $"Ready-made: {project.Template}  ·  ")}Plate inside: {units.Format(project.DrawerWidth)} × {units.Format(project.DrawerDepth)} {units.Label()}{(project.HasShapedDrawer ? $" · {project.DrawerShape!.Name}" : "")}";
        var large = project.Bins.Where(b => !project.Printer.Fits(b)).Select(b => b.Name).ToList();
        if (large.Count > 0) DrawerSizeText.Text += $"  ·  Too large for the printer: {string.Join(", ", large)}";
        hovered = -1;
        ShowBin();
        current.Draw();
    }

    /// <summary>Describes the bin under the pointer, or else the selected one.</summary>
    void ShowBin()
    {
        var project = session.Active.Project;
        bool isHovering = hovered >= 0 && hovered < project.Bins.Count;
        int index = isHovering ? hovered : project.SelectedBin;
        if (index < 0 || index >= project.Bins.Count)
        {
            (PreviewSelectionText.Text, PreviewLipText.Text) = ("No bin selected", "Lip: none");
            return;
        }
        var bin = project.Bins[index];
        PreviewSelectionText.Text = $"{bin.Name}{(index != project.SelectedBin ? " · hover" : " · selected")}  ·  {units.Format(bin.Width)} × {units.Format(bin.Depth)} × {units.Format(bin.Height)} {units.Label()}{(bin.IsShaped ? $"  ·  {bin.Shape!.Name}" : "")}";
        var walls = new[] { LipWalls.Front, LipWalls.Back, LipWalls.Left, LipWalls.Right }.Where(w => bin.LipWalls.HasFlag(w)).Select(w => w.ToString().ToLowerInvariant());
        PreviewLipText.Text = !bin.HasLip ? "Lip: off"
            : $"Lip: {(bin.Lip == LipContour.Inside ? "inside" : "outside")} · {string.Join(", ", walls)} · {units.Format(bin.LipWidth)} × {units.Format(bin.LipHeight)} {units.Label()}";
    }
}
