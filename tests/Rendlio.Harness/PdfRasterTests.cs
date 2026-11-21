using PDFtoImage;
using SkiaSharp;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 2, measured on the committed pairs: 150 dpi, a 24-bit sRGB plane, its 8-bit
/// grayscale derivation, and HRN004 when pdfium says no.
/// </summary>
/// <remarks>
/// The inputs are <c>spec/fixtures/HARNESS/</c>'s own PDFs rather than documents authored here, so
/// what is measured is the rasteriser against the fixtures the pipeline will actually run over. The
/// pair geometry — a 612 × 792 pt media box — is <see cref="HarnessPairs"/>'s, which is what makes
/// the expected pixel extents arithmetic rather than a golden.
/// </remarks>
public sealed class PdfRasterTests
{
    /// <summary>Byte offset of the bit-depth field in a PNG's IHDR.</summary>
    private const int IhdrBitDepth = 24;

    /// <summary>Byte offset of the colour-type field in a PNG's IHDR.</summary>
    private const int IhdrColourType = 25;

    /// <summary>PNG colour type 2 — truecolour, three channels, no alpha.</summary>
    private const byte TrueColour = 2;

    /// <summary>PNG colour type 0 — greyscale, one channel.</summary>
    private const byte Greyscale = 0;

    [Fact]
    public void The_dpi_and_the_luma_coefficients_are_the_numbers_fs13_step_2_states()
    {
        string step2 = Step2();

        step2.ShouldContain("150 dpi");
        step2.ShouldContain("Y = round(0.299R + 0.587G + 0.114B)");
        step2.ShouldContain("1 pt = 150/72 px");
        step2.ShouldContain("padded bottom/right with white");

        RasterConstants.Dpi.ShouldBe(150);
        RasterConstants.LumaRed.ShouldBe(0.299);
        RasterConstants.LumaGreen.ShouldBe(0.587);
        RasterConstants.LumaBlue.ShouldBe(0.114);
        RasterConstants.PadColour.ShouldBe(SKColors.White);

        // The three coefficients sum to 1.0 to within double's last place, which is what makes a
        // white pixel derive to 255 rather than to 254 or 256. A typo in any one of them would
        // move the sum and the white page corner asserted below with it.
        (RasterConstants.LumaRed + RasterConstants.LumaGreen + RasterConstants.LumaBlue)
            .ShouldBe(1.0, tolerance: 1e-12);
    }

    /// <summary>
    /// FS-13 §3 step 2's <c>1 pt = 150/72 px</c> on the committed pairs' own media box, and the
    /// extent pdfium actually produces for it.
    /// </summary>
    /// <remarks>
    /// <para>612 pt × 150/72 = 1275 px and 792 pt × 150/72 = 1650 px, both exact, so the conversion
    /// is checkable against arithmetic rather than against a renderer's opinion.</para>
    /// <para><strong>The raster is 1275 × 1649, and the shortfall is the measurement this row
    /// exists for.</strong> pdfium 139.0.7215 through <c>PDFtoImage</c> 5.1.1 is exact on the width
    /// and one pixel short on the height — measured, on both arms of the wrapper's aspect-ratio
    /// switch, so it is the wrapper's own arithmetic truncating rather than an option this front
    /// chose. Pinned as a literal because ADR-012 says outright that a pdfium bump "can move
    /// antialiasing by a pixel, which re-baselines the whole corpus": if the extent moves, that has
    /// to arrive as this test failing and not as a corpus of scores that quietly changed. See
    /// <see cref="RasterConstants.ToPixels"/> for what the difference does and does not
    /// affect.</para>
    /// </remarks>
    [Fact]
    public void A_letter_page_rasterises_at_150_dpi_one_pixel_short_of_the_fs_conversion()
    {
        RasterConstants.ToPixels(HarnessPairs.PageWidthPt).ShouldBe(1275);
        RasterConstants.ToPixels(HarnessPairs.PageHeightPt).ShouldBe(1650);

        RasterPage page = Page(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName, 0);

        page.WidthPx.ShouldBe(1275);
        page.HeightPx.ShouldBe(1649);

        // The media box is read from pdfium rather than inferred from those extents, which is what
        // keeps the drift rule's input in points and exact: 1649 px back-converted would be
        // 791.52 pt.
        page.WidthPt.ShouldBe(HarnessPairs.PageWidthPt, tolerance: 0.001);
        page.HeightPt.ShouldBe(HarnessPairs.PageHeightPt, tolerance: 0.001);
    }

    /// <summary>
    /// The one render option this front sets is load-bearing: the wrapper's own <c>Dpi</c> default
    /// is 300, so a raster produced without it would be at twice FS-13 §3 step 2's resolution.
    /// </summary>
    /// <remarks>
    /// The mirror of <c>src/Rendlio.Render.Png/PngEncoding.cs</c>'s reasoning about a default that
    /// happens to match — here the default does not match, which is the stronger reason to assert
    /// that the value is passed rather than inherited.
    /// </remarks>
    [Fact]
    public void The_render_options_carry_150_dpi_and_the_wrappers_default_is_not_150()
    {
        PdfRaster.Options.Dpi.ShouldBe(RasterConstants.Dpi);

        // The record's primary constructor, not its copy constructor.
        System.Reflection.ParameterInfo dpi = typeof(RenderOptions)
            .GetConstructors()
            .SelectMany(static constructor => constructor.GetParameters())
            .Single(static parameter => string.Equals(parameter.Name, "Dpi", StringComparison.Ordinal));

        dpi.HasDefaultValue.ShouldBeTrue();
        dpi.DefaultValue.ShouldNotBe(RasterConstants.Dpi, "the wrapper's Dpi default is not 150, so passing it is load-bearing");

        // Nothing else is set, and the type's remarks say why. Asserted so that a later change that
        // starts configuring anti-aliasing — which RUBRIC §3.3 N1 exists to classify, so turning it
        // off would silence one of the rubric's own rows — has to move this row too.
        PdfRaster.Options.AntiAliasing.ShouldBe(PdfAntiAliasing.All);
        PdfRaster.Options.Width.ShouldBeNull();
        PdfRaster.Options.Height.ShouldBeNull();
        PdfRaster.Options.Bounds.ShouldBeNull();
    }

    [Fact]
    public void Every_page_of_every_committed_pair_rasterises_at_the_pairs_own_geometry()
    {
        foreach (string fixtureId in HarnessPairs.All)
        {
            foreach (string file in new[] { HarnessPairs.OracleFileName, HarnessPairs.CandidateFileName })
            {
                RasterResult result = Rasterise(fixtureId, file);
                result.Diagnostic.ShouldBeNull(fixtureId + "/" + file);

                RasterDocument document = result.Document.ShouldNotBeNull();
                document.PageCount.ShouldBeGreaterThan(0);

                foreach (RasterPage page in document.Pages)
                {
                    // Every pair shares one media box, so every page shares one extent — and the
                    // point of asserting it here rather than only on one document is that a pair
                    // whose two halves rasterised to different sizes would take FS-13 §3 step 2's
                    // padding path on a difference that is not in the documents.
                    page.WidthPx.ShouldBe(1275);
                    page.HeightPx.ShouldBe(1649);

                    // The two planes are the two FS-13 §3 step 2 names, at the two widths it gives
                    // them: three bytes per pixel and one.
                    page.Rgb.Length.ShouldBe(page.WidthPx * page.HeightPx * 3);
                    page.Gray.Length.ShouldBe(page.WidthPx * page.HeightPx);
                }
            }
        }
    }

    /// <summary>
    /// The grayscale plane is step 2's formula applied to the 24-bit plane, recomputed here from the
    /// FS's own coefficients rather than from the production constants.
    /// </summary>
    /// <remarks>
    /// The literals below are deliberately a second copy of the three coefficients: a derivation
    /// checked against <see cref="RasterConstants"/> would agree with itself whatever those said.
    /// </remarks>
    [Fact]
    public void The_grayscale_plane_is_the_luma_of_the_rgb_plane()
    {
        RasterPage page = Page(HarnessPairs.ColourDelta, HarnessPairs.OracleFileName, 0);

        ReadOnlySpan<byte> rgb = page.Rgb.Span;
        ReadOnlySpan<byte> gray = page.Gray.Span;

        for (int pixel = 0; pixel < gray.Length; pixel++)
        {
            int at = pixel * 3;
            byte expected = (byte)Math.Round(
                (0.299 * rgb[at]) + (0.587 * rgb[at + 1]) + (0.114 * rgb[at + 2]),
                MidpointRounding.AwayFromZero);

            if (gray[pixel] != expected)
            {
                Assert.Fail(
                    $"pixel {pixel} is RGB({rgb[at]}, {rgb[at + 1]}, {rgb[at + 2]}), which FS-13 "
                    + $"§3 step 2 derives to {expected} and the plane carries {gray[pixel]}.");
            }
        }
    }

    /// <summary>
    /// A distinct-colour probe: the conditional-formatting fill the colour-delta pair paints is a
    /// known RGB triple, so its luma is known too.
    /// </summary>
    /// <remarks>
    /// The whole-plane check above would pass on a plane that was uniformly white, because white
    /// derives to white. This one names one pixel of one colour that is not grey and not white and
    /// says what it must be — 0.299·99 + 0.587·142 + 0.114·198 = 135.6, so 136.
    /// </remarks>
    [Fact]
    public void A_coloured_fill_derives_to_the_grey_level_its_own_channels_give()
    {
        HarnessPairs.CfOracleFill.Red.ShouldBe((byte)0x63);
        HarnessPairs.CfOracleFill.Green.ShouldBe((byte)0x8E);
        HarnessPairs.CfOracleFill.Blue.ShouldBe((byte)0xC6);

        RasterPage page = Page(HarnessPairs.ColourDelta, HarnessPairs.OracleFileName, 0);

        // Well inside the probe rectangle, so anti-aliasing at its edges cannot reach the sample.
        int x = RasterConstants.ToPixels(HarnessPairs.FieldLeftPt + (HarnessPairs.CfProbeWidthPt / 2));
        int y = RasterConstants.ToPixels(HarnessPairs.FieldTopPt + (HarnessPairs.CfProbeHeightPt / 2));
        int at = ((y * page.WidthPx) + x) * 3;

        page.Rgb.Span[at].ShouldBe(HarnessPairs.CfOracleFill.Red);
        page.Rgb.Span[at + 1].ShouldBe(HarnessPairs.CfOracleFill.Green);
        page.Rgb.Span[at + 2].ShouldBe(HarnessPairs.CfOracleFill.Blue);
        page.Gray.Span[(y * page.WidthPx) + x].ShouldBe((byte)136);
    }

    [Fact]
    public void An_unmarked_page_corner_is_white_in_both_planes()
    {
        RasterPage page = Page(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName, 0);

        // The bottom-right pixel. Every pair draws in the top two thirds of the page, so this one
        // is paper — and it is the corner the padding rule would overwrite, so knowing what an
        // unpadded page has there is what makes RasterPairingTests' assertion mean something.
        int at = (((page.HeightPx - 1) * page.WidthPx) + page.WidthPx - 1) * 3;

        page.Rgb.Span[at].ShouldBe((byte)255);
        page.Rgb.Span[at + 1].ShouldBe((byte)255);
        page.Rgb.Span[at + 2].ShouldBe((byte)255);
        page.Gray.Span[((page.HeightPx - 1) * page.WidthPx) + page.WidthPx - 1].ShouldBe((byte)255);
    }

    /// <summary>
    /// The two planes encode to the two PNG shapes FS-13 §3 step 2 names — 24-bit sRGB and 8-bit
    /// greyscale — read back out of each PNG's own IHDR.
    /// </summary>
    /// <remarks>
    /// The bit depth and colour type are the two fields a PNG states about itself, so "24-bit" and
    /// "8-bit grayscale" are checkable rather than a claim about intent. Bit depth 8 with colour
    /// type 2 is three 8-bit channels — 24 bits — and colour type 0 at bit depth 8 is one.
    /// </remarks>
    [Fact]
    public void The_two_planes_encode_to_a_24_bit_srgb_png_and_an_8_bit_grayscale_one()
    {
        RasterPage page = Page(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName, 0);

        byte[] rgb = PdfRaster.EncodePng(page.WidthPx, page.HeightPx, page.Rgb, SKColorType.Rgb888x);
        byte[] gray = PdfRaster.EncodePng(page.WidthPx, page.HeightPx, page.Gray, SKColorType.Gray8);

        rgb[IhdrBitDepth].ShouldBe((byte)8);
        rgb[IhdrColourType].ShouldBe(TrueColour);

        gray[IhdrBitDepth].ShouldBe((byte)8);
        gray[IhdrColourType].ShouldBe(Greyscale);
    }

    [Fact]
    public void A_plane_written_to_png_and_read_back_is_the_same_plane()
    {
        RasterPage page = Page(HarnessPairs.ColourDelta, HarnessPairs.OracleFileName, 0);

        PdfRaster
            .DecodePng(
                PdfRaster.EncodePng(page.WidthPx, page.HeightPx, page.Rgb, SKColorType.Rgb888x),
                SKColorType.Rgb888x)
            .ToArray()
            .ShouldBe(page.Rgb.ToArray());

        PdfRaster
            .DecodePng(
                PdfRaster.EncodePng(page.WidthPx, page.HeightPx, page.Gray, SKColorType.Gray8),
                SKColorType.Gray8)
            .ToArray()
            .ShouldBe(page.Gray.ToArray());
    }

    /// <summary>
    /// FS-13 §3 step 2's failure path, on bytes pdfium cannot open at all.
    /// </summary>
    /// <remarks>
    /// The document is named the way the run names it and the page is 1 — the first unit of work
    /// asked for and not delivered, which <see cref="Hrn.Rasterisation"/> records as the
    /// reading of a page-scoped template on a page-less failure.
    /// </remarks>
    [Fact]
    public void Bytes_that_are_not_a_pdf_are_hrn004_against_page_1()
    {
        RasterResult result = PdfRaster.Rasterise("not a PDF at all"u8.ToArray(), "corpus/public/PUB-0001/candidate.pdf");

        result.Ok.ShouldBeFalse();
        result.Document.ShouldBeNull();

        HarnessDiagnostic diagnostic = result.Diagnostic.ShouldNotBeNull();
        diagnostic.Code.Id.ShouldBe("HRN004");
        diagnostic.IsError.ShouldBeTrue();
        diagnostic.Line.ShouldBe(
            "HRN004: Rasterisation failed for corpus/public/PUB-0001/candidate.pdf page 1");
    }

    [Fact]
    public void An_empty_document_is_hrn004_and_not_a_zero_page_success()
    {
        RasterResult result = PdfRaster.Rasterise([], "runs/candidate.pdf");

        result.Ok.ShouldBeFalse();
        result.Diagnostic.ShouldNotBeNull().Code.Id.ShouldBe("HRN004");
    }

    /// <summary>
    /// A PDF truncated after its header — a container pdfium recognises and a body it cannot read.
    /// </summary>
    /// <remarks>
    /// The mirror of the not-a-PDF row, and the one that would pass if the failure detection keyed
    /// on the <c>%PDF</c> signature rather than on what pdfium says: these bytes have the signature
    /// and nothing else.
    /// </remarks>
    [Fact]
    public void A_pdf_truncated_to_its_header_is_hrn004()
    {
        byte[] committed = File.ReadAllBytes(
            HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName));

        RasterResult result = PdfRaster.Rasterise(committed[..64], "runs/truncated.pdf");

        result.Ok.ShouldBeFalse();
        result.Diagnostic.ShouldNotBeNull().Code.Id.ShouldBe("HRN004");
    }

    /// <summary>
    /// A cancelled token stops the rasterisation, which is where nearly all of step 2's time goes.
    /// </summary>
    /// <remarks>
    /// Asserted at the entry rather than mid-document, because a two-page fixture cannot be
    /// cancelled reliably between its pages — what the per-page
    /// <c>ThrowIfCancellationRequested</c> buys is that a hundred-page corpus file is interruptible,
    /// and the reachable proof of the same statement is that the token is read at all. It was not,
    /// before: <c>Rasterise</c> took no token.
    /// </remarks>
    [Fact]
    public void A_cancelled_token_stops_the_rasterisation()
    {
        byte[] pdf = File.ReadAllBytes(
            HarnessFixturePaths.FixtureFile(HarnessPairs.PageCountMismatch, HarnessPairs.OracleFileName));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(
            () => PdfRaster.Rasterise(pdf, "oracle.pdf", cancelled.Token));

        // And the same bytes rasterise clean with a live token, so the throw above is the
        // cancellation and not the document.
        PdfRaster.Rasterise(pdf, "oracle.pdf", CancellationToken.None).Diagnostic.ShouldBeNull();
    }

    /// <summary>
    /// One document rasterises to the same bytes every time — the premise the raster cache rests on.
    /// </summary>
    /// <remarks>
    /// <para>FS-13 §3's cache serves a stored raster in place of a fresh one, and every row in
    /// <c>RasterCacheTests</c> checks that what comes back is what was <em>put in</em>. That is the
    /// storage half. This is the other one: what was put in has to be what a second run would have
    /// produced, or a hit is not returning "the same rasters" but one arbitrary run's. Nothing else
    /// in this front asserts it, because every other row rasterises once — including the hit row,
    /// which compares the stored page against the miss's own in-memory result.</para>
    /// <para>Digests rather than a byte-by-byte comparison: a page of the committed geometry is
    /// 1275 × 1649 px, so the 24-bit plane is six megabytes and a failure message that tried to
    /// print the difference would be unreadable. Whether two digests agree is the whole of what
    /// this row has to say.</para>
    /// <para>The encoder is pinned in the same breath, as a consequence of the first half: the
    /// manifest records a SHA-256 per <em>encoded</em> plane, so an encoder that varied between
    /// runs would give an unchanged raster a fresh digest on every write — and
    /// <c>Matches</c> would then read a re-written entry as a plane whose bytes had moved.</para>
    /// </remarks>
    [Fact]
    public void Rasterising_one_document_twice_gives_the_same_bytes_both_times()
    {
        byte[] pdf = File.ReadAllBytes(
            HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName));

        RasterDocument first = PdfRaster.Rasterise(pdf, "oracle.pdf").Document.ShouldNotBeNull();
        RasterDocument second = PdfRaster.Rasterise(pdf, "oracle.pdf").Document.ShouldNotBeNull();

        second.PageCount.ShouldBe(first.PageCount);

        for (int index = 0; index < first.PageCount; index++)
        {
            RasterPage left = first.Pages[index];
            RasterPage right = second.Pages[index];
            string page = "page " + (index + 1);

            right.WidthPx.ShouldBe(left.WidthPx, page);
            right.HeightPx.ShouldBe(left.HeightPx, page);
            right.WidthPt.ShouldBe(left.WidthPt, page);
            right.HeightPt.ShouldBe(left.HeightPt, page);

            RasterCache.Sha256(right.Rgb.ToArray())
                .ShouldBe(RasterCache.Sha256(left.Rgb.ToArray()), page + " rgb");
            RasterCache.Sha256(right.Gray.ToArray())
                .ShouldBe(RasterCache.Sha256(left.Gray.ToArray()), page + " gray");

            RasterCache.Sha256(PdfRaster.EncodePng(right.WidthPx, right.HeightPx, right.Rgb, SKColorType.Rgb888x))
                .ShouldBe(
                    RasterCache.Sha256(PdfRaster.EncodePng(left.WidthPx, left.HeightPx, left.Rgb, SKColorType.Rgb888x)),
                    page + " rgb png");
            RasterCache.Sha256(PdfRaster.EncodePng(right.WidthPx, right.HeightPx, right.Gray, SKColorType.Gray8))
                .ShouldBe(
                    RasterCache.Sha256(PdfRaster.EncodePng(left.WidthPx, left.HeightPx, left.Gray, SKColorType.Gray8)),
                    page + " gray png");
        }
    }

    [Fact]
    public void Rasterise_refuses_a_null_document_or_a_null_name()
    {
        Should.Throw<ArgumentNullException>(() => PdfRaster.Rasterise(null!, "x.pdf"));
        Should.Throw<ArgumentNullException>(() => PdfRaster.Rasterise([], null!));
    }

    /// <summary>Rasterises one committed fixture document.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <param name="fileName">Which half.</param>
    /// <returns>The result.</returns>
    internal static RasterResult Rasterise(string fixtureId, string fileName)
    {
        string path = HarnessFixturePaths.FixtureFile(fixtureId, fileName);

        return PdfRaster.Rasterise(File.ReadAllBytes(path), HarnessFixturePaths.Relative(path));
    }

    /// <summary>One page of one committed fixture document.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <param name="fileName">Which half.</param>
    /// <param name="index">The 0-based page index.</param>
    /// <returns>The page.</returns>
    internal static RasterPage Page(string fixtureId, string fileName, int index)
    {
        RasterResult result = Rasterise(fixtureId, fileName);
        result.Diagnostic.ShouldBeNull(fixtureId + "/" + fileName);

        return result.Document.ShouldNotBeNull().Pages[index];
    }

    /// <summary>FS-13 §3's rasterisation step — the whole normative line.</summary>
    /// <returns>The line.</returns>
    private static string Step2()
    {
        string[] matches =
        [
            .. File.ReadAllText(HarnessFixturePaths.Fs13)
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Split('\n')
                .Where(static line => line.StartsWith("2. **Rasterise both PDFs at 150 dpi.**", StringComparison.Ordinal)),
        ];

        matches.Length.ShouldBe(
            1,
            "FS-13 §3 has " + matches.Length + " lines opening step 2, so an assertion about that "
            + "line would measure the wrong text, or nothing at all.");

        return matches[0];
    }
}
