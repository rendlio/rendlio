using System.Globalization;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 5a: the normalisation, the ordering, and the OPEN-3 deviation note.
/// </summary>
/// <remarks>
/// <para>Step 5a is the step everything after it is a function of. A token boundary in the wrong
/// place moves a cluster, a baseline in the wrong group moves a row line, and both come out as a
/// drift finding on a page where nothing drifted — so the rules are pinned one at a time here
/// rather than only through the fixtures, where a compensating pair of errors would pass.</para>
/// <para>The documents are written by <see cref="MinimalPdf"/> and read back with PdfPig, which is
/// the pipeline's own reader. A unit test over a string would check the normaliser and not the
/// step: whether a no-break space arrives inside a word or between two is the reader's decision,
/// and that is exactly what these rows are about.</para>
/// </remarks>
public sealed class TextLayerTests
{
    /// <summary>A page big enough that nothing here is near an edge.</summary>
    private const double WidthPt = 612.0;

    /// <summary>The same.</summary>
    private const double HeightPt = 792.0;

    /// <summary>
    /// Unicode NFC, over the composition the fr-FR corpus actually carries.
    /// </summary>
    /// <param name="input">The reader's string.</param>
    /// <param name="expected">Its NFC form.</param>
    /// <remarks>
    /// A decomposed <c>e</c> + combining acute and a composed <c>é</c> are the same text and must
    /// be the same token: an oracle exported one way and a candidate rendered the other would
    /// otherwise produce a <c>C-TEXT-MISSING</c> and a <c>C-TEXT-EXTRA</c> over a word both
    /// documents spell identically.
    /// </remarks>
    [Theory]
    [InlineData("e\u0301", "\u00E9")]
    [InlineData("Recette\u0301", "Recett\u00E9")]
    [InlineData("\u00E9", "\u00E9")]
    [InlineData("A\u030A", "\u00C5")]
    public void Normalisation_composes_to_nfc(string input, string expected)
    {
        TextNormalisation.Normalise(input).ShouldBe(expected);
    }

    /// <summary>
    /// Whitespace collapsing and trimming, including the separators a locale-grouped number uses.
    /// </summary>
    /// <param name="input">The reader's string.</param>
    /// <param name="expected">The normalised string.</param>
    [Theory]
    [InlineData("1\u00A0234,56", "1 234,56")]
    [InlineData("1\u202F234,56", "1 234,56")]
    [InlineData("1\u00A0\u00A0234", "1 234")]
    [InlineData("  Region  ", "Region")]
    [InlineData("\u00A0Region\u00A0", "Region")]
    [InlineData("a\t\r\n b", "a b")]
    [InlineData("   ", "")]
    [InlineData("", "")]
    public void Normalisation_collapses_whitespace_and_trims(string input, string expected)
    {
        TextNormalisation.Normalise(input).ShouldBe(expected);
    }

    /// <summary>
    /// RUBRIC §2's numeric-token rule: at least one <strong>ASCII</strong> digit.
    /// </summary>
    /// <param name="token">A normalised token.</param>
    /// <param name="numeric">Whether RUBRIC §2 calls it numeric.</param>
    /// <remarks>
    /// <c>P1</c> is numeric by that rule and the row is here on purpose: a period label in a table
    /// of numbers carries a digit, so a mismatch on it is <c>C-TEXT-NUM</c> rather than
    /// <c>C-TEXT-MISSING</c>. The Arabic-Indic row is the other half — the rule says ASCII, and
    /// widening it would be this front rewriting a signed definition.
    /// </remarks>
    [Theory]
    [InlineData("234,56", true)]
    [InlineData("P1", true)]
    [InlineData("1", true)]
    [InlineData("South", false)]
    [InlineData("", false)]
    [InlineData("\u0663\u0664", false)]
    public void A_numeric_token_is_one_with_an_ascii_digit(string token, bool numeric)
    {
        TextNormalisation.IsNumeric(token).ShouldBe(numeric);
    }

    /// <summary>
    /// FS-13 §3 step 5c's garble threshold, on both sides of it.
    /// </summary>
    /// <param name="token">A normalised candidate token.</param>
    /// <param name="garbled">Whether more than 20% of its characters are U+FFFD or private-use.</param>
    /// <remarks>
    /// The four-letter row with one U+FFFD is exactly 20% and is <em>not</em> a garble: the rule
    /// reads "&gt; 20%", and a threshold implemented as <c>&gt;=</c> would put a CRITICAL on a
    /// five-character token with one bad glyph. The supplementary-plane row is the one that fails
    /// if the count is taken in UTF-16 code units — a plane-15 private-use character is two units
    /// and one character, and counting units would report 2 of 5 rather than 1 of 4.
    /// </remarks>
    [Theory]
    [InlineData("Re\uFFFD\uFFFD\uFFFD\uFFFD", true)]
    [InlineData("Re\uFFFD", true)]
    [InlineData("abcd\uFFFD", false)]
    [InlineData("abc\uFFFD", true)]
    [InlineData("abcde\uFFFD", false)]
    [InlineData("Region", false)]
    [InlineData("", false)]
    [InlineData("\uE000abc", true)]
    [InlineData("\uE000abcd", false)]
    [InlineData("\U000F0000abc", true)]
    public void A_garbled_token_is_more_than_a_fifth_replacement_or_private_use(string token, bool garbled)
    {
        TextNormalisation.IsGarbled(token).ShouldBe(garbled);
    }

    [Fact]
    public void Normalisation_refuses_a_null_string()
    {
        Should.Throw<ArgumentNullException>(() => TextNormalisation.Normalise(null!));
    }

    /// <summary>
    /// Lines are top-to-bottom and tokens left-to-right within a line, whatever the draw order was.
    /// </summary>
    [Fact]
    public void The_token_order_is_lines_down_the_page_and_words_across_each()
    {
        // Drawn deliberately backwards: last row first, and right-hand column before left.
        PageText page = Extract(MinimalPdfPage.OfText(
            new MinimalPdfText("Third", 360.0, 140.0),
            new MinimalPdfText("Second", 216.0, 140.0),
            new MinimalPdfText("First", 72.0, 140.0),
            new MinimalPdfText("Beta", 216.0, 100.0),
            new MinimalPdfText("Alpha", 72.0, 100.0)));

        page.Texts.ShouldBe(["Alpha", "Beta", "First", "Second", "Third"]);
        page.Tokens.Select(static token => token.Line).ShouldBe([0, 0, 1, 1, 1]);
        page.LineCount.ShouldBe(2);
    }

    /// <summary>
    /// The 2.0 pt baseline tolerance, on both sides of it.
    /// </summary>
    /// <param name="secondBaselineTopPt">Where the second token's baseline is.</param>
    /// <param name="lines">How many lines the two tokens make.</param>
    [Theory]
    [InlineData(100.0, 1)]
    [InlineData(101.9, 1)]
    [InlineData(102.0, 1)]
    [InlineData(102.1, 2)]
    [InlineData(104.0, 2)]
    public void Two_tokens_share_a_line_within_two_points_of_baseline(double secondBaselineTopPt, int lines)
    {
        PageText page = Extract(MinimalPdfPage.OfText(
            new MinimalPdfText("Alpha", 72.0, 100.0),
            new MinimalPdfText("Beta", 216.0, secondBaselineTopPt)));

        page.LineCount.ShouldBe(
            lines,
            string.Create(CultureInfo.InvariantCulture, $"second baseline at {secondBaselineTopPt} pt"));
    }

    /// <summary>
    /// A ladder of baselines each inside the tolerance of the last does not become one line.
    /// </summary>
    /// <remarks>
    /// Single-linkage grouping would chain these into one line spanning 6 pt, and every one of the
    /// six tokens would then be in one row cluster for step 5e. Anchoring each line to its own
    /// first baseline bounds a line at the tolerance whatever the page holds, and this is the page
    /// that tells the two apart.
    /// </remarks>
    [Fact]
    public void A_ladder_of_baselines_inside_the_tolerance_does_not_chain_into_one_line()
    {
        MinimalPdfText[] ladder =
        [
            .. Enumerable.Range(0, 7).Select(step => new MinimalPdfText(
                "T" + step.ToString(CultureInfo.InvariantCulture),
                72.0 + (step * 20.0),
                100.0 + (step * 1.0))),
        ];

        PageText page = Extract(new MinimalPdfPage([], ladder));

        // 100.0-102.0 anchor one line, 103.0-105.0 the next, 106.0 the third.
        page.LineCount.ShouldBe(3);
        page.Tokens.Select(static token => token.Line).ShouldBe([0, 0, 0, 1, 1, 1, 2]);
    }

    /// <summary>
    /// A left edge is the pen origin, not the ink: four words sharing an origin are one cluster.
    /// </summary>
    /// <remarks>
    /// Helvetica's <c>R</c>, <c>N</c>, <c>S</c> and <c>E</c> have different left side bearings, so
    /// an implementation that read the left of the glyph box would report four different left
    /// edges here — spread across 0.4 pt of the 0.5 pt clustering tolerance, which is a cluster
    /// this page did not intend and one an added fifth word could split.
    /// </remarks>
    [Fact]
    public void A_tokens_left_edge_is_where_its_first_glyph_is_placed()
    {
        PageText page = Extract(MinimalPdfPage.OfText(
            new MinimalPdfText("Region", 72.0, 96.0),
            new MinimalPdfText("North", 72.0, 116.0),
            new MinimalPdfText("South", 72.0, 136.0),
            new MinimalPdfText("East", 72.0, 156.0)));

        page.Tokens.Select(static token => token.LeftPt).ShouldAllBe(left => Math.Abs(left - 72.0) < 0.001);
        page.Tokens.Select(static token => token.BaselineTopPt).ShouldBe([96.0, 116.0, 136.0, 156.0]);

        // The glyph box is a different number, which is what makes the assertion above a choice.
        page.Tokens[0].Box.LeftPt.ShouldBeGreaterThan(72.0);
        page.Tokens[0].Box.WidthPt.ShouldBeGreaterThan(20.0);
        page.Tokens[0].Box.TopPt.ShouldBeLessThan(96.0);
        page.Tokens[0].Box.BottomPt.ShouldBeGreaterThan(90.0);
    }

    /// <summary>
    /// A no-break space inside a drawn string is two tokens, each with its own geometry.
    /// </summary>
    /// <remarks>
    /// RUBRIC §2 makes a token whitespace-delimited and step 5a collapses whitespace, so the two
    /// halves of a French amount are two tokens whether the reader split them or not. The second
    /// one's left edge is its own: giving both the whole string's origin would put a phantom member
    /// into a column cluster 0.5 pt wide, which is how a drift fixture would start reporting a
    /// column that had not moved.
    /// </remarks>
    [Fact]
    public void A_no_break_space_inside_an_amount_yields_two_tokens_with_their_own_left_edges()
    {
        PageText page = Extract(MinimalPdfPage.OfText(new MinimalPdfText("1\u00A0234,56", 360.0, 96.0)));

        page.Texts.ShouldBe(["1", "234,56"]);
        page.Tokens[0].LeftPt.ShouldBe(360.0, 0.001);
        page.Tokens[1].LeftPt.ShouldBeGreaterThan(363.0);
        page.Tokens.ShouldAllBe(token => token.Line == 0);
        page.Tokens.ShouldAllBe(token => token.IsNumeric);
    }

    /// <summary>
    /// FS-13 OPEN-3's fallback: the page is measured, and the deviation is recorded.
    /// </summary>
    /// <param name="mapped">The scalar the page's <c>/ToUnicode</c> claims its glyphs mean.</param>
    /// <param name="reason">What the note says was seen.</param>
    [Theory]
    [InlineData('\u05D0', "right-to-left script")]
    [InlineData('\u0627', "right-to-left script")]
    [InlineData('\u200F', "bidirectional control characters")]
    [InlineData('\uE000', "private-use characters")]
    public void A_page_whose_ordering_open_3_has_not_decided_is_recorded(char mapped, string reason)
    {
        DocumentText text = Extract(Remapped(mapped));

        TextOrderAnomaly anomaly = text.Anomalies.ShouldHaveSingleItem();
        anomaly.Page.ShouldBe(1);
        anomaly.Reason.ShouldBe(reason);

        // And the page is still extracted: the fallback records a deviation, it does not refuse.
        text.Pages[0].Tokens.ShouldNotBeEmpty();
    }

    /// <summary>
    /// A replacement character is not an ordering question, and must not raise the note.
    /// </summary>
    /// <remarks>
    /// U+FFFD is a broken <c>/ToUnicode</c>, which FS-13 §3 step 5c already classifies as
    /// <c>C-GARBLED</c>. Treating it as an OPEN-3 deviation as well would put an <c>HRN014</c> on
    /// <c>spec/fixtures/HARNESS/harness-garbled-run</c>, whose text order is not in doubt at all.
    /// </remarks>
    [Fact]
    public void A_replacement_character_is_not_an_ordering_deviation()
    {
        Extract(Remapped('\uFFFD')).Anomalies.ShouldBeEmpty();
        Extract(HarnessPairs.CandidateBytes(HarnessPairs.GarbledRun)).Anomalies.ShouldBeEmpty();
    }

    [Fact]
    public void A_latin_page_earns_no_note_at_all()
    {
        Extract(HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair)).Anomalies.ShouldBeEmpty();
    }

    [Fact]
    public void Extraction_refuses_a_null_document_and_observes_a_cancelled_token()
    {
        Should.Throw<ArgumentNullException>(() => TextLayer.Extract(null!));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(
            () => TextLayer.Extract(HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair), cancelled.Token));
    }

    /// <summary>
    /// FS-13 OPEN-21's fallback: a document the reader refuses comes back unreadable, not thrown.
    /// </summary>
    /// <param name="pdf">Bytes the reader cannot make a document of.</param>
    /// <param name="what">What the row is.</param>
    /// <remarks>
    /// <para>Reaching step 5 proves only that <em>pdfium</em> opened both files, and pdfium is the
    /// more lenient of the two parsers — so "rasterises, will not extract" is a case that survives
    /// step 3 and arrives here. Unguarded it is an exception out of the whole pipeline: no finding,
    /// no diagnostic, no band, and one file kills the run.</para>
    /// <para>The truncated row is the one that matters most: it is a real PDF's real bytes with the
    /// tail cut off, which is what a half-written render or a truncated download actually looks
    /// like, and it is the shape a synthetic "not a PDF at all" input cannot stand in for.</para>
    /// </remarks>
    [Theory]
    [MemberData(nameof(UnreadableDocuments))]
    public void A_document_the_reader_refuses_is_unreadable_rather_than_an_exception(byte[] pdf, string what)
    {
        DocumentText text = TextLayer.Extract(pdf);

        text.Readable.ShouldBeFalse(what);
        text.Pages.ShouldBeEmpty(what);
        text.Anomalies.ShouldBeEmpty(what);

        string reason = text.Unreadable.ShouldNotBeNull(what);

        // The reader's own type and message, on one line: OPEN-21's discovery task asks which of the
        // refusals it was, and an HRN is a line.
        reason.ShouldNotBeEmpty(what);
        reason.ShouldContain(":", Case.Sensitive, what);
        reason.ShouldNotContain("\n", Case.Sensitive, what);
        reason.ShouldNotContain("\r", Case.Sensitive, what);
    }

    /// <summary>A document that reads is readable, and says so.</summary>
    [Fact]
    public void A_document_that_reads_carries_no_refusal()
    {
        DocumentText text = Extract(HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair));

        text.Readable.ShouldBeTrue();
        text.Unreadable.ShouldBeNull();
        text.Pages.ShouldNotBeEmpty();
    }

    /// <summary>Bytes the reader cannot make a document of, one row each.</summary>
    public static TheoryData<byte[], string> UnreadableDocuments
    {
        get
        {
            byte[] sound = HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair);

            var data = new TheoryData<byte[], string>
            {
                { [.. "%PDF-1.7 and then nothing that is a PDF"u8], "a header and no document" },
                { [.. sound[..(sound.Length / 2)]], "a real document truncated in half" },
                { [.. sound[..32]], "a real document truncated to its header" },
                { [], "no bytes at all" },
            };

            return data;
        }
    }

    /// <summary>A one-page document whose glyphs are re-mapped to one scalar by a CMap.</summary>
    /// <param name="mapped">The scalar every drawn code claims to mean.</param>
    /// <returns>The document's bytes.</returns>
    /// <remarks>
    /// The only way to put a non-WinAnsi character into the text layer of a Standard-14 page, and
    /// the same mechanism <c>spec/fixtures/HARNESS/harness-garbled-run</c> uses: the glyphs drawn
    /// are Latin and the <c>/ToUnicode</c> CMap is what a reader believes.
    /// </remarks>
    private static byte[] Remapped(char mapped) => MinimalPdf.Write(new MinimalPdfDocument(
        WidthPt,
        HeightPt,
        [new MinimalPdfFont("F1", "Helvetica", [new MinimalPdfUnicodeEntry('a', mapped)])],
        [MinimalPdfPage.OfText(new MinimalPdfText("aaa", 72.0, 96.0))]));

    /// <summary>Extracts one page written on the fly.</summary>
    /// <param name="page">The page.</param>
    /// <returns>Its normalised text layer.</returns>
    private static PageText Extract(MinimalPdfPage page) => Extract(MinimalPdf.Write(
        new MinimalPdfDocument(
            WidthPt,
            HeightPt,
            [new MinimalPdfFont("F1", "Helvetica", [])],
            [page]))).Pages[0];

    /// <summary>Extracts a document written on the fly.</summary>
    /// <param name="pdf">The document's bytes.</param>
    /// <returns>Its normalised text layer.</returns>
    private static DocumentText Extract(byte[] pdf) => TextLayer.Extract(pdf);
}
