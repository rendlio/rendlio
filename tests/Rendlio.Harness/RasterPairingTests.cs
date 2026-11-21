namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 2's last clause: unequal pixel extents are padded bottom/right with white, and the
/// media-box delta in points goes to the drift rule.
/// </summary>
public sealed class RasterPairingTests
{
    [Fact]
    public void A_pair_of_equal_pages_is_not_padded_and_carries_a_zero_delta()
    {
        RasterDocument document = Rasterised(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName);
        RasterDocument copy = Rasterised(HarnessPairs.IdenticalPair, HarnessPairs.CandidateFileName);

        IReadOnlyList<RasterPagePair> pairs = RasterPairing.Pair(document, copy);

        pairs.Count.ShouldBe(1);
        pairs[0].Page.ShouldBe(1);
        pairs[0].Delta.IsZero.ShouldBeTrue();
        pairs[0].Delta.WidthPt.ShouldBe(0.0);
        pairs[0].Delta.HeightPt.ShouldBe(0.0);

        // Same instance, not a padded copy: padding a page to its own extent would allocate two
        // planes to no end, on every page of every file in a 360-file nightly run.
        pairs[0].Oracle.ShouldBeSameAs(document.Pages[0]);
        pairs[0].Candidate.ShouldBeSameAs(copy.Pages[0]);

        // The two committed halves of this pair are byte-identical PDFs, so their grayscale planes
        // are byte-identical too — which is what makes the fixture's own `ssimPerPage: exactly 1.0`
        // reachable at all, and it is the strongest thing steps 2-3 can say about it.
        pairs[0].Candidate.Gray.ToArray().ShouldBe(pairs[0].Oracle.Gray.ToArray());
    }

    /// <summary>
    /// The padding rule, on a page shrunk by hand rather than by a second media box.
    /// </summary>
    /// <remarks>
    /// Every committed pair shares one media box (<see cref="HarnessPairs"/>), so no fixture
    /// exercises the padding clause and this row builds the smaller side itself: the oracle's own
    /// raster with 40 px taken off each dimension. That is the honest way round — a fixture pair
    /// with two page sizes would be an eleventh row of FS-13's Fixtures table and belongs to that
    /// table, not to a test that needed one.
    /// </remarks>
    [Fact]
    public void The_smaller_page_is_padded_bottom_right_with_white()
    {
        RasterPage full = PdfRasterTests.Page(HarnessPairs.ColourDelta, HarnessPairs.OracleFileName, 0);
        RasterPage small = Crop(full, full.WidthPx - 40, full.HeightPx - 40);

        RasterPage padded = RasterPairing.Pad(small, full.WidthPx, full.HeightPx);

        padded.WidthPx.ShouldBe(full.WidthPx);
        padded.HeightPx.ShouldBe(full.HeightPx);
        padded.Rgb.Length.ShouldBe(full.Rgb.Length);
        padded.Gray.Length.ShouldBe(full.Gray.Length);

        // The media box is unchanged: the page still describes the same paper, it is the raster
        // that grew. A padded page whose media box had grown would report a media-box delta of zero
        // for a pair that really does differ.
        padded.WidthPt.ShouldBe(small.WidthPt);
        padded.HeightPt.ShouldBe(small.HeightPt);

        // Top-left of the padded raster is the smaller page, pixel for pixel — which is what makes
        // "bottom/right" the padding that leaves shared content at shared coordinates.
        for (int row = 0; row < small.HeightPx; row++)
        {
            padded.Gray.Span.Slice(row * padded.WidthPx, small.WidthPx).ToArray()
                .ShouldBe(small.Gray.Span.Slice(row * small.WidthPx, small.WidthPx).ToArray(), "row " + row);
        }

        // The right band and the bottom band are white in both planes.
        for (int row = 0; row < padded.HeightPx; row++)
        {
            for (int column = small.WidthPx; column < padded.WidthPx; column++)
            {
                ShouldBeWhite(padded, row, column);
            }
        }

        for (int row = small.HeightPx; row < padded.HeightPx; row++)
        {
            for (int column = 0; column < padded.WidthPx; column++)
            {
                ShouldBeWhite(padded, row, column);
            }
        }
    }

    [Fact]
    public void Padding_to_the_pages_own_extent_returns_the_page()
    {
        RasterPage page = PdfRasterTests.Page(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName, 0);

        RasterPairing.Pad(page, page.WidthPx, page.HeightPx).ShouldBeSameAs(page);
    }

    [Fact]
    public void Padding_refuses_a_target_smaller_than_the_page()
    {
        RasterPage page = PdfRasterTests.Page(HarnessPairs.IdenticalPair, HarnessPairs.OracleFileName, 0);

        Should.Throw<ArgumentOutOfRangeException>(() => RasterPairing.Pad(page, page.WidthPx - 1, page.HeightPx));
        Should.Throw<ArgumentOutOfRangeException>(() => RasterPairing.Pad(page, page.WidthPx, page.HeightPx - 1));
    }

    /// <summary>
    /// The media-box delta is signed candidate-minus-oracle, in points — FS-13 §3 step 5e's own
    /// convention, because RUBRIC §2 makes the four page edges shared edges like any other.
    /// </summary>
    [Fact]
    public void The_media_box_delta_is_candidate_minus_oracle_in_points()
    {
        RasterPage oracle = Sized(612.0, 792.0, 1275, 1649);
        RasterPage candidate = Sized(595.0, 842.0, 1240, 1754);

        IReadOnlyList<RasterPagePair> pairs = RasterPairing.Pair(
            new RasterDocument([oracle]),
            new RasterDocument([candidate]));

        pairs[0].Delta.WidthPt.ShouldBe(-17.0);
        pairs[0].Delta.HeightPt.ShouldBe(50.0);
        pairs[0].Delta.IsZero.ShouldBeFalse();

        // Both halves are padded up to the union extent, so the comparison steps 4-5 run has one
        // grid — and the delta above is what tells the drift rule the pages were not the same size.
        pairs[0].Oracle.WidthPx.ShouldBe(1275);
        pairs[0].Oracle.HeightPx.ShouldBe(1754);
        pairs[0].Candidate.WidthPx.ShouldBe(1275);
        pairs[0].Candidate.HeightPx.ShouldBe(1754);
    }

    [Fact]
    public void Pairing_refuses_an_unequal_page_count()
    {
        RasterDocument oracle = Rasterised(HarnessPairs.PageCountMismatch, HarnessPairs.OracleFileName);
        RasterDocument candidate = Rasterised(HarnessPairs.PageCountMismatch, HarnessPairs.CandidateFileName);

        oracle.PageCount.ShouldBe(2);
        candidate.PageCount.ShouldBe(1);

        // FS-13 §3 step 3 makes that C-PAGE-COUNT and skips steps 4-5, so pairing the common prefix
        // would be quietly producing the input to steps the FS has said must not run.
        Should.Throw<ArgumentException>(() => RasterPairing.Pair(oracle, candidate));
    }

    [Fact]
    public void Pairing_refuses_a_null_document()
    {
        RasterDocument document = new([]);

        Should.Throw<ArgumentNullException>(() => RasterPairing.Pair(null!, document));
        Should.Throw<ArgumentNullException>(() => RasterPairing.Pair(document, null!));
        Should.Throw<ArgumentNullException>(() => RasterPairing.Pad(null!, 1, 1));
    }

    /// <summary>Asserts one pixel of a padded raster is white in both planes.</summary>
    /// <param name="page">The padded page.</param>
    /// <param name="row">Row index.</param>
    /// <param name="column">Column index.</param>
    private static void ShouldBeWhite(RasterPage page, int row, int column)
    {
        int pixel = (row * page.WidthPx) + column;
        int at = pixel * RasterConstants.RgbBytesPerPixel;

        if (page.Gray.Span[pixel] != RasterConstants.PadLuma
            || page.Rgb.Span[at] != 255
            || page.Rgb.Span[at + 1] != 255
            || page.Rgb.Span[at + 2] != 255)
        {
            Assert.Fail(
                $"padding at row {row}, column {column} is RGB({page.Rgb.Span[at]}, "
                + $"{page.Rgb.Span[at + 1]}, {page.Rgb.Span[at + 2]}) / grey {page.Gray.Span[pixel]}; "
                + "FS-13 §3 step 2 pads with white.");
        }
    }

    /// <summary>The top-left rectangle of a page, as a page in its own right.</summary>
    /// <param name="page">The source.</param>
    /// <param name="width">Target pixel width.</param>
    /// <param name="height">Target pixel height.</param>
    /// <returns>The cropped page, with a media box scaled to match.</returns>
    private static RasterPage Crop(RasterPage page, int width, int height)
    {
        byte[] rgb = new byte[width * height * RasterConstants.RgbBytesPerPixel];
        byte[] gray = new byte[width * height];

        for (int row = 0; row < height; row++)
        {
            page.Rgb.Span
                .Slice(row * page.WidthPx * RasterConstants.RgbBytesPerPixel, width * RasterConstants.RgbBytesPerPixel)
                .CopyTo(rgb.AsSpan(row * width * RasterConstants.RgbBytesPerPixel));
            page.Gray.Span
                .Slice(row * page.WidthPx, width)
                .CopyTo(gray.AsSpan(row * width));
        }

        return new RasterPage(
            width,
            height,
            width / RasterConstants.PixelsPerPoint,
            height / RasterConstants.PixelsPerPoint,
            rgb,
            gray);
    }

    /// <summary>A blank page of a stated media box and pixel extent.</summary>
    /// <param name="widthPt">Media-box width.</param>
    /// <param name="heightPt">Media-box height.</param>
    /// <param name="widthPx">Pixel width.</param>
    /// <param name="heightPx">Pixel height.</param>
    /// <returns>The page.</returns>
    private static RasterPage Sized(double widthPt, double heightPt, int widthPx, int heightPx) =>
        new(
            widthPx,
            heightPx,
            widthPt,
            heightPt,
            new byte[widthPx * heightPx * RasterConstants.RgbBytesPerPixel],
            new byte[widthPx * heightPx]);

    /// <summary>One committed fixture document, rasterised.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <param name="fileName">Which half.</param>
    /// <returns>The rasters.</returns>
    private static RasterDocument Rasterised(string fixtureId, string fileName)
    {
        RasterResult result = PdfRasterTests.Rasterise(fixtureId, fileName);
        result.Diagnostic.ShouldBeNull(fixtureId + "/" + fileName);

        return result.Document.ShouldNotBeNull();
    }
}
