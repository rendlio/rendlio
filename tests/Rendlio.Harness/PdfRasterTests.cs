using System.Globalization;
using System.Text;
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

    /// <summary>
    /// The budget is the largest plane this front can address, and the derivation is asserted rather
    /// than the literal (FS-13 <c>OPEN-36</c>).
    /// </summary>
    /// <remarks>
    /// The number alone would be a constant restating itself. What the budget has to be true of is
    /// that a page at it still fits the <c>byte[]</c> the read path allocates at four bytes per
    /// pixel, and that one pixel more does not — so both sides of the boundary are measured against
    /// <see cref="Array.MaxLength"/> and not against the constant being pinned.
    /// </remarks>
    [Fact]
    public void The_page_budget_is_the_largest_plane_the_read_path_can_address()
    {
        ((long)RasterConstants.MaxPagePixels * 4).ShouldBeLessThanOrEqualTo(Array.MaxLength);
        (((long)RasterConstants.MaxPagePixels + 1) * 4).ShouldBeGreaterThan(Array.MaxLength);

        // And it is a ceiling nothing a corpus normally holds goes near: a letter page at 150 dpi is
        // 1275 x 1650 px, some two hundred and fifty times inside it, so the guard below cannot be
        // refusing ordinary documents.
        RasterConstants.PagePixels(HarnessPairs.PageWidthPt, HarnessPairs.PageHeightPt)
            .ShouldBeLessThan(RasterConstants.MaxPagePixels / 100.0);
    }

    /// <summary>
    /// The extent is computed as a product that does not overflow, which is the half a pair of
    /// <see cref="RasterConstants.ToPixels"/> calls would get wrong.
    /// </summary>
    /// <remarks>
    /// 14400 pt is the largest page dimension ISO 32000-1 Annex C.2 admits. Its two axes are 30000 px
    /// each — comfortably inside an <see langword="int"/> — and their product is 900 million, which
    /// is over the budget. An arithmetic that multiplied the two <see langword="int"/> pixel counts
    /// would be inside <see langword="int"/> here and would not be for a page four times the area,
    /// so the width and the height are each in range while the thing being range-checked is not.
    /// </remarks>
    [Fact]
    public void The_pixel_extent_of_the_largest_page_a_pdf_may_declare_is_over_the_budget()
    {
        RasterConstants.ToPixels(MaxMediaBoxPt).ShouldBe(30000);

        RasterConstants.PagePixels(MaxMediaBoxPt, MaxMediaBoxPt).ShouldBe(900_000_000);
        RasterConstants.PagePixels(MaxMediaBoxPt, MaxMediaBoxPt)
            .ShouldBeGreaterThan(RasterConstants.MaxPagePixels);
    }

    /// <summary>
    /// A page past the budget is HRN023 and the document is not measured — never HRN004, and never a
    /// band (FS-13 <c>OPEN-36</c>).
    /// </summary>
    /// <remarks>
    /// <para><strong>This is the escape that ended a full-corpus run.</strong> <c>PDFtoImage</c>
    /// 5.1.1 answers a page it cannot allocate with a bare <c>System.Exception("Unable to allocate
    /// pixels for the bitmap.")</c> out of <c>PdfDocument.RenderSubset</c>, and a bare
    /// <c>Exception</c> is not a type <c>IsRasterFailure</c> can admit without admitting a missing
    /// native beside it — so it left step 2 unhandled, and on the 360-entry public mirror it took
    /// every id after the sixtieth with it. The guard reads the media box pdfium has already
    /// reported, which is why nothing is allocated to discover this.</para>
    /// <para><strong>And the code matters as much as the survival.</strong> HRN004 means pdfium
    /// returned an error, and step 2 reads that as band D with a <c>C-RENDER-FAIL</c> — a verdict
    /// about a render. Scoring a page this harness cannot hold as band D would publish an apparatus
    /// ceiling as a fidelity result, and on the oracle side as one against Excel.</para>
    /// </remarks>
    [Fact]
    public void A_page_past_the_budget_is_hrn023_and_the_document_is_not_measured()
    {
        RasterResult result = PdfRaster.Rasterise(
            OnePageDocument(MaxMediaBoxPt, MaxMediaBoxPt),
            "corpus/public/PUB-0060/candidate.pdf");

        result.Ok.ShouldBeFalse();
        result.Document.ShouldBeNull();

        HarnessDiagnostic diagnostic = result.Diagnostic.ShouldNotBeNull();
        diagnostic.Code.Id.ShouldBe("HRN023");
        diagnostic.IsError.ShouldBeTrue();
        diagnostic.Line.ShouldBe(
            "HRN023: Raster budget exceeded for corpus/public/PUB-0060/candidate.pdf page 1: "
                + "30000 x 30000 px exceed the "
                + RasterConstants.MaxPagePixels.ToString(CultureInfo.InvariantCulture)
                + "-pixel page budget");

        // The half HRN004 has no shape for, and the reason a second code exists rather than a second
        // message: a caller has to be able to tell "not measured" from "measured, band D".
        string why = result.NotMeasured.ShouldNotBeNull();
        why.ShouldContain("OPEN-36");
        why.ShouldContain("14400 x 14400 pt");
        why.ShouldContain("no score.json is emitted");
    }

    /// <summary>
    /// The synthetic document the guard refuses is one pdfium opens and reports a page size for, so
    /// the row above measures the guard and not a malformed file.
    /// </summary>
    /// <remarks>
    /// Without this the assertion would pass identically if <see cref="OnePageDocument"/> produced
    /// bytes pdfium rejected — the refusal would be HRN004 for the wrong reason, and a guard that
    /// had been deleted would still redden nothing. The control is the same bytes with a media box
    /// inside the budget: pdfium opens it, reports its size, and step 2 rasterises it.
    /// </remarks>
    [Fact]
    public void The_same_document_inside_the_budget_rasterises()
    {
        RasterResult result = PdfRaster.Rasterise(
            OnePageDocument(HarnessPairs.PageWidthPt, HarnessPairs.PageHeightPt),
            "runs/synthetic.pdf");

        result.Diagnostic.ShouldBeNull();

        RasterPage page = result.Document.ShouldNotBeNull().Pages.ShouldHaveSingleItem();
        page.WidthPt.ShouldBe(HarnessPairs.PageWidthPt, tolerance: 0.001);
        page.HeightPt.ShouldBe(HarnessPairs.PageHeightPt, tolerance: 0.001);
    }

    /// <summary>
    /// The budget is read over <em>every</em> page, and the refusal names the first page that is
    /// over it rather than page 1 (FS-13 <c>OPEN-36</c>).
    /// </summary>
    /// <remarks>
    /// <para><strong>Every row above is single-page, and a single-page document cannot tell these
    /// two apart from the guard as written.</strong> A guard that read only <c>widthsPt[0]</c> would
    /// satisfy all of them and would let this document through to the allocator — which is the
    /// measured 2026-12-04 escape itself, arriving on page 2 instead of page 1. A refusal that
    /// reported a hard-coded page 1 would satisfy them too, and would send an operator to the wrong
    /// page of the file it names.</para>
    /// <para>The first page is ordinary and is deliberately the larger <em>document's</em> first:
    /// what the guard has to do here is decline the document, so page 1's own raster — which is
    /// inside the budget and would have come out — must not be in the result either. The pre-pass
    /// is what makes that true, and <c>Document</c> being null is how it is seen.</para>
    /// </remarks>
    [Fact]
    public void The_budget_is_read_over_every_page_and_the_refusal_names_the_first_one_over_it()
    {
        RasterResult result = PdfRaster.Rasterise(
            TwoPageDocument(HarnessPairs.PageWidthPt, MaxMediaBoxPt),
            "corpus/public/PUB-0289/oracle.pdf");

        result.Ok.ShouldBeFalse();

        // Not page 1, which is inside the budget, and not "no page" either.
        HarnessDiagnostic diagnostic = result.Diagnostic.ShouldNotBeNull();
        diagnostic.Code.Id.ShouldBe("HRN023");
        diagnostic.Line.ShouldBe(
            "HRN023: Raster budget exceeded for corpus/public/PUB-0289/oracle.pdf page 2: "
                + "30000 x 30000 px exceed the "
                + RasterConstants.MaxPagePixels.ToString(CultureInfo.InvariantCulture)
                + "-pixel page budget");

        result.NotMeasured.ShouldNotBeNull().ShouldContain("page 2 of");

        // THE HALF THE MESSAGE CANNOT SHOW: page 1 was inside the budget and is still not here. The
        // document is refused whole, so the pages before the offending one are never rasterised.
        result.Document.ShouldBeNull();
    }

    /// <summary>
    /// The largest page dimension ISO 32000-1 Annex C.2 admits, in points: 200 inches.
    /// </summary>
    private const double MaxMediaBoxPt = 14400;

    /// <summary>A one-page PDF with the given media box and nothing drawn on it.</summary>
    /// <param name="widthPt">The media-box width in points.</param>
    /// <param name="heightPt">Its height.</param>
    /// <returns>The document's bytes.</returns>
    /// <remarks>
    /// <see cref="MinimalPdf"/> and not a committed pair under <c>spec/fixtures/HARNESS/</c>,
    /// because what the two rows above vary is the media box and nothing else: one needs a page no
    /// workbook produces and the other needs the same document with that one number changed, and two
    /// committed files would leave "the same document" as a claim about bytes nobody re-reads. The
    /// writer is the one the committed pairs themselves are written with, so these bytes are a PDF
    /// by the same construction they are.
    /// </remarks>
    private static byte[] OnePageDocument(double widthPt, double heightPt) =>
        MinimalPdf.Write(new MinimalPdfDocument(widthPt, heightPt, [], [MinimalPdfPage.OfText()]));

    /// <summary>A two-page PDF whose two pages carry different media boxes.</summary>
    /// <param name="firstSidePt">The first page's media box, square, in points.</param>
    /// <param name="secondSidePt">The second page's.</param>
    /// <returns>The document's bytes.</returns>
    /// <remarks>
    /// <para>Hand-written rather than through <see cref="MinimalPdf"/>, which every other row here
    /// uses: <c>MinimalPdfDocument</c> carries ONE media box for the whole document, so it cannot
    /// express the only thing this document varies. Widening it was the alternative and is the wrong
    /// trade — <c>HarnessFixtureRegeneration</c> re-derives all twenty committed fixture PDFs
    /// through that writer on every run and compares the bytes, so a new field there puts those
    /// twenty at risk for the sake of one test document.</para>
    /// <para>Four objects and no content streams, because the guard reads a page size and nothing
    /// else: pdfium reports one off the media box alone. It is the same shape
    /// <c>SyntheticRepo.OversizedPdf</c> drives the verb-level row with, at two pages.</para>
    /// </remarks>
    private static byte[] TwoPageDocument(double firstSidePt, double secondSidePt)
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            PageObject(firstSidePt),
            PageObject(secondSidePt),
        ];

        var document = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>(objects.Length);

        for (int number = 1; number <= objects.Length; number++)
        {
            offsets.Add(document.Length);
            document.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{objects[number - 1]}\nendobj\n");
        }

        int startxref = document.Length;
        document.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n");

        // Twenty bytes per entry, which ISO 32000-1 §7.5.4 fixes: ten digits, a space, five digits,
        // a space, the type, and a two-byte end-of-line.
        document.Append("0000000000 65535 f \n");
        foreach (int offset in offsets)
        {
            document.Append(CultureInfo.InvariantCulture, $"{offset:0000000000} 00000 n \n");
        }

        document.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\n");
        document.Append(CultureInfo.InvariantCulture, $"startxref\n{startxref}\n%%EOF\n");

        // ASCII, so a character offset above is a byte offset in the cross-reference table.
        return Encoding.ASCII.GetBytes(document.ToString());
    }

    /// <summary>One square page dictionary, parented to the page tree at object 2.</summary>
    /// <param name="sidePt">The media box's side in points.</param>
    /// <returns>The dictionary.</returns>
    private static string PageObject(double sidePt)
    {
        string side = sidePt.ToString("0.####", CultureInfo.InvariantCulture);

        return "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + side + " " + side
            + "] /Resources << >> >>";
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
