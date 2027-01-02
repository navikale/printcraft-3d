using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace PrintCraft3D.ToolViews;

/// <summary>A mesh of a scene in its color.</summary>
/// <param name="Mesh">Frozen, so it can come from another thread.</param>
/// <param name="Owner">Index of the bin or box it belongs to.</param>
sealed record PaintedMesh(MeshGeometry3D Mesh, Color Color, Vector3D Offset, int Owner);

/// <summary>The lights of previews, and pictures of scenes.</summary>
static class Scenery
{
    public static IEnumerable<Light> Lights() => new Light[]
    {
        new AmbientLight(Color.FromRgb(62, 68, 76)), new DirectionalLight(Color.FromRgb(150, 156, 164), new(-.6, 1, -1.1)), new DirectionalLight(Color.FromRgb(70, 80, 92), new(1, .4, -.4)), new DirectionalLight(Color.FromRgb(46, 50, 56), new(-.3, -1, .5))
    };

    public static GeometryModel3D Model(PaintedMesh part)
    {
        var material = new DiffuseMaterial(new SolidColorBrush(part.Color));
        return new(part.Mesh, material) { BackMaterial = material, Transform = new TranslateTransform3D(part.Offset) };
    }

    /// <summary>Draws a scene once, on a clear background.</summary>
    public static BitmapSource Picture(IReadOnlyList<PaintedMesh> parts, double width, double height)
    {
        // Drawn larger than shown, which smooths its edges.
        const double sharp = 4;
        var viewport = new Viewport3D { Width = width, Height = height };
        viewport.Measure(new(width, height));
        viewport.Arrange(new(0, 0, width, height));
        var group = new Model3DGroup();
        foreach (var light in Lights()) group.Children.Add(light);
        var box = Rect3D.Empty;
        foreach (var part in parts)
        {
            group.Children.Add(Model(part));
            box.Union(Rect3D.Offset(part.Mesh.Bounds, part.Offset));
        }
        viewport.Children.Add(new ModelVisual3D { Content = group });
        var camera = new OrbitCamera(viewport);
        if (!box.IsEmpty) camera.Fit(box);
        camera.Zoom(1.1);
        var picture = new RenderTargetBitmap((int)(width * sharp), (int)(height * sharp), 96 * sharp, 96 * sharp, PixelFormats.Pbgra32);
        picture.Render(viewport);
        picture.Freeze();
        return picture;
    }
}

/// <summary>A choice of ready-made designs. Each shows a picture of itself before it is picked.</summary>
/// <param name="Group">The submenu it is in, or null.</param>
/// <param name="Scene">Builds what the picture shows. Called on another thread.</param>
sealed record PresetChoice(string Name, string Description, Func<IReadOnlyList<PaintedMesh>> Scene, Action Pick, string? Group = null);

static class PresetMenu
{
    const double Width = 250, Height = 180;

    /// <summary>Pictures by group, name and description. They are kept as long as the app runs.</summary>
    static readonly Dictionary<string, Task<BitmapSource?>> pictures = new();
    /// <summary>One picture is built at a time, so moving across a menu does not take all of the processor.</summary>
    static readonly SemaphoreSlim turn = new(1);

    /// <summary>A line above a preview for the name of the ready-made design that is used.</summary>
    public static TextBlock Mark()
    {
        var mark = Ui.Text("", "Caption").Spaced(0, 0, 0, 3);
        (mark.TextTrimming, mark.Visibility, mark.ToolTip) = (TextTrimming.CharacterEllipsis, Visibility.Collapsed, "The ready-made design that this began with. Your changes are kept.");
        return mark;
    }

    public static void Show(TextBlock mark, string? name)
    {
        mark.Text = $"Ready-made: {name}";
        mark.Visibility = Ui.VisibleIf(!string.IsNullOrEmpty(name));
    }

    /// <summary>A button that opens the menu.</summary>
    public static Button Button(object content, string tip, IEnumerable<PresetChoice> choices)
    {
        var menu = new ContextMenu();
        foreach (var group in choices.GroupBy(c => c.Group))
        {
            var items = menu.Items;
            if (group.Key is not null)
            {
                var parent = new MenuItem { Header = group.Key };
                menu.Items.Add(parent);
                items = parent.Items;
            }
            foreach (var choice in group) items.Add(Entry(choice));
        }
        Button button = null!;
        button = Ui.Button(content, () => (menu.PlacementTarget, menu.Placement, menu.IsOpen) = (button, PlacementMode.Bottom, true), tip: tip);
        return button;
    }

    static MenuItem Entry(PresetChoice choice)
    {
        var image = new Image { Width = Width, Height = Height };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var wait = Ui.Text("Drawing a preview…", "Caption");
        (wait.HorizontalAlignment, wait.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        var frame = Ui.Fill(new Grid { Width = Width, Height = Height, ClipToBounds = true }, new UIElement[] { wait, image });
        var tip = new ToolTip { Content = Ui.Stack(frame, new TextBlock { Text = choice.Description, MaxWidth = Width, TextWrapping = TextWrapping.Wrap }.Spaced(0, 6, 0, 2)) };
        var item = new MenuItem { Header = choice.Name, ToolTip = tip };
        ToolTipService.SetInitialShowDelay(item, 150);
        ToolTipService.SetBetweenShowDelay(item, 0);
        ToolTipService.SetShowDuration(item, 60000);
        ToolTipService.SetPlacement(item, PlacementMode.Right);
        tip.Opened += async (_, _) =>
        {
            if (image.Source is not null) return;
            string key = $"{choice.Group}\n{choice.Name}\n{choice.Description}";
            if (!pictures.TryGetValue(key, out var picture)) pictures[key] = picture = Draw(choice);
            image.Source = await picture;
            wait.Text = image.Source is null ? "No preview" : "";
        };
        item.Click += (_, _) => choice.Pick();
        return item;
    }

    static async Task<BitmapSource?> Draw(PresetChoice choice)
    {
        await turn.WaitAsync();
        // A picture that fails must not keep anyone from using the design.
        try { return Scenery.Picture(await Task.Run(choice.Scene), Width, Height); }
        catch (Exception) { return null; }
        finally { turn.Release(); }
    }
}
