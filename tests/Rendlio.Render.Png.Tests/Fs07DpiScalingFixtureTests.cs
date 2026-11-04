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

        // And the tables the two theories above transcribe are still in it, so a fixture edited to a
        // different pair of pages cannot leave them asserting the old one.
        Assert.Contains("216 × 144 pt", readme, StringComparison.Ordinal);
        Assert.Contains("200 × 100 pt", readme, StringComparison.Ordinal);

        foreach (int dpi in new[] { 96, 150, 300, 600 })
        {
            Assert.Contains(
                FormattableString.Invariant($"| {dpi}"),
                readme,
                StringComparison.Ordinal);
        }
    }
}
