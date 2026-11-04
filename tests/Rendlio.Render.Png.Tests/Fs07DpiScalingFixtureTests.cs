using System.Globalization;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// <c>spec/fixtures/PNG/dpi-scaling</c>: the two assertions FS-07's Fixtures table names for it —
/// "96 vs 300 dpi pixel dimensions per formula; dpi=601 → exit 3".
/// </summary>
/// <remarks>
/// <para>
/// The input side of this fixture is pinned by <c>tests/Rendlio.Ir.Tests/EmitterFixtureInputTests</c>
/// — it is a valid, canonical, LF-committed display list carrying the geometry its README describes —
/// because that was all that could be checked before a rasteriser existed. This is the half that
/// needed one, and it is deliberately over the <em>committed</em> bytes: a fixture whose numbers are
/// re-derived from the same formula the rasteriser uses would agree with a wrong formula.
/// </para>
/// <para>
/// The row's second half needs no page of its own, and that is the fixture README's own point: the
/// run fails on its argument before it reaches a document. So what is asserted here is the refusal
/// the rasteriser produces, not an exit code — FS-10 §4 owns the mapping and this front hands over
/// the verdict (<see cref="PngRequestValidation"/>).
/// </para>
/// </remarks>
public sealed class Fs07DpiScalingFixtureTests
{
    /// <summary>
    /// The README's table of pixel dimensions, transcribed: <c>(dpi, pxW1, pxH1, pxW2, pxH2)</c>.
    /// </summary>
    public static TheoryData<int, int, int, int, int> ReadmeDimensions => new()
    {
        { 96, 288, 192, 267, 134 },
        { 150, 450, 300, 417, 209 },
        { 300, 900, 600, 834, 417 },
        { 600, 1800, 1200, 1667, 834 },
    };

    [Theory]
    [MemberData(nameof(ReadmeDimensions))]
    public void The_fixtures_pages_rasterise_to_the_dimensions_its_README_tabulates(
        int dpi,
        int firstWidth,
        int firstHeight,
        int secondWidth,
        int secondHeight)
    {
        DocumentIr document = SpecFixtures.DpiScalingInput();

        Assert.Equal(2, document.Pages.Count);

        using RasterisedPage first = new(document.Pages[0], dpi);
        using RasterisedPage second = new(document.Pages[1], dpi);

        Assert.Equal((firstWidth, firstHeight), (first.Width, first.Height));
        Assert.Equal((secondWidth, secondHeight), (second.Width, second.Height));
    }

    [Theory]
    [InlineData(601)]
    [InlineData(95)]
    public void The_out_of_range_row_is_an_invalid_input_verdict_and_never_a_smaller_page(int dpi)
    {
        // FS-07 §10.1: out of range is invalid input, exit 3, "no silent clamping". Clamping is the
        // failure this asserts against, and it would be invisible in a pixel count alone — a run
        // clamped to 600 produces a perfectly plausible raster. So both halves are pinned: the
        // verdict is a refusal, and the rasteriser will not size a page for the value either.
        PngRequestValidation validation = PngGeometry.ValidateDpi(dpi);

        Assert.False(validation.IsValid);
        Assert.Equal(PngRequestErrorCode.DpiOutOfRange, validation.Code);
        Assert.Contains(
            dpi.ToString(CultureInfo.InvariantCulture),
            validation.Message ?? string.Empty,
            StringComparison.Ordinal);

        IrPage page = SpecFixtures.DpiScalingInput().Pages[1];

        Assert.Throws<ArgumentOutOfRangeException>(() => PngRasteriser.RasterisePage(page, dpi));
    }

    [Fact]
    public void The_fixtures_own_geometry_lands_where_its_README_says_it_does()
    {
        // The README's "Inside the page" describes an opaque white background, one filled rectangle
        // and one 1 pt rule across the middle, and says why: "so the pixel dimensions are not the only
        // thing a raster can be compared on". This is that comparison. Page 1 is chosen because its
        // rectangle is at whole pixels at every dpi — (36, 36), 144 x 72 pt — so the probes are exact.
        IrPage page = SpecFixtures.DpiScalingInput().Pages[0];
        const int Dpi = 288;
        const int PixelsPerPoint = Dpi / 72;

        using RasterisedPage raster = new(page, Dpi);

        Assert.Equal((216 * PixelsPerPoint, 144 * PixelsPerPoint), (raster.Width, raster.Height));

        // The half-inch margin is background.
        Assert.Equal(PngRasteriser.PageBackground, raster.At(10, 10));

        // The rectangle: #4472c4, from (36, 36) to (180, 108) pt.
        SKColor rectangle = new(0x44, 0x72, 0xC4, 0xFF);
        Assert.Equal(rectangle, raster.At(36 * PixelsPerPoint, 36 * PixelsPerPoint));
        Assert.Equal(rectangle, raster.At((180 * PixelsPerPoint) - 1, (108 * PixelsPerPoint) - 1));
        Assert.Equal(PngRasteriser.PageBackground, raster.At((36 * PixelsPerPoint) - 1, 36 * PixelsPerPoint));

        // The 1 pt black rule across y = 72 pt, which at 4 px/pt is 4 px tall and centred on the
        // boundary: rows 286..289. It runs the full width, so it is over the margin too.
        SKColor rule = new(0x00, 0x00, 0x00, 0xFF);
        Assert.Equal(rule, raster.At(10, (72 * PixelsPerPoint) - 1));
        Assert.Equal(rule, raster.At(10, 72 * PixelsPerPoint));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(10, (72 * PixelsPerPoint) - 3));
    }

    [Fact]
    public void Page_2s_interior_geometry_scales_with_the_canvas_and_is_not_snapped()
    {
        // The other half of "Inside the page", and the claim the README makes about the page the test
        // above cannot make it about: page 2's rectangle is at (30, 25), 140 x 50 pt, which at 96 dpi
        // lands on x 40, y 33.33, w 186.67, h 66.67 — "Interior geometry scales with the canvas and is
        // not snapped."
        //
        // Snapping is the failure this asserts against, and it would be invisible in the pixel
        // dimensions the theories above measure: a rasteriser that rounded the rect to whole pixels
        // produces a 267 x 134 px page with every edge crisp and every probe on a whole-pixel edge
        // still passing. So the two edge KINDS are separated. The left and bottom edges land on whole
        // pixels and must be crisp; the top and right edges land two thirds of the way into a pixel
        // and must be a BLEND — neither the fill colour nor the background. That asymmetry is the
        // measurement, and only an unsnapped rasteriser produces it.
        IrPage page = SpecFixtures.DpiScalingInput().Pages[1];
        const int Dpi = 96;

        using RasterisedPage raster = new(page, Dpi);

        Assert.Equal((267, 134), (raster.Width, raster.Height));

        SKColor rectangle = new(0x44, 0x72, 0xC4, 0xFF);

        // Well inside, clear of the 1 pt rule at y = 50 pt (rows 66-67).
        Assert.Equal(rectangle, raster.At(100, 45));

        // x = 30 pt is exactly 40 px, so the left edge is crisp: no blend column.
        Assert.Equal(PngRasteriser.PageBackground, raster.At(39, 45));
        Assert.Equal(rectangle, raster.At(40, 45));

        // y = 75 pt is exactly 100 px, so the bottom edge is crisp too.
        Assert.Equal(rectangle, raster.At(100, 99));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(100, 100));

        // y = 25 pt is 33.33 px: row 32 is background, row 34 is fill, and row 33 is two thirds
        // covered. A snapped rasteriser has no such row.
        Assert.Equal(PngRasteriser.PageBackground, raster.At(100, 32));
        Assert.Equal(rectangle, raster.At(100, 34));
        AssertBlend(raster.At(100, 33), rectangle, "the top edge at y = 33.33 px");

        // x = 170 pt is 226.67 px: the same asymmetry on the other axis.
        Assert.Equal(rectangle, raster.At(225, 45));
        Assert.Equal(PngRasteriser.PageBackground, raster.At(227, 45));
        AssertBlend(raster.At(226, 45), rectangle, "the right edge at x = 226.67 px");
    }

    [Fact]
    public void The_README_still_records_the_intent_and_the_provenance_the_assertions_rest_on()
    {
        // These assertions are only meaningful while the README still says the fixture is about
        // FS-07 §10.1's arithmetic and that nothing in it was measured from Excel — a fixture whose
        // numbers came from a probe would have to be re-probed rather than re-read. Held here, in the
        // suite that consumes them, rather than trusted.
        string readme = SpecFixtures.ReadRepositoryText(
            "spec/fixtures/" + SpecFixtures.DpiScaling + "/README.md");

        Assert.Contains("FS-07 §10.1", readme, StringComparison.Ordinal);
        Assert.Contains("pxW = ceil(widthPt × dpi / 72)", readme, StringComparison.Ordinal);
        Assert.Contains("Nothing here was measured from Excel", readme, StringComparison.Ordinal);
        Assert.Contains("`--dpi 601`", readme, StringComparison.Ordinal);

        // And the page sizes the two theories above transcribe are still in it, so a fixture edited
        // to a different pair of pages cannot leave them asserting the old one.
        Assert.Contains("216 × 144 pt", readme, StringComparison.Ordinal);
        Assert.Contains("200 × 100 pt", readme, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(ReadmeDimensions))]
    public void Every_number_the_README_tabulates_is_the_number_the_theories_transcribed(
        int dpi,
        int firstWidth,
        int firstHeight,
        int secondWidth,
        int secondHeight)
    {
        // The README's Assertions section claims the theory numbers are "transcribed from that table
        // rather than re-derived from the formula, so a wrong formula cannot agree with itself". That
        // claim is only worth anything if the two copies are held against each other — otherwise the
        // table can be edited to any numbers at all and the suite stays green, because the oracle
        // that actually gates is ReadmeDimensions in this file. So: the row is located by its dpi
        // cell and then every one of its four pixel counts is checked, in the shape the table writes
        // them. All eight pairs, both directions — edit the table and this reds; edit the
        // transcription and this reds too, along with the two theories above.
        string cell = FormattableString.Invariant($"| {dpi} ");
        string row = Assert.Single(
            SpecFixtures.ReadRepositoryText("spec/fixtures/" + SpecFixtures.DpiScaling + "/README.md")
                .Split('\n'),
            line => line.StartsWith(cell, StringComparison.Ordinal));

        // Page 1 is whole inches, so the table writes its two sides bare and exact.
        Assert.Contains(
            FormattableString.Invariant($"| {firstWidth} × {firstHeight} |"),
            row,
            StringComparison.Ordinal);

        // Page 2 is not, so the table writes each side as "exact → **ceil**". Both halves are
        // checked: the fraction is what makes the ceil load-bearing, and the bold value is what the
        // rasteriser is asserted to produce.
        Assert.Contains(
            FormattableString.Invariant($"{Fraction(200.0, dpi)} → **{secondWidth}**"),
            row,
            StringComparison.Ordinal);
        Assert.Contains(
            FormattableString.Invariant($"{Fraction(100.0, dpi)} → **{secondHeight}**"),
            row,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// Asserts a pixel is a partial coverage of <paramref name="fill"/> over the page background
    /// rather than either of them.
    /// </summary>
    /// <param name="actual">The pixel read from the raster.</param>
    /// <param name="fill">The fill colour whose edge crosses this pixel.</param>
    /// <param name="what">Which edge, for the failure message.</param>
    /// <remarks>
    /// Bounded rather than pinned to a byte. The coverage here is two thirds, so the exact value is
    /// computable — but it comes out of Skia's analytic antialiasing and through a premultiplied
    /// surface, and pinning that byte would make this test a change detector for Skia's rounding on
    /// whichever platform ran it first. What the README claims, and all it claims, is that the edge is
    /// not snapped: the pixel lies strictly between the two colours. Every channel of this fill is
    /// darker than the background, so "between" is one direction on all three.
    /// </remarks>
    private static void AssertBlend(SKColor actual, SKColor fill, string what)
    {
        Assert.Equal(byte.MaxValue, actual.Alpha);
        Assert.NotEqual(fill, actual);
        Assert.NotEqual(PngRasteriser.PageBackground, actual);

        foreach ((string Channel, byte Actual, byte Fill) channel in new[]
        {
            ("red", actual.Red, fill.Red),
            ("green", actual.Green, fill.Green),
            ("blue", actual.Blue, fill.Blue),
        })
        {
            Assert.True(
                channel.Actual > channel.Fill && channel.Actual < byte.MaxValue,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} should be a partial coverage of the fill, but its {1} channel is {2} — "
                    + "outside the open range ({3}, {4}) a blend has to be in, so the edge was "
                    + "snapped to a whole pixel.",
                    what,
                    channel.Channel,
                    channel.Actual,
                    channel.Fill,
                    byte.MaxValue));
        }
    }

    /// <summary>The exact pixel count for a side, in the two decimals the README's table prints.</summary>
    /// <param name="sidePt">The page side, pt.</param>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The unrounded value as the table writes it, e.g. <c>266.67</c>.</returns>
    /// <remarks>
    /// Derived rather than transcribed, and that is the one thing here that may be: it is the value
    /// FS-07 §10.1's formula produces <em>before</em> the ceil, so it is what the table's "266.67 →
    /// **267**" is showing the reader. The number under test is the one after the arrow, and that one
    /// is transcribed.
    /// </remarks>
    private static string Fraction(double sidePt, int dpi) => (sidePt * dpi / 72.0)
        .ToString("0.##", CultureInfo.InvariantCulture);
}
