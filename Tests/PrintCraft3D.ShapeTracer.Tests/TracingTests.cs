namespace PrintCraft3D.ShapeTracer.Tests;

/// <summary>Photos with known measures must give those measures back.</summary>
public class TracingTests
{
    static readonly (int, int, int) Red = (200, 40, 30), Black = (40, 42, 46), Steel = (118, 124, 134);

    /// <summary>The largest distance between two edges.</summary>
    static double Off(Outline a, Outline b)
    {
        double One(Outline from, Outline to)
        {
            var field = DistanceField.Of(new[] { to }, 12);
            return Fits.Resampled(from, .7).Max(q => Math.Abs(field.Distance(q)));
        }
        return Math.Max(One(a, b), One(b, a));
    }

    static readonly TraceSettings OnA4 = new() { Paper = new() { Size = PaperSize.A4 } };
    static (SheetView View, IReadOnlyList<FoundThing> Things, TraceSettings Settings) Trace(PhotoMaker maker, TraceSettings settings, params Thing[] things)
    {
        var studio = new TraceStudio(maker);
        var photo = maker.Take(things);
        var found = studio.FindPaper(photo, settings);
        Assert.NotNull(found);
        return (studio.View(photo, found), studio.Things(photo, found), found);
    }

    static FoundThing Near(IReadOnlyList<FoundThing> things, Thing thing) => things.MinBy(t => Outlines.Length(FingerGrabs.Axis(t.Edge).Middle, FingerGrabs.Axis(thing.Outline).Middle))!;
    static FittedShape Fitted(FoundThing found, Thing thing, CameraPose? camera, out TracedItem item)
    {
        item = ShapeFitter.Suited(new() { Edge = TracedInset.ToPoints(found.Edge), Holes = found.Holes.Select(TracedInset.ToPoints).ToArray(), Thickness = 2 * thing.WidestAt });
        return ShapeFitter.Fit(item, camera);
    }

    public static IEnumerable<object[]> Cameras => new[]
    {
        new object[] { 150.0, 105.0, 500.0, 0.0 }, new object[] { 190.0, 30.0, 430.0, 7.0 }, new object[] { 60.0, 190.0, 460.0, -14.0 }, new object[] { 150.0, -60.0, 480.0, 3.0 }
    };

    [Theory, MemberData(nameof(Cameras))]
    public void Things_have_their_true_size_from_any_side(double x, double y, double height, double roll)
    {
        var things = new[] { new Thing(Things.Screwdriver(150, 165, 4), 12, Red), new Thing(Things.Bar(70, 60, 80, 45, 12, 8), 10, Black), new Thing(Things.Disc(170, 70, 60), 5, Steel) };
        var (view, found, settings) = Trace(new() { Camera = (x, y, height), Roll = roll }, OnA4, things);
        Assert.False(settings.Paper.IsUpright);
        Assert.Null(view.LikelyPaper);
        Assert.InRange(view.Camera!.Height, height - 4, height + 4);
        Assert.True(Outlines.Length(view.Camera.Foot, (x, y)) < 6);
        Assert.Equal(3, found.Count);
        foreach (var (thing, style) in things.Zip(new[] { ShapeStyle.Clean, ShapeStyle.Rectangle, ShapeStyle.Circle }))
        {
            var shape = Fitted(Near(found, thing), thing, view.Camera, out var item);
            Assert.Equal(style, item.Style);
            Assert.InRange(Off(shape.Outline, thing.Outline), 0, style == ShapeStyle.Clean ? 1.3 : .7);
            Assert.InRange(Polygons.Area(shape.Outline) / Polygons.Area(thing.Outline), .975, 1.025);
        }
        // The screwdriver is the same on both sides.
        Assert.True(Fitted(Near(found, things[0]), things[0], view.Camera, out var driver).Outline.Count < 200 && driver.IsSymmetric);
    }

    [Fact]
    public void Paper_of_another_size_is_noticed()
    {
        var maker = new PhotoMaker { Paper = (279.4, 215.9), Camera = (140, 100, 480), Target = (140, 108) };
        var thing = new Thing(Things.Bar(140, 100, 90, 30, 0), 4, Black);
        Assert.Equal(PaperSize.Letter, Trace(maker, OnA4, thing).View.LikelyPaper);
        var (view, found, _) = Trace(maker, new() { Paper = new() { Size = PaperSize.Letter } }, thing);
        Assert.Null(view.LikelyPaper);
        Assert.InRange(Off(Fitted(Assert.Single(found), thing, view.Camera, out _).Outline, thing.Outline), 0, .6);
    }

    [Fact]
    public void Upright_paper_and_missing_focal_length_work()
    {
        var maker = new PhotoMaker { Width = 1200, Height = 1600, Paper = (210, 297), Camera = (105, 150, 520), Target = (105, 150), Focal = 26 };
        var thing = new Thing(Things.Bar(105, 150, 150, 30, 90), 10, Red);
        var studio = new TraceStudio(maker);
        var photo = maker.Take(thing) with { Focal = 0 };
        var settings = studio.FindPaper(photo, OnA4)!;
        Assert.True(settings.Paper.IsUpright);
        Assert.Null(studio.View(photo, settings).Camera);
        var view = studio.View(photo, settings with { CameraHeight = 520 });
        Assert.InRange(Off(Fitted(Assert.Single(studio.Things(photo, settings)), thing, view.Camera, out _).Outline, thing.Outline), 0, .95);
        // Without a height, the bar comes out too large.
        Assert.InRange(Polygons.Bounds(studio.Things(photo, settings)[0].Edge).Height, 152, 154);
    }

    [Fact]
    public void Shadows_are_left_out_and_holes_are_kept_if_wanted()
    {
        var ring = new Thing(Things.Disc(100, 100, 70), 3, Black) { Holes = new[] { Things.Disc(100, 100, 40) } };
        var maker = new PhotoMaker { Shadow = .4 };
        var (_, found, settings) = Trace(maker, OnA4, ring);
        Assert.Empty(Assert.Single(found).Holes);
        Assert.InRange(Off(found[0].Edge, ring.Outline), 0, 1.2);
        var (view, open, _) = Trace(maker, OnA4 with { KeepsHoles = true }, ring);
        Assert.InRange(Off(Fitted(open[0], ring, view.Camera, out _).Holes[0], Enumerable.Reverse(ring.Holes[0]).ToList()), 0, 1);
        // Nothing but a shadow is nothing.
        Assert.Empty(Trace(maker, OnA4, Array.Empty<Thing>()).Things);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(.92, 1.1)]
    [InlineData(1.15, .8)]
    public void Pale_things_are_told_from_shadows_of_any_tone(double red, double blue)
    {
        var things = new[] { new Thing(Things.Bar(230, 80, 70, 30, 70), 3, (170, 172, 176)), new Thing(Things.Bar(90, 100, 90, 24, 20, 6), 6, (150, 160, 185)), new Thing(Things.Disc(160, 60, 40), 4, Red) };
        var (view, found, _) = Trace(new() { ShadowTone = (red, blue), Camera = (170, 60, 450) }, OnA4, things);
        Assert.Equal(3, found.Count);
        foreach (var thing in things)
        {
            var shape = Fitted(Near(found, thing), thing, view.Camera, out _).Outline;
            // Corners of a thing that hardly differs from its shadow are found less exactly.
            Assert.InRange(Off(shape, thing.Outline), 0, 1.8);
            Assert.InRange(Polygons.Area(shape) / Polygons.Area(thing.Outline), .96, 1.04);
        }
    }

    [Fact]
    public void Curves_have_no_flat_parts()
    {
        // An oval is neither a circle nor a rectangle.
        for (int seed = 0; seed < 6; seed++)
        {
            var r = new Random(seed);
            var oval = Outlines.Ellipse(new(50, 50, 60 + 12 * seed, 45), 180);
            var rough = Fits.Resampled(oval, .5).ConvertAll(q => (q.X + (r.NextDouble() - .5) * .25, q.Y + (r.NextDouble() - .5) * .25));
            var shape = ShapeFitter.Fit(new() { Edge = TracedInset.ToPoints(rough) }, null).Outline;
            Assert.InRange(Off(shape, oval), 0, .3);
            // The direction changes little by little, without corners between flat parts. The tight ends of the oval take the most.
            Assert.InRange(shape.Select((q, i) =>
            {
                var (before, after) = (shape[(i + shape.Count - 1) % shape.Count], shape[(i + 1) % shape.Count]);
                double ax = q.X - before.X, ay = q.Y - before.Y, bx = after.X - q.X, by = after.Y - q.Y;
                return Math.Abs(Math.Atan2(ax * by - ay * bx, ax * bx + ay * by)) * 180 / Math.PI;
            }).Max(), 0, 10);
        }
    }

    [Fact]
    public void Brushes_join_and_cut_what_was_found()
    {
        var things = new[] { new Thing(Things.Bar(80, 100, 60, 20, 0), 2, Black), new Thing(Things.Bar(160, 100, 60, 20, 0), 2, Black) };
        var maker = new PhotoMaker();
        Assert.Equal(2, Trace(maker, OnA4, things).Things.Count);
        var bridge = new Stroke { IsAdded = true, Width = 10, Points = new double[] { 100, 100, 140, 100 } };
        Assert.Single(Trace(maker, OnA4 with { Strokes = new[] { bridge } }, things).Things);
        Assert.Equal(2, Trace(maker, OnA4 with { Strokes = new[] { bridge, new Stroke { Width = 4, Points = new double[] { 120, 80, 120, 120 } } } }, things).Things.Count);
    }

    [Fact]
    public void Things_at_the_edge_are_reported()
    {
        var found = Trace(new(), OnA4, new Thing(Things.Bar(290, 100, 60, 20, 0), 1, Black), new Thing(Things.Bar(150, 100, 60, 20, 0), 1, Black)).Things;
        Assert.Equal(new[] { false, true }, found.OrderBy(t => t.IsCut).Select(t => t.IsCut));
    }

    [Fact]
    public void Without_paper_there_is_none()
    {
        var maker = new PhotoMaker { Paper = (0, 0) };
        Assert.Null(new TraceStudio(maker).FindPaper(maker.Take(), new()));
        Assert.Null(Perspective.Of(new[] { (0.0, 0.0), (10.0, 10.0), (10.0, 0.0), (0.0, 10.0) }, 297, 210));
    }

    [Theory]
    [InlineData(ShapeStyle.Clean)]
    [InlineData(ShapeStyle.Traced)]
    [InlineData(ShapeStyle.Hull)]
    [InlineData(ShapeStyle.Rectangle)]
    [InlineData(ShapeStyle.Circle)]
    public void Uneven_edges_become_even_and_stay_simple(ShapeStyle style)
    {
        for (int seed = 0; seed < 12; seed++)
        {
            var r = new Random(seed);
            var clean = seed % 2 == 0 ? Things.Screwdriver(100, 100, r.Next(360)) : Things.Bar(100, 100, 90, 40, r.Next(360), 10);
            var rough = Fits.Resampled(clean, .6).ConvertAll(q => (q.X + (r.NextDouble() - .5) * .35, q.Y + (r.NextDouble() - .5) * .35));
            var item = new TracedItem { Edge = TracedInset.ToPoints(rough), Style = style, IsSymmetric = seed % 3 == 0 };
            var shape = ShapeFitter.Fit(item, null);
            Assert.True(Outlines.IsSimple(shape.Outline) && Polygons.SignedArea(shape.Outline) > 0, $"{style} {seed}");
            if (style == ShapeStyle.Clean) Assert.InRange(Off(shape.Outline, clean), 0, 1.3);
            // A long side has few points once it is straight.
            if (style == ShapeStyle.Clean) Assert.True(shape.Outline.Count < 110, $"{seed}: {shape.Outline.Count} points");
        }
    }

    [Fact]
    public void Pulling_moves_the_edge_nearby_only()
    {
        var edge = Things.Bar(100, 100, 80, 40, 0);
        var pulled = OutlineEdits.Pulled(edge, (100, 120), (100, 125), 12);
        Assert.Equal(125, pulled.Max(q => q.Y), 1);
        Assert.Equal(80, pulled.Min(q => q.Y), 3);
        Assert.DoesNotContain(pulled, q => q.Y > 120.1 && Math.Abs(q.X - 100) > 12.5);
    }
}
