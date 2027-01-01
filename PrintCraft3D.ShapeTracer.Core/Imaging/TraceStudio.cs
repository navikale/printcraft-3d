using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Imaging;

/// <summary>What a photo and the place of the sheet in it tell.</summary>
/// <param name="Camera">Null if the height of the camera is not known.</param>
/// <param name="LikelyPaper">Another common size that suits the proportions of the sheet better. Null if the chosen one does.</param>
public sealed record SheetView(PhotoPixels Photo, Perspective? View, CameraPose? Camera, PaperSize? LikelyPaper);

/// <summary>Looks at photos, and remembers the last results because most changes of a project do not touch them.</summary>
public sealed class TraceStudio
{
    const int Kept = 4;

    readonly IPhotoCodec codec;
    readonly object turn = new();
    readonly List<(object Key, object Value)> known = new();

    public TraceStudio(IPhotoCodec codec) => this.codec = codec;

    T Known<T>(object key, Func<T> create) where T : class
    {
        lock (turn)
        {
            int index = known.FindIndex(k => k.Key.Equals(key));
            var entry = index >= 0 ? known[index] : (key, create());
            if (index >= 0) known.RemoveAt(index);
            known.Add(entry);
            // Every kind of result has its own places.
            foreach (var old in known.Where(k => k.Value is T).SkipLast(Kept).ToList()) known.Remove(old);
            return (T)entry.Value;
        }
    }

    public TracePhoto Import(byte[] file) => codec.Import(file);
    /// <exception cref="InvalidDataException">The photo is damaged.</exception>
    public PhotoPixels Pixels(TracePhoto photo) => Known(("pixels", photo.Id), () => photo.Turn == 0 ? codec.Decode(photo) : Pixels(photo.Turned(-1)).Turned());

    static string Text(IEnumerable<double> values) => string.Join(' ', values);

    public SheetView View(TracePhoto photo, TraceSettings settings) => Known(("view", photo.Id, settings.Paper, Text(settings.Corners), settings.CameraHeight), () =>
    {
        var (pixels, paper) = (Pixels(photo), settings.Paper);
        var corners = TracedInset.ToOutline(settings.Corners).ConvertAll(c => (c.X * pixels.Width, c.Y * pixels.Height));
        if (Perspective.Of(corners, paper.Width, paper.Height) is not { } view) return new SheetView(pixels, null, null, null);
        CameraPose? camera = null;
        PaperSize? likely = null;
        if (photo.Focal > 0) camera = view.Pose(pixels.Width, pixels.Height, photo.Focal);
        // Messengers take the focal length away. Those of phones differ little, so the size of the paper is told if it is the same for all of them.
        var sizes = (photo.Focal > 0 ? new[] { photo.Focal } : new[] { 22.0, 27, 36 }).Select(Other).Distinct().ToList();
        if (sizes.Count == 1) likely = sizes[0];
        PaperSize? Other(double focal)
        {
            double ratio = paper.Width / paper.Height * view.Stretch(pixels.Width, pixels.Height, focal);
            if (ratio < 1) ratio = 1 / ratio;
            return paper.Size != PaperSize.Custom && Math.Abs(ratio - paper.Long / paper.Short) > .05 && Paper.Like(ratio) is { } other && other != paper.Size ? other : null;
        }
        // Without a focal length, the camera was likely held above the middle of the photo.
        if (settings.CameraHeight > 0) camera = new(camera?.Foot ?? view.ToSheet((pixels.Width / 2.0, pixels.Height / 2.0)), settings.CameraHeight);
        return new(pixels, view, camera is { Height: > 60 } ? camera : null, likely);
    });

    /// <summary>The sheet from straight above. Null if its corners are not in a sensible place.</summary>
    public SheetImage? Sheet(TracePhoto photo, TraceSettings settings)
    {
        var view = View(photo, settings);
        return view.View is null ? null : Known(("sheet", photo.Id, settings.Paper, Text(settings.Corners)), () => SheetImage.From(view.Photo, view.View, settings.Paper.Width, settings.Paper.Height));
    }

    public IReadOnlyList<FoundThing> Things(TracePhoto photo, TraceSettings settings) =>
        Sheet(photo, settings) is { } sheet ? Known(("things", photo.Id, settings with { CameraHeight = 0 }), () => (IReadOnlyList<FoundThing>)ThingFinder.Find(sheet, settings)) : Array.Empty<FoundThing>();

    /// <summary>Looks for the sheet, and tells from its sides how it lies.</summary>
    /// <returns>Settings with new corners, or null if there is no sheet to be seen.</returns>
    public TraceSettings? FindPaper(TracePhoto photo, TraceSettings settings)
    {
        var pixels = Pixels(photo);
        return PaperFinder.Find(pixels) is { } corners ? Upright(settings with { Corners = corners }, pixels) : null;
    }

    /// <summary>The settings after corners were moved by hand. If they now go around a sheet that clearly lies the other way than before, the paper follows. A way that was chosen by hand stays as long as the corners tell nothing new.</summary>
    public TraceSettings Followed(TracePhoto photo, TraceSettings before, TraceSettings after)
    {
        var pixels = Pixels(photo);
        return Lies(after.Corners, pixels) is { } isUpright && Lies(before.Corners, pixels) != isUpright ? after with { Paper = after.Paper with { IsUpright = isUpright } } : after;
    }

    /// <summary>For corners that are not those of a sheet yet: it likely lies as the photo does.</summary>
    public TraceSettings Unplaced(TracePhoto photo, TraceSettings settings) => Upright(settings with { Corners = new TraceSettings().Corners }, Pixels(photo));

    static double Slimness(IReadOnlyList<double> corners, PhotoPixels photo)
    {
        var c = TracedInset.ToOutline(corners).ConvertAll(q => (q.X * photo.Width, q.Y * photo.Height));
        return (Outlines.Length(c[1], c[2]) + Outlines.Length(c[3], c[0])) / Math.Max(1e-6, Outlines.Length(c[0], c[1]) + Outlines.Length(c[2], c[3]));
    }

    /// <summary>True for upright, false for on its side, and null if the corners are too much like a square to tell.</summary>
    static bool? Lies(IReadOnlyList<double> corners, PhotoPixels photo) => Slimness(corners, photo) switch { > 1.1 => true, < 1 / 1.1 => false, _ => null };

    static TraceSettings Upright(TraceSettings settings, PhotoPixels photo) => settings with { Paper = settings.Paper with { IsUpright = Slimness(settings.Corners, photo) > 1 } };
}
