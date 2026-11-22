using System.Globalization;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Rendlio.Harness;

/// <summary>
/// The generator's self-test: what <see cref="MinimalPdf"/> writes is what PdfPig reads back.
/// </summary>
/// <remarks>
/// <para>FS-13 §3 step 5 extracts the text of both PDFs with PdfPig, so a fixture pair whose text
/// layer that reader cannot see is a fixture the pipeline will fail on the day it lands. This suite
/// is the gate on that: it opens the written bytes with the same library the pipeline will use and
/// holds the words, their order and their positions against what the model asked for.</para>
/// <para>It also pins the properties the fixture READMEs argue from — that the drift pairs move a
/// column by exactly the stated number of points, and that the garbled pair's two halves differ in
/// the text layer alone. Those arguments are what the expected fragments rest on, so they are
/// measured rather than asserted in prose.</para>
/// </remarks>
public sealed class MinimalPdfTests
{
    /// <summary>
    /// The words of the shared front page, in the order the writer draws them.
    /// </summary>
    /// <remarks>
    /// <b>The amounts arrive as two tokens each</b>, not one: measured against PdfPig 0.1.15, the
    /// U+00A0 that groups <c>1 234,56</c> separates words, so the page yields <c>1</c> and
    /// <c>234,56</c>. FS-13 §3 step 5a collapses whitespace and its tokens are whitespace-delimited,
    /// which reads the same way, but the FS does not say so about a locale-grouped number and this
    /// is not the place to decide it. The pairs are built so it does not have to be decided: both
    /// halves of every amount carry ASCII digits, so RUBRIC §2 calls each a numeric token, and the
    /// finding codes and verdict bands the fixtures expect are the same under either reading.
    /// </remarks>
    private const string FrontPageWords =
        "Region|Period|Amount|North|P1|1|234,56|South|P2|987,00|East|P3|1|002,45";

    [Fact]
    public void The_writer_produces_a_document_pdfpig_opens_at_the_declared_media_box()
    {
        using PdfDocument pdf = Open(HarnessPairs.IdenticalPair, oracle: true);

        pdf.NumberOfPages.ShouldBe(1);

        Page page = pdf.GetPage(1);
        page.Width.ShouldBe(HarnessPairs.PageWidthPt, 0.001);
        page.Height.ShouldBe(HarnessPairs.PageHeightPt, 0.001);
    }

    [Fact]
    public void Every_word_the_front_page_draws_comes_back_out_of_the_text_layer()
    {
        using PdfDocument pdf = Open(HarnessPairs.IdenticalPair, oracle: true);

        Words(pdf.GetPage(1)).ShouldBe(FrontPageWords);
    }

    [Fact]
    public void A_word_lands_at_the_left_edge_and_baseline_the_model_states()
    {
        using PdfDocument pdf = Open(HarnessPairs.IdenticalPair, oracle: true);

        Word first = pdf.GetPage(1).GetWords().First();

        first.Text.ShouldBe("Region");
        first.Letters[0].StartBaseLine.X.ShouldBe(HarnessPairs.ColumnLeftsPt[0], 0.001);

        // The model states baselines from the top (FS-00 §6); a PDF states them from the bottom.
        first.Letters[0].StartBaseLine.Y
            .ShouldBe(HarnessPairs.PageHeightPt - HarnessPairs.BaselineTopPt(0), 0.001);
    }

    [Theory]
    [InlineData(HarnessPairs.Drift5Pt, HarnessPairs.MajorDriftPt)]
    [InlineData(HarnessPairs.Drift3Pt, HarnessPairs.MinorDriftPt)]
    public void A_drift_pair_moves_column_one_by_exactly_the_stated_distance(string fixtureId, double shiftPt)
    {
        using PdfDocument oracle = Open(fixtureId, oracle: true);
        using PdfDocument candidate = Open(fixtureId, oracle: false);

        double[] oracleLefts = ColumnOneLefts(oracle.GetPage(1));
        double[] candidateLefts = ColumnOneLefts(candidate.GetPage(1));

        // Four rows: FS-13 §3 step 5e needs three to call a cluster a column edge line at all, so a
        // pair that measured drift over two words would be measuring nothing.
        oracleLefts.Length.ShouldBe(4);
        candidateLefts.Length.ShouldBe(4);

        for (int row = 0; row < oracleLefts.Length; row++)
        {
            (candidateLefts[row] - oracleLefts[row]).ShouldBe(
                shiftPt,
                0.001,
                $"row {row.ToString(CultureInfo.InvariantCulture)} of {fixtureId}");
        }

        // Nothing else moved: the drift has to be attributable to one column edge line, or the
        // finding the row expects would be one of several.
        Words(candidate.GetPage(1)).ShouldBe(Words(oracle.GetPage(1)));
        Baselines(candidate.GetPage(1)).ShouldBe(Baselines(oracle.GetPage(1)));
    }

    [Fact]
    public void The_garbled_pair_differs_in_the_text_layer_and_nowhere_else()
    {
        using PdfDocument oracle = Open(HarnessPairs.GarbledRun, oracle: true);
        using PdfDocument candidate = Open(HarnessPairs.GarbledRun, oracle: false);

        Word garbled = candidate.GetPage(1).GetWords().First();

        garbled.Text.ShouldBe("Re\uFFFD\uFFFD\uFFFD\uFFFD");
        garbled.Text.Count(c => c == '\uFFFD').ShouldBe(4);

        // FS-13 §3 step 5c's threshold is "> 20% of characters"; this is 66.7 %.
        (garbled.Text.Count(c => c == '\uFFFD') / (double)garbled.Text.Length).ShouldBeGreaterThan(0.20);

        // Same glyph, same size, same place, letter for letter. That is what makes the two pages
        // rasterise identically, so the only difference the pipeline can see is in step 5 — and it
        // is why the pair's expected fragment can forbid every finding that comes off a raster.
        Placements(candidate.GetPage(1)).ShouldBe(Placements(oracle.GetPage(1)));

        // And the same drawing instructions, character code for character code, straight out of the
        // bytes with no reader in between. The only thing the candidate's stream does differently is
        // name a second font resource for the first run — and both resources are
        // /BaseFont /Helvetica under /WinAnsiEncoding, so the same glyphs are selected. The whole
        // difference between these two files is the /ToUnicode CMap one of them carries.
        Drawing(HarnessPairs.CandidateBytes(HarnessPairs.GarbledRun))
            .ShouldBe(Drawing(HarnessPairs.OracleBytes(HarnessPairs.GarbledRun)));
    }

    [Fact]
    public void The_number_typo_changes_one_amount_and_nothing_else()
    {
        using PdfDocument oracle = Open(HarnessPairs.NumberTypo, oracle: true);
        using PdfDocument candidate = Open(HarnessPairs.NumberTypo, oracle: false);

        string[] before = [.. oracle.GetPage(1).GetWords().Select(w => w.Text)];
        string[] after = [.. candidate.GetPage(1).GetWords().Select(w => w.Text)];

        after.Length.ShouldBe(before.Length);
        before.Zip(after).Count(pair => !string.Equals(pair.First, pair.Second, StringComparison.Ordinal))
            .ShouldBe(1);

        // Both sides of the change carry ASCII digits, so RUBRIC §2's numeric-token definition
        // applies to the mismatch however the amount is tokenised.
        (string was, string now) = before.Zip(after).First(pair => !string.Equals(pair.First, pair.Second, StringComparison.Ordinal));
        was.ShouldContain("56");
        now.ShouldContain("65");
        was.Any(char.IsAsciiDigit).ShouldBeTrue();
        now.Any(char.IsAsciiDigit).ShouldBeTrue();
    }

    [Fact]
    public void The_missing_word_pair_drops_exactly_one_non_numeric_token()
    {
        using PdfDocument oracle = Open(HarnessPairs.MissingWord, oracle: true);
        using PdfDocument candidate = Open(HarnessPairs.MissingWord, oracle: false);

        List<string> before = [.. oracle.GetPage(1).GetWords().Select(w => w.Text)];
        List<string> after = [.. candidate.GetPage(1).GetWords().Select(w => w.Text)];

        before.Count.ShouldBe(after.Count + 1);
        string[] dropped = [.. before.Except(after, StringComparer.Ordinal)];

        dropped.ShouldBe(["South"]);
        dropped[0].Any(char.IsAsciiDigit).ShouldBeFalse("a numeric token would be RUBRIC C2, not C3");
    }

    [Fact]
    public void The_pagebreak_pair_moves_one_row_across_and_leaves_every_other_row_where_it_was()
    {
        using PdfDocument oracle = Open(HarnessPairs.PageBreakShift, oracle: true);
        using PdfDocument candidate = Open(HarnessPairs.PageBreakShift, oracle: false);

        // Same page count: RUBRIC C5 is explicit that a page-break fault counts "including when
        // total page counts agree", and this pair is the case that separates C5 from C1.
        oracle.NumberOfPages.ShouldBe(2);
        candidate.NumberOfPages.ShouldBe(2);

        Words(oracle.GetPage(1)).ShouldBe("Region|Period|Amount|North|P1|1|234,56|South|P2|987,00|East|P3|1|002,45");
        Words(candidate.GetPage(1)).ShouldBe("Region|Period|Amount|North|P1|1|234,56|South|P2|987,00");

        Words(candidate.GetPage(2)).ShouldBe("East|P3|1|002,45|" + Words(oracle.GetPage(2)));

        // The rows that did not move kept their exact baselines on page 2, so the pipeline sees no
        // drift to report alongside the reconciliation.
        double[] stayed = [.. Baselines(candidate.GetPage(2)).Skip(1)];
        stayed.ShouldBe(Baselines(oracle.GetPage(2)));
    }

    [Fact]
    public void The_pagecount_pair_differs_only_in_how_many_pages_it_has()
    {
        using PdfDocument oracle = Open(HarnessPairs.PageCountMismatch, oracle: true);
        using PdfDocument candidate = Open(HarnessPairs.PageCountMismatch, oracle: false);

        oracle.NumberOfPages.ShouldBe(2);
        candidate.NumberOfPages.ShouldBe(1);

        Words(candidate.GetPage(1)).ShouldBe(Words(oracle.GetPage(1)));
    }

    [Fact]
    public void The_stripe_field_is_exactly_half_inked_and_the_flat_field_covers_the_same_rectangle()
    {
        // spec/fixtures/HARNESS/harness-ssim-degraded/README.md derives its SSIM bound from two
        // properties of this geometry: that the field is 50 % black, so the candidate's flat grey is
        // genuinely its mean, and that no window can see it as flat. If the generator ever tiled the
        // field differently the README's arithmetic would be quietly wrong, so both are measured.
        IReadOnlyList<MinimalPdfFill> stripes =
            HarnessPairs.Oracle(HarnessPairs.SsimDegraded).Pages[0].Fills;

        stripes.Count.ShouldBe(55);
        stripes.Sum(stripe => stripe.WidthPt).ShouldBe(HarnessPairs.StripeFieldWidthPt / 2.0, 1e-9);

        for (int i = 0; i < stripes.Count; i++)
        {
            MinimalPdfFill stripe = stripes[i];
            stripe.Colour.ShouldBe(MinimalPdfColour.Black);
            stripe.LeftPt.ShouldBe(HarnessPairs.FieldLeftPt + (i * HarnessPairs.StripePeriodPt), 1e-9);
            stripe.WidthPt.ShouldBe(HarnessPairs.StripeInkPt, 1e-9);
            stripe.TopPt.ShouldBe(HarnessPairs.FieldTopPt, 1e-9);
            stripe.HeightPt.ShouldBe(HarnessPairs.StripeFieldHeightPt, 1e-9);

            // No stripe may leave the field; the last one's gap ends exactly on its right edge.
            (stripe.LeftPt + stripe.WidthPt)
                .ShouldBeLessThanOrEqualTo(HarnessPairs.FieldLeftPt + HarnessPairs.StripeFieldWidthPt);
        }

        // An 11 px window is 5.28 pt at 150 dpi and the period is 4.0 pt, so every window position
        // inside the field spans at least one whole period and none of them sees a flat oracle.
        HarnessPairs.StripePeriodPt.ShouldBeLessThan(11.0 * 72.0 / 150.0);

        IReadOnlyList<MinimalPdfFill> flat =
            HarnessPairs.Candidate(HarnessPairs.SsimDegraded).Pages[0].Fills;

        flat.ShouldHaveSingleItem();
        flat[0].ShouldBe(new MinimalPdfFill(
            HarnessPairs.FieldLeftPt,
            HarnessPairs.FieldTopPt,
            HarnessPairs.StripeFieldWidthPt,
            HarnessPairs.StripeFieldHeightPt,
            HarnessPairs.StripeFieldMean));
    }

    [Fact]
    public void The_colour_delta_pair_fills_the_declared_probe_rectangle_in_both_halves()
    {
        // spec/fixtures/HARNESS/harness-colour-delta/regions.json declares the rectangle the probe
        // measures, and its README's ΔE00 holds only because that rectangle is exactly what both
        // halves fill — a region larger than the fill would dilute the mean with white.
        var expected = new MinimalPdfFill(
            HarnessPairs.FieldLeftPt,
            HarnessPairs.FieldTopPt,
            HarnessPairs.CfProbeWidthPt,
            HarnessPairs.CfProbeHeightPt,
            HarnessPairs.CfOracleFill);

        HarnessPairs.Oracle(HarnessPairs.ColourDelta).Pages[0].Fills.ShouldHaveSingleItem()
            .ShouldBe(expected);
        HarnessPairs.Candidate(HarnessPairs.ColourDelta).Pages[0].Fills.ShouldHaveSingleItem()
            .ShouldBe(expected with { Colour = HarnessPairs.CfCandidateFill });

        // The two fills differ, or the fixture would measure nothing.
        HarnessPairs.CfCandidateFill.ShouldNotBe(HarnessPairs.CfOracleFill);
    }

    [Fact]
    public void No_source_file_here_writes_an_invisible_character_as_itself()
    {
        // Both characters are load-bearing in this generator and both are invisible in review: a raw
        // U+00A0 reads as an ordinary space, and a raw U+FFFD renders as whatever the viewer picks.
        // The escapes are the point -- MinimalPdf's own NoBreakSpace comment says exactly that, and
        // the constant beside it held a raw U+00A0 anyway until this test existed. Every other
        // non-ASCII character in these files is prose in a comment and is left alone.
        string sources = Path.Combine(HarnessFixturePaths.Root, "tests", "Rendlio.Harness");
        string[] files = [.. Directory.EnumerateFiles(sources, "*.cs", SearchOption.TopDirectoryOnly)];

        // Self-check: a moved or renamed project would sweep nothing and pass.
        files.Length.ShouldBeGreaterThan(5, sources);

        List<string> offenders = [];
        foreach (string file in files)
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                // A control character other than tab is the same defect one class wider, and it
                // is not hypothetical: RE-621 wrote `string.Join(' ', ...)` and a raw U+0000 landed
                // in the char literal, where it compiled, formatted clean, and satisfied every
                // substring assertion over the value it produced.
                // Ordinal spelled out: this project opts out of InvariantGlobalization so that
                // FS-13 \u00A73 step 5a's NFC normalisation exists at all (see the csproj), which makes
                // the CA131x analyzers live here. Behaviour-identical -- Contains(char) is ordinal.
                if (lines[i].Contains('\u00A0', StringComparison.Ordinal)
                    || lines[i].Contains('\uFFFD', StringComparison.Ordinal)
                    || lines[i].Any(static character => char.IsControl(character) && character != '\t'))
                {
                    offenders.Add(
                        $"{Path.GetFileName(file)}:{(i + 1).ToString(CultureInfo.InvariantCulture)}");
                }
            }
        }

        string report = string.Join(", ", offenders);
        report.ShouldBeEmpty(
            "write U+00A0 as \\u00A0, U+FFFD as \\uFFFD and any other control character as its own "
            + "escape; a raw one is invisible in review.");
    }

    [Fact]
    public void The_identical_pair_is_byte_identical()
    {
        HarnessPairs.CandidateBytes(HarnessPairs.IdenticalPair)
            .ShouldBe(HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair));
    }

    [Fact]
    public void The_writer_is_a_pure_function_of_its_model()
    {
        // Nothing in the writer reads a clock, an environment or a culture, so two calls in the
        // same process must agree byte for byte — the property the committed bytes rest on.
        foreach (string fixtureId in HarnessPairs.All)
        {
            HarnessPairs.OracleBytes(fixtureId).ShouldBe(HarnessPairs.OracleBytes(fixtureId), fixtureId);
            HarnessPairs.CandidateBytes(fixtureId).ShouldBe(HarnessPairs.CandidateBytes(fixtureId), fixtureId);
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Neither_half_of_any_pair_is_deflated_or_dated(string fixtureId)
    {
        foreach (byte[] bytes in (byte[][])[HarnessPairs.OracleBytes(fixtureId), HarnessPairs.CandidateBytes(fixtureId)])
        {
            string text = System.Text.Encoding.Latin1.GetString(bytes);

            // Deflate would make the committed bytes depend on which runtime packed them, and a
            // date would make them depend on when.
            text.ShouldNotContain("/Filter");
            text.ShouldNotContain("/CreationDate");
            text.ShouldNotContain("/ModDate");
            text.ShouldNotContain("/Producer");
            text.ShouldNotContain("/ID");
        }
    }

    /// <summary>The ten pairs, as theory data.</summary>
    /// <returns>One row per fixture id.</returns>
    public static TheoryData<string> Pairs()
    {
        TheoryData<string> data = [];
        foreach (string fixtureId in HarnessPairs.All)
        {
            data.Add(fixtureId);
        }

        return data;
    }

    /// <summary>Opens one half of a pair straight from the generator, not from disk.</summary>
    /// <param name="fixtureId">The fixture.</param>
    /// <param name="oracle">True for the oracle half.</param>
    /// <returns>The opened document.</returns>
    private static PdfDocument Open(string fixtureId, bool oracle) =>
        PdfDocument.Open(oracle ? HarnessPairs.OracleBytes(fixtureId) : HarnessPairs.CandidateBytes(fixtureId));

    /// <summary>A page's words, joined so a mismatch reports the whole page rather than one item.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The words, pipe-separated.</returns>
    private static string Words(Page page) => string.Join("|", page.GetWords().Select(w => w.Text));

    /// <summary>
    /// Where every glyph a page draws starts, ends and at what size — the raster's inputs, short of
    /// rasterising. Deliberately not the letter's <em>value</em>: a garbled font's whole point is
    /// that its values differ while its glyphs do not.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>One line per letter, in draw order.</returns>
    private static string[] Placements(Page page) =>
    [
        .. page.Letters.Select(letter => string.Create(
            CultureInfo.InvariantCulture,
            $"{letter.FontSize:0.###} {letter.StartBaseLine.X:0.###} {letter.StartBaseLine.Y:0.###} "
                + $"{letter.EndBaseLine.X:0.###} {letter.EndBaseLine.Y:0.###}")),
    ];

    /// <summary>
    /// The content streams of a document's pages, straight out of the bytes. Uncompressed, so no
    /// reader is needed — and reading them without one is the point: the assertion this feeds is
    /// about what the file <em>says</em> to draw, before any interpretation of it.
    /// </summary>
    /// <param name="pdf">The file bytes.</param>
    /// <returns>One entry per stream that draws text.</returns>
    private static string[] ContentStreams(byte[] pdf)
    {
        const string Open = "\nstream\n";
        const string Close = "\nendstream";

        string text = System.Text.Encoding.Latin1.GetString(pdf);
        List<string> streams = [];
        int at = 0;
        while (true)
        {
            int start = text.IndexOf(Open, at, StringComparison.Ordinal);
            if (start < 0)
            {
                break;
            }

            int from = start + Open.Length;
            int end = text.IndexOf(Close, from, StringComparison.Ordinal);
            end.ShouldBeGreaterThan(-1, "every stream this writer opens, it closes");
            streams.Add(text[from..end]);
            at = end + 1;
        }

        return [.. streams.Where(stream => stream.Contains("BT\n", StringComparison.Ordinal))];
    }

    /// <summary>
    /// What a document's pages draw and where: the text-positioning and text-showing operators
    /// only. <c>Tf</c> is left out on purpose — which font resource a run names is exactly what the
    /// garbled pair varies, and it is not what gets rasterised.
    /// </summary>
    /// <param name="pdf">The file bytes.</param>
    /// <returns>The operators, in order, across all pages.</returns>
    private static string[] Drawing(byte[] pdf) =>
    [
        .. ContentStreams(pdf)
            .SelectMany(stream => stream.Split('\n'))
            .Where(line => line.EndsWith(" Tm", StringComparison.Ordinal)
                || line.EndsWith(" Tj", StringComparison.Ordinal)),
    ];

    /// <summary>The distinct baselines on a page, top to bottom.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The baselines in PDF user space, descending.</returns>
    private static double[] Baselines(Page page) =>
    [
        .. page.Letters
            .Select(letter => Math.Round(letter.StartBaseLine.Y, 3))
            .Distinct()
            .OrderByDescending(y => y),
    ];

    /// <summary>The left edges of column 1's words, top to bottom.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The left edges in points.</returns>
    private static double[] ColumnOneLefts(Page page) =>
    [
        .. page.GetWords()
            .Where(word => word.Letters[0].StartBaseLine.X < HarnessPairs.ColumnLeftsPt[1])
            .Select(word => word.Letters[0].StartBaseLine.X),
    ];
}
