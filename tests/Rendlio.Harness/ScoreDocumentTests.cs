using System.Globalization;
using System.Text.Json;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 6 over the committed pairs: the whole pipeline, the document it emits, and the
/// verdict each pair's own <c>expected.score.json</c> commits it to.
/// </summary>
/// <remarks>
/// <para><strong>Every pair, not a chosen few.</strong> FS-13 §Fixtures' ten rows each name one
/// difference and one conclusion, and until this front there was no step that produced a
/// conclusion — the earlier suites hold steps 2–3, 4 and 5 against the parts of a fragment their
/// own step can answer for. This is where the fragment is answered whole: the exhaustive CRITICAL
/// and MAJOR sets, the MINOR lower bound, the forbidden codes, the band, the acceptance, the page
/// counts, the skipped steps and the per-page SSIM.</para>
/// <para><strong>Read from the committed fragment, never restated here.</strong> A test that
/// repeated those values would be checking this file against itself; <see cref="ExpectedFragment"/>
/// is the one reader and <c>HarnessFixtureManifestTests</c> is what holds the fragments themselves
/// against FS-13 and the RUBRIC.</para>
/// <para><strong>No fidelity result is produced by any of this.</strong> Every input is a prepared
/// pair under <c>spec/fixtures/HARNESS/</c>, which is the arm <see cref="RubricSignatureGate"/>
/// exempts by construction — there is no corpus file and no Excel oracle behind a HARNESS pair, so
/// scoring one says nothing about the engine's fidelity. The gate is called rather than bypassed, so
/// that the exemption is exercised on the path the pipeline actually takes.</para>
/// </remarks>
public sealed class ScoreDocumentTests
{
    /// <summary>FS-13 §Fixtures' ten pairs, one per theory case.</summary>
    public static TheoryData<string> Pairs
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string fixtureId in HarnessPairs.All)
            {
                data.Add(fixtureId);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public async Task The_pack_scores_the_verdict_each_fragment_commits(string fixtureId)
    {
        var expected = ExpectedFragment.Read(fixtureId);
        (DiffPipelineState state, ScoreJson score) = await Score(fixtureId);

        state.StepsSkipped.ShouldBe(expected.StepsSkipped, ignoreOrder: false);
        score.Pages.Oracle.ShouldBe(expected.OraclePages);
        score.Pages.Candidate.ShouldBe(expected.CandidatePages);

        // The fragment's whole finding contract, over the classified list the document carries.
        IReadOnlyList<PipelineFinding> classified = RubricClassifier.Classify(state);
        expected.ShouldMatch(classified);

        score.Findings.Select(finding => finding.Code).ShouldBe(
            classified.Select(finding => finding.Code),
            ignoreOrder: false,
            customMessage: "the document carries the findings the classifier produced, in order");

        score.Verdict.ShouldBe(RubricVerdict.From(classified));
        score.Verdict.Band.ShouldBe(expected.Band);
        score.Verdict.Acceptable.ShouldBe(expected.Acceptable);

        Ssim(fixtureId, score);
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public async Task Every_pairs_document_passes_its_own_post_emit_schema_check(string fixtureId)
    {
        // HRN010. Run over the rendered bytes of every pair rather than over one, because the shapes
        // differ: a stopped file has no SSIM list, a clean one has no findings, and a band-D one has
        // a worstFindings that is the whole list.
        (_, ScoreJson score) = await Score(fixtureId);

        ScoreSchema.Validate(ScoreDocument.Render(score), fixtureId).ShouldBeNull();
    }

    [Fact]
    public async Task The_identical_pair_emits_a_document_with_no_findings_and_a_band_A_verdict()
    {
        // FS-13 §Fixtures row 1, and the row every other one is a one-line difference from.
        (_, ScoreJson score) = await Score(HarnessPairs.IdenticalPair);

        score.SchemaVersion.ShouldBe(1);
        score.CorpusId.ShouldBe(HarnessPairs.IdenticalPair);
        score.SsimPerPage.ShouldBe([1.0]);
        score.TextDiffs.ShouldBeEmpty();
        score.Findings.ShouldBeEmpty();
        score.WorstFindings.ShouldBeEmpty();
        score.Verdict.ShouldBe(new RubricVerdict('A', 0, 0, 0, true));
        score.RubricVersion.ShouldBe(RubricDocument.Version(HarnessFixturePaths.Root).Version);
    }

    [Fact]
    public async Task The_page_count_mismatch_emits_one_critical_and_no_ssim_at_all()
    {
        // FS-13 §Fixtures row 2: "Single C-PAGE-COUNT; band D; steps 4-5 skipped". The empty SSIM
        // list is the visible half of the skip in the document itself.
        (_, ScoreJson score) = await Score(HarnessPairs.PageCountMismatch);

        score.SsimPerPage.ShouldBeEmpty();
        score.TextDiffs.ShouldBeEmpty();

        ScoreFinding finding = score.Findings.ShouldHaveSingleItem();
        finding.Code.ShouldBe(FindingCodes.PageCount);
        finding.Severity.ShouldBe(FindingSeverity.Critical);
        finding.Page.ShouldBeNull("the mismatch is a fact about the file, not about a page");

        score.Verdict.Band.ShouldBe('D');
        score.Verdict.Acceptable.ShouldBeFalse();
        score.WorstFindings.ShouldBe(score.Findings);
    }

    [Fact]
    public async Task The_three_point_drift_scores_band_A_with_a_minor_and_no_major()
    {
        // FS-13 §Fixtures row 8. The row that makes the reading of RUBRIC M7 in
        // spec/fixtures/HARNESS/README.md §3 load-bearing: a colour finding over the moved column's
        // word boxes would put this file in band B and RUBRIC N2's whole MINOR band out of reach.
        (_, ScoreJson score) = await Score(HarnessPairs.Drift3Pt);

        score.Findings.Select(finding => finding.Code).Distinct(StringComparer.Ordinal)
            .ShouldBe([FindingCodes.Drift]);
        score.Verdict.Band.ShouldBe('A');
        score.Verdict.Majors.ShouldBe(0);
        score.Verdict.Criticals.ShouldBe(0);
    }

    [Fact]
    public async Task The_number_typo_scores_band_D_on_the_numeric_token_rule()
    {
        // FS-13 §Fixtures row 3, and RUBRIC §10's counterfactual 1 in miniature: one digit pair
        // transposed puts the file in band D whatever every other measurement says.
        (_, ScoreJson score) = await Score(HarnessPairs.NumberTypo);

        score.Findings.ShouldContain(finding => finding.Code == FindingCodes.TextNum);
        score.Findings.ShouldAllBe(finding => finding.Severity == FindingSeverity.Critical);
        score.Verdict.Band.ShouldBe('D');
        score.Verdict.Acceptable.ShouldBeFalse();

        score.TextDiffs.ShouldContain(diff => diff.Kind == TextDiffKind.NumericMismatch);
    }

    [Fact]
    public async Task The_colour_delta_pairs_cf_probe_becomes_the_major_the_row_names()
    {
        // FS-13 §Fixtures row 10, through the seam: the probe region arrives as committed fixture
        // data because a HARNESS pair has no workbook, and step 6 turns its 8.0 CIEDE2000 into M4.
        (_, ScoreJson score) = await Score(HarnessPairs.ColourDelta);

        ScoreFinding finding = score.Findings
            .Where(candidate => candidate.Severity == FindingSeverity.Major)
            .ToList()
            .ShouldHaveSingleItem();

        finding.Code.ShouldBe(FindingCodes.CfVisual);
        finding.Page.ShouldBe(1);

        RectPt region = finding.Region.ShouldNotBeNull();
        region.LeftPt.ShouldBe(HarnessPairs.FieldLeftPt);
        region.TopPt.ShouldBe(HarnessPairs.FieldTopPt);

        score.Verdict.Band.ShouldBe('B');
        score.Verdict.Acceptable.ShouldBeTrue("RUBRIC §5 admits up to two MAJOR findings");
    }

    [Fact]
    public void Worst_findings_are_ten_at_most_ordered_by_severity_then_page()
    {
        // FS-13 §3 step 6's own sentence, over a case no fixture reaches: twelve findings across
        // three severities and four pages, deliberately recorded out of order.
        ScoreFinding[] findings =
        [
            Finding(FindingCodes.Drift, 2),
            Finding(FindingCodes.SsimFloor, 3),
            Finding(FindingCodes.TextNum, 4),
            Finding(FindingCodes.MinorColour, 1),
            Finding(FindingCodes.EdgeDrift, 1),
            Finding(FindingCodes.Garbled, 2),
            Finding(FindingCodes.AntiAliasing, 3),
            Finding(FindingCodes.Colour, 4),
            Finding(FindingCodes.PageCount, null),
            Finding(FindingCodes.RowFlow, 2),
            Finding(FindingCodes.Kerning, null),
            Finding(FindingCodes.TextExtra, 1),
        ];

        IReadOnlyList<ScoreFinding> worst = ScoreDocument.Worst(findings);

        worst.Count.ShouldBe(ScoreDocument.WorstFindingsLimit);
        worst.Select(finding => finding.Code + ":" + Page(finding.Page)).ShouldBe(
            [
                // CRITICAL first, and the file-level one ahead of every paged one.
                "C-PAGE-COUNT:-",
                "C-TEXT-EXTRA:1",
                "C-GARBLED:2",
                "C-TEXT-NUM:4",

                // then MAJOR, by page
                "M-EDGE-DRIFT:1",
                "M-ROW-FLOW:2",
                "M-SSIM-FLOOR:3",
                "M-COLOUR:4",

                // then MINOR, by page — and the twelfth and eleventh fall off the end
                "N-KERN:-",
                "N-COLOUR:1",
            ],
            ignoreOrder: false);
    }

    [Fact]
    public void Worst_findings_keeps_the_order_two_findings_of_one_page_were_recorded_in()
    {
        // Determinism (FS-00 §3 R4): FS-13 §4.2 auto-files an issue quoting this list, so two runs
        // over one file have to quote the same ten in the same order.
        ScoreFinding[] findings =
        [
            Finding(FindingCodes.TextMissing, 1) with { Detail = "second" },
            Finding(FindingCodes.TextExtra, 1) with { Detail = "first" },
        ];

        ScoreDocument.Worst(findings).Select(finding => finding.Detail).ShouldBe(
            ["second", "first"],
            ignoreOrder: false);
    }

    [Fact]
    public void Worst_findings_of_a_short_list_is_the_whole_list()
    {
        ScoreFinding[] findings = [Finding(FindingCodes.Drift, 1)];

        ScoreDocument.Worst(findings).ShouldBe(findings);
        ScoreDocument.Worst([]).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_rendered_document_is_lf_with_one_trailing_newline_and_no_bom()
    {
        // The same normalisation every other artefact in this tree gets: an indented writer takes
        // its line ending from the platform, and a document whose bytes differ between this box and
        // a Linux runner is one nobody can diff.
        (_, ScoreJson score) = await Score(HarnessPairs.IdenticalPair);

        string rendered = ScoreDocument.Render(score);

        rendered.ShouldNotContain("\r");
        rendered.EndsWith("}\n", StringComparison.Ordinal).ShouldBeTrue();
        rendered[0].ShouldBe('{');
    }

    [Fact]
    public async Task The_document_names_its_fields_the_way_the_schema_sketch_does()
    {
        (_, ScoreJson score) = await Score(HarnessPairs.NumberTypo);

        using var document = JsonDocument.Parse(ScoreDocument.Render(score));

        document.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(ScoreSchema.Fields, ignoreOrder: false);

        // The enums are written as FS-13 §3.1's own identifiers rather than as numbers, so the
        // document spells what the schema sketch spells.
        document.RootElement.GetProperty("findings")[0].GetProperty("severity").GetString()
            .ShouldBe("Critical");
        document.RootElement.GetProperty("textDiffs")[0].GetProperty("kind").GetString()
            .ShouldBe("NumericMismatch");
    }

    [Fact]
    public async Task Two_runs_over_one_pair_render_identical_bytes()
    {
        (_, ScoreJson first) = await Score(HarnessPairs.ColourDelta);
        (_, ScoreJson second) = await Score(HarnessPairs.ColourDelta);

        ScoreDocument.Render(second).ShouldBe(ScoreDocument.Render(first));
    }

    [Fact]
    public async Task A_page_that_admits_no_ssim_window_is_named_and_its_document_is_refused()
    {
        // FS-13 OPEN-24. §3.1 types `ssimPerPage` IReadOnlyList<double>, so step 4 hands step 6 no
        // list at all when one page admits no window (a page under 11 px in either axis) rather than
        // inventing a value for it — and step 6 composes §3.1's only legal shape for that, the empty
        // list a stop carries. The two are told apart by the C-PAGE-COUNT step 3's stop records —
        // the only stop that reaches step 6 having counted a page — and the page itself is named
        // beside the refusal because no field of the document can carry it.
        (DiffPipelineState measured, ScoreJson score) = await Score(HarnessPairs.IdenticalPair);

        ScoreDocument.UnmeasuredPages(measured).ShouldBeEmpty("every page of this pair measured");
        score.SsimPerPage.ShouldBe([1.0]);

        DiffPipelineState lost = measured with
        {
            Regions = measured.Regions.ShouldNotBeNull() with
            {
                Pages = [new PageSsim(1, null, 0L, false)],
            },
        };

        ScoreDocument.UnmeasuredPages(lost).ShouldHaveSingleItem()
            .ShouldContain("page 1 admits no SSIM window");

        ScoreJson silent = ScoreDocument.Compose(
            Authority([HarnessPairs.IdenticalPair]),
            Pins,
            lost);

        silent.SsimPerPage.ShouldBeEmpty();
        silent.Verdict.Band.ShouldBe('A', "which is the band nobody measured");

        HarnessDiagnostic invalid = ScoreSchema
            .Validate(ScoreDocument.Render(silent), HarnessPairs.IdenticalPair)
            .ShouldNotBeNull();

        invalid.Code.ShouldBeSameAs(Hrn.ScoreSchemaInvalid);
        invalid.IsError.ShouldBeTrue();
        invalid.Message.ShouldContain("carries neither a C-PAGE-COUNT nor a C-SHEET-PAGE-COUNT finding");
    }

    [Fact]
    public async Task A_page_that_admits_no_window_is_refused_beside_a_step_5_critical_too()
    {
        // The row above with one thing added: the numeric typo step 5 records. `DiffPipeline`
        // performs steps 1-3 and step 5, and `RegionAnalysis.Run` follows it, so a C-TEXT-NUM sits
        // in the findings WHILE step 4 measures — a CRITICAL is therefore no evidence that step 4
        // never ran, and a guard reading "carries no CRITICAL" would accept this document. It
        // asserts a stop (§3.1's empty list) and exhibits the step that stop precludes.
        //
        // The band is right either way; what a pass would lose is the record, and under FS-00 §3
        // the record is the deliverable. It is also what keeps `UnmeasuredPages` from being a
        // guarantee that holds only on the runs the guard happens to refuse.
        (DiffPipelineState measured, _) = await Score(HarnessPairs.IdenticalPair);

        DiffPipelineState lost = measured with
        {
            Regions = measured.Regions.ShouldNotBeNull() with
            {
                Pages = [new PageSsim(1, null, 0L, false)],
            },
            Findings =
            [
                .. measured.Findings,
                new PipelineFinding(
                    FindingCodes.TextNum,
                    1,
                    "oracle reads 1 234,56 and the candidate reads 1 234,65"),
            ],
        };

        ScoreJson typo = ScoreDocument.Compose(
            Authority([HarnessPairs.IdenticalPair]),
            Pins,
            lost);

        typo.SsimPerPage.ShouldBeEmpty();
        typo.Verdict.Band.ShouldBe('D', "the typo alone puts it there");
        typo.Findings
            .Any(static finding => string.Equals(
                finding.Code,
                FindingCodes.PageCount,
                StringComparison.Ordinal))
            .ShouldBeFalse("the premise: page counts matched, so step 3 did not stop this file");

        ScoreSchema
            .Validate(ScoreDocument.Render(typo), HarnessPairs.IdenticalPair)
            .ShouldNotBeNull()
            .Message
            .ShouldContain("carries neither a C-PAGE-COUNT nor a C-SHEET-PAGE-COUNT finding");

        // And the page is still named, which is the half of the record the bytes cannot carry.
        ScoreDocument.UnmeasuredPages(lost).ShouldHaveSingleItem()
            .ShouldContain("page 1 admits no SSIM window");
    }

    [Fact]
    public async Task An_already_cancelled_token_stops_step_6_before_a_document_exists()
    {
        // Compose's own contract. Argument validation precedes cancellation — the conventional
        // order, and the one `Composing_refuses_a_null_argument` pins from the other side — so this
        // arm hands it three valid arguments and only the token is wrong.
        (DiffPipelineState state, _) = await Score(HarnessPairs.IdenticalPair);
        ScoringAuthority authority = Authority([HarnessPairs.IdenticalPair]);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        Should.Throw<OperationCanceledException>(
            () => ScoreDocument.Compose(authority, Pins, state, cancelled.Token));

        // Control: the same three arguments compose under a live token, so the row is about the
        // token and not about a state Compose would have refused anyway.
        ScoreDocument.Compose(authority, Pins, state, CancellationToken.None).ShouldNotBeNull();
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public async Task A_pair_renders_the_same_document_under_a_comma_decimal_culture(string fixtureId)
    {
        // FS-00 §3 R4: determinism is a product feature, and a score.json is what a scoreboard, a
        // nightly gate and an auto-filed regression issue read (FS-13 §4.2). System.Text.Json writes
        // ssimPerPage invariantly whatever the ambient culture, so the trap here is not the
        // serializer — it is the hand-formatted decimals inside every `detail`, written by
        // RubricClassifier's string.Create. A run on a German host must not emit "floor of 0,9700".
        string invariant = ScoreDocument.Render((await Score(fixtureId)).Score);
        string hostile = await InCommaDecimalCulture(async () =>
            ScoreDocument.Render((await Score(fixtureId)).Score));

        hostile.ShouldBe(invariant);

        // And the document is still one HRN010 accepts: byte-equality alone would be satisfied by
        // two equally broken runs.
        ScoreSchema.Validate(hostile, fixtureId).ShouldBeNull();
    }

    [Fact]
    public async Task The_documents_the_culture_row_guards_really_do_carry_hand_formatted_decimals()
    {
        // The anti-inert arm. A culture row over documents whose every number came from
        // System.Text.Json would be a no-op that reads as coverage, so this names two details the
        // classifier formats itself and pins the decimal point in each. If a fixture stops
        // producing these findings this reddens here rather than quietly hollowing out the row
        // above.
        Details(HarnessPairs.SsimDegraded, await Score(HarnessPairs.SsimDegraded))
            .ShouldContain(detail => detail.Contains("floor of 0.9700", StringComparison.Ordinal));

        Details(HarnessPairs.ColourDelta, await Score(HarnessPairs.ColourDelta))
            .ShouldContain(detail => detail.Contains("M4's 5.0", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Composing_refuses_a_null_argument()
    {
        (DiffPipelineState state, _) = await Score(HarnessPairs.IdenticalPair);
        ScoringAuthority authority = Authority([HarnessPairs.IdenticalPair]);

        Should.Throw<ArgumentNullException>(() => ScoreDocument.UnmeasuredPages(null!));
        Should.Throw<ArgumentNullException>(() => ScoreDocument.Compose(null!, Pins, state));
        Should.Throw<ArgumentNullException>(() => ScoreDocument.Compose(authority, null!, state));
        Should.Throw<ArgumentNullException>(() => ScoreDocument.Compose(authority, Pins, null!));
        Should.Throw<ArgumentNullException>(() => ScoreDocument.Render((ScoreJson)null!));
        Should.Throw<ArgumentNullException>(() => ScoreDocument.Render((AdjudicationReport)null!));
        Should.Throw<ArgumentNullException>(() => ScoreDocument.Worst(null!));
    }

    /// <summary>
    /// The run pins a self-test scores under.
    /// </summary>
    /// <remarks>
    /// Synthetic, and they have to be: a HARNESS pair is two prepared PDFs (FS-13 §Fixtures), so
    /// there is no engine run behind the candidate and no Excel export behind the oracle. Nothing
    /// asserted here reads them — they are the three fields §3.1 requires and a fixture cannot fix,
    /// which is the reason the committed fragments carry none of them.
    /// </remarks>
    private static ScoreRunPins Pins { get; } = new(
        new EngineInfo("Rendlio Sheets", "0.0.0-fixture"),
        new OracleInfo("0.0.0.0", "NONE"),
        "ofl-only");

    /// <summary>
    /// Runs <paramref name="body"/> with a comma-decimal current culture, then restores it.
    /// </summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="body">The work to run under the hostile culture.</param>
    /// <returns>The body's result.</returns>
    /// <remarks>
    /// The repo builds with <c>InvariantGlobalization=true</c> (Directory.Build.props), so this test
    /// host cannot construct <c>de-DE</c>; a clone of the invariant culture carrying a comma decimal
    /// separator is hostile in exactly the way that matters and needs no ICU data, so it behaves
    /// identically on the Linux leg. Same technique and same reasoning as
    /// <c>Rendlio.Engine.Tests.OutputCultureInvarianceTests</c>.
    /// <see cref="CultureInfo.CurrentCulture"/> flows with the execution context, so it survives the
    /// awaits inside <paramref name="body"/> and leaves a concurrently running collection alone.
    /// </remarks>
    private static async Task<T> InCommaDecimalCulture<T>(Func<Task<T>> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            culture.NumberFormat.NegativeSign = "!";
            CultureInfo.CurrentCulture = culture;

            // Self-check: if the culture ever stops being hostile these rows become no-ops.
            0.9700.ToString(CultureInfo.CurrentCulture).ShouldBe("0,97");

            return await body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>Runs FS-13 §3 steps 1–6 over one committed pair, step 1 skipped.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The run state and the document step 6 composed from it.</returns>
    private static async Task<(DiffPipelineState State, ScoreJson Score)> Score(string fixtureId)
    {
        DiffPipelineState state = await DiffPipeline.RunAsync(
            new DiffPipelineRequest(
                fixtureId,
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName),
                HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.CandidateFileName)),
            adapter: null);

        state = RegionAnalysis.Run(state, Sources(fixtureId));

        return (state, ScoreDocument.Compose(Authority([fixtureId]), Pins, state));
    }

    /// <summary>The fixture-only authority the gate grants a run over prepared pairs.</summary>
    /// <param name="fixtureIds">The pairs the run reads.</param>
    /// <returns>The authority.</returns>
    private static ScoringAuthority Authority(IReadOnlyList<string> fixtureIds)
    {
        string version = RubricDocument.Version(HarnessFixturePaths.Root).Version!;

        RubricSignatureGate.Result gate = RubricSignatureGate.Check(
            HarnessFixturePaths.Root,
            version,
            signedDate: null,
            version,
            [
                .. fixtureIds.SelectMany(fixtureId => new[]
                {
                    HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName),
                    HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.CandidateFileName),
                }),
            ]);

        gate.Refusal.ShouldBeNull("a prepared pair is exempt while RUBRIC §12 is unsigned");
        return gate.Authority.ShouldNotBeNull();
    }

    /// <summary>Step 4's sources for one pair: the oracle's masks, the absent workbook, and — where
    /// the fragment names one — the committed region file.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <returns>The sources, in the order step 4 consults them.</returns>
    private static IRegionSource[] Sources(string fixtureId)
    {
        List<IRegionSource> sources =
        [
            new OracleRegionMasks(
                File.ReadAllBytes(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.OracleFileName))),
            RegionSources.WorkbookProbes(),
        ];

        using var fragment = JsonDocument.Parse(
            File.ReadAllText(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.FragmentFileName)));

        if (fragment.RootElement.GetProperty("probeRegions").GetString() is { } file)
        {
            sources.Add(new FixtureRegionFile(HarnessFixturePaths.FixtureFile(fixtureId, file)));
        }

        return [.. sources];
    }

    /// <summary>
    /// Every <c>detail</c> the rendered document carries, decoded.
    /// </summary>
    /// <param name="fixtureId">The pair, for the schema check.</param>
    /// <param name="run">The run state and its document.</param>
    /// <returns>One string per finding, in the document's own order.</returns>
    /// <remarks>
    /// Read out of the rendered bytes rather than off the record, so what is asserted is what a
    /// consumer reads. It has to be decoded to be asserted on: <c>System.Text.Json</c>'s default
    /// encoder escapes an apostrophe, and every non-ASCII character such as the section sign,
    /// into six-character JSON escape sequences, so a raw substring test against a detail
    /// carrying either silently never matches.
    /// </remarks>
    private static IReadOnlyList<string> Details(
        string fixtureId,
        (DiffPipelineState State, ScoreJson Score) run)
    {
        string json = ScoreDocument.Render(run.Score);
        ScoreSchema.Validate(json, fixtureId).ShouldBeNull();

        using var document = JsonDocument.Parse(json);

        return
        [
            .. document.RootElement.GetProperty("findings").EnumerateArray()
                .Select(static finding => finding.GetProperty("detail").GetString()!),
        ];
    }

    /// <summary>Holds a document's <c>ssimPerPage</c> against what the fragment commits.</summary>
    /// <param name="fixtureId">The pair.</param>
    /// <param name="score">The composed document.</param>
    private static void Ssim(string fixtureId, ScoreJson score)
    {
        using var fragment = JsonDocument.Parse(
            File.ReadAllText(HarnessFixturePaths.FixtureFile(fixtureId, HarnessPairs.FragmentFileName)));

        JsonElement committed = fragment.RootElement.GetProperty("ssimPerPage");
        if (committed.ValueKind == JsonValueKind.Null)
        {
            // Unconstrained by the fragment — but the document still owes one value per page, which
            // is the invariant ScoreSchema checks and the one a short list would break silently.
            score.SsimPerPage.Count.ShouldBe(score.Pages.Candidate);
            return;
        }

        if (committed.GetArrayLength() == 0)
        {
            score.SsimPerPage.ShouldBeEmpty("the fragment commits an empty list: step 4 never ran");
            return;
        }

        foreach (JsonElement entry in committed.EnumerateArray())
        {
            int page = entry.GetProperty("page").GetInt32();
            double measured = score.SsimPerPage[page - 1];

            if (entry.TryGetProperty("exactly", out JsonElement exactly))
            {
                measured.ShouldBe(exactly.GetDouble());
            }
            else
            {
                measured.ShouldBeLessThanOrEqualTo(entry.GetProperty("atMost").GetDouble());
            }
        }
    }

    /// <summary>One finding of a code, on a page.</summary>
    /// <param name="code">The RUBRIC code.</param>
    /// <param name="page">The page, or null for a file-level finding.</param>
    /// <returns>The finding.</returns>
    private static ScoreFinding Finding(string code, int? page) =>
        new(FindingCodes.SeverityOf(code), code, page, code + " on " + Page(page), null);

    /// <summary>A page number for a message, or the dash a file-level finding gets.</summary>
    /// <param name="page">The page, or null.</param>
    /// <returns>The token.</returns>
    private static string Page(int? page) =>
        page?.ToString(CultureInfo.InvariantCulture) ?? "-";
}
