using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07 §10.1: <c>pxW = ceil(widthPt × dpi / 72)</c>, <c>pxH = ceil(heightPt × dpi / 72)</c>, and
/// the closed 96–600 range those are defined over.
/// </summary>
/// <remarks>
/// The arithmetic is asserted against numbers written down independently of it — the table in
/// <c>spec/fixtures/PNG/dpi-scaling/README.md</c>, transcribed here as
/// <see cref="ExpectedPixels"/> — rather than against a second implementation of the formula, which
/// would agree with a wrong one.
/// </remarks>
public sealed class Fs07GeometryTests
{
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";
    private const string Fs10 = "docs/FS/FS-10-cli.md";

    /// <summary>
    /// The fixture README's own table: <c>(dpi, widthPt, heightPt, pxW, pxH)</c> at the range ends,
    /// the default, and 300.
    /// </summary>
    /// <remarks>
    /// Page 1 is 216 × 144 pt — 3 in × 2 in, so both sides are whole pixels at every dpi and
    /// <c>ceil</c> never fires. Page 2 is 200 × 100 pt, where both sides land on a fraction at all
    /// four resolutions. The pair is what separates the formula from truncation and from
    /// round-to-nearest; one page cannot.
    /// </remarks>
    public static TheoryData<int, double, double, int, int> ExpectedPixels => new()
    {
        { 96, 216.0, 144.0, 288, 192 },
        { 96, 200.0, 100.0, 267, 134 },
        { 150, 216.0, 144.0, 450, 300 },
        { 150, 200.0, 100.0, 417, 209 },
        { 300, 216.0, 144.0, 900, 600 },
        { 300, 200.0, 100.0, 834, 417 },
        { 600, 216.0, 144.0, 1800, 1200 },
        { 600, 200.0, 100.0, 1667, 834 },
    };

    [Theory]
    [MemberData(nameof(ExpectedPixels))]
    public void The_formula_produces_the_pixel_dimensions_the_fixture_states(
        int dpi,
        double widthPt,
        double heightPt,
        int expectedWidth,
        int expectedHeight)
    {
        Assert.Equal(expectedWidth, PngGeometry.PixelsFor(widthPt, dpi));
        Assert.Equal(expectedHeight, PngGeometry.PixelsFor(heightPt, dpi));

        IrPage page = Page(widthPt, heightPt);
        Assert.Equal(expectedWidth, PngGeometry.PixelWidthOf(page, dpi));
        Assert.Equal(expectedHeight, PngGeometry.PixelHeightOf(page, dpi));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    [InlineData(300)]
    [InlineData(600)]
    public void Ceil_is_load_bearing_and_not_accidentally_satisfied(int dpi)
    {
        // The firing control for the theory above, and the claim the fixture README makes: a
        // rasteriser that divided and truncated, or that rounded to nearest, agrees with page 1 at
        // every dpi and disagrees with page 2 at all four. Page 1 alone therefore proves nothing.
        //
        // The claim is about the PAGE and not about each side, and the difference matters. Page 2's
        // width lands on .67 at all four resolutions, where round-to-nearest and ceil agree; its
        // height lands on .33, where they do not. Truncation disagrees on both. So the pair of sides
        // is what separates ceil from round-to-nearest, which is why the fixture's second page is
        // 200 x 100 pt rather than square.
        const double WidthPt = 200.0;
        const double HeightPt = 100.0;

        (int Width, int Height) ceil = (
            PngGeometry.PixelsFor(WidthPt, dpi),
            PngGeometry.PixelsFor(HeightPt, dpi));

        Assert.Equal(SizedBy(Math.Ceiling, dpi), ceil);
        Assert.NotEqual(SizedBy(Math.Truncate, dpi), ceil);
        Assert.NotEqual(SizedBy(static value => Math.Round(value, MidpointRounding.AwayFromZero), dpi), ceil);

        // Neither side is a whole number of pixels, so the ceil really does fire on this page.
        Assert.NotEqual(WidthPt * dpi / 72.0, Math.Floor(WidthPt * dpi / 72.0));
        Assert.NotEqual(HeightPt * dpi / 72.0, Math.Floor(HeightPt * dpi / 72.0));

        // And the other half of the pair: on whole inches every candidate agrees, which is why the
        // fixture carries both pages rather than one.
        const double WholeInches = 216.0;
        double whole = WholeInches * dpi / 72.0;
        Assert.Equal(whole, Math.Floor(whole));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(97)]
    [InlineData(150)]
    [InlineData(599)]
    [InlineData(600)]
    public void The_range_is_closed_at_both_ends(int dpi)
    {
        Assert.True(PngGeometry.IsSupportedDpi(dpi));
        Assert.True(PngGeometry.ValidateDpi(dpi).IsValid);
        Assert.Same(PngRequestValidation.Valid, PngGeometry.ValidateDpi(dpi));
        Assert.Null(PngGeometry.ValidateDpi(dpi).Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(95)]
    [InlineData(601)]
    [InlineData(1200)]
    [InlineData(int.MaxValue)]
    public void A_resolution_outside_the_range_is_invalid_input_and_is_never_clamped(int dpi)
    {
        Assert.False(PngGeometry.IsSupportedDpi(dpi));

        PngRequestValidation validation = PngGeometry.ValidateDpi(dpi);

        Assert.False(validation.IsValid);
        Assert.Equal(PngRequestErrorCode.DpiOutOfRange, validation.Code);

        // FS-07 §10.1 is "out-of-range → invalid input, exit 3 (no silent clamping)", and FS-10 §4's
        // exit-3 contract is "Message says exactly what and the remedy" — so the sentence names the
        // value that was refused, the range that refused it, and that nothing was substituted.
        string message = Assert.IsType<string>(validation.Message);
        Assert.Contains(dpi.ToString(CultureInfo.InvariantCulture), message, StringComparison.Ordinal);
        Assert.Contains(
            PngGeometry.MinimumDpi.ToString(CultureInfo.InvariantCulture),
            message,
            StringComparison.Ordinal);
        Assert.Contains(
            PngGeometry.MaximumDpi.ToString(CultureInfo.InvariantCulture),
            message,
            StringComparison.Ordinal);
        Assert.Contains("refused", message, StringComparison.Ordinal);
        Assert.Contains("clamped", message, StringComparison.Ordinal);
        Assert.Equal(message, validation.ToString());
    }

    [Theory]
    [InlineData(95)]
    [InlineData(601)]
    public void The_geometry_refuses_an_out_of_range_resolution_rather_than_sizing_a_page_for_it(int dpi)
    {
        // The predicate and the arithmetic are the same front's, so the arithmetic does not quietly
        // extrapolate past the range the predicate guards. Both entry points refuse.
        ArgumentOutOfRangeException widthFailure = Assert.Throws<ArgumentOutOfRangeException>(
            () => PngGeometry.PixelWidthOf(Page(200.0, 100.0), dpi));
        Assert.Equal("dpi", widthFailure.ParamName);

        Assert.Throws<ArgumentOutOfRangeException>(() => PngGeometry.PixelsFor(200.0, dpi));
        Assert.Throws<ArgumentOutOfRangeException>(() => PngGeometry.ScaleFor(dpi));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]

    // Past the largest page of a PDF. The last one is more pixels than an int counts, and the conversion
    // would make int.MaxValue of it without a word.
    [InlineData(14400.1)]
    [InlineData(3e8)]
    public void A_page_side_that_is_not_a_positive_finite_length_is_refused(double side)
    {
        ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(
            () => PngGeometry.PixelsFor(side, 150));

        Assert.Equal("lengthPt", failure.ParamName);
    }

    [Fact]
    public void A_null_page_is_refused_by_both_side_accessors()
    {
        Assert.Throws<ArgumentNullException>(() => PngGeometry.PixelWidthOf(null!, 150));
        Assert.Throws<ArgumentNullException>(() => PngGeometry.PixelHeightOf(null!, 150));
    }

    [Theory]
    [InlineData(96, 96f / 72f)]
    [InlineData(150, 150f / 72f)]
    [InlineData(300, 300f / 72f)]
    [InlineData(600, 600f / 72f)]
    public void The_canvas_prefix_scale_is_the_single_precision_ratio_section_10_2_writes(int dpi, float expected)
    {
        // §10.2 writes `canvas.Scale(dpi / 72f)`. Single precision is part of the rule rather than a
        // convenience: Skia's matrix is float throughout, so computing the ratio in double and
        // handing it over would round twice and can differ in the last pixel of a large page.
        Assert.Equal(expected, PngGeometry.ScaleFor(dpi));
        Assert.Equal(1.0f, PngGeometry.ScaleFor(72 * 2) / 2f, 6);
    }

    [Fact]
    public void The_bounds_are_the_two_numbers_FS07_and_FS10_both_print()
    {
        // The two constants are FS-07 §10.1's, and FS-10 §2's option row prints them too. Neither
        // this front nor Rendlio.Cli's reader is pinned to the other's copy — both are pinned to the
        // FS text, so a range changed in one place and not the other reddens on whichever side was
        // not brought along rather than silently admitting a value the other refuses.
        string png = Section(Fs07, "## 10. PNG output", "## 11.");

        Assert.Contains("pxW = ceil(widthPt × dpi / 72)", png, StringComparison.Ordinal);
        Assert.Contains("pxH = ceil(heightPt × dpi / 72)", png, StringComparison.Ordinal);
        Assert.Contains("no silent clamping", png, StringComparison.Ordinal);
        Assert.Contains(
            FormattableString.Invariant(
                $"valid range {PngGeometry.MinimumDpi}–{PngGeometry.MaximumDpi}"),
            png,
            StringComparison.Ordinal);
        Assert.Contains("canvas.Scale(dpi / 72f)", png, StringComparison.Ordinal);
        Assert.Contains("no flip needed", png, StringComparison.Ordinal);

        // FS-10 names `--dpi` in two tables — §2's option row and §7.1's canonical-options key row —
        // and exactly one of them, §2's, is the one that publishes the range. Asserted as "exactly
        // one row prints it" rather than by picking a row by position, so a re-ordered table does not
        // silently move the assertion onto the other one.
        string[] dpiRows =
        [
            .. SpecFixtures.ReadRepositoryText(Fs10)
                .Split('\n')
                .Where(static line => line.TrimStart().StartsWith("| `--dpi`", StringComparison.Ordinal)),
        ];

        Assert.NotEmpty(dpiRows);

        string range = FormattableString.Invariant(
            $"`{PngGeometry.MinimumDpi}` … `{PngGeometry.MaximumDpi}`");

        Assert.Single(dpiRows, row => row.Contains(range, StringComparison.Ordinal));
    }

    [Fact]
    public void The_point_is_a_seventysecond_of_an_inch_and_not_a_tunable()
    {
        // FS-00 §6 fixes the unit; the constant exists so the formula reads like the FS rather than
        // carrying a bare 72, and this is the assertion that it is the FS's number.
        Assert.Equal(72.0, PngGeometry.PointsPerInch);
        Assert.Contains(
            "1 pt = 1/72 in",
            SpecFixtures.ReadRepositoryText("docs/FS/FS-00-architecture.md"),
            StringComparison.Ordinal);
    }

    /// <summary>The fixture's second page sized by a candidate rounding rule instead of by ceil.</summary>
    /// <param name="round">The candidate — <c>Math.Ceiling</c>, <c>Math.Truncate</c> or a round.</param>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The width and height that rule would produce.</returns>
    private static (int Width, int Height) SizedBy(Func<double, double> round, int dpi) => (
        (int)round(200.0 * dpi / 72.0),
        (int)round(100.0 * dpi / 72.0));

    private static IrPage Page(double widthPt, double heightPt) => new(widthPt, heightPt, []);

    private static string Section(string document, string heading, string nextHeading)
    {
        string text = SpecFixtures.ReadRepositoryText(document);
        int start = text.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{document} has no heading '{heading}'.");

        int end = text.IndexOf(nextHeading, start + heading.Length, StringComparison.Ordinal);
        Assert.True(end > start, $"{document} has no heading '{nextHeading}' after '{heading}'.");

        return text[start..end];
    }
}
