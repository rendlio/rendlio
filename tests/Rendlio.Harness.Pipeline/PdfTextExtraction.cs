using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Graphics;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// One word of a PDF's text layer, as PdfPig groups it, in FS-00 §6's units.
/// </summary>
/// <param name="Text">
/// The word's characters exactly as the extractor produced them. <strong>Not normalised</strong> —
/// FS-13 §3 step 5a's NFC, whitespace collapsing and trimming are step 5's rules and belong to the
/// comparison, not to the reading. A component that normalised on the way out would leave step 4's
/// masks and step 5's tokens disagreeing about which characters a box contains.
/// </param>
/// <param name="Bounds">The word's bounding box, points, top-left origin.</param>
/// <param name="BaselineTopPt">
/// The baseline the word sits on, measured from the page's top edge — FS-13 §3 step 5a's line
/// grouping key and step 5e's <c>dy</c>.
/// </param>
internal sealed record PdfWordBox(string Text, RectPt Bounds, double BaselineTopPt);

/// <summary>One page of an extracted text layer.</summary>
/// <param name="Page">The 1-based page number.</param>
/// <param name="WidthPt">The page's width in points.</param>
/// <param name="HeightPt">The page's height in points — the flip that puts the origin top-left.</param>
/// <param name="Words">The words, in the order the extractor produced them.</param>
internal sealed record PdfTextPage(
    int Page,
    double WidthPt,
    double HeightPt,
    IReadOnlyList<PdfWordBox> Words);

/// <summary>One axis-aligned straight segment of a stroked path, in points, top-left origin.</summary>
/// <param name="FromLeftPt">The first endpoint's distance from the left edge.</param>
/// <param name="FromTopPt">The first endpoint's distance from the top edge.</param>
/// <param name="ToLeftPt">The second endpoint's distance from the left edge.</param>
/// <param name="ToTopPt">The second endpoint's distance from the top edge.</param>
/// <param name="LineWidthPt">
/// The stroke's width in points, as the graphics state had it when the path was painted.
/// </param>
internal sealed record PdfStrokedSegment(
    double FromLeftPt,
    double FromTopPt,
    double ToLeftPt,
    double ToTopPt,
    double LineWidthPt)
{
    /// <summary>The segment's length in points.</summary>
    internal double LengthPt => Math.Sqrt(
        ((ToLeftPt - FromLeftPt) * (ToLeftPt - FromLeftPt))
        + ((ToTopPt - FromTopPt) * (ToTopPt - FromTopPt)));

    /// <summary>How far the segment departs from horizontal, in points.</summary>
    internal double VerticalExtentPt => Math.Abs(ToTopPt - FromTopPt);

    /// <summary>How far it departs from vertical, in points.</summary>
    internal double HorizontalExtentPt => Math.Abs(ToLeftPt - FromLeftPt);
}

/// <summary>The stroked segments of one page.</summary>
/// <param name="Page">The 1-based page number.</param>
/// <param name="HeightPt">The page's height in points.</param>
/// <param name="Segments">Every straight segment of every stroked path, in content order.</param>
internal sealed record PdfStrokePage(int Page, double HeightPt, IReadOnlyList<PdfStrokedSegment> Segments);

/// <summary>A whole PDF, read.</summary>
/// <param name="Pages">The text layer, one entry per page in document order.</param>
/// <param name="Strokes">The stroked segments, one entry per page in document order.</param>
internal sealed record PdfTextDocument(
    IReadOnlyList<PdfTextPage> Pages,
    IReadOnlyList<PdfStrokePage> Strokes);

/// <summary>What one extraction produced: a document, or the reason there is none.</summary>
/// <param name="Document">The document, or null when PdfPig would not read it.</param>
/// <param name="FailureReason">Why not, in one clause, or null on success.</param>
internal sealed record PdfTextResult(PdfTextDocument? Document, string? FailureReason);

/// <summary>
/// The one PdfPig reading of a PDF this harness does.
/// </summary>
/// <remarks>
/// <para><strong>Shared between step 4 and step 5, on purpose.</strong> FS-13 §3 step 4's
/// text-region masks are "union of oracle word bounding boxes … (from step 5's PdfPig extraction of
/// the ORACLE pdf)" — the FS names the sharing itself. Two extractions of one document would be two
/// readings that could disagree about where a word is, and the mask that says a difference is
/// inside a word would then be measured against a token list that puts it outside one.</para>
/// <para><strong>Everything comes out in points on a top-left origin.</strong> A PDF's own user
/// space has its origin at the bottom left; FS-00 §6 puts this repo's at the top left, and the flip
/// happens here, once. Every consumer downstream — masks, drift, the raster mapping — is then in one
/// coordinate system, and <c>MinimalPdf</c> already writes its fixtures from the same one.</para>
/// <para><strong>Words, not letters.</strong> PdfPig's default word extractor is what FS-13 §3
/// step 5a's "words per page" means, and its boxes are what step 4 inflates. Letters are available
/// from the same reader if a later rule needs them; nothing here does, and a component that carried
/// every glyph of a thousand-page document would be paying for it on every run.</para>
/// <para><strong>Strokes come out of the same read.</strong> Step 4's table masks are "horizontal/
/// vertical stroked path segments longer than 36 pt extracted from the oracle PDF content streams
/// via PdfPig path enumeration", so the paths are read where the words are: one open of the
/// document, one traversal.</para>
/// </remarks>
internal static class PdfTextExtraction
{
    /// <summary>
    /// Reads a PDF's text layer and its stroked path segments.
    /// </summary>
    /// <param name="pdf">The document's bytes.</param>
    /// <param name="ct">Cancellation, observed once per page.</param>
    /// <returns>The document, or the reason PdfPig would not read it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static PdfTextResult Extract(byte[] pdf, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ct.ThrowIfCancellationRequested();

        try
        {
            using var document = PdfDocument.Open(pdf);

            var pages = new List<PdfTextPage>(document.NumberOfPages);
            var strokes = new List<PdfStrokePage>(document.NumberOfPages);

            for (int number = 1; number <= document.NumberOfPages; number++)
            {
                ct.ThrowIfCancellationRequested();

                Page page = document.GetPage(number);
                pages.Add(new PdfTextPage(number, page.Width, page.Height, Words(page)));
                strokes.Add(new PdfStrokePage(number, page.Height, Segments(page)));
            }

            return new PdfTextResult(new PdfTextDocument(pages, strokes), null);
        }
        catch (Exception exception) when (IsExtractionFailure(exception))
        {
            // The failure belongs to the document, not to this code — the same distinction
            // PdfRaster.IsRasterFailure draws, and for the same reason: an OutOfMemoryException or a
            // missing assembly is the apparatus failing and must not be reported as a property of
            // the file.
            return new PdfTextResult(null, "PdfPig could not read it: " + exception.Message);
        }
    }

    /// <summary>One page's words, flipped into FS-00 §6's coordinate system.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The words.</returns>
    private static List<PdfWordBox> Words(Page page)
    {
        var words = new List<PdfWordBox>();

        foreach (Word word in page.GetWords())
        {
            PdfRectangle box = word.BoundingBox;

            // The baseline of the word's first letter. PdfPig reports a per-letter baseline and a
            // word's letters share one for horizontal text; the first is taken rather than an
            // average so that a word is placed where its reading starts, which is the anchor
            // FS-13 §3 step 5e's dy is measured against.
            double baseline = word.Letters.Count > 0
                ? page.Height - word.Letters[0].StartBaseLine.Y
                : page.Height - box.Bottom;

            words.Add(new PdfWordBox(
                word.Text,
                new RectPt(box.Left, page.Height - box.Top, box.Width, box.Height),
                baseline));
        }

        return words;
    }

    /// <summary>One page's stroked straight segments, flipped into FS-00 §6's coordinate system.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The segments, in content order.</returns>
    /// <remarks>
    /// <para>Only <em>stroked</em> paths are walked: FS-13 §3 step 4 says so, and it is the
    /// distinction the two fixture rows that paint large rectangles rely on —
    /// <c>MinimalPdf</c> writes them with <c>re … f</c> and the content stream contains no stroking
    /// operator at all, so neither field is a table mask however long its edges are.</para>
    /// <para>A closed subpath contributes its closing segment too. PdfPig models
    /// <c>h</c> as a <c>Close</c> command carrying no endpoints, so the walk keeps the subpath's
    /// start point and closes against it; a stroked rectangle whose fourth side went unread would
    /// lose one rule of every table drawn as one path.</para>
    /// <para>Curves are skipped. "Horizontal/vertical … segments" is a statement about straight
    /// lines, and a Bézier flattened into some number of chords would make the 36 pt threshold a
    /// property of the flattening tolerance.</para>
    /// </remarks>
    private static List<PdfStrokedSegment> Segments(Page page)
    {
        var segments = new List<PdfStrokedSegment>();

        foreach (PdfPath path in page.Paths.Where(static path => path.IsStroked))
        {
            foreach (PdfSubpath subpath in path)
            {
                PdfPoint? start = null;
                PdfPoint? current = null;

                foreach (PdfSubpath.IPathCommand command in subpath.Commands)
                {
                    switch (command)
                    {
                        case PdfSubpath.Move move:
                            start = move.Location;
                            current = move.Location;
                            break;

                        case PdfSubpath.Line line:
                            start ??= line.From;
                            current = line.To;
                            segments.Add(Segment(page, line.From, line.To, path.LineWidth));
                            break;

                        case PdfSubpath.Close:
                            if (start is { } origin && current is { } end)
                            {
                                segments.Add(Segment(page, end, origin, path.LineWidth));
                            }

                            current = start;
                            break;

                        default:
                            // A curve. The 36 pt rule is about straight segments, and every
                            // straight one carries its own From and To — so nothing is lost by not
                            // tracking a curve's end point here. What a curve does do is move the
                            // pen, so the running position is dropped rather than left stale: a
                            // Close after a curve would otherwise draw a segment from wherever the
                            // last line ended, which is not where the subpath is.
                            current = null;
                            break;
                    }
                }
            }
        }

        return segments;
    }

    /// <summary>Builds one segment, flipping both endpoints.</summary>
    /// <param name="page">The page, for the height the flip needs.</param>
    /// <param name="from">The first endpoint, in PDF user space.</param>
    /// <param name="to">The second endpoint.</param>
    /// <param name="lineWidth">The stroke width, in points.</param>
    /// <returns>The segment.</returns>
    private static PdfStrokedSegment Segment(Page page, PdfPoint from, PdfPoint to, double lineWidth) =>
        new(from.X, page.Height - from.Y, to.X, page.Height - to.Y, lineWidth);

    /// <summary>
    /// Whether an exception out of PdfPig is a statement about the document rather than about this
    /// code.
    /// </summary>
    /// <param name="exception">What was thrown.</param>
    /// <returns><see langword="true"/> when the document is at fault.</returns>
    private static bool IsExtractionFailure(Exception exception) => exception
        is PdfDocumentFormatException
        or ArgumentException
        or InvalidOperationException
        or NotSupportedException;
}
