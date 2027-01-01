using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §10.2: the surface the rasteriser creates, and the canvas prefix it plays IR points
/// through.
/// </summary>
public sealed class Fs07RasteriserSurfaceTests
{
    /// <summary>144 dpi — exactly 2 px per pt, so a pixel assertion reads as a point assertion.</summary>
    private const int TwoPixelsPerPoint = 144;

    private static readonly SKColor Blue = new(0x44, 0x72, 0xC4, 0xFF);

    // Two independent calls, held in fields rather than in locals: what they assert is that the two
    // are one object, so disposing either — which is what CA2000 asks of a local — would tear down a
    // colour space every other surface in the process is still using.
    private static readonly SKColorSpace Srgb = SKColorSpace.CreateSrgb();

    private static readonly SKColorSpace SrgbAgain = SKColorSpace.CreateSrgb();

    [Theory]
    [InlineData(96, 0, 288, 192)]
    [InlineData(96, 1, 267, 134)]
    [InlineData(300, 0, 900, 600)]
    [InlineData(300, 1, 834, 417)]
    public void The_surface_is_the_size_section_10_1_gives_for_the_fixtures_pages(
        int dpi,
        int pageIndex,
        int expectedWidth,
        int expectedHeight)
    {
        // The assertion FS-07 §Fixtures names for PNG/dpi-scaling — "96 vs 300 dpi pixel dimensions
        // per formula" — taken over the committed display list rather than over a page built here,
        // so the fixture's own sizes are what is measured.
        IrPage page = SpecFixtures.DpiScalingInput().Pages[pageIndex];

        using RasterisedPage raster = new(page, dpi);

        Assert.Equal(expectedWidth, raster.Width);
        Assert.Equal(expectedHeight, raster.Height);
    }

    [Fact]
    public void The_surface_is_eight_bit_RGBA_in_sRGB()
    {
        using RasterisedPage raster = new(Page(200.0, 100.0), 150);

        Assert.Equal(SKColorType.Rgba8888, raster.Info.ColorType);
        Assert.Equal(4, raster.Info.BytesPerPixel);
        Assert.Equal(SKAlphaType.Premul, raster.Info.AlphaType);

        SKColorSpace? colorSpace = raster.Info.ColorSpace;
        Assert.NotNull(colorSpace);
        Assert.True(
            colorSpace.IsSrgb,
            "FS-07 §10.2 pins the surface's colour space to sRGB; the surface came back with "
            + "something else, so every colour on it means a different thing than the IR said.");
    }

    [Fact]
    public void The_sRGB_colour_space_is_a_cached_instance_and_so_is_not_the_rasterisers_to_dispose()
    {
        // The claim PngRasteriser.SrgbColorSpace's remark rests on. If SkiaSharp ever starts handing
        // back a fresh handle per call, holding one in a static field leaks it and this reddens
        // rather than the leak going unnoticed.
        Assert.Same(Srgb, SrgbAgain);
        Assert.True(Srgb.IsSrgb);

        // And the reason it is safe: SkiaSharp returns a `SKColorSpaceStatic`, its own subclass for
        // an object whose native handle it does not own, so the instance is not one anybody's Dispose
        // is meant to reach.
        Assert.Equal("SKColorSpaceStatic", Srgb.GetType().Name);
    }

    [Fact]
    public void The_page_background_is_opaque_white_because_a_PNG_has_no_intrinsic_one()
    {
        Assert.Equal(new SKColor(0xFF, 0xFF, 0xFF, 0xFF), PngRasteriser.PageBackground);
        Assert.Equal(byte.MaxValue, PngRasteriser.PageBackground.Alpha);
    }

    [Fact]
    public void A_page_with_no_ops_is_opaque_white_to_its_last_ceil_rounded_pixel()
    {
        // 200 x 100 pt at 96 dpi is 267 x 134 px, and the page itself only reaches 266.67 x 133.33 —
        // so the final column and row exist because of the ceil and lie partly outside the page box.
        // The prefill covers them: it is applied before the canvas transform, over the whole
        // surface, precisely so a ceil-rounded edge is not left at whatever the allocator returned.
        using RasterisedPage raster = new(Page(200.0, 100.0), 96);

        Assert.Equal(267, raster.Width);
        Assert.Equal(134, raster.Height);

        foreach ((int X, int Y) probe in new[]
        {
            (0, 0),
            (266, 0),
            (0, 133),
            (266, 133),
            (133, 67),
        })
        {
            Assert.Equal(PngRasteriser.PageBackground, raster.At(probe.X, probe.Y));
        }
    }

    [Fact]
    public void The_canvas_prefix_scales_and_does_not_flip()
    {
        // The single most likely defect in this file, and the reason FS-07 §10.2 states the rule
        // rather than leaving it to be inferred: §3 begins every PDF content stream with
        // `1 0 0 -1 0 H cm` because PDF's origin is bottom-left, and copying that here would render
        // every page upside down. A band across the TOP of the page must land at the TOP of the
        // raster. Note that a centred band would pass either way — that is why this one is not.
        IrPage page = Page(
            100.0,
            100.0,
            new IrFillRectOp(new IrRect(0.0, 0.0, 100.0, 20.0), Rgba(Blue)));

        using RasterisedPage raster = new(page, TwoPixelsPerPoint);

        Assert.Equal(200, raster.Width);
        Assert.Equal(200, raster.Height);

        Assert.Equal(Blue, raster.At(100, 5));
        Assert.Equal(Blue, raster.At(100, 39));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(100, 40));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(100, 195));
    }

    [Fact]
    public void Geometry_and_stroke_width_are_both_in_points_and_both_scale()
    {
        // §10.2's prefix is a scale on the canvas, not a coordinate conversion applied to positions,
        // so the pen scales with the geometry: the fixture README's own note that "a 1 pt rule is
        // 1.33 px wide at 96 dpi and 4.17 px at 300". Measured here at 2 px/pt on a 4 pt rule, where
        // the edges land on whole pixels and antialiasing cannot blur the answer.
        IrPage page = Page(
            100.0,
            100.0,
            new IrLineOp(0.0, 50.0, 100.0, 50.0, 0x000000FFu, 4.0));

        using RasterisedPage raster = new(page, TwoPixelsPerPoint);

        // 4 pt at 2 px/pt is 8 px, centred on y = 100 px: rows 96..103 inclusive.
        Assert.Equal(new SKColor(0x00, 0x00, 0x00, 0xFF), raster.At(100, 96));
        Assert.Equal(new SKColor(0x00, 0x00, 0x00, 0xFF), raster.At(100, 103));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(100, 95));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(100, 104));
    }

    [Fact]
    public void An_unbalanced_restore_cannot_pop_the_canvas_prefix()
    {
        // FS-08 §7 reports such a page as UnbalancedRestore, so it is refused upstream — but the
        // rasteriser does not validate (FS-07 §1's playback rules do no state tracking), so what it
        // does with one is worth pinning. Skia's Restore is a no-op at the base save count and the
        // scale is applied at that base, so the page after the stray restore is still drawn in
        // points. Drawn at 1:1 instead, the band below would be 20 px tall rather than 40.
        IrPage page = Page(
            100.0,
            100.0,
            new IrRestoreOp(),
            new IrFillRectOp(new IrRect(0.0, 0.0, 100.0, 20.0), Rgba(Blue)));

        using RasterisedPage raster = new(page, TwoPixelsPerPoint);

        Assert.Equal(Blue, raster.At(100, 39));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(100, 40));
    }

    [Fact]
    public void The_rasteriser_refuses_a_null_page_and_a_resolution_section_10_1_does_not_admit()
    {
        Assert.Throws<ArgumentNullException>(() => PngRasteriser.RasterisePage(null!, 150));

        ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(
            () => PngRasteriser.RasterisePage(Page(200.0, 100.0), 601));

        Assert.Equal("dpi", failure.ParamName);
        Assert.Contains("refused", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(999, 0)]
    [InlineData(1_000, 1)]
    [InlineData(2_500, 2)]
    public void A_page_asks_for_the_limits_of_the_run_once_for_every_thousand_ops(int ops, int asked)
    {
        // FS-12 §6 item 4: one page can hold the text of a thousand shapes.
        int calls = 0;
        var images = new PngImageTable([]) { Checkpoint = () => calls++ };
        IrOp[] same = [.. Enumerable.Repeat<IrOp>(new IrFillRectOp(new IrRect(0.0, 0.0, 1.0, 1.0), Rgba(Blue)), ops)];

        PngRasteriser.RasterisePage(Page(20.0, 10.0, same), 96, new CarlitoFaceSource(), images).Dispose();

        Assert.Equal(asked, calls);
    }

    [Theory]
    [InlineData(99_899, 1)]
    [InlineData(99_900, 2)]
    public void A_page_of_few_ops_that_hold_much_asks_too(int segments, int asked)
    {
        // One line of a turned text is one path of a million segments.
        int calls = 0;
        var images = new PngImageTable([]) { Checkpoint = () => calls++ };
        IrPathSeg[] path = [new('M', [0.0, 0.0]), .. Enumerable.Repeat(new IrPathSeg('L', [1.0, 1.0]), segments - 1)];
        var line = new IrFillPathOp(path, Rgba(Blue), IrFillRule.Nonzero);

        PngRasteriser.RasterisePage(Page(20.0, 10.0, line, line), 96, new CarlitoFaceSource(), images).Dispose();

        Assert.Equal(asked, calls);
    }

    [Fact]
    public void The_front_opens_no_file_and_leaves_the_single_write_site_to_FS12_10()
    {
        // FS-07 §10: "the rasteriser likewise yields encoded bytes per page … No emitter opens a
        // FileStream", and FS-12 §10 makes PartialOutputScope the single write site so a multi-page
        // PNG set is promoted all at once or not at all. That is what these four tokens hold, and
        // it is the whole of what this test still claims.
        //
        // Two tokens that used to sit beside them are gone, both for the same reason and by the
        // same precedent. `png-pattern` went when RE-674 landed §10.4 here as PngNamePattern;
        // `SKPngEncoderOptions` goes now that RE-680 has landed §10.3 here as PngEncoding. Each was
        // guarding against this front pre-empting a child that had not been written yet, and once
        // the child lands IN this project the token stops being a guard and becomes a bar on the
        // very file that satisfies the section. The write-site tokens are different in kind: no
        // child of FS-07 §10 will ever make a FileStream here correct, because FS-12 §10 owns that
        // seam permanently.
        string[] sources = Directory
            .EnumerateFiles(
                SpecFixtures.RepositoryPath("src/Rendlio.Render.Png"),
                "*.cs",
                SearchOption.AllDirectories)
            .Where(static file =>
                !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.NotEmpty(sources);

        foreach (string source in sources)
        {
            string text = File.ReadAllText(source);
            foreach (string forbidden in new[]
            {
                "FileStream",
                "File.Write",
                "File.Create",
                "File.Open",
            })
            {
                Assert.DoesNotContain(forbidden, text, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>The IR's 0xRRGGBBAA for a Skia colour, so a test states one colour once.</summary>
    private static uint Rgba(SKColor color) =>
        ((uint)color.Red << 24) | ((uint)color.Green << 16) | ((uint)color.Blue << 8) | color.Alpha;

    private static IrPage Page(double widthPt, double heightPt, params IrOp[] ops) =>
        new(widthPt, heightPt, ops);
}
