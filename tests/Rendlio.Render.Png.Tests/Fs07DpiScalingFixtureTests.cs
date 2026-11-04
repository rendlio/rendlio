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
