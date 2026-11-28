namespace Rendlio.Harness;

/// <summary>
/// FS-13 HRN010 — the post-emit self-check, and every way of failing it.
/// </summary>
/// <remarks>
/// <para>The rows below mutate the <em>rendered bytes</em> of a valid document, one property at a
/// time, and each one is a way a composer could go wrong without anything else noticing: a field
/// dropped from the record, a code invented, a severity that disagrees with RUBRIC §3, a band that
/// disagrees with its own counts, a <c>worstFindings</c> in the wrong order. A schema check that
/// only proved the document parses would catch none of them.</para>
/// <para><c>ScoreDocumentTests</c> holds the other direction: every committed pair's document passes
/// this check. A validator nothing valid passes is as useless as one nothing fails.</para>
/// </remarks>
public sealed class ScoreSchemaTests
{
    private const string Id = "PUB-0113";

    [Fact]
    public void A_valid_document_raises_nothing()
    {
        ScoreSchema.Validate(Valid, Id).ShouldBeNull();
    }

    [Fact]
    public void The_diagnostic_is_hrn010_at_error_severity_and_names_the_file_and_the_reason()
    {
        HarnessDiagnostic entry = ScoreSchema.Validate("not json at all", Id).ShouldNotBeNull();

        entry.Code.ShouldBeSameAs(Hrn.ScoreSchemaInvalid);
        entry.IsError.ShouldBeTrue("FS-13's Severity column reads 'error' for HRN010");
        entry.Line.ShouldStartWith("HRN010: score.json schema validation failed for " + Id + ": ");
        entry.Message.ShouldNotContain("{");
    }

    [Fact]
    public void A_document_that_is_not_an_object_is_refused()
    {
        Reason("[]").ShouldContain("not an object");
    }

    [Fact]
    public void A_field_fs13_declares_and_the_document_omits_is_refused()
    {
        Reason(Without("\"rubricVersion\": \"1.0.0\",")).ShouldContain("FS-13 §3.1 declares");
    }

    [Fact]
    public void A_field_fs13_does_not_declare_is_refused()
    {
        // The set is closed in both directions. A composer that added a field would otherwise ship a
        // document its consumers have no schema for.
        Reason(Valid.Replace(
            "\"schemaVersion\": 1,",
            "\"schemaVersion\": 1,\n  \"notes\": \"extra\",",
            StringComparison.Ordinal))
            .ShouldContain("notes");
    }

    [Fact]
    public void A_document_whose_fields_are_out_of_order_is_refused()
    {
        // Order is part of the shape here, and cheaply so: FS-13 §3.1 declares the record's fields in
        // one order and a reader diffing two runs' documents should never see a reordering.
        string reordered = Valid
            .Replace("\"schemaVersion\": 1,\n  \"corpusId\": \"" + Id + "\",",
                "\"corpusId\": \"" + Id + "\",\n  \"schemaVersion\": 1,",
                StringComparison.Ordinal);

        Reason(reordered).ShouldContain("FS-13 §3.1 declares");
    }

    [Fact]
    public void A_wrong_schema_version_is_refused()
    {
        Reason(Valid.Replace("\"schemaVersion\": 1,", "\"schemaVersion\": 2,", StringComparison.Ordinal))
            .ShouldContain("schemaVersion is not 1");
    }

    [Fact]
    public void A_field_holding_the_wrong_type_is_a_reason_and_never_a_throw()
    {
        // The self-check exists to turn a bad document into a diagnostic, so it may not itself throw
        // on one. `GetInt32` over a string is the shortest way to prove the guard is there.
        Reason(Valid.Replace("\"schemaVersion\": 1,", "\"schemaVersion\": \"1\",", StringComparison.Ordinal))
            .ShouldContain("does not hold the type");
    }

    [Fact]
    public void An_empty_identifying_field_is_refused()
    {
        Reason(Valid.Replace("\"corpusId\": \"" + Id + "\"", "\"corpusId\": \"\"", StringComparison.Ordinal))
            .ShouldContain("corpusId is empty");

        Reason(Valid.Replace(
            "\"rubricVersion\": \"1.0.0\"",
            "\"rubricVersion\": \" \"",
            StringComparison.Ordinal))
            .ShouldContain("rubricVersion is empty");
    }

    [Fact]
    public void A_code_outside_the_closed_set_is_refused()
    {
        // FS-13 §3.1's set is closed and a nineteenth member is an edit to that sentence. A document
        // carrying one would be a code addition that never went through the FS.
        Reason(Valid.Replace("\"M-SSIM-FLOOR\"", "\"M-BLURRY\"", StringComparison.Ordinal))
            .ShouldContain("not in FS-13 §3.1's closed set");
    }

    [Fact]
    public void A_severity_that_disagrees_with_the_rubric_is_refused()
    {
        // RUBRIC §3 fixes one severity per code. A document recording M-SSIM-FLOOR as MINOR would
        // put the file a band better than the rubric says, and the verdict beside it would agree.
        Reason(Valid.Replace(
            "\"severity\": \"Major\",\n      \"code\": \"M-SSIM-FLOOR\"",
            "\"severity\": \"Minor\",\n      \"code\": \"M-SSIM-FLOOR\"",
            StringComparison.Ordinal))
            .ShouldContain("RUBRIC §3 gives it Major");
    }

    [Fact]
    public void A_finding_with_no_detail_is_refused()
    {
        // RUBRIC §1.3 asks that every cited finding be reproducible from the stored artefacts, and
        // the detail is where the numbers are. A blank one is a code with no evidence.
        Reason(Valid.Replace(
            "\"detail\": \"page SSIM 0.9412 is below the floor\"",
            "\"detail\": \"\"",
            StringComparison.Ordinal))
            .ShouldContain("carries no detail");
    }

    [Fact]
    public void A_verdict_whose_counts_disagree_with_the_findings_is_refused()
    {
        Reason(Valid.Replace("\"majors\": 1,", "\"majors\": 0,", StringComparison.Ordinal))
            .ShouldContain("(CRITICAL/MAJOR/MINOR)");
    }

    [Fact]
    public void A_band_that_disagrees_with_its_own_counts_is_refused()
    {
        Reason(Valid.Replace("\"band\": \"B\",", "\"band\": \"A\",", StringComparison.Ordinal))
            .ShouldContain("RUBRIC §6 gives 'B'");
    }

    [Fact]
    public void An_acceptance_that_disagrees_with_its_own_counts_is_refused()
    {
        Reason(Valid.Replace("\"acceptable\": true", "\"acceptable\": false", StringComparison.Ordinal))
            .ShouldContain("RUBRIC §5 gives true");
    }

    [Fact]
    public void An_ssim_list_that_is_not_one_value_per_page_is_refused()
    {
        // Empty is the shape of a run that never reached step 4, and the two rows below hold it to
        // exactly that. Anything else has to be one value per page, or every reader that indexes it
        // by page reads the wrong one.
        Reason(Valid.Replace(
            "[\n    0.9412,\n    0.9931\n  ]",
            "[\n    0.9412\n  ]",
            StringComparison.Ordinal))
            .ShouldContain("1 entr(y/ies) for 2 candidate page(s)");
    }

    [Fact]
    public void An_ssim_outside_the_metrics_own_range_is_refused()
    {
        Reason(Valid.Replace("0.9931", "1.4", StringComparison.Ordinal)).ShouldContain("[-1, 1]");
    }

    [Fact]
    public void An_empty_ssim_list_is_accepted_from_the_file_that_stopped_before_step_4()
    {
        // FS-13 §3 step 3's early exit, which spec/fixtures/HARNESS/harness-pagecount-mismatch
        // commits: two pages against one, nothing measured, one C-PAGE-COUNT. The only stop that
        // reaches step 6 having counted a page, and so the only shape this list is legal in.
        ScoreSchema.Validate(Stopped, Id).ShouldBeNull();
    }

    [Fact]
    public void An_empty_ssim_list_is_accepted_from_the_file_that_stopped_on_a_sheet_alone()
    {
        // The amendment's motivating case, and the one the arm above cannot reach: the document
        // totals AGREE at six pages, so the file carries no C-PAGE-COUNT at all and the per-sheet
        // code is the only evidence that step 4 never ran. Without the second disjunct of
        // ScoreDocument.Measured's `stopped` predicate this document is refused — which is HRN010
        // on every `harness score`, and so on every `run --smoke`, over exactly the files FS-13 §3
        // step 3's per-sheet half exists to report.
        SheetStopped.ShouldNotContain(
            FindingCodes.PageCount,
            Case.Sensitive,
            "C-SHEET-PAGE-COUNT does not contain C-PAGE-COUNT, so this arm is about the other code");
        ScoreSchema.Validate(SheetStopped, Id).ShouldBeNull();
    }

    [Fact]
    public void An_empty_ssim_list_from_a_file_that_reached_step_4_is_refused()
    {
        // The same empty list, the other reading: step 4 ran and one page admitted no SSIM window,
        // so `RegionAnalysisResult.SsimPerPage` is null and §3.1 has no shape for that (FS-13
        // OPEN-24). Composed as [] the two documents are byte-identical but for the C-PAGE-COUNT
        // step 3's stop carries — and without this rule a page nobody could measure scores its file
        // band A in silence, in a document a scoreboard and a nightly gate read.
        Reason(Valid.Replace("[\n    0.9412,\n    0.9931\n  ]", "[]", StringComparison.Ordinal))
            .ShouldContain("carries neither a C-PAGE-COUNT nor a C-SHEET-PAGE-COUNT finding");
    }

    [Theory]
    [MemberData(nameof(ContradictoryDocuments))]
    public void An_empty_ssim_list_beside_a_critical_that_is_not_step_3s_stop_is_refused(string arm)
    {
        // A CRITICAL is not evidence that step 4 never ran, and the pipeline's own order is why:
        // `DiffPipeline.RunAsync` performs steps 1-3 AND step 5, and `RegionAnalysis.Run` follows
        // it, so a step-5 C-TEXT-NUM sits in the findings while step 4 measures. Each row here is a
        // file with a numeric typo and one page too small to measure: the bytes assert a stop ([]
        // per §3.1) and exhibit the step that stop precludes, at once. Only step 3's stop counts a
        // page and does not measure it, and it says so by code.
        //
        // The first two arms carry findings ONLY step 4 can produce — `RubricClassifier` is the sole
        // source of a region-bearing finding and of M-SSIM-FLOOR, and it returns the state's
        // findings untouched when `Regions` is null. The third carries neither, and is the arm that
        // decides the rule cannot be written as "step 4 left a trace": it is refused for the same
        // reason as the other two, because the question the guard asks is which stop the document
        // claims, and this document claims none.
        Reason(Unmeasured(Arm(arm)))
            .ShouldContain(
                "carries neither a C-PAGE-COUNT nor a C-SHEET-PAGE-COUNT finding",
                customMessage: arm);
    }

    /// <summary>
    /// The arms above, by name — <c>PipelineFinding</c> is internal, so the theory carries the key
    /// and the method resolves it.
    /// </summary>
    public static TheoryData<string> ContradictoryDocuments =>
        [.. Arms.Select(static arm => arm.What)];

    [Fact]
    public void A_text_diff_kind_outside_the_five_is_refused()
    {
        Reason(Valid.Replace("\"NumericMismatch\"", "\"Reflowed\"", StringComparison.Ordinal))
            .ShouldContain("TextDiffKind");
    }

    [Fact]
    public void A_worst_findings_list_in_the_wrong_order_is_refused()
    {
        // FS-13 §3 step 6 fixes the order, and it is the order an auto-filed regression issue quotes
        // (§4.2). A list that opened with the MINOR would bury the CRITICAL.
        Reason(Swapped()).ShouldContain("not ordered CRITICAL > MAJOR > MINOR then by page");
    }

    [Fact]
    public void A_worst_findings_list_shorter_than_the_findings_it_summarises_is_refused()
    {
        Reason(Valid.Replace(
            "  \"worstFindings\": [\n" + Worst,
            "  \"worstFindings\": [\n",
            StringComparison.Ordinal))
            .ShouldContain("worstFindings is short");
    }

    [Fact]
    public void A_worst_findings_list_that_leaves_a_critical_out_of_the_ten_is_refused()
    {
        // Ten correctly ordered MINORs while a CRITICAL sits in `findings`: monotone by (severity,
        // page), exactly min(total, 10) long, every entry well formed. The auto-filed regression
        // issue FS-13 §4.2 builds from this list would open with an N-DRIFT and never mention the
        // page-count mismatch, which is the whole story of the file.
        Reason(Buried).ShouldContain("worstFindings[0]");
    }

    [Fact]
    public void The_validator_refuses_a_null_argument()
    {
        Should.Throw<ArgumentNullException>(() => ScoreSchema.Validate(null!, Id));
        Should.Throw<ArgumentNullException>(() => ScoreSchema.Validate(Valid, null!));
    }

    /// <summary>The reason a mutated document was refused.</summary>
    /// <param name="json">The document.</param>
    /// <returns>HRN010's rendered message.</returns>
    private static string Reason(string json) =>
        ScoreSchema.Validate(json, Id).ShouldNotBeNull().Message;

    /// <summary>The CRITICAL FS-13 §3 step 5 records, which is recorded before step 4 measures.</summary>
    private static PipelineFinding Typo { get; } = new(
        FindingCodes.TextNum,
        1,
        "oracle reads 1 234,56 and the candidate reads 1 234,65");

    /// <summary>
    /// The finding lists <see cref="ContradictoryDocuments"/> names, in a fixed order.
    /// </summary>
    /// <remarks>
    /// An array rather than a dictionary because the theory's row order is the file's, and a hash
    /// order would make two runs of one suite disagree about which row ran first.
    /// </remarks>
    private static (string What, PipelineFinding[] Findings)[] Arms { get; } =
    [
        (
            "a region-bearing M-COLOUR is step 4's and nothing else's",
            [
                Typo,
                new PipelineFinding(FindingCodes.Colour, 2, "colour error 6.2 over the chart region")
                {
                    Region = new RectPt(72.0, 240.0, 180.0, 48.0),
                },
            ]
        ),
        (
            "M-SSIM-FLOOR is a page SSIM, which only step 4 measures",
            [
                Typo,
                new PipelineFinding(FindingCodes.SsimFloor, 1, "page SSIM 0.9412 is below the floor"),
            ]
        ),
        (
            "the typo alone: step 4 ran, found nothing, and the page is still unmeasured",
            [Typo]
        ),
    ];

    /// <summary>One arm's findings.</summary>
    /// <param name="what">The arm's name, as the theory row carries it.</param>
    /// <returns>The findings.</returns>
    private static PipelineFinding[] Arm(string what) =>
        Arms.Single(arm => string.Equals(arm.What, what, StringComparison.Ordinal)).Findings;

    /// <summary>
    /// A document that counted two candidate pages and carries no per-page SSIM at all.
    /// </summary>
    /// <param name="findings">The findings, in the order the steps recorded them.</param>
    /// <returns>The rendered document.</returns>
    /// <remarks>
    /// The verdict and the worst list come from the production types rather than from numbers typed
    /// here, so a row can only fail on the rule it is about: a hand-written band would let a
    /// document be refused for disagreeing with its own counts and read as if the SSIM rule fired.
    /// </remarks>
    private static string Unmeasured(IReadOnlyList<PipelineFinding> findings)
    {
        ScoreFinding[] entries =
        [
            .. findings.Select(static finding => new ScoreFinding(
                finding.Severity,
                finding.Code,
                finding.Page,
                finding.Detail,
                finding.Region)),
        ];

        return ScoreDocument.Render(new ScoreJson(
            ScoreDocument.SchemaVersion,
            Id,
            new EngineInfo("Rendlio Sheets", "0.1.0"),
            new OracleInfo("16.0.19029.20144", "MEC"),
            "ms-fonts",
            "1.0.0",
            new PageCounts(2, 2),
            [],
            [],
            entries,
            RubricVerdict.From(findings),
            ScoreDocument.Worst(entries)));
    }

    /// <summary>The valid document without one line.</summary>
    /// <param name="line">The line's text, without its indent.</param>
    /// <returns>The document.</returns>
    private static string Without(string line) =>
        Valid.Replace("  " + line + "\n", string.Empty, StringComparison.Ordinal);

    /// <summary>The valid document with its two worst findings swapped.</summary>
    /// <returns>The document.</returns>
    private static string Swapped() => Valid.Replace(
        Worst,
        """
            {
              "severity": "Minor",
              "code": "N-DRIFT",
              "page": 2,
              "detail": "max edge drift 3.0 pt",
              "region": null
            },
            {
              "severity": "Major",
              "code": "M-SSIM-FLOOR",
              "page": 1,
              "detail": "page SSIM 0.9412 is below the floor",
              "region": null
            }
        """.Replace("\r\n", "\n", StringComparison.Ordinal),
        StringComparison.Ordinal);

    /// <summary>The two entries of the valid document's <c>worstFindings</c>, in order.</summary>
    private const string Worst = """
            {
              "severity": "Major",
              "code": "M-SSIM-FLOOR",
              "page": 1,
              "detail": "page SSIM 0.9412 is below the floor",
              "region": null
            },
            {
              "severity": "Minor",
              "code": "N-DRIFT",
              "page": 2,
              "detail": "max edge drift 3.0 pt",
              "region": null
            }
        """;

    /// <summary>The CRITICAL an early exit records.</summary>
    private static ScoreFinding Stop { get; } = new(
        FindingSeverity.Critical,
        FindingCodes.PageCount,
        null,
        "2 oracle pages against 1 candidate page",
        null);

    /// <summary>Ten MINOR findings, one per page, already in FS-13 §3 step 6's order.</summary>
    private static IReadOnlyList<ScoreFinding> Minors { get; } =
    [
        .. Enumerable.Range(1, ScoreDocument.WorstFindingsLimit).Select(static page =>
            new ScoreFinding(
                FindingSeverity.Minor,
                FindingCodes.Drift,
                page,
                "max edge drift 3.0 pt",
                null)),
    ];

    /// <summary>
    /// The document FS-13 §3 step 3's early exit writes: page counts taken, nothing measured, one
    /// CRITICAL. The one shape an empty <c>ssimPerPage</c> is legal in.
    /// </summary>
    private static string Stopped { get; } = ScoreDocument.Render(new ScoreJson(
        ScoreDocument.SchemaVersion,
        Id,
        new EngineInfo("Rendlio Sheets", "0.1.0"),
        new OracleInfo("16.0.19029.20144", "MEC"),
        "ms-fonts",
        "1.0.0",
        new PageCounts(2, 1),
        [],
        [],
        [Stop],
        new RubricVerdict('D', 1, 0, 0, false),
        [Stop]));

    /// <summary>The two CRITICALs a per-sheet stop records, one per diverging sheet.</summary>
    private static IReadOnlyList<ScoreFinding> SheetStops { get; } =
    [
        new ScoreFinding(
            FindingSeverity.Critical,
            FindingCodes.SheetPageCount,
            null,
            "sheet Summary: 2 oracle pages against 3 candidate pages",
            null),
        new ScoreFinding(
            FindingSeverity.Critical,
            FindingCodes.SheetPageCount,
            null,
            "sheet Detail: 4 oracle pages against 3 candidate pages",
            null),
    ];

    /// <summary>
    /// The document FS-13 §3 step 3's per-sheet half writes when the document totals AGREE: six
    /// pages against six, nothing measured, one CRITICAL per diverging sheet — and no
    /// <c>C-PAGE-COUNT</c> anywhere in it. The shape
    /// <c>spec/fixtures/HARNESS/harness-sheet-pagecount</c> commits, and the one
    /// <see cref="Stopped"/> cannot reach, because that document's own page counts differ.
    /// </summary>
    private static string SheetStopped { get; } = ScoreDocument.Render(new ScoreJson(
        ScoreDocument.SchemaVersion,
        Id,
        new EngineInfo("Rendlio Sheets", "0.1.0"),
        new OracleInfo("16.0.19029.20144", "MEC"),
        "ms-fonts",
        "1.0.0",
        new PageCounts(6, 6),
        [],
        [],
        SheetStops,
        new RubricVerdict('D', 2, 0, 0, false),
        SheetStops));

    /// <summary>
    /// A document whose <c>worstFindings</c> is ten ordered MINORs with a CRITICAL left in
    /// <c>findings</c> — the case monotonicity alone cannot see.
    /// </summary>
    private static string Buried { get; } = ScoreDocument.Render(new ScoreJson(
        ScoreDocument.SchemaVersion,
        Id,
        new EngineInfo("Rendlio Sheets", "0.1.0"),
        new OracleInfo("16.0.19029.20144", "MEC"),
        "ms-fonts",
        "1.0.0",
        new PageCounts(10, 10),
        [.. Enumerable.Repeat(0.9931, 10)],
        [],
        [Stop, .. Minors],
        new RubricVerdict('D', 1, 0, 10, false),
        Minors));

    /// <summary>
    /// One valid document, rendered by the emitter itself so a mutation is a mutation of what a run
    /// really writes.
    /// </summary>
    private static string Valid { get; } = ScoreDocument.Render(new ScoreJson(
        ScoreDocument.SchemaVersion,
        Id,
        new EngineInfo("Rendlio Sheets", "0.1.0"),
        new OracleInfo("16.0.19029.20144", "MEC"),
        "ms-fonts",
        "1.0.0",
        new PageCounts(2, 2),
        [0.9412, 0.9931],
        [new TextDiff(1, TextDiffKind.NumericMismatch, "1 234,56", "1 234,65", null)],
        [
            new ScoreFinding(
                FindingSeverity.Major,
                FindingCodes.SsimFloor,
                1,
                "page SSIM 0.9412 is below the floor",
                null),
            new ScoreFinding(FindingSeverity.Minor, FindingCodes.Drift, 2, "max edge drift 3.0 pt", null),
        ],
        new RubricVerdict('B', 0, 1, 1, true),
        [
            new ScoreFinding(
                FindingSeverity.Major,
                FindingCodes.SsimFloor,
                1,
                "page SSIM 0.9412 is below the floor",
                null),
            new ScoreFinding(FindingSeverity.Minor, FindingCodes.Drift, 2, "max edge drift 3.0 pt", null),
        ]));
}
