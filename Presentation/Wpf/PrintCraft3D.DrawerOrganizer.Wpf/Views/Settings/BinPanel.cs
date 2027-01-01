using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Bins;
using PrintCraft3D.DrawerOrganizer.Features.Drawer;
using PrintCraft3D.DrawerOrganizer.Features.MergeBins;
using PrintCraft3D.DrawerOrganizer.Features.ResizeBins;
using PrintCraft3D.DrawerOrganizer.Features.SplitBins;

namespace PrintCraft3D.DrawerOrganizer.Views.Settings;

/// <summary>Selecting, sizing, adding and removing bins, and the print geometry they share.</summary>
sealed class BinPanel : SettingsPanel
{
    [Part] ComboBox BinPicker = null!, BinSizeModePicker = null!;
    [Part] TextBlock SelectionSummaryText = null!, BinWidthLabel = null!, BinDepthLabel = null!, BinXLabel = null!, BinYLabel = null!, HeightLabel = null!, WallLabel = null!, FloorLabel = null!, RadiusLabel = null!;
    [Part] TextBox BinWidthBox = null!, BinDepthBox = null!, BinXBox = null!, BinYBox = null!, HeightBox = null!, DefaultHeightBox = null!, WallBox = null!, FloorBox = null!, RadiusBox = null!;
    [Part] Button AddBinButton = null!, ApplySizeButton = null!, DeleteBinButton = null!, MergeBinButton = null!, SplitVerticalButton = null!, SplitHorizontalButton = null!, ExportStlButton = null!, SetAllHeightButton = null!;

    readonly NumberField width, depth, x, y, height, defaultHeight, wall, floor, radius;
    readonly NumberField[] size;
    /// <summary>Applies typed sizes after a short pause, so the preview follows the input.</summary>
    readonly DispatcherTimer typingPause = new() { Interval = TimeSpan.FromMilliseconds(160) };
    (OrganizerDocument Document, int Bin) shown;

    public BinPanel(FrameworkElement root, DrawerSession session, IUnitPreferences units, Action focusPreview, Action exportSelected) : base(root, session, units)
    {
        width = Number(BinWidthBox, ApplySize);
        depth = Number(BinDepthBox, ApplySize);
        x = Number(BinXBox, ApplySize);
        y = Number(BinYBox, ApplySize);
        height = Number(HeightBox, ApplySize);
        size = new[] { width, depth, x, y, height };
        foreach (var field in size) field.Edited += RestartPause;
        typingPause.Tick += (_, _) => CommitPendingSize();

        wall = Number(WallBox, ApplyPrintGeometry);
        floor = Number(FloorBox, ApplyPrintGeometry);
        radius = Number(RadiusBox, ApplyPrintGeometry);
        defaultHeight = Number(DefaultHeightBox, ApplyDefaultHeight, commitOnLeave: false);

        OnSelected(BinPicker, index =>
        {
            session.SelectPartition(-1);
            session.SelectBin(index);
            focusPreview();
        });
        OnSelected(BinSizeModePicker, mode => Run(TakeSize().Append(new SetBinSizeMode(Inside: mode == 0)).ToArray()));
        ApplySizeButton.Click += (_, _) => Run(TakeSize().DefaultIfEmpty(new SetBinBounds()).ToArray());
        AddBinButton.Click += (_, _) => Run(new AddBin());
        DeleteBinButton.Click += (_, _) => Run(new DeleteBin());
        MergeBinButton.Click += (_, _) => Run(new MergeSelectedBins());
        SplitVerticalButton.Click += (_, _) => Run(new SplitBin(PartitionOrientation.Vertical));
        SplitHorizontalButton.Click += (_, _) => Run(new SplitBin(PartitionOrientation.Horizontal));
        ExportStlButton.Click += (_, _) => exportSelected();
        SetAllHeightButton.Click += (_, _) => ApplyDefaultHeight();
        session.GestureMoved += () => { if (session.Gesture is BinResizeGesture) Refresh(); };
    }

    public void Focus() => BinPicker.Focus();

    void RestartPause()
    {
        typingPause.Stop();
        if (size.All(f => f.IsValid)) typingPause.Start();
    }

    /// <summary>Applies a typed size without waiting for the pause.</summary>
    public void CommitPendingSize()
    {
        typingPause.Stop();
        if (size.Any(f => f.IsEdited) && size.All(f => f.IsValid)) ApplySize();
    }

    void ApplySize() => Run(TakeSize().ToArray());

    /// <summary>The command for the edited boxes, if any.</summary>
    IEnumerable<ICommand> TakeSize()
    {
        typingPause.Stop();
        if (!size.Any(f => f.IsEdited)) return Enumerable.Empty<ICommand>();
        bool onlyHeight = size.All(f => f == height || !f.IsEdited);
        return new ICommand[] { onlyHeight ? new SetBinHeight(height.TakeEdit()) : new SetBinBounds(width.TakeEdit(), depth.TakeEdit(), x.TakeEdit(), y.TakeEdit(), height.TakeEdit()) };
    }

    void ApplyPrintGeometry() => Run(new SetPrintGeometry(wall.TakeEdit(), floor.TakeEdit(), radius.TakeEdit()));
    void ApplyDefaultHeight() => Run(new SetAllBinHeights(defaultHeight.Value));

    protected override void Show(OrganizerDocument document, bool force)
    {
        var project = document.Project;
        // Input meant for one bin must not stay behind and end up in another.
        var now = (document, project.SelectedBin);
        if (shown != now)
        {
            (shown, force) = (now, true);
            typingPause.Stop();
        }

        var sizeMode = project.BinDimensionsAreInside ? "inside" : "overall";
        BinWidthLabel.Text = $"Width {sizeMode}";
        BinDepthLabel.Text = $"Depth {sizeMode}";
        BinXLabel.Text = "Position X";
        BinYLabel.Text = "Position Y";
        HeightLabel.Text = "Bin height";
        WallLabel.Text = "Wall";
        FloorLabel.Text = "Floor";
        RadiusLabel.Text = "Corner radius";

        BinPicker.ItemsSource = project.Bins.Select(b => $"{b.Name}  ·  {Units.Format(b.Width)} × {Units.Format(b.Depth)} {Units.Label()}").ToList();
        BinPicker.SelectedIndex = project.SelectedBin;
        BinSizeModePicker.SelectedIndex = project.BinDimensionsAreInside ? 0 : 1;
        if (document.SelectedBin is { } bin)
        {
            width.Show(BinSize.ToEntered(project, bin.Width), force);
            depth.Show(BinSize.ToEntered(project, bin.Depth), force);
            x.Show(bin.X, force);
            y.Show(bin.Y, force);
        }
        height.Show(document.SelectedBin?.Height ?? project.Height, force);
        defaultHeight.Show(project.Height, force);
        wall.Show(project.Wall, force);
        floor.Show(project.Floor, force);
        radius.Show(project.Radius, force);

        int count = document.SelectedBins.Count;
        SelectionSummaryText.Text = count == 1
            ? $"{document.SelectedBin?.Name ?? "No bin"} selected · arrow keys move 0.01 (double-tap 0.1); Ctrl+arrow resizes"
            : $"{count} bins selected · merge joins bins that stand next to each other";
        MergeBinButton.IsEnabled = count >= 2;
    }
}
