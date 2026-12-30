namespace Rendlio.Harness.Pipeline;

/// <summary>
/// The media-box difference of one page pair, in points — FS-13 §3 step 2's input to the drift rule.
/// </summary>
/// <param name="Page">The 1-based page the pair sits on.</param>
/// <param name="WidthPt">Candidate width minus oracle width.</param>
/// <param name="HeightPt">Candidate height minus oracle height.</param>
/// <remarks>
/// <para><strong>Signed, and candidate-minus-oracle.</strong> FS-13 §3 step 5e defines every other
/// drift the same way round (<c>dx = candidate.left − oracle.left</c>), and the four page edges are
/// shared edges like any other (RUBRIC §2, §3.2 M1) — so a page-edge delta has to arrive in the
/// same sign convention as the deltas it is compared with, or a page 1 pt narrow and a page 1 pt
/// wide would be one number.</para>
/// <para><strong>Points, not pixels.</strong> The raster boundary is the only pixel domain in the
/// harness (<see cref="RasterConstants"/>); the drift rule's thresholds — 0.5 pt and 4.0 pt — are
/// in points, so this is where the conversion stops rather than one step further on.</para>
/// <para>Step 5e consumes this — <see cref="DiffPipeline.RunAsync"/> hands the per-page deltas to
/// <see cref="TextLayerDiff.Run"/>. Nothing in steps 1–3 turns it into a finding: which of
/// <c>M-EDGE-DRIFT</c> and <c>N-DRIFT</c> a delta earns is RUBRIC §3.2 M1 / §3.3 N2 applied to the
/// median over a cluster, and a page-edge cluster is one member — the classification is step 5's,
/// and deciding it here would be two places deciding one rule.</para>
/// </remarks>
internal sealed record MediaBoxDelta(int Page, double WidthPt, double HeightPt)
{
    /// <summary>Whether the two media boxes are the same size.</summary>
    internal bool IsZero => WidthPt == 0.0 && HeightPt == 0.0;
}

/// <summary>One page pair, padded to a common pixel extent and ready to compare.</summary>
/// <param name="Page">The 1-based page index the pair sits on.</param>
/// <param name="Oracle">The oracle page, padded if it was the smaller.</param>
/// <param name="Candidate">The candidate page, padded if it was the smaller.</param>
/// <param name="Delta">The media-box difference in points, for the drift rule.</param>
internal sealed record RasterPagePair(int Page, RasterPage Oracle, RasterPage Candidate, MediaBoxDelta Delta);

/// <summary>
/// FS-13 §3 step 2's last clause: "If a page pair differs in pixel dimensions, the smaller is padded
/// bottom/right with white before comparison and the media-box delta in points is fed to the drift
/// rule."
/// </summary>
/// <remarks>
/// <para><strong>Bottom/right, because the origin is top-left.</strong> FS-00 §6 puts the origin at
/// the top-left of the page, so padding at the bottom and the right leaves every pixel that exists
/// in both rasters at the same coordinate in both. Padding top/left instead would shift the whole
/// of the smaller page by the difference and turn a 1 pt media-box difference into a whole-page
/// drift finding.</para>
/// <para><strong>White, because that is what a blank page is.</strong> Step 2 says white and does
/// not say why; the reason it has to be *some* stated colour is that the padded band is compared
/// like any other region, and black padding would put an SSIM floor breach on every page pair whose
/// sizes differ by a pixel.</para>
/// <para><strong>Padding does not change the media-box delta.</strong> The delta is measured from
/// the two media boxes before either raster is padded — padding is what makes the pixel comparison
/// possible, and reading a delta off the padded rasters would report zero for every pair.</para>
/// </remarks>
internal static class RasterPairing
{
    /// <summary>
    /// Pairs two documents page by page, padding each pair to a common extent.
    /// </summary>
    /// <param name="oracle">The oracle document's rasters.</param>
    /// <param name="candidate">The candidate document's rasters.</param>
    /// <returns>One pair per page index, in document order.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <exception cref="ArgumentException">The two documents have different page counts.</exception>
    /// <remarks>
    /// Refuses a page-count mismatch rather than pairing what it can. FS-13 §3 step 3 makes an
    /// unequal count a <c>C-PAGE-COUNT</c> and skips steps 4–5, so a pairing that returned the
    /// common prefix would be producing the input to steps the FS has already said must not run —
    /// and would do it silently. <see cref="DiffPipeline"/> is the caller that applies step 3.
    /// </remarks>
    internal static IReadOnlyList<RasterPagePair> Pair(RasterDocument oracle, RasterDocument candidate)
    {
        ArgumentNullException.ThrowIfNull(oracle);
        ArgumentNullException.ThrowIfNull(candidate);

        if (oracle.PageCount != candidate.PageCount)
        {
            throw new ArgumentException(
                $"{oracle.PageCount} oracle pages against {candidate.PageCount} candidate pages. "
                    + "FS-13 §3 step 3 makes that C-PAGE-COUNT and skips steps 4-5, so there is "
                    + "nothing here to pair.",
                nameof(candidate));
        }

        var pairs = new OnDemandList<RasterPagePair>(oracle.PageCount, index =>
        {
            RasterPage left = oracle.Pages[index];
            RasterPage right = candidate.Pages[index];

            int width = Math.Max(left.WidthPx, right.WidthPx);
            int height = Math.Max(left.HeightPx, right.HeightPx);

            return new RasterPagePair(index + 1, Pad(left, width, height), Pad(right, width, height), Delta(oracle, candidate, index));
        });

        // Of a long document no page is kept: each pair is drawn when step 4 comes to it.
        return oracle.PageCount > RasterConstants.MaxPagesHeld ? pairs : [.. pairs];
    }

    /// <summary>Step 2's media-box deltas, page by page, without drawing one.</summary>
    /// <param name="oracle">Excel's document.</param>
    /// <param name="candidate">The engine's, of as many pages.</param>
    /// <returns>One delta to a page.</returns>
    internal static IReadOnlyList<MediaBoxDelta> Deltas(RasterDocument oracle, RasterDocument candidate) =>
        [.. Enumerable.Range(0, oracle.PageCount).Select(index => Delta(oracle, candidate, index))];

    private static MediaBoxDelta Delta(RasterDocument oracle, RasterDocument candidate, int index)
    {
        (double excelWidth, double excelHeight) = oracle.Size(index);
        (double width, double height) = candidate.Size(index);
        return new MediaBoxDelta(index + 1, width - excelWidth, height - excelHeight);
    }

    /// <summary>
    /// Pads one page's two planes bottom/right with white, up to a given extent.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="width">The target pixel width; never smaller than the page's own.</param>
    /// <param name="height">The target pixel height.</param>
    /// <returns>
    /// The page itself when it is already that size — padding a page to its own extent would copy
    /// two planes to no end — otherwise a padded copy. The media box is carried over unchanged:
    /// the page still describes the same paper, it is the raster that grew.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The target is smaller than the page.</exception>
    internal static RasterPage Pad(RasterPage page, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, page.WidthPx);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, page.HeightPx);

        if (width == page.WidthPx && height == page.HeightPx)
        {
            return page;
        }

        byte[] rgb = new byte[width * height * RasterConstants.RgbBytesPerPixel];
        byte[] gray = new byte[width * height];

        // The pad colour first, then the page over the top-left of it. Filling before copying is
        // what makes "bottom/right" true without a second loop over the two bands, and it is one
        // statement rather than an arithmetic that could get an edge wrong.
        //
        // Per channel rather than one Array.Fill: white's three channels happen to be equal, so a
        // single fill would produce the right bytes today and the wrong ones the moment the pad
        // colour were ever something else. The plane is R,G,B per pixel and it is written that way.
        for (int at = 0; at < rgb.Length; at += RasterConstants.RgbBytesPerPixel)
        {
            rgb[at + 0] = RasterConstants.PadColour.Red;
            rgb[at + 1] = RasterConstants.PadColour.Green;
            rgb[at + 2] = RasterConstants.PadColour.Blue;
        }

        Array.Fill(gray, RasterConstants.PadLuma);

        ReadOnlySpan<byte> sourceRgb = page.Rgb.Span;
        ReadOnlySpan<byte> sourceGray = page.Gray.Span;
        for (int row = 0; row < page.HeightPx; row++)
        {
            sourceRgb
                .Slice(row * page.WidthPx * RasterConstants.RgbBytesPerPixel, page.WidthPx * RasterConstants.RgbBytesPerPixel)
                .CopyTo(rgb.AsSpan(row * width * RasterConstants.RgbBytesPerPixel));

            sourceGray
                .Slice(row * page.WidthPx, page.WidthPx)
                .CopyTo(gray.AsSpan(row * width));
        }

        return page with { WidthPx = width, HeightPx = height, Rgb = rgb, Gray = gray };
    }
}
