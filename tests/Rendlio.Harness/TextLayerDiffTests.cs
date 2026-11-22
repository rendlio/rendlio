using System.Globalization;
using System.Text.Json;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 5, over the six <c>spec/fixtures/HARNESS/</c> pairs whose content is the text-layer
/// diff, and over the rules no committed pair reaches.
/// </summary>
/// <remarks>
/// <para>The six fixture rows are asserted <em>from their own committed
/// <c>expected.score.json</c></em> through <see cref="ExpectedFragment"/>, never from literals
/// repeated here: FS-13 §Fixtures fixes what each pair must conclude and the tree README §3 fixes
/// the fragment's shape, so a test restating those values would be checking this file against
/// itself. Each row goes through <see cref="DiffPipeline.RunAsync"/> — the whole pipeline, not step
/// 5 alone — because what a fixture fixes is a file result.</para>
/// <para>What the fixtures cannot reach is here too, over pages written on the fly: the backwards
/// arm of the cross-page reconciliation, a page break with a genuine deletion in front of it, an
/// empty text layer, a document the reader refuses outright, the two flow rules, the two
/// font-substitution rules, and the alignment bound. Those are rules FS-13 states — two of them
/// through an Open row's documented fallback — and the committed pairs do not exercise; without
/// them the code would be asserted only where it happens to be looked at.</para>
/// </remarks>
public sealed class TextLayerDiffTests
{
    /// <summary>The page every synthetic document here uses.</summary>
    private const double WidthPt = 612.0;

    /// <summary>The same.</summary>
    private const double HeightPt = 792.0;

    /// <summary>The six FS-13 §Fixtures rows whose content is step 5.</summary>
    public static TheoryData<string> TextRows =>
    [
        HarnessPairs.NumberTypo,
        HarnessPairs.MissingWord,
        HarnessPairs.GarbledRun,
        HarnessPairs.PageBreakShift,
        HarnessPairs.Drift5Pt,
        HarnessPairs.Drift3Pt,
    ];

    /// <summary>The four rows whose text layers are identical and must produce nothing.</summary>
    public static TheoryData<string> SilentRows =>
    [
        HarnessPairs.IdenticalPair,
        HarnessPairs.SsimDegraded,
        HarnessPairs.ColourDelta,
    ];

    /// <summary>
    /// Every text row concludes what FS-13 and the RUBRIC say it must.
    /// </summary>
    /// <param name="fixtureId">The pair.</param>
    [Theory]
    [MemberData(nameof(TextRows))]
    public async Task Every_text_fixture_produces_the_codes_and_band_its_fragment_states(string fixtureId)
    {
        var expected = ExpectedFragment.Read(fixtureId);
        DiffPipelineState state = await Run(fixtureId);

        state.StepsSkipped.ShouldBe(expected.StepsSkipped);
        state.Pages.ShouldNotBeNull().Oracle.ShouldBe(expected.OraclePages);
        state.Pages.ShouldNotBeNull().Candidate.ShouldBe(expected.CandidatePages);

        expected.ShouldMatch(state.Findings);

        // A fixture that produced no finding at all would satisfy every `forbiddenCodes` row above
        // and none of the sets, so the two exhaustive sets are also checked to be non-empty here
        // where the FS row says the pair has one.
        (expected.CriticalCodes.Count + expected.MajorCodes.Count + expected.MinorCodesAtLeast.Count)
            .ShouldBeGreaterThan(0, fixtureId + " is in TextRows but its fragment expects nothing");
        state.Findings.ShouldNotBeEmpty(fixtureId);
    }

    /// <summary>
    /// The pairs whose difference is not in the text layer produce no step-5 finding at all.
    /// </summary>
    /// <param name="fixtureId">The pair.</param>
    /// <remarks>
    /// The colour and SSIM rows are step 4's, and the identical row is nobody's. If step 5 spoke on
    /// any of them the fixture tree would stop being able to attribute a finding to a step.
    /// </remarks>
    [Theory]
    [MemberData(nameof(SilentRows))]
    public async Task A_pair_whose_text_layers_agree_produces_no_text_finding(string fixtureId)
    {
        DiffPipelineState state = await Run(fixtureId);

        state.Findings.ShouldBeEmpty(fixtureId);
        state.TextDiffs.ShouldBeEmpty(fixtureId);
        state.Diagnostics.ShouldBeEmpty(fixtureId);
        state.Verdict.Band.ShouldBe('A');
    }

    /// <summary>
    /// The number-typo row is one <c>C-TEXT-NUM</c> and it names both amounts.
    /// </summary>
    /// <remarks>
    /// RUBRIC §1.3 asks that a cited finding be reproducible from the stored extraction, and a
    /// <c>C-TEXT-NUM</c> that did not say which number was wrong is not. The
    /// <see cref="TextDiffKind"/> beside it is what FS-13 §3.1's <c>TextDiffs</c> carries.
    /// </remarks>
    [Fact]
    public async Task The_number_typo_names_the_oracles_amount_and_the_candidates()
    {
        DiffPipelineState state = await Run(HarnessPairs.NumberTypo);

        PipelineFinding finding = state.Findings.ShouldHaveSingleItem();
        finding.Code.ShouldBe(FindingCodes.TextNum);
        finding.Page.ShouldBe(1);
        finding.Detail.ShouldContain("234,56");
        finding.Detail.ShouldContain("234,65");

        TextDiff diff = state.TextDiffs.ShouldHaveSingleItem();
        diff.Kind.ShouldBe(TextDiffKind.NumericMismatch);
        diff.OracleText.ShouldBe("234,56");
        diff.CandidateText.ShouldBe("234,65");
        diff.OracleBox.ShouldNotBeNull().WidthPt.ShouldBeGreaterThan(0.0);
    }

    /// <summary>The missing-word row is one deletion, and the token it names carries no digit.</summary>
    [Fact]
    public async Task The_missing_word_row_is_one_non_numeric_deletion()
    {
        DiffPipelineState state = await Run(HarnessPairs.MissingWord);

        state.Findings.ShouldHaveSingleItem().Code.ShouldBe(FindingCodes.TextMissing);

        TextDiff diff = state.TextDiffs.ShouldHaveSingleItem();
        diff.Kind.ShouldBe(TextDiffKind.MissingToken);
        diff.OracleText.ShouldBe("South");
        diff.CandidateText.ShouldBeNull();
    }

    /// <summary>The garbled row is <c>C-GARBLED</c> and not the generic pair.</summary>
    /// <remarks>
    /// Two rules of the same severity match one observation here — the token also "changed" — and
    /// FS-13 §Fixtures row 5 names which one wins. A differ that reported the change generically
    /// would produce the same band and lose the only thing a maintainer can act on.
    /// </remarks>
    [Fact]
    public async Task The_garbled_row_is_the_garble_code_and_names_the_run()
    {
        DiffPipelineState state = await Run(HarnessPairs.GarbledRun);

        state.Findings.ShouldHaveSingleItem().Code.ShouldBe(FindingCodes.Garbled);

        TextDiff diff = state.TextDiffs.ShouldHaveSingleItem();
        diff.Kind.ShouldBe(TextDiffKind.GarbledRun);
        diff.OracleText.ShouldBe(HarnessPairs.GarbledWord);
        diff.CandidateText.ShouldNotBeNull().Count(static character => character == TextNormalisation.Replacement)
            .ShouldBe(4);
    }

    /// <summary>
    /// The page-break row reclassifies all four moved tokens, including the numeric ones.
    /// </summary>
    /// <remarks>
    /// Two of the four carry digits, so without the reconciliation they would be <c>C-TEXT-NUM</c>
    /// rather than <c>C-TEXT-MISSING</c> — a code the fragment's exhaustive <c>criticalCodes</c>
    /// excludes but its <c>forbiddenCodes</c> does not name. Checking the four by name is what makes
    /// that unambiguous.
    /// </remarks>
    [Fact]
    public async Task The_page_break_row_moves_four_tokens_and_reports_them_as_pagination()
    {
        DiffPipelineState state = await Run(HarnessPairs.PageBreakShift);

        state.Findings.Count.ShouldBe(4);
        state.Findings.ShouldAllBe(finding => finding.Code == FindingCodes.PageBreak);
        state.Findings.ShouldAllBe(finding => finding.Page == 1);
        state.TextDiffs.ShouldAllBe(diff => diff.Kind == TextDiffKind.PageBreakMoved);
        state.TextDiffs.Select(static diff => diff.OracleText).ShouldBe(["East", "P3", "1", "002,45"]);

        // The detail names both pages: the oracle's is where the content belongs and the
        // candidate's is where it went, and a reader needs the pair to see what happened.
        state.Findings.ShouldAllBe(finding => finding.Detail.Contains("page 1 in the oracle"));
        state.Findings.ShouldAllBe(finding => finding.Detail.Contains("page 2 in the candidate"));
    }

    /// <summary>The drift rows measure the column their READMEs argue from.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <param name="driftPt">The distance FS-13 §Fixtures states for it.</param>
    /// <param name="code">The code that distance earns.</param>
    [Theory]
    [InlineData(HarnessPairs.Drift5Pt, HarnessPairs.MajorDriftPt, FindingCodes.EdgeDrift)]
    [InlineData(HarnessPairs.Drift3Pt, HarnessPairs.MinorDriftPt, FindingCodes.Drift)]
    public async Task A_drift_row_measures_the_column_edge_line_its_readme_names(
        string fixtureId,
        double driftPt,
        string code)
    {
        DiffPipelineState state = await Run(fixtureId);

        PipelineFinding finding = state.Findings.ShouldHaveSingleItem();
        finding.Code.ShouldBe(code);
        finding.Page.ShouldBe(1);
        finding.Detail.ShouldContain("column edge at x = 72 pt");

        SharedEdge worst = state.Edges
            .Where(static edge => edge.Measured)
            .OrderByDescending(static edge => edge.DriftPt)
            .First();

        worst.Kind.ShouldBe(SharedEdgeKind.Column);
        worst.Words.ShouldBe(4);
        worst.MatchedPairs.ShouldBe(4);
        worst.DriftPt.ShouldBe(driftPt, 0.001);

        // Nothing else on the page moved: the two other columns and the four row lines are all at
        // zero, which is what makes the finding attributable to one edge.
        state.Edges
            .Where(edge => edge.Measured && !ReferenceEquals(edge, worst))
            .ShouldAllBe(edge => edge.DriftPt < EdgeDrift.NoiseFloorPt);
    }

    /// <summary>
    /// FS-13 §3 step 5d's other arm: content the candidate pulled <em>back</em> onto the page before.
    /// </summary>
    /// <remarks>
    /// "or vice versa" in the FS, and unreachable from the committed pairs — the tree has one
    /// page-break row and it moves content forwards. A pipeline with only the forward arm reports
    /// this file as a missing row and a spurious one, which is the misdescription step 5d exists to
    /// prevent, and it would pass every fixture in the tree.
    /// </remarks>
    [Fact]
    public void Content_pulled_back_onto_the_previous_page_is_also_a_page_break()
    {
        byte[] oracle = Write(
            Rows(("Alpha", 96.0), ("Beta", 116.0)),
            Rows(("Gamma", 96.0), ("Delta", 116.0)));
        byte[] candidate = Write(
            Rows(("Alpha", 96.0), ("Beta", 116.0), ("Gamma", 136.0)),
            Rows(("Delta", 116.0)));

        TextLayerDiffResult result = Diff(oracle, candidate);

        PipelineFinding finding = result.Findings.ShouldHaveSingleItem();
        finding.Code.ShouldBe(FindingCodes.PageBreak);
        finding.Page.ShouldBe(2, "the oracle drew it on page 2, which is where it belongs");
        finding.Detail.ShouldContain("page 2 in the oracle");
        finding.Detail.ShouldContain("page 1 in the candidate");

        TextDiff diff = result.TextDiffs.ShouldHaveSingleItem();
        diff.Kind.ShouldBe(TextDiffKind.PageBreakMoved);
        diff.OracleText.ShouldBe("Gamma");
    }

    /// <summary>
    /// A token deleted just before the page break does not stop the tokens after it reconciling.
    /// </summary>
    /// <remarks>
    /// The tail gap holds <c>Beta</c> — genuinely gone — and then <c>Gamma</c>, which moved. Pairing
    /// the two gaps from their first entries finds nothing at all and reports both as content
    /// faults; matching the tail's longest <em>suffix</em> against the head's prefix finds exactly
    /// the run that moved and leaves the deletion to step 5c, which is the honest reading of both.
    /// </remarks>
    [Fact]
    public void A_deletion_in_front_of_the_break_is_reported_separately_from_the_move()
    {
        byte[] oracle = Write(
            Rows(("Alpha", 96.0), ("Beta", 116.0), ("Gamma", 136.0)),
            Rows(("Delta", 116.0)));
        byte[] candidate = Write(
            Rows(("Alpha", 96.0)),
            Rows(("Gamma", 96.0), ("Delta", 116.0)));

        TextLayerDiffResult result = Diff(oracle, candidate);

        result.Findings.Select(static finding => finding.Code).Order(StringComparer.Ordinal).ShouldBe(
            [FindingCodes.PageBreak, FindingCodes.TextMissing],
            ignoreOrder: false,
            customMessage: string.Join("; ", result.Findings.Select(static finding => finding.Detail)));

        result.TextDiffs.Single(static diff => diff.Kind == TextDiffKind.PageBreakMoved).OracleText
            .ShouldBe("Gamma");
        result.TextDiffs.Single(static diff => diff.Kind == TextDiffKind.MissingToken).OracleText
            .ShouldBe("Beta");
    }

    /// <summary>
    /// FS-13 §3 step 5c's other garble arm: an empty extraction where the oracle has text.
    /// </summary>
    /// <remarks>
    /// One <c>C-GARBLED</c> for the page, not one <c>C-TEXT-MISSING</c> per token. Both readings
    /// give band D, so the band cannot tell them apart — but a hundred CRITICALs that all say the
    /// same thing bury the one fact a maintainer can act on, which is that the candidate's text
    /// layer is not there.
    /// </remarks>
    [Fact]
    public void A_candidate_page_that_extracts_nothing_is_one_garble_finding()
    {
        byte[] oracle = Write(Rows(("Alpha", 96.0), ("Beta", 116.0), ("Gamma", 136.0)));
        byte[] candidate = Write(new MinimalPdfPage([], []));

        TextLayerDiffResult result = Diff(oracle, candidate);

        PipelineFinding finding = result.Findings.ShouldHaveSingleItem();
        finding.Code.ShouldBe(FindingCodes.Garbled);
        finding.Page.ShouldBe(1);
        finding.Detail.ShouldContain("3 token(s)");
    }

    /// <summary>
    /// RUBRIC §3.2 M2's first clause cannot fire, and a swapped page is reported higher instead.
    /// </summary>
    /// <remarks>
    /// <para>"Matched tokens change relative vertical order within a page" is unobservable through
    /// step 5b: step 5a orders a page's tokens line-major and a longest common subsequence is
    /// increasing in both index sequences, so the matched pairs' lines are non-decreasing on both
    /// sides by construction. This page is the case that would trip the clause if anything could —
    /// three rows drawn in the opposite order — and the alignment matches one token of the three,
    /// reporting the other two as gone and two more as spurious.</para>
    /// <para>Which is the outcome RUBRIC §11 rule 1 asks for: those are CRITICAL, against M2's
    /// MAJOR. The row is here so that the absence of an <c>M-ROW-FLOW</c> is an asserted property
    /// rather than an implementation that forgot the clause.</para>
    /// </remarks>
    [Fact]
    public void A_page_whose_rows_were_swapped_is_reported_at_critical_and_not_as_row_flow()
    {
        byte[] oracle = Write(Rows(("Alpha", 96.0), ("Beta", 116.0), ("Gamma", 136.0)));
        byte[] candidate = Write(Rows(("Gamma", 96.0), ("Beta", 116.0), ("Alpha", 136.0)));

        TextLayerDiffResult result = Diff(oracle, candidate);

        result.Findings.ShouldNotBeEmpty();
        result.Findings.ShouldAllBe(finding => finding.Severity == FindingSeverity.Critical);
        result.Findings.ShouldNotContain(static finding => finding.Code == FindingCodes.RowFlow);
        result.Findings.Select(static finding => finding.Code).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe([FindingCodes.TextExtra, FindingCodes.TextMissing]);
        RubricVerdict.From(result.Findings).Band.ShouldBe('D');

        // And the alignment is what makes the clause unreachable, not a missing check: the matched
        // pairs' line numbers are non-decreasing on both sides.
        PageAlignment alignment = result.Alignments.ShouldHaveSingleItem();
        int[] oracleLines = [.. alignment.Matches.Select(match => result.Oracle.Pages[0].Tokens[match.Oracle].Line)];
        int[] candidateLines = [.. alignment.Matches.Select(match => result.Candidate.Pages[0].Tokens[match.Candidate].Line)];

        oracleLines.ShouldBe([.. oracleLines.Order()]);
        candidateLines.ShouldBe([.. candidateLines.Order()]);
    }

    /// <summary>
    /// RUBRIC §3.2 M2's second clause over the page: the matched tokens wrap onto fewer lines.
    /// </summary>
    [Fact]
    public void A_changed_line_count_with_no_substitution_is_a_row_flow_finding()
    {
        TextLayerDiffResult result = Diff(Reflowed().Oracle, Reflowed().Candidate);

        result.Findings.Select(static finding => finding.Code).ShouldContain(FindingCodes.RowFlow);
        result.Findings.ShouldNotContain(static finding => finding.Code == FindingCodes.FontLines);
        result.Findings.First(static finding => finding.Code == FindingCodes.RowFlow).Detail
            .ShouldContain("line(s) in the oracle");
    }

    /// <summary>
    /// RUBRIC §3.2 M5: the same reflow, with a substitution recorded, is the font-lines finding.
    /// </summary>
    /// <remarks>
    /// Both rules are MAJOR, so RUBRIC §11 rule 1 does not order them by severity. M5 names a cause
    /// and M2 does not, so the substituted font takes the observation and the generic code is not
    /// emitted beside it — one observation, one finding, and the more specific of the two.
    /// </remarks>
    [Fact]
    public void A_changed_line_count_with_a_substitution_is_the_font_lines_finding()
    {
        TextLayerDiffResult result = Diff(
            Reflowed().Oracle,
            Reflowed().Candidate,
            [new FontSubstitution("Calibri", "Carlito", "metric-substitute")]);

        PipelineFinding finding = result.Findings.ShouldHaveSingleItem();
        finding.Code.ShouldBe(FindingCodes.FontLines);
        finding.Page.ShouldBe(1);
        finding.Detail.ShouldContain("Calibri -> Carlito");
    }

    /// <summary>
    /// RUBRIC §3.3 N4: a substitution that changed no line count is a MINOR, once for the file.
    /// </summary>
    [Fact]
    public void A_substitution_with_the_line_counts_unchanged_is_a_kerning_finding()
    {
        byte[] document = Write(Rows(("Alpha", 96.0), ("Beta", 116.0)));

        TextLayerDiffResult result = Diff(
            document,
            document,
            [new FontSubstitution("Aptos Narrow", "Carlito", "missing-default")]);

        PipelineFinding finding = result.Findings.ShouldHaveSingleItem();
        finding.Code.ShouldBe(FindingCodes.Kerning);
        finding.Page.ShouldBeNull("a substitution is a property of the render, not of a page");
        finding.Detail.ShouldContain("Aptos Narrow -> Carlito");
        RubricVerdict.From(result.Findings).Band.ShouldBe('A');
    }

    /// <summary>And with no substitution recorded, an identical pair says nothing at all.</summary>
    [Fact]
    public void With_no_substitution_an_identical_pair_earns_no_kerning_finding()
    {
        byte[] document = Write(Rows(("Alpha", 96.0), ("Beta", 116.0)));

        Diff(document, document).Findings.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-13 §3 step 5b's bound, through the pipeline: <c>HRN016</c>, and no finding for the page.
    /// </summary>
    /// <remarks>
    /// The page carries 2 001 tokens on each side, one cell past the bound. What the row is really
    /// about is the second half: a guard that refused the page and then reported its 2 001 tokens
    /// as missing would fail the run for the right reason and blame the engine for it.
    /// </remarks>
    [Fact]
    public void A_page_past_the_alignment_bound_is_hrn016_and_no_finding()
    {
        const int Tokens = 2001;

        byte[] oracle = Write(Grid(Tokens, "o"));
        byte[] candidate = Write(Grid(Tokens, "c"));

        TextLayerDiffResult result = Diff(oracle, candidate);

        result.Findings.ShouldBeEmpty();
        result.TextDiffs.ShouldBeEmpty();
        result.Alignments.ShouldHaveSingleItem().Measured.ShouldBeFalse();

        HarnessDiagnostic diagnostic = result.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Code.Id.ShouldBe("HRN016");
        diagnostic.IsError.ShouldBeTrue("a page nobody measured has no verdict to give");
        diagnostic.Message.ShouldContain("2001 x 2001");
        diagnostic.Message.ShouldContain(TokenAlignment.MaxCells.ToString(CultureInfo.InvariantCulture));
        diagnostic.Message.ShouldNotContain("{");
    }

    /// <summary>
    /// FS-13 OPEN-22's fallback, through the pipeline: <c>HRN015</c>, and the file unmeasured.
    /// </summary>
    /// <param name="breakOracle">Whether it is the oracle that will not read.</param>
    /// <param name="side">The side the diagnostic must name.</param>
    /// <remarks>
    /// <para>The second half is the one that matters. Comparing a real text layer against an empty
    /// one is arithmetically fine and would report every token of the other document as missing or
    /// spurious — the reader's limit written down as a page of CRITICALs about the engine, and on
    /// the oracle side about an engine that did nothing wrong at all. So the file's text layer is
    /// not measured on <em>either</em> side, and the diagnostic is the whole of what the run
    /// records.</para>
    /// <para>The refusal is document-scoped rather than page-scoped for the same class of reason: a
    /// page that threw and a page with no text are the same value once the pages are a list, and
    /// the second is step 5c's garble rule.</para>
    /// </remarks>
    [Theory]
    [InlineData(true, "oracle")]
    [InlineData(false, "candidate")]
    public void A_document_the_reader_refuses_is_hrn015_and_the_file_is_not_measured(bool breakOracle, string side)
    {
        byte[] sound = Write(Rows(("Alpha", 96.0), ("Beta", 116.0), ("Gamma", 136.0)));
        byte[] broken = [.. sound[..(sound.Length / 2)]];

        TextLayerDiffResult result = TextLayerDiff.Run(
            "synthetic",
            breakOracle ? broken : sound,
            breakOracle ? sound : broken,
            [new MediaBoxDelta(1, 0.0, 0.0)],
            []);

        HarnessDiagnostic diagnostic = result.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Code.Id.ShouldBe("HRN015");
        diagnostic.IsError.ShouldBeTrue("a file nobody could read has no text verdict to give");
        diagnostic.Line.ShouldStartWith("HRN015: Text extraction failed for synthetic: " + side + ": ");
        diagnostic.Message.ShouldNotContain("{");

        // Nothing is claimed about the file: no finding, no diff, no edge, no alignment.
        result.Findings.ShouldBeEmpty();
        result.TextDiffs.ShouldBeEmpty();
        result.Edges.ShouldBeEmpty();
        result.Alignments.ShouldBeEmpty();
        RubricVerdict.From(result.Findings).Band.ShouldBe('A', "a band D would be a claim this run cannot make");

        // And the side that did read is still there for a reader of the stored extraction.
        DocumentText refused = breakOracle ? result.Oracle : result.Candidate;
        DocumentText read = breakOracle ? result.Candidate : result.Oracle;
        refused.Readable.ShouldBeFalse();
        read.Readable.ShouldBeTrue();
        read.Pages[0].Tokens.ShouldNotBeEmpty();
    }

    /// <summary>Both sides refused is two diagnostics, and still no finding.</summary>
    [Fact]
    public void Two_documents_the_reader_refuses_are_two_diagnostics_and_no_finding()
    {
        byte[] sound = Write(Rows(("Alpha", 96.0)));
        byte[] broken = [.. sound[..(sound.Length / 2)]];

        TextLayerDiffResult result = Diff(broken, broken);

        result.Diagnostics.Count.ShouldBe(2);
        result.Diagnostics.ShouldAllBe(entry => entry.Code.Id == "HRN015");
        result.Diagnostics[0].Message.ShouldContain("oracle: ");
        result.Diagnostics[1].Message.ShouldContain("candidate: ");
        result.Findings.ShouldBeEmpty();
    }

    /// <summary>
    /// A refused document is stored as an empty extraction that says why it is empty.
    /// </summary>
    /// <remarks>
    /// RUBRIC §1.3 asks that a finding be reproducible from the stored extraction. There is no
    /// finding here — but a reader of `runs/text-extractions/` still has to be able to tell a
    /// document with no text from one nobody could read, and an empty `pages` array alone cannot.
    /// </remarks>
    [Fact]
    public void A_refused_documents_stored_extraction_says_why_it_is_empty()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-refused-");
        try
        {
            byte[] sound = Write(Rows(("Alpha", 96.0)));
            byte[] broken = [.. sound[..(sound.Length / 2)]];

            TextLayerDiffResult result = TextLayerDiff.Run(
                "refused",
                broken,
                sound,
                [],
                [],
                new TextExtractionStore(temp.FullName));

            using var refused = JsonDocument.Parse(File.ReadAllText(result.OracleExtractionPath.ShouldNotBeNull()));
            refused.RootElement.GetProperty("pages").GetArrayLength().ShouldBe(0);
            refused.RootElement.GetProperty("unreadable").GetString().ShouldNotBeNullOrEmpty();

            using var read = JsonDocument.Parse(File.ReadAllText(result.CandidateExtractionPath.ShouldNotBeNull()));
            read.RootElement.GetProperty("pages").GetArrayLength().ShouldBe(1);
            read.RootElement.GetProperty("unreadable").ValueKind.ShouldBe(JsonValueKind.Null);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>
    /// FS-13 OPEN-3's fallback, through the pipeline: <c>HRN014</c>, warn, and the page measured.
    /// </summary>
    [Fact]
    public void A_right_to_left_page_is_hrn014_and_is_still_measured()
    {
        byte[] document = MinimalPdf.Write(new MinimalPdfDocument(
            WidthPt,
            HeightPt,
            [new MinimalPdfFont("F1", "Helvetica", [new MinimalPdfUnicodeEntry('a', 'א')])],
            [MinimalPdfPage.OfText(new MinimalPdfText("aaa", 72.0, 96.0))]));

        TextLayerDiffResult result = Diff(document, document);

        HarnessDiagnostic[] notes = [.. result.Diagnostics];
        notes.Length.ShouldBe(2, "one per document: " + string.Join("; ", notes.Select(static note => note.Line)));
        notes.ShouldAllBe(note => note.Code.Id == "HRN014");
        notes.ShouldAllBe(note => !note.IsError);
        notes[0].Message.ShouldContain("oracle: right-to-left script");
        notes[1].Message.ShouldContain("candidate: right-to-left script");
        notes.ShouldAllBe(note => note.Message.Contains("OPEN-3"));

        // The fallback records a deviation; it does not refuse the page or invent a finding.
        result.Findings.ShouldBeEmpty();
        result.Oracle.Pages[0].Tokens.ShouldNotBeEmpty();
    }

    /// <summary>
    /// RUBRIC §1.3: the extraction the findings came out of is stored with the run.
    /// </summary>
    [Fact]
    public void The_normalised_extraction_is_persisted_where_the_run_can_be_reproduced_from_it()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-text-");
        try
        {
            var store = new TextExtractionStore(temp.FullName);
            TextLayerDiffResult result = TextLayerDiff.Run(
                HarnessPairs.NumberTypo,
                HarnessPairs.OracleBytes(HarnessPairs.NumberTypo),
                HarnessPairs.CandidateBytes(HarnessPairs.NumberTypo),
                [new MediaBoxDelta(1, 0.0, 0.0)],
                [],
                store);

            string oraclePath = result.OracleExtractionPath.ShouldNotBeNull();
            string candidatePath = result.CandidateExtractionPath.ShouldNotBeNull();
            Path.GetFileName(oraclePath).ShouldBe(TextExtractionStore.OracleFileName);
            Path.GetFileName(candidatePath).ShouldBe(TextExtractionStore.CandidateFileName);
            Path.GetFileName(Path.GetDirectoryName(oraclePath)!).ShouldBe(HarnessPairs.NumberTypo);

            using var stored = JsonDocument.Parse(File.ReadAllText(oraclePath));
            JsonElement root = stored.RootElement;

            root.GetProperty("schemaVersion").GetInt32().ShouldBe(TextExtractionStore.SchemaVersion);
            root.GetProperty("corpusId").GetString().ShouldBe(HarnessPairs.NumberTypo);
            root.GetProperty("side").GetString().ShouldBe("oracle");
            root.GetProperty("anomalies").GetArrayLength().ShouldBe(0);

            JsonElement page = root.GetProperty("pages")[0];
            page.GetProperty("page").GetInt32().ShouldBe(1);
            page.GetProperty("widthPt").GetDouble().ShouldBe(HarnessPairs.PageWidthPt, 0.001);

            JsonElement[] tokens = [.. page.GetProperty("tokens").EnumerateArray()];
            tokens.Length.ShouldBe(result.Oracle.Pages[0].Tokens.Count);

            // The stored document is what a reader re-derives the drift from, so the coordinates
            // are the measurement rather than a rounding of it.
            for (int index = 0; index < tokens.Length; index++)
            {
                NormalisedToken token = result.Oracle.Pages[0].Tokens[index];
                tokens[index].GetProperty("text").GetString().ShouldBe(token.Text);
                tokens[index].GetProperty("leftPt").GetDouble().ShouldBe(token.LeftPt);
                tokens[index].GetProperty("baselineTopPt").GetDouble().ShouldBe(token.BaselineTopPt);
                tokens[index].GetProperty("line").GetInt32().ShouldBe(token.Line);
            }

            // The finding the fixture expects is reproducible from that document alone.
            tokens.Select(static token => token.GetProperty("text").GetString()).ShouldContain("234,56");
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>Without a store nothing is written, and the run says so.</summary>
    [Fact]
    public void Without_a_store_no_extraction_is_persisted()
    {
        TextLayerDiffResult result = Diff(
            HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair),
            HarnessPairs.CandidateBytes(HarnessPairs.IdenticalPair));

        result.OracleExtractionPath.ShouldBeNull();
        result.CandidateExtractionPath.ShouldBeNull();
    }

    /// <summary>A corpus id that would climb out of the store's root is refused a directory.</summary>
    [Fact]
    public void A_corpus_id_that_would_leave_the_store_root_is_flattened()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("rendlio-harness-store-");
        try
        {
            var store = new TextExtractionStore(temp.FullName);
            var empty = new DocumentText([], []);

            foreach (string id in new[] { "..", ".", "a/b", string.Empty })
            {
                string written = store.Write(id, oracleSide: true, empty);

                Path.GetFullPath(written).ShouldStartWith(
                    Path.GetFullPath(temp.FullName) + Path.DirectorySeparatorChar,
                    Case.Sensitive,
                    id);
            }
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public void Step_5_refuses_nulls_and_observes_a_cancelled_token()
    {
        byte[] document = HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair);

        Should.Throw<ArgumentNullException>(() => TextLayerDiff.Run(null!, document, document, [], []));
        Should.Throw<ArgumentNullException>(() => TextLayerDiff.Run("x", null!, document, [], []));
        Should.Throw<ArgumentNullException>(() => TextLayerDiff.Run("x", document, null!, [], []));
        Should.Throw<ArgumentNullException>(() => TextLayerDiff.Run("x", document, document, null!, []));
        Should.Throw<ArgumentNullException>(() => TextLayerDiff.Run("x", document, document, [], null!));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(
            () => TextLayerDiff.Run("x", document, document, [], [], store: null, cancelled.Token));
    }

    /// <summary>Steps 1-3 and step 5 over one committed pair, step 1 skipped.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The run state.</returns>
    private static Task<DiffPipelineState> Run(string fixtureId) =>
        DiffPipeline.RunAsync(
            new DiffPipelineRequest(
                fixtureId,
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName),
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.CandidateFileName)),
            adapter: null);

    /// <summary>Step 5 alone, over two documents written on the fly.</summary>
    /// <param name="oracle">The oracle's bytes.</param>
    /// <param name="candidate">The candidate's bytes.</param>
    /// <param name="substitutions">What the compat report recorded, if anything.</param>
    /// <returns>The step's measurements.</returns>
    /// <remarks>
    /// The media-box deltas are zero for every page: these pages are all the same size, so the four
    /// page edges contribute nothing and every drift number below is a token's.
    /// </remarks>
    private static TextLayerDiffResult Diff(
        byte[] oracle,
        byte[] candidate,
        IReadOnlyList<FontSubstitution>? substitutions = null)
    {
        int pages = Math.Max(Pages(oracle), Pages(candidate));

        return TextLayerDiff.Run(
            "synthetic",
            oracle,
            candidate,
            [.. Enumerable.Range(1, pages).Select(static page => new MediaBoxDelta(page, 0.0, 0.0))],
            substitutions ?? []);
    }

    /// <summary>How many pages a written document has.</summary>
    /// <param name="pdf">The document's bytes.</param>
    /// <returns>The page count.</returns>
    private static int Pages(byte[] pdf) => TextLayer.Extract(pdf).PageCount;

    /// <summary>
    /// A pair whose candidate fits the same words onto one line fewer.
    /// </summary>
    /// <returns>The two documents.</returns>
    /// <remarks>
    /// Three words on three lines against three words on two, with every word matched: the matched
    /// tokens occupy a different number of lines and nothing else about the page differs. That is
    /// RUBRIC M2's second clause and M5's, and which of the two fires is decided by whether a
    /// substitution was recorded.
    /// </remarks>
    private static (byte[] Oracle, byte[] Candidate) Reflowed() => (
        Write(Rows(("Alpha", 96.0), ("Beta", 116.0), ("Gamma", 136.0))),
        Write(new MinimalPdfPage(
            [],
            [
                new MinimalPdfText("Alpha", 72.0, 96.0),
                new MinimalPdfText("Beta", 216.0, 96.0),
                new MinimalPdfText("Gamma", 72.0, 116.0),
            ])));

    /// <summary>One page, one word per row, all in column 1.</summary>
    /// <param name="rows">The words and their baselines, from the page's top edge.</param>
    /// <returns>The page.</returns>
    private static MinimalPdfPage Rows(params (string Text, double BaselineTopPt)[] rows) => new(
        [],
        [.. rows.Select(static row => new MinimalPdfText(row.Text, 72.0, row.BaselineTopPt))]);

    /// <summary>One page holding a stated number of distinct one-word rows.</summary>
    /// <param name="tokens">How many words.</param>
    /// <param name="prefix">What to prefix each word with, so two grids share no token.</param>
    /// <returns>The page.</returns>
    /// <remarks>
    /// Laid out in columns of 60 rows so the page holds thousands of words without any two sharing
    /// a place. Nothing about the geometry matters here — the row is about a token count.
    /// </remarks>
    private static MinimalPdfPage Grid(int tokens, string prefix) => new(
        [],
        [
            .. Enumerable.Range(0, tokens).Select(index => new MinimalPdfText(
                prefix + index.ToString(CultureInfo.InvariantCulture),
                20.0 + ((index / 60) * 40.0),
                20.0 + ((index % 60) * 12.0),
                "F1",
                6.0)),
        ]);

    /// <summary>Writes a document over the plain Helvetica resource.</summary>
    /// <param name="pages">The pages.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Write(params MinimalPdfPage[] pages) => MinimalPdf.Write(
        new MinimalPdfDocument(WidthPt, HeightPt, [new MinimalPdfFont("F1", "Helvetica", [])], pages));
}
