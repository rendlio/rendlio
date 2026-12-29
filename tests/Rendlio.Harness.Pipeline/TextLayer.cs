using System.Globalization;
using System.Text;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// One token of one page's text layer, after FS-13 §3 step 5a's normalisation.
/// </summary>
/// <param name="Page">The 1-based page.</param>
/// <param name="Line">
/// The 0-based line the token belongs to, top to bottom — step 5a's baseline grouping at
/// <see cref="TextLayer.BaselineTolerancePt"/>.
/// </param>
/// <param name="Text">
/// The normalised text: NFC, internal whitespace runs collapsed to one space, trimmed. Never empty
/// and never contains a space — RUBRIC §2 makes a token whitespace-delimited, so a normalised word
/// that still held one is two tokens.
/// </param>
/// <param name="LeftPt">
/// The token's left edge: the x at which its first glyph is placed, in points from the page's left
/// edge. FS-13 §3 step 5e clusters oracle left-edges at 0.5 pt, so which x this is matters — see
/// <see cref="TextLayer"/>.
/// </param>
/// <param name="BaselineTopPt">
/// The token's baseline, in points from the page's <em>top</em> edge (FS-00 §6). Step 5e's
/// <c>dy</c> and step 5a's line grouping are both measured on this.
/// </param>
/// <param name="Box">
/// The union of the token's glyph boxes. Evidence for FS-13 §3.1's <c>TextDiff.OracleBox</c>, and
/// the input to step 4's text-region masks — FS-13 §3 step 4 takes them "from step 5's PdfPig
/// extraction of the ORACLE pdf", which is this.
/// </param>
internal sealed record NormalisedToken(
    int Page,
    int Line,
    string Text,
    double LeftPt,
    double BaselineTopPt,
    RectPt Box)
{
    /// <summary>RUBRIC §2: a token containing at least one ASCII digit after normalisation.</summary>
    internal bool IsNumeric => TextNormalisation.IsNumeric(Text);

    /// <summary>Each letter's own box, on page 1 only (<see cref="PdfWordRun.Letters"/>).</summary>
    internal LetterBoxes Letters { get; init; } = LetterBoxes.None;

    /// <summary>Whether it stands turned on the page (<see cref="PdfWordRun.Turned"/>).</summary>
    internal bool Turned { get; init; }

    /// <summary>The token, spelled invariantly for a diagnostic.</summary>
    /// <returns>The text and where it sits.</returns>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"'{Text}' p{Page} line {Line} at ({LeftPt:0.###}, {BaselineTopPt:0.###})");
}

/// <summary>One page's normalised text layer.</summary>
/// <param name="Page">The 1-based page.</param>
/// <param name="WidthPt">The media box's width.</param>
/// <param name="HeightPt">The media box's height.</param>
/// <param name="Tokens">
/// The page's tokens in FS-13 §3 step 5a's order: lines top-to-bottom, tokens left-to-right within
/// a line. This is the sequence step 5b aligns.
/// </param>
internal sealed record PageText(int Page, double WidthPt, double HeightPt, IReadOnlyList<NormalisedToken> Tokens)
{
    /// <summary>How many lines the page's tokens occupy.</summary>
    internal int LineCount => Tokens.Count == 0 ? 0 : Tokens[^1].Line + 1;

    /// <summary>The token texts, in order — step 5b's input.</summary>
    internal IReadOnlyList<string> Texts => [.. Tokens.Select(static token => token.Text)];
}

/// <summary>
/// One page whose extraction order FS-13 OPEN-3 has not decided — the documented fallback's
/// deviation note.
/// </summary>
/// <param name="Page">The 1-based page.</param>
/// <param name="Reason">What was observed, in one clause.</param>
/// <remarks>
/// OPEN-3 is "text-diff ordering normalisation for RTL and wrapped/hyphenated text", and its
/// discovery task needs the oracle rig. Until it is decided, step 5a runs the FS rule as written
/// and records this beside the result, so a page whose order may be wrong is never scored silently.
/// <see cref="Hrn.TextOrder"/> is how it leaves the run.
/// </remarks>
internal sealed record TextOrderAnomaly(int Page, string Reason);

/// <summary>One document's normalised text layer, page by page.</summary>
/// <param name="Pages">One entry per page, in document order.</param>
/// <param name="Anomalies">
/// The pages whose ordering FS-13 OPEN-3 leaves undecided. Empty for a document with no
/// bidirectional control characters, no strong right-to-left script and no private-use characters.
/// </param>
internal sealed record DocumentText(IReadOnlyList<PageText> Pages, IReadOnlyList<TextOrderAnomaly> Anomalies)
{
    /// <summary>How many pages the document has.</summary>
    internal int PageCount => Pages.Count;

    /// <summary>
    /// Why the reader refused the document, or null when it read — FS-13 OPEN-22's fallback.
    /// </summary>
    /// <remarks>
    /// Document-scoped rather than page-scoped, deliberately. A page that <em>threw</em> and a page
    /// that holds no text are the same value once the pages are a list, and the second is FS-13 §3
    /// step 5c's garble rule — a CRITICAL. So a document whose reader refused any part of it is not
    /// measured at all, and <see cref="Pages"/> is empty rather than short.
    /// </remarks>
    internal string? Unreadable { get; init; }

    /// <summary>Whether the text layer was read. False only on OPEN-22's fallback path.</summary>
    internal bool Readable => Unreadable is null;
}

/// <summary>
/// FS-13 §3 step 5a's normalisation, and RUBRIC §2's two predicates over the result.
/// </summary>
/// <remarks>
/// <para><strong>Ordinal throughout, and nothing here reads a culture.</strong> Unicode
/// normalisation and <see cref="char.IsWhiteSpace(char)"/> are properties of the code points, not
/// of a locale; the repo's CA1304/1305/1307/1309/1310/1311 analyzers are errors and this file
/// passes them by having no culture-sensitive call in it at all. That is not bookkeeping: this code
/// runs on a Windows box and on the Linux runner, whose ICU builds differ
/// (<c>docs/DEVELOPMENT.md</c> §6 row 3), and a token boundary that moved between them would
/// make one corpus score two ways.</para>
/// <para><strong>Whitespace includes U+00A0, and that is what makes the number rows robust.</strong>
/// The fr-FR grouping separator in <c>1&#160;234,56</c> is a no-break space, and whether a PDF
/// reader hands that back as one word or two is the reader's decision rather than the FS's. Because
/// normalisation collapses <em>any</em> whitespace run and RUBRIC §2 makes a token
/// whitespace-delimited, both readings produce the same two tokens — so
/// <c>spec/fixtures/HARNESS/harness-number-typo</c> classifies the same way whichever PdfPig does.
/// </para>
/// </remarks>
internal static class TextNormalisation
{
    /// <summary>The one separator a normalised string may contain.</summary>
    internal const char Space = ' ';

    /// <summary>
    /// FS-13 §3 step 5c's garble threshold: "&gt; 20% of characters are U+FFFD or private-use".
    /// </summary>
    internal const double GarbleThreshold = 0.20;

    /// <summary>The replacement character a broken CMap produces.</summary>
    internal const char Replacement = '\uFFFD';

    /// <summary>
    /// Normalises one extracted string: Unicode NFC, internal whitespace runs collapsed to one
    /// space, trimmed.
    /// </summary>
    /// <param name="text">The reader's string.</param>
    /// <returns>The normalised string, possibly empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <remarks>
    /// One pass. Leading whitespace never opens a space because nothing has been written yet, and
    /// trailing whitespace never closes one because the pending space is only flushed by a
    /// non-whitespace character — so the trim is the collapse's own arithmetic rather than a second
    /// call over the result.
    /// </remarks>
    internal static string Normalise(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        string composed = text.IsNormalized(NormalizationForm.FormC)
            ? text
            : text.Normalize(NormalizationForm.FormC);

        var normalised = new StringBuilder(composed.Length);
        bool pending = false;
        foreach (char character in composed)
        {
            if (char.IsWhiteSpace(character))
            {
                pending = normalised.Length > 0;
                continue;
            }

            if (pending)
            {
                normalised.Append(Space);
                pending = false;
            }

            normalised.Append(character);
        }

        return normalised.ToString();
    }

    /// <summary>
    /// RUBRIC §2: "a token containing at least one ASCII digit after normalisation".
    /// </summary>
    /// <param name="token">A normalised token.</param>
    /// <returns>Whether it is a numeric token.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is null.</exception>
    /// <remarks>
    /// ASCII digits only, exactly as written. A token of Arabic-Indic digits is not a numeric token
    /// under this rule; widening it would be this front deciding a question RUBRIC §2 has answered.
    /// </remarks>
    internal static bool IsNumeric(string token)
    {
        ArgumentNullException.ThrowIfNull(token);

        return token.Any(char.IsAsciiDigit);
    }

    /// <summary>
    /// The fraction of a token's characters that are U+FFFD or private-use.
    /// </summary>
    /// <param name="token">A normalised token.</param>
    /// <returns>The fraction, 0 for an empty token.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is null.</exception>
    /// <remarks>
    /// Counted in runes rather than in UTF-16 code units, so a private-use character from plane 15
    /// or 16 counts once and is recognised at all: <see cref="char.GetUnicodeCategory(char)"/> over
    /// a surrogate reports <see cref="System.Globalization.UnicodeCategory.Surrogate"/> and would
    /// miss every supplementary-plane PUA code point — which is where a font's own private
    /// encoding usually lands.
    /// </remarks>
    internal static double GarbleRatio(string token)
    {
        ArgumentNullException.ThrowIfNull(token);

        int total = 0;
        int garbled = 0;
        foreach (Rune rune in token.EnumerateRunes())
        {
            total++;
            if (rune.Value == Replacement || Rune.GetUnicodeCategory(rune) == UnicodeCategory.PrivateUse)
            {
                garbled++;
            }
        }

        return total == 0 ? 0.0 : garbled / (double)total;
    }

    /// <summary>
    /// FS-13 §3 step 5c's garble rule over one candidate token.
    /// </summary>
    /// <param name="token">A normalised candidate token.</param>
    /// <returns>Whether more than 20% of its characters are U+FFFD or private-use.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is null.</exception>
    internal static bool IsGarbled(string token) => GarbleRatio(token) > GarbleThreshold;
}

/// <summary>
/// FS-13 §3 step 5a: the ordered, normalised text layer of one PDF, read with PdfPig.
/// </summary>
/// <remarks>
/// <para><strong>One extraction, two consumers.</strong> FS-13 §3 step 4 builds its text-region
/// masks "from step 5's PdfPig extraction of the ORACLE pdf", so the oracle side of this is step
/// 4's input as well as step 5's. It is one component rather than two readers of one file: two
/// extractions that disagreed about which glyphs make a word would put a step-4 mask somewhere no
/// step-5 token is.</para>
/// <para><strong>What a token's left edge is, and why it is not the ink.</strong>
/// <see cref="NormalisedToken.LeftPt"/> is the x at which the token's first glyph is
/// <em>placed</em> — the pen origin — and not the left of its inked box. Step 5e forms a column
/// edge line from oracle left-edges within 0.5 pt of each other, and a glyph's ink starts at its
/// own left side bearing: over Helvetica's <c>R</c>, <c>N</c>, <c>S</c> and <c>E</c> those bearings
/// span 0.42 pt at 10 pt, so a column of four words that share an origin exactly would be clustered
/// by their bearings rather than by the grid. The pen origin is also what a laid-out cell's text
/// origin is, which is the thing FS-13 §3 step 5e is measuring the drift of.</para>
/// <para><strong>Lines are anchored, not chained.</strong> Step 5a groups by baseline "with 2.0 pt
/// tolerance" and does not say tolerance to <em>what</em>. Single-linkage would chain: a hundred
/// tokens each 0.1 pt below the last would be one line spanning 10 pt. So a line's tolerance is
/// measured against the baseline of its first token, which bounds a line at 2.0 pt whatever the
/// page holds. Ties in baseline and left edge keep the reader's own order, so one document
/// extracts one way.</para>
/// <para><strong>OPEN-3 rides on the anomaly list.</strong> The FS rule is run as written for RTL,
/// wrapped and hyphenated text, because the rule that would replace it needs 10 probe fixtures
/// exported on the rig. What this front owes until then is that such a page is never scored
/// silently: <see cref="Anomaly"/> detects the characters whose order the rule may get wrong and
/// the pipeline records an <c>HRN014</c> against the page.</para>
/// </remarks>
internal static class TextLayer
{
    /// <summary>FS-13 §3 step 5a's baseline grouping tolerance, in points.</summary>
    internal const double BaselineTolerancePt = 2.0;

    /// <summary>
    /// The bidirectional formatting characters whose presence makes visual order a question —
    /// LRM, RLM, ALM, the LRE/RLE/PDF/LRO/RLO embeddings and the LRI/RLI/FSI/PDI isolates.
    /// </summary>
    private static readonly char[] BidiControls =
    [
        '\u200E', '\u200F', '\u061C',
        '\u202A', '\u202B', '\u202C', '\u202D', '\u202E',
        '\u2066', '\u2067', '\u2068', '\u2069',
    ];

    /// <summary>
    /// The blocks of strongly right-to-left script, as inclusive code-point ranges.
    /// </summary>
    /// <remarks>
    /// .NET exposes no bidirectional class, so the blocks are listed. They are the ones the Unicode
    /// character database gives class <c>R</c> or <c>AL</c> throughout: Hebrew, Arabic, Syriac,
    /// Thaana, NKo, Samaritan, Mandaic, Hanifi Rohingya and Adlam, plus the Arabic and Hebrew
    /// presentation forms a PDF's own encoding often carries. A page holding any of them is a page
    /// OPEN-3 is about.
    /// </remarks>
    private static readonly (int From, int To)[] RightToLeftBlocks =
    [
        (0x0590, 0x05FF), // Hebrew
        (0x0600, 0x06FF), // Arabic
        (0x0700, 0x074F), // Syriac
        (0x0750, 0x077F), // Arabic Supplement
        (0x0780, 0x07BF), // Thaana
        (0x07C0, 0x07FF), // NKo
        (0x0800, 0x083F), // Samaritan
        (0x0840, 0x085F), // Mandaic
        (0x0860, 0x08FF), // Syriac Supplement, Arabic Extended-A/B
        (0x10D00, 0x10D3F), // Hanifi Rohingya
        (0x1E900, 0x1E95F), // Adlam
        (0xFB1D, 0xFB4F), // Hebrew presentation forms
        (0xFB50, 0xFDFF), // Arabic presentation forms-A
        (0xFE70, 0xFEFF), // Arabic presentation forms-B
    ];

    /// <summary>
    /// Extracts and normalises the text layer of one PDF.
    /// </summary>
    /// <param name="pdf">The document's bytes.</param>
    /// <param name="ct">Cancellation, observed once per page.</param>
    /// <returns>
    /// The normalised extraction, or — where the reader refused the document — an empty one whose
    /// <see cref="DocumentText.Unreadable"/> carries the reason. Never an exception out of step 5:
    /// FS-13 OPEN-22's documented fallback.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    /// <remarks>
    /// <para><strong>The document is read by <see cref="PdfTextExtraction"/> and by nothing else.</strong>
    /// FS-13 §3 step 4 builds its text-region masks "from step 5's PdfPig extraction of the ORACLE
    /// pdf", so the FS names the sharing; what this method adds is step 5a's rules — NFC, whitespace
    /// collapsing, baseline grouping, ordering — over the runs that reader already produced. A second
    /// <c>PdfDocument.Open</c> here would be a second opinion about where a word is, and step 4's
    /// mask would then be measured against a token list that disagrees with it.</para>
    /// <para><strong>Reaching this point proves only that pdfium opened the document.</strong> Step
    /// 2's rasteriser is the more lenient of the two parsers in this pipeline, so "rasterises, will
    /// not extract" is a case that survives step 3 and arrives here — and for a corpus that will
    /// hold competitor renders (FS-13 OPEN-6) beside Excel's own exports it is not hypothetical.
    /// Unguarded, that is an exception out of <see cref="DiffPipeline.RunAsync"/>: no finding, no
    /// diagnostic, no band, and one file kills the run.</para>
    /// <para><strong><c>ParsingOptions.SkipMissingFonts</c> is deliberately not set.</strong> PdfPig
    /// documents it as the switch that "will prevent the library throwing where the source PDF has
    /// some corrupted text", which is exactly the trade this front must not take: it converts a loud
    /// refusal into a quiet partial extraction, and a partial extraction is indistinguishable from
    /// missing content — which step 5c reports as a CRITICAL against the engine. A refusal recorded
    /// as <c>HRN015</c> costs a run; a silent short read costs a wrong verdict. OPEN-22 carries the
    /// question of whether a corpus that meets this often should read leniently instead.</para>
    /// </remarks>
    internal static DocumentText Extract(byte[] pdf, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ct.ThrowIfCancellationRequested();

        PdfTextResult read = PdfTextExtraction.Extract(pdf, ct);

        if (read.Document is not { } document)
        {
            // The refusal is document-scoped, never page-scoped: a page that threw must not be
            // mistakeable for a page with no text, which is step 5c's garble rule and a CRITICAL.
            return new DocumentText([], [])
            {
                Unreadable = read.FailureReason ?? "the reader produced no document and gave no reason",
            };
        }

        var pages = new List<PageText>(document.Pages.Count);
        List<TextOrderAnomaly> anomalies = [];

        foreach (PdfTextPage extracted in document.Pages)
        {
            ct.ThrowIfCancellationRequested();

            PageText page = ReadPage(extracted);
            pages.Add(page);

            if (Anomaly(page) is { } reason)
            {
                anomalies.Add(new TextOrderAnomaly(extracted.Page, reason));
            }
        }

        return new DocumentText(pages, anomalies);
    }

    /// <summary>
    /// The OPEN-3 deviation note one page earns, or null when its order is not in question.
    /// </summary>
    /// <param name="page">The page's normalised tokens.</param>
    /// <returns>The reason, or null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is null.</exception>
    /// <remarks>
    /// U+FFFD is deliberately not one of the triggers: a replacement character is a broken
    /// <c>/ToUnicode</c>, which step 5c already classifies as <c>C-GARBLED</c>, and it says nothing
    /// about the order the tokens came out in. Private-use characters do — a font's private
    /// encoding is exactly the case where a reader's idea of a word boundary is its own.
    /// </remarks>
    internal static string? Anomaly(PageText page)
    {
        ArgumentNullException.ThrowIfNull(page);

        bool bidi = false;
        bool rightToLeft = false;
        bool privateUse = false;

        foreach (NormalisedToken token in page.Tokens)
        {
            foreach (Rune rune in token.Text.EnumerateRunes())
            {
                bidi |= rune.Value <= char.MaxValue && Array.IndexOf(BidiControls, (char)rune.Value) >= 0;
                rightToLeft |= IsRightToLeft(rune);
                privateUse |= Rune.GetUnicodeCategory(rune) == UnicodeCategory.PrivateUse;
            }
        }

        List<string> observed = [];
        if (bidi)
        {
            observed.Add("bidirectional control characters");
        }

        if (rightToLeft)
        {
            observed.Add("right-to-left script");
        }

        if (privateUse)
        {
            observed.Add("private-use characters");
        }

        return observed.Count == 0 ? null : string.Join(" and ", observed);
    }

    /// <summary>Whether a rune belongs to a strongly right-to-left block.</summary>
    /// <param name="rune">The rune.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsRightToLeft(Rune rune)
    {
        foreach ((int from, int to) in RightToLeftBlocks)
        {
            if (rune.Value >= from && rune.Value <= to)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Normalises and orders one already-extracted page.</summary>
    /// <param name="page">The reader's page.</param>
    /// <returns>The normalised page.</returns>
    private static PageText ReadPage(PdfTextPage page)
    {
        List<NormalisedToken> unordered = [];
        foreach (PdfWordRun run in page.Runs)
        {
            unordered.AddRange(Tokens(run, page.Page));
        }

        // Lines by baseline, top to bottom; then left to right inside a line. The secondary key is
        // already applied here so that the anchor a line takes is the leftmost token on it, which
        // makes the grouping a function of the page rather than of the reader's emission order.
        List<NormalisedToken> ordered =
        [
            .. unordered
                .OrderBy(static token => token.BaselineTopPt)
                .ThenBy(static token => token.LeftPt),
        ];

        List<NormalisedToken> lines = [];
        int line = -1;
        double anchor = 0.0;
        List<NormalisedToken> current = [];

        foreach (NormalisedToken token in ordered)
        {
            if (line < 0 || token.BaselineTopPt - anchor > BaselineTolerancePt)
            {
                Flush(lines, current);
                current = [];
                line++;
                anchor = token.BaselineTopPt;
            }

            current.Add(token with { Line = line });
        }

        Flush(lines, current);

        return new PageText(page.Page, page.WidthPt, page.HeightPt, lines);
    }

    /// <summary>Appends one finished line's tokens, left to right.</summary>
    /// <param name="lines">The page's tokens so far.</param>
    /// <param name="current">The line's tokens, empty before the first line opens.</param>
    private static void Flush(List<NormalisedToken> lines, List<NormalisedToken> current)
    {
        if (current.Count == 0)
        {
            return;
        }

        lines.AddRange(current.OrderBy(static token => token.LeftPt));
    }

    /// <summary>The tokens one extracted run normalises to, carrying the run's own geometry.</summary>
    /// <param name="run">The reader's whitespace-free run.</param>
    /// <param name="page">The 1-based page.</param>
    /// <returns>The tokens, in the run's own order.</returns>
    /// <remarks>
    /// <para>Normally exactly one, and the split that makes a word into several runs has already
    /// happened: <see cref="PdfWordRun"/> is what a reader that kept a no-break space inside
    /// <c>1&#160;234,56</c> yields two of, each with its own pen position, so this method never has
    /// to give two tokens one left edge.</para>
    /// <para>It can still yield more than one, for a case the letters cannot resolve either: a
    /// single glyph mapped to "a b" by a <c>/ToUnicode</c> CMap. Those DO share the run's geometry,
    /// because there is no finer geometry to give them — one glyph was drawn in one place — and
    /// RUBRIC §2 still makes them two tokens.</para>
    /// <para>Zero is the third answer. A run whose whole normalised form is empty — a reader that
    /// mapped every glyph of it to nothing — contributes no token rather than an empty one, which
    /// would align against real text and be classified as a mismatch by step 5c.</para>
    /// </remarks>
    private static IEnumerable<NormalisedToken> Tokens(PdfWordRun run, int page)
    {
        string normalised = TextNormalisation.Normalise(run.Text);
        if (normalised.Length == 0)
        {
            yield break;
        }

        foreach (string text in normalised.Split(TextNormalisation.Space))
        {
            if (text.Length > 0)
            {
                yield return new NormalisedToken(
                    page,
                    0,
                    text,
                    run.PenLeftPt,
                    run.BaselineTopPt,
                    run.InkBounds)
                {
                    Letters = run.Letters,
                    Turned = run.Turned,
                };
            }
        }
    }
}
