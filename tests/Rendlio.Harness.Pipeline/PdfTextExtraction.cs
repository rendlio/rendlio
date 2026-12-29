using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Exceptions;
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

/// <summary>
/// One whitespace-free run of one word's letters — what FS-13 §3 step 5a normalises into a token.
/// </summary>
/// <param name="Text">
/// The run's characters exactly as the extractor produced them, <strong>not normalised</strong>, for
/// <see cref="PdfWordBox.Text"/>'s reason.
/// </param>
/// <param name="PenLeftPt">
/// Where the run's first glyph was placed: the x of its start baseline, in points from the page's
/// left edge. The pen position rather than the ink's left edge, because step 5e clusters left edges
/// at 0.5 pt and a glyph's left side bearing is a property of the face — under the very font
/// substitution step 5e is measuring, an ink-left cluster would drift for a reason that is not the
/// layout's.
/// </param>
/// <param name="BaselineTopPt">The run's baseline, from the page's top edge — step 5e's <c>dy</c>.</param>
/// <param name="InkBounds">The union of the run's glyph boxes, points, top-left origin.</param>
/// <remarks>
/// <strong>Why a run and not a word.</strong> RUBRIC §2 makes a token whitespace-delimited, and
/// PdfPig's word extractor does not: a no-break space inside <c>1&#160;234,56</c> comes back as one
/// <see cref="PdfWordBox"/> holding two tokens. Splitting on the string afterwards would give both
/// halves the whole word's left edge and baseline, which puts a phantom member in a 0.5 pt column
/// cluster; splitting on the letters is the only place the second half's own geometry exists. That
/// split is done here rather than in step 5 because it needs the letters, and letters are what this
/// reader deliberately does not retain — see <see cref="PdfTextExtraction"/>.
/// </remarks>
internal sealed record PdfWordRun(string Text, double PenLeftPt, double BaselineTopPt, RectPt InkBounds)
{
    /// <summary>
    /// Each letter's own box, on page 1 only and empty elsewhere: FS-13 §3.2 looks for them on the raster of
    /// the first page, and a document may have thousands more.
    /// </summary>
    internal LetterBoxes Letters { get; init; } = LetterBoxes.None;

    /// <summary>Whether the run stands turned on the page, by any angle; its first letter says so.</summary>
    internal bool Turned { get; init; }
}

/// <summary>The boxes of a run's letters, in reading order. Two of them are equal when their boxes are.</summary>
/// <param name="Boxes">The boxes, points, top-left origin.</param>
internal sealed record LetterBoxes(IReadOnlyList<RectPt> Boxes)
{
    /// <summary>No boxes: every page after the first.</summary>
    internal static LetterBoxes None { get; } = new([]);

    /// <inheritdoc/>
    public bool Equals(LetterBoxes? other) => other is not null && Boxes.SequenceEqual(other.Boxes);

    /// <inheritdoc/>
    public override int GetHashCode() => Boxes.Count;
}

/// <summary>One page of an extracted text layer.</summary>
/// <param name="Page">The 1-based page number.</param>
/// <param name="WidthPt">The page's width in points.</param>
/// <param name="HeightPt">The page's height in points — the flip that puts the origin top-left.</param>
/// <param name="Words">The words, in the order the extractor produced them.</param>
/// <param name="Runs">
/// The same text as whitespace-free runs, in the same order — FS-13 §3 step 5a's input. Usually one
/// per entry of <paramref name="Words"/> and never fewer; a word the extractor kept a space inside
/// yields more.
/// </param>
internal sealed record PdfTextPage(
    int Page,
    double WidthPt,
    double HeightPt,
    IReadOnlyList<PdfWordBox> Words,
    IReadOnlyList<PdfWordRun> Runs);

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
/// The one PdfPig reader of a PDF this harness has.
/// </summary>
/// <remarks>
/// <para><strong>Shared between step 4 and step 5, on purpose.</strong> FS-13 §3 step 4's
/// text-region masks are "union of oracle word bounding boxes … (from step 5's PdfPig extraction of
/// the ORACLE pdf)" — the FS names the sharing itself. Two <em>readers</em> of one document would be
/// two answers about where a word is, and the mask that says a difference is inside a word would
/// then be measured against a token list that puts it outside one. This is the one reader, and it is
/// a pure function of the bytes, so the two steps cannot get different answers.</para>
/// <para><strong>What is shared is this reader, not yet one read.</strong>
/// <see cref="OracleRegionMasks"/> and <c>TextLayer.Extract</c> each call <see cref="Extract"/> for
/// themselves, so a run that does step 5 and then step 4 parses the oracle twice. That costs a
/// second parse and cannot cost a wrong answer — which is why the paragraph above is about readers
/// and not about opens. Sharing the read as well is <c>RE-1069</c>, and it belongs with the step-6
/// wiring: it needs a region source built from an already-read document rather than from bytes, and
/// a decision about carrying a whole document's word boxes for the length of a run.</para>
/// <para><strong>Everything comes out in points on a top-left origin.</strong> A PDF's own user
/// space has its origin at the bottom left; FS-00 §6 puts this repo's at the top left, and the flip
/// happens here, once. Every consumer downstream — masks, drift, the raster mapping — is then in one
/// coordinate system, and <c>MinimalPdf</c> already writes its fixtures from the same one.</para>
/// <para><strong>Words, not letters — still.</strong> PdfPig's default word extractor is what FS-13
/// §3 step 5a's "words per page" means, and its boxes are what step 4 inflates. Letters are the one
/// thing this reader will not hand out: a component that carried every glyph of a thousand-page
/// document would be paying for it on every run. Step 5a is the later rule that needs them, and it
/// gets what it needs rather than what it asked for — the letters are walked here, once, and what
/// survives the walk is <see cref="PdfWordRun"/>, which is bounded by the token count and not by the
/// glyph count. A step 5 that opened the file a second time to see the letters would be a second
/// reader of one document, which is the thing the first paragraph rules out — so the split happens
/// inside this walk rather than after it, and no caller ever needs a <c>PdfDocument.Open</c> of its
/// own.</para>
/// <para><strong>Strokes come out of the same read.</strong> Step 4's table masks are "horizontal/
/// vertical stroked path segments longer than 36 pt extracted from the oracle PDF content streams
/// via PdfPig path enumeration", so the paths are read where the words are: one open of the
/// document, one traversal.</para>
/// </remarks>
internal static class PdfTextExtraction
{
    /// <summary>
    /// The gate every read below takes, so that no two of them are inside PdfPig at once.
    /// </summary>
    /// <remarks>
    /// <para><strong>PdfPig 0.1.15 carries state that outlives a document, and RE-1096 is what
    /// that costs.</strong> Measured: a cold process, N threads released together on a barrier, each
    /// holding its <em>own</em> copy of the bytes and opening its <em>own</em>
    /// <see cref="PdfDocument"/> over <c>spec/fixtures/HARNESS/harness-identical-pair/oracle.pdf</c>
    /// — 965 bytes, one page, one font, the Standard-14 <c>/Helvetica</c> — failed three times in
    /// about two hundred cold processes at 48–64 threads on a 24-core box, and never once below 32.
    /// Every failure was the line RE-1096 reports: <c>InvalidOperationException: Could not find the
    /// font with name /F1 in the resource store. It has not been loaded yet.</c> Those threads
    /// shared no byte array and no document, so what the failure names is neither this reader's
    /// state nor the caller's. It is PdfPig's own, and two callers must not be inside it at once.
    /// </para>
    /// <para><strong>Which structure loses the race is NOT established, and the gate does not rest
    /// on it.</strong> The three obvious candidates were measured and none of them explains it, so
    /// they are recorded here as closed rather than left for the next reader to redo.
    /// <c>Standard14.Standard14Cache</c> is not lazily grown at all — 39 entries before a first read
    /// and 39 after. <c>CMapCache.Cache</c> is untouched by this document: 0 and 0.
    /// <c>OperatorToken.PooledNames</c> <em>is</em> lazily grown — one read adds exactly the five
    /// operators this fixture uses and the trailer's, <c>Tj Tm f rg trailer</c>, to a starting 22 —
    /// but interning through its factory from 32 threads, 4 000 distinct keys each, faulted in none
    /// of 12 cold processes. Whatever the losing write is, it is somewhere the same scan did not
    /// classify, and finding it would change nothing here: the remedy for shared state a caller
    /// cannot reach is to stop being two callers.</para>
    /// <para><strong>Which is why it only ever showed under a whole-suite run.</strong> Only the
    /// <em>first</em> reads of a process are exposed — afterwards whatever is lazily built is built,
    /// and later readers only read it. A run under <c>--filter</c> is one assembly's cold start with
    /// few threads live, and RE-1096 never reproduced there in three tries; a solution-wide run is
    /// every assembly's cold start at once under heavy oversubscription, and it reddened about one
    /// whole-suite run in four. The concurrency is xUnit's — it runs collections in parallel — and
    /// nothing in this pipeline or in <c>harness</c> reads two documents at once.</para>
    /// <para><strong>A gate rather than a prime.</strong> Priming whatever is lazily built, once,
    /// before any concurrency, would close the same window — but only for what the priming document
    /// happens to touch, and the paragraph above is the measurement of how little that is known to
    /// be. It would also have to be guaranteed to run before every reader. A gate is indifferent to
    /// what PdfPig builds next, and it costs this repository nothing it spends: an extraction is
    /// milliseconds, <c>harness</c> reads one document at a time, and the readers that contend are
    /// independent tests rather than one run's own work.</para>
    /// <para><strong>What it does not cover, and why that is still the whole of RE-1096.</strong>
    /// The only <c>PdfDocument.Open</c> calls in this tree outside <see cref="Read"/> are three
    /// private helpers in <c>tests/Rendlio.Harness</c>, which read committed fixture bytes through a
    /// document of their own. Those are assertions about what a fixture contains rather than a
    /// second reader of a pipeline document — the first paragraph of this type's own remark is
    /// untouched by them — but they reach the same process-wide state around this gate, and each
    /// holds its document open across a whole test body, so taking the gate is not the edit they
    /// need. Filed as its own item, with the three helpers, their call-site counts and the shapes
    /// worth measuring.</para>
    /// <para><strong>How much of that is pinned, exactly.</strong>
    /// <c>PdfReaderReachabilityTests</c> asserts the load-bearing half — the <c>harness</c> binary's
    /// reference graph does not contain <c>Rendlio.Harness</c>, so those three helpers are not
    /// reachable from the tool at all — and that this reader's type lands in this assembly. It does
    /// not, and nothing else does, pin the <em>absence</em> of a second <c>PdfDocument.Open</c>
    /// added inside <c>Rendlio.Harness.Pipeline</c>, <c>Rendlio.Harness.Cli</c> or
    /// <c>Rendlio.Harness.Cli.Tests</c>: today there is none — checked, twice, across the whole
    /// tree — but a new one would go around this gate and no row would redden. That residue is
    /// unpinned on purpose rather than by oversight: guarding it wants a census of every
    /// <c>PdfDocument.Open</c> in the gated assemblies, which is a mechanism of its own and has a
    /// false-positive problem this very paragraph creates — the method is named in prose here, in
    /// the README and in the reachability suite, so a source sweep has to tell a call from a
    /// sentence. It is not something this remark can make true by asserting it.</para>
    /// </remarks>
    internal static Lock Gate { get; } = new();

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

        // Both checks above are outside the gate deliberately: neither looks at the document, and a
        // refusal that had to queue behind somebody else's parse would make the cost of being told
        // "null" a property of what another thread was doing.
        lock (Gate)
        {
            return Read(pdf, ct);
        }
    }

    /// <summary>One read, with <see cref="Gate"/> already held.</summary>
    /// <param name="pdf">The document's bytes.</param>
    /// <param name="ct">Cancellation, observed once per page.</param>
    /// <returns>The document, or the reason PdfPig would not read it.</returns>
    private static PdfTextResult Read(byte[] pdf, CancellationToken ct)
    {
        try
        {
            using var document = PdfDocument.Open(pdf);

            var pages = new List<PdfTextPage>(document.NumberOfPages);
            var strokes = new List<PdfStrokePage>(document.NumberOfPages);

            for (int number = 1; number <= document.NumberOfPages; number++)
            {
                ct.ThrowIfCancellationRequested();

                Page page = document.GetPage(number);
                (List<PdfWordBox> words, List<PdfWordRun> runs) = Walk(page);
                pages.Add(new PdfTextPage(number, page.Width, page.Height, words, runs));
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
            return new PdfTextResult(null, Describe(exception));
        }
    }

    /// <summary>
    /// One page's words and whitespace-free runs, flipped into FS-00 §6's coordinate system.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>The words step 4 inflates, and the runs step 5a normalises.</returns>
    /// <remarks>
    /// One traversal for both. <c>Page.GetWords</c> runs the word extractor over the page's letters
    /// on every call, so asking it twice would cost the extraction twice and — worse — leave two
    /// lists that a later change could make disagree about how many words the page holds.
    /// </remarks>
    private static (List<PdfWordBox> Words, List<PdfWordRun> Runs) Walk(Page page)
    {
        var words = new List<PdfWordBox>();
        var runs = new List<PdfWordRun>();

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

            Split(page, word, runs);
        }

        return (words, runs);
    }

    /// <summary>Appends one word's whitespace-free runs.</summary>
    /// <param name="page">The page, for the height the flip needs.</param>
    /// <param name="word">The extractor's word.</param>
    /// <param name="runs">The page's runs so far.</param>
    /// <remarks>
    /// A letter whose own value is whitespace closes the run it follows. The test is on the letter's
    /// value rather than on the word's string because a <c>/ToUnicode</c> CMap can map one glyph to
    /// several characters, and it is the glyph that carries the geometry.
    /// </remarks>
    private static void Split(Page page, Word word, List<PdfWordRun> runs)
    {
        List<Letter> run = [];

        foreach (Letter letter in word.Letters)
        {
            if (letter.Value.Length > 0 && letter.Value.All(char.IsWhiteSpace))
            {
                Emit(page, run, runs);
                run.Clear();
                continue;
            }

            run.Add(letter);
        }

        Emit(page, run, runs);
    }

    /// <summary>Appends one finished run, or nothing when it is empty.</summary>
    /// <param name="page">The page, for the height the flip needs.</param>
    /// <param name="run">The run's letters.</param>
    /// <param name="runs">The page's runs so far.</param>
    private static void Emit(Page page, List<Letter> run, List<PdfWordRun> runs)
    {
        if (run.Count == 0)
        {
            return;
        }

        // Letter.BoundingBox is PdfPig's "box surrounding the visible glyph as it appears on the
        // page" — the ink, descenders included. GlyphRectangleLoose is the alternative and is
        // deliberately not taken: it is the same for every glyph of a face, so a box built from it
        // would measure the font's ascent and descent rather than what was drawn.
        double inkLeft = run.Min(static letter => letter.BoundingBox.Left);
        double inkRight = run.Max(static letter => letter.BoundingBox.Right);
        double inkBottom = run.Min(static letter => letter.BoundingBox.Bottom);
        double inkTop = run.Max(static letter => letter.BoundingBox.Top);

        runs.Add(new PdfWordRun(
            string.Concat(run.Select(static letter => letter.Value)),
            run[0].StartBaseLine.X,
            page.Height - run[0].StartBaseLine.Y,
            new RectPt(
                inkLeft,
                page.Height - inkTop,
                Math.Max(0.0, inkRight - inkLeft),
                Math.Max(0.0, inkTop - inkBottom)))
        {
            Turned = run[0].TextOrientation != TextOrientation.Horizontal,
            Letters = page.Number != 1
                ? LetterBoxes.None
                : new LetterBoxes(
                [
                    .. run.Select(letter => new RectPt(
                        letter.BoundingBox.Left,
                        page.Height - letter.BoundingBox.Top,
                        Math.Max(0.0, letter.BoundingBox.Width),
                        Math.Max(0.0, letter.BoundingBox.Height))),
                ]),
        });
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
    /// <remarks>
    /// <para>The same shape, and the same argument, as <c>PdfRaster.IsRasterFailure</c> one step
    /// earlier. PdfPig 0.1.15 declares three exceptions of its own and gives them no common base —
    /// <c>PdfDocumentFormatException</c>, <c>PdfDocumentEncryptedException</c> and
    /// <c>PdfDocumentStackDepthException</c> all derive straight from <see cref="Exception"/> — so
    /// they are listed. Four framework exceptions are added because the reader reaches its own
    /// argument validation before its parser on bytes that are not a PDF, because a truncated
    /// document runs out of stream, because an unsupported filter or security handler is a property
    /// of the document, and because <see cref="string.Normalize(System.Text.NormalizationForm)"/>
    /// throws <see cref="ArgumentException"/> on invalid Unicode — an unpaired surrogate out of a
    /// broken <c>/ToUnicode</c> is precisely that, and FS-13 §3 step 5a normalises what this reader
    /// hands it.</para>
    /// <para>Deliberately <em>not</em> a bare <c>catch (Exception)</c>, for the reason
    /// <c>PdfRaster</c> gives: an <see cref="OutOfMemoryException"/> is the apparatus failing and
    /// FS-13 §4.2 calls that an infrastructure error rather than a result about a file. Nor does it
    /// catch <see cref="OperationCanceledException"/>, which is the caller's own answer coming back.
    /// <see cref="IndexOutOfRangeException"/> is not an <see cref="ArgumentException"/>, so a real
    /// indexing bug in the walks above still surfaces as one.</para>
    /// <para><strong>One guard, two consumers.</strong> Step 4 reports a refusal as a region source
    /// it could not collect (<c>HRN013</c>) and step 5 as a text layer it could not measure
    /// (<c>HRN015</c>); both consequences are read off <see cref="PdfTextResult.FailureReason"/>, so
    /// a document either is readable for both steps or is readable for neither. A second list of
    /// exception types beside this one is the arrangement in which a file is a fidelity result to
    /// one step and an apparatus failure to the other.</para>
    /// </remarks>
    private static bool IsExtractionFailure(Exception exception) => exception
        is PdfDocumentFormatException
        or PdfDocumentEncryptedException
        or PdfDocumentStackDepthException
        or ArgumentException
        or InvalidOperationException
        or NotSupportedException
        or EndOfStreamException;

    /// <summary>
    /// The reader's refusal, on one line: the exception's type and its message.
    /// </summary>
    /// <param name="exception">What the reader threw.</param>
    /// <returns>The reason <c>HRN013</c> and <c>HRN015</c> carry.</returns>
    /// <remarks>
    /// The type name is kept because the message alone does not say which of the reader's refusals
    /// it was, and FS-13 OPEN-22's discovery task asks for exactly that. Flattened to one line
    /// because an HRN is a line: a reader's message with a newline in it would break the log into
    /// two diagnostics, one of them anonymous. Both consumers frame it themselves — "text extraction
    /// failed for {id}", "the oracle document's text layer and paths could not be read" — so this
    /// says only why, and no third sentence repeats them.
    /// </remarks>
    private static string Describe(Exception exception) => string.Join(
        ' ',
        (exception.GetType().Name + ": " + exception.Message)
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
