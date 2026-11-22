namespace Rendlio.Harness.Pipeline;

/// <summary>
/// FS-13 §3 step 4's two PdfPig-derived region sources, read out of the ORACLE document: the
/// text-region masks and the table masks.
/// </summary>
/// <remarks>
/// <para><strong>The oracle, and only the oracle.</strong> Step 4 says "union of <em>oracle</em>
/// word bounding boxes" and "extracted from the <em>oracle</em> PDF content streams". A mask taken
/// from the candidate would move whenever the candidate did, so a word the candidate failed to draw
/// would simply have no region and the difference would go unmeasured — the mask has to be a
/// statement about what should be there.</para>
/// <para><strong>Two of FS-13's numbers, and one it does not state.</strong> The 1.5 pt inflation
/// and the 36 pt segment threshold are the FS's, verbatim. What a table mask's extent
/// <em>perpendicular</em> to its segment is, and how straight a segment has to be to count as
/// horizontal or vertical, FS-13 does not say; both are FS-13 <b>OPEN-21</b>, and the fallbacks that
/// row records are implemented here — the stroke's own width, and one raster pixel. Neither is a
/// number chosen to make a measurement come out: the first is the ink the segment actually puts on
/// the page, and the second is the smallest difference the 150 dpi rasters of FS-13 §3 step 2 can
/// represent at all.</para>
/// </remarks>
internal sealed class OracleRegionMasks : IRegionSource
{
    /// <summary>The name this source records itself under.</summary>
    internal const string SourceName = "oracle-masks";

    /// <summary>FS-13 §3 step 4: oracle word boxes are "inflated by 1.5 pt".</summary>
    internal const double TextInflationPt = 1.5;

    /// <summary>FS-13 §3 step 4: a table mask is a stroked segment "longer than 36 pt".</summary>
    internal const double TableSegmentMinimumPt = 36.0;

    /// <summary>
    /// One raster pixel, in points — <c>72/150 = 0.48 pt</c>.
    /// </summary>
    /// <remarks>
    /// Two unstated readings take this value, for one reason: it is the finest distinction the
    /// rasters exist in. A segment whose endpoints differ perpendicular by less than a pixel cannot
    /// be told from a straight one in the only images the metric is computed over, so that is where
    /// "horizontal" stops (FS-13 OPEN-21). And a PDF line width of 0 means "the thinnest line the
    /// device can draw" (ISO 32000-1 §8.4.3.2), which on this device is one pixel — so a hairline
    /// gets a mask one pixel thick rather than a mask of zero height that would enclose nothing.
    /// </remarks>
    internal static double RasterPixelPt => RasterConstants.PointsPerInch / RasterConstants.Dpi;

    private readonly byte[] oraclePdf;

    /// <summary>Reads masks out of one oracle document.</summary>
    /// <param name="oraclePdf">The oracle PDF's bytes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="oraclePdf"/> is null.</exception>
    internal OracleRegionMasks(byte[] oraclePdf)
    {
        ArgumentNullException.ThrowIfNull(oraclePdf);

        this.oraclePdf = oraclePdf;
    }

    /// <inheritdoc/>
    public string Name => SourceName;

    /// <inheritdoc/>
    public RegionSourceOutcome Collect(CancellationToken ct = default)
    {
        PdfTextResult read = PdfTextExtraction.Extract(oraclePdf, ct);

        if (read.Document is not { } document)
        {
            // An oracle whose text layer cannot be read has an unknown number of text regions, which
            // is not the same as none: recorded as unavailable rather than as an empty page.
            return RegionSourceOutcome.Unavailable(
                "the oracle document's text layer and paths could not be read — " + read.FailureReason);
        }

        List<ProbeRegion> regions = [];

        foreach (PdfTextPage page in document.Pages)
        {
            ct.ThrowIfCancellationRequested();

            foreach (PdfWordBox word in page.Words)
            {
                RectPt inflated = word.Bounds.Inflate(TextInflationPt);
                if (!inflated.IsEmpty)
                {
                    regions.Add(new ProbeRegion(page.Page, RegionKind.Text, inflated, SourceName));
                }
            }
        }

        foreach (PdfStrokePage page in document.Strokes)
        {
            ct.ThrowIfCancellationRequested();

            foreach (PdfStrokedSegment segment in page.Segments)
            {
                if (TableMask(segment) is { } mask)
                {
                    regions.Add(new ProbeRegion(page.Page, RegionKind.Table, mask, SourceName));
                }
            }
        }

        return RegionSourceOutcome.Found(regions);
    }

    /// <summary>
    /// The table mask one stroked segment contributes, or null when it is not one.
    /// </summary>
    /// <param name="segment">The segment.</param>
    /// <returns>The mask rectangle, in points, or null.</returns>
    /// <remarks>
    /// The rectangle is the segment's own bounding box grown by half the stroke width on each side
    /// of it — the area the stroke inks, and nothing more. FS-13 gives text regions an inflation and
    /// gives table masks none, so none is applied: extending the 1.5 pt to a rule it was not written
    /// for would widen every table mask by more than three raster pixels on each side and pull the
    /// cells' contents into a measurement about the rule.
    /// </remarks>
    internal static RectPt? TableMask(PdfStrokedSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);

        if (segment.LengthPt <= TableSegmentMinimumPt)
        {
            return null;
        }

        bool horizontal = segment.VerticalExtentPt < RasterPixelPt;
        bool vertical = segment.HorizontalExtentPt < RasterPixelPt;

        if (!horizontal && !vertical)
        {
            return null;
        }

        double half = (segment.LineWidthPt > 0.0 ? segment.LineWidthPt : RasterPixelPt) / 2.0;

        double left = Math.Min(segment.FromLeftPt, segment.ToLeftPt);
        double top = Math.Min(segment.FromTopPt, segment.ToTopPt);
        double width = segment.HorizontalExtentPt;
        double height = segment.VerticalExtentPt;

        // A segment that is within a pixel of both axes cannot happen: it would have to be shorter
        // than a pixel in both, and it is longer than 36 pt in at least one. The horizontal arm is
        // taken first so the branch is total either way.
        return horizontal
            ? new RectPt(left, top - half, width, height + (2.0 * half))
            : new RectPt(left - half, top, width + (2.0 * half), height);
    }
}
