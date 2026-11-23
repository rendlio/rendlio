namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 6's classification: RUBRIC §3's rules over step 4's measurements, §11's precedence
/// and completeness, and §3.1's chart/CF attribution.
/// </summary>
/// <remarks>
/// <para>Driven over hand-built measurements rather than over rasters. What is under test here is
/// the rule — which code a number becomes, and which findings a page is allowed to carry — and a
/// measurement produced by rasterising a fixture would make every one of these rows depend on
/// pdfium's arithmetic as well. <c>ScoreDocumentTests</c> is the other half: the committed pairs,
/// end to end, held against the verdicts their own fragments commit.</para>
/// <para>The thresholds are read out of <c>docs/RUBRIC.md</c> in
/// <see cref="The_thresholds_are_the_numbers_the_rubric_states"/>, so the constants below are
/// traceable to the document rather than to each other.</para>
/// </remarks>
public sealed class RubricClassifierTests
{
    private const string CfSource = "fixture-regions";
    private const string MaskSource = "oracle-masks";

    [Fact]
    public void The_thresholds_are_the_numbers_the_rubric_states()
    {
        // The harness measures and never redefines. Each of these appears in the rubric's own prose,
        // so a number moved in code without the document moving first reddens here.
        string rubric = File.ReadAllText(HarnessFixturePaths.Rubric);

        rubric.ShouldContain("The per-page SSIM floor is **0.9700**");
        RubricThresholds.SsimFloor.ShouldBe(0.9700);

        rubric.ShouldContain("colour error > 5.0 or region SSIM < 0.90 over a CF probed region");
        RubricThresholds.ColourError.ShouldBe(5.0);
        RubricThresholds.CfRegionSsimFloor.ShouldBe(0.90);

        rubric.ShouldContain("zero CRITICAL findings and at most 2 MAJOR findings");
        RubricThresholds.AcceptableMajors.ShouldBe(2);

        // The two drift numbers live beside the measurement that produces them, and are pinned here
        // as well so one list names every RUBRIC constant this pipeline holds.
        rubric.ShouldContain("Cumulative layout drift > 4.0 pt");
        EdgeDrift.MajorThresholdPt.ShouldBe(4.0);
        rubric.ShouldContain("drift ≤ 0.5 pt is measurement noise and ignored");
        EdgeDrift.NoiseFloorPt.ShouldBe(0.5);
    }

    [Fact]
    public void A_run_that_never_reached_step_4_is_returned_with_the_findings_it_already_had()
    {
        // FS-13 §3 steps 1 and 3 stop with steps 4-5 skipped, and the classifier has no input on
        // that path. Returning the same list rather than a copy of it is what makes "step 6 adds
        // nothing here" checkable.
        var stopped = new PipelineFinding(FindingCodes.PageCount, null, "2 pages against 1");
        DiffPipelineState state = State([stopped], regions: null);

        RubricClassifier.Classify(state).ShouldBe([stopped]);
    }

    [Fact]
    public void A_page_below_the_rubric_floor_takes_one_m_ssim_floor_naming_its_measurement()
    {
        DiffPipelineState state = State([], Result([Page(1, 0.9412, below: true)], []));

        PipelineFinding finding = RubricClassifier.Classify(state).ShouldHaveSingleItem();

        finding.Code.ShouldBe(FindingCodes.SsimFloor);
        finding.Severity.ShouldBe(FindingSeverity.Major);
        finding.Page.ShouldBe(1);
        finding.Region.ShouldBeNull("M6 is about a page, not a rectangle");
        finding.Detail.ShouldContain("0.9412");
        finding.Detail.ShouldContain("0.9700");
    }

    [Fact]
    public void A_page_at_the_floor_is_not_below_it()
    {
        // RUBRIC §3.2 M6 reads "< 0.9700", so exactly the floor passes. The comparison itself is
        // step 4's (PageSsim.BelowFloor); this row pins that step 6 reads that flag and does not
        // apply a second, looser one of its own.
        DiffPipelineState state = State([], Result([Page(1, RubricThresholds.SsimFloor, below: false)], []));

        RubricClassifier.Classify(state).ShouldBeEmpty();
    }

    [Fact]
    public void A_page_carrying_a_critical_adds_no_ssim_finding_but_keeps_every_other_finding_on_it()
    {
        // RUBRIC §11 rule 2, both halves in one row. The page is under the floor AND carries a
        // CRITICAL AND has a CF region well past the colour threshold: M6 goes, M4 stays.
        var garbled = new PipelineFinding(FindingCodes.Garbled, 1, "the candidate page extracts no text");

        DiffPipelineState state = State(
            [garbled],
            Result([Page(1, 0.81, below: true)], [Region(RegionKind.Cf, colourError: 9.8)]));

        IReadOnlyList<PipelineFinding> classified = RubricClassifier.Classify(state);

        classified.ShouldContain(garbled);
        classified.Select(finding => finding.Code)
            .ShouldNotContain(FindingCodes.SsimFloor, "RUBRIC §11 rule 2 suppresses M6 on a CRITICAL page");
        classified.Count(finding => finding.Code == FindingCodes.CfVisual).ShouldBe(
            1,
            "rule 2 suppresses M6 and nothing else — 'all other independent findings on that page "
                + "are still recorded'");
    }

    [Fact]
    public void A_critical_on_one_page_does_not_suppress_another_pages_ssim_finding()
    {
        DiffPipelineState state = State(
            [new PipelineFinding(FindingCodes.TextNum, 1, "1 234,56 reads 1 234,65")],
            Result([Page(1, 0.5, below: true), Page(2, 0.94, below: true)], []));

        PipelineFinding finding = RubricClassifier.Classify(state)
            .Where(candidate => candidate.Code == FindingCodes.SsimFloor)
            .ToList()
            .ShouldHaveSingleItem();

        finding.Page.ShouldBe(2, "rule 2 is about the page that carries the CRITICAL, not the file");
    }

    [Fact]
    public void A_conditional_formatting_region_past_the_colour_threshold_is_one_major_and_only_one()
    {
        // RUBRIC §11 rule 1: one observation, one finding, the highest severity that matches. The
        // region also has a visible pixel diff, which is N3's and N1's territory — neither may be
        // recorded beside the MAJOR.
        DiffPipelineState state = State(
            [],
            Result([Page(1, 0.99, below: false)], [Region(RegionKind.Cf, colourError: 8.0)]));

        PipelineFinding finding = RubricClassifier.Classify(state).ShouldHaveSingleItem();

        finding.Code.ShouldBe(FindingCodes.CfVisual);
        finding.Severity.ShouldBe(FindingSeverity.Major);
        finding.Region.ShouldNotBeNull().ShouldBe(Bounds);
        finding.Detail.ShouldContain("8");
        finding.Detail.ShouldContain("M4");
    }

    [Fact]
    public void A_conditional_formatting_region_below_the_region_ssim_floor_is_a_major_on_its_own()
    {
        // M4's second arm. The colour error is inside the threshold, so only the SSIM can raise it.
        DiffPipelineState state = State(
            [],
            Result(
                [Page(1, 0.99, below: false)],
                [Region(RegionKind.Cf, colourError: 1.2, regionSsim: 0.87)]));

        PipelineFinding finding = RubricClassifier.Classify(state).ShouldHaveSingleItem();

        finding.Code.ShouldBe(FindingCodes.CfVisual);
        finding.Detail.ShouldContain("0.87");
        finding.Detail.ShouldContain("0.90");
    }

    [Fact]
    public void A_chart_region_past_the_colour_threshold_is_m_colour() => ColourMajor(RegionKind.Chart);

    [Fact]
    public void A_table_mask_past_the_colour_threshold_is_m_colour() => ColourMajor(RegionKind.Table);

    /// <summary>
    /// RUBRIC M7 — "any other probed region (fills, chart regions)". Other than M4's CF range, which
    /// is why the CF row above gets its own code over the same measurement.
    /// </summary>
    /// <param name="kind">The region kind under test.</param>
    /// <remarks>
    /// Two facts rather than a theory: <c>RegionKind</c> is internal to the pipeline library, and an
    /// xUnit theory method is public.
    /// </remarks>
    private static void ColourMajor(RegionKind kind)
    {
        DiffPipelineState state = State(
            [],
            Result([Page(1, 0.99, below: false)], [Region(kind, colourError: 12.5)]));

        PipelineFinding finding = RubricClassifier.Classify(state).ShouldHaveSingleItem();

        finding.Code.ShouldBe(FindingCodes.Colour);
        finding.Detail.ShouldContain("M7");
    }

    [Fact]
    public void A_colour_error_exactly_at_the_threshold_is_the_minor_and_not_the_major()
    {
        // M7 reads "> 5.0" and N3 reads "≤ 5.0", so the two partition the measurement at exactly the
        // threshold and 5.0 belongs to N3. The one value where an implementation can be off by a
        // rule.
        DiffPipelineState state = State(
            [],
            Result(
                [Page(1, 0.99, below: false)],
                [Region(RegionKind.Chart, colourError: RubricThresholds.ColourError)]));

        PipelineFinding finding = RubricClassifier.Classify(state).ShouldHaveSingleItem();

        finding.Code.ShouldBe(FindingCodes.MinorColour);
        finding.Severity.ShouldBe(FindingSeverity.Minor);
    }

    [Fact]
    public void A_region_whose_pixel_diffs_do_not_survive_the_erosion_is_anti_aliasing()
    {
        // RUBRIC §3.3 N1, stated exactly in the two counts step 4 records.
        DiffPipelineState state = State(
            [],
            Result(
                [Page(1, 0.99, below: false)],
                [Region(RegionKind.Text, colourError: 0.0, differing: 240, erodedDiffering: 0)]));

        PipelineFinding finding = RubricClassifier.Classify(state).ShouldHaveSingleItem();

        finding.Code.ShouldBe(FindingCodes.AntiAliasing);
        finding.Detail.ShouldContain("240");
        finding.Detail.ShouldContain("erosion");
    }

    [Fact]
    public void A_text_region_carries_no_colour_finding_at_either_severity()
    {
        // spec/fixtures/HARNESS/README.md §3's reading, forced by FS-13 §Fixtures row 8: band A for
        // a 3.0 pt column drift is unreachable if moving ink inside an oracle word box raises a
        // colour finding. §11.3's backstop does not fire either, and for the reason `Accounted`
        // states rather than because the page scored something: the drift finding carries no
        // rectangle, so it is a statement about the whole page and this region is inside it.
        var drift = new PipelineFinding(FindingCodes.Drift, 1, "max edge drift 3.0 pt");

        drift.Region.ShouldBeNull("a step-5 finding is about a token, not a rectangle");

        DiffPipelineState state = State(
            [drift],
            Result(
                [Page(1, 0.993, below: false)],
                [Region(RegionKind.Text, colourError: 96.4, differing: 900, erodedDiffering: 700)]));

        RubricClassifier.Classify(state).ShouldBe([drift]);
    }

    [Fact]
    public void A_page_that_visibly_differs_and_scores_nothing_takes_the_rule_11_3_minor()
    {
        // RUBRIC §11.3's completeness half, and the case it reaches mechanically: ink drawn in a
        // different colour at the same place, inside a text region. No token changed, nothing
        // drifted, and the colour rules do not reach a text region — so without this the page would
        // be reported clean.
        DiffPipelineState state = State(
            [],
            Result(
                [Page(1, 0.998, below: false)],
                [Region(RegionKind.Text, colourError: 41.2, differing: 5000, erodedDiffering: 4800)]));

        PipelineFinding finding = RubricClassifier.Classify(state).ShouldHaveSingleItem();

        finding.Severity.ShouldBe(FindingSeverity.Minor, "RUBRIC §11.3 records it as MINOR");
        finding.Code.ShouldBe(FindingCodes.MinorColour);
        FindingCodes.All.ShouldContain(finding.Code, "the finding-code set is closed (FS-13 §3.1)");
        finding.Detail.ShouldContain("§11.3");
        finding.Detail.ShouldContain("OPEN-23");
        finding.Detail.ShouldContain("41.2");
        finding.Region.ShouldNotBeNull().ShouldBe(Bounds);

        // And it is MINOR, so it never moves a band: the file is still A.
        RubricVerdict.From(RubricClassifier.Classify(state)).Band.ShouldBe('A');
    }

    [Fact]
    public void A_page_whose_own_ssim_finding_covers_it_takes_no_backstop()
    {
        // M6 is the page's, and it carries no rectangle: RUBRIC §4 states the floor over "any page"
        // and `SsimFloor` records it without one. So it accounts for every region on the page, and a
        // second MINOR restating the ink that pulled the page SSIM down would be noise. What this
        // row does NOT license is the page as the unit — see the two rows below.
        DiffPipelineState state = State(
            [],
            Result(
                [Page(1, 0.94, below: true)],
                [Region(RegionKind.Text, colourError: 41.2, differing: 5000, erodedDiffering: 4800)]));

        PipelineFinding finding = RubricClassifier.Classify(state).ShouldHaveSingleItem();

        finding.Code.ShouldBe(FindingCodes.SsimFloor);
        finding.Region.ShouldBeNull("which is why it accounts for a region it never named");
    }

    [Fact]
    public void A_region_no_rule_captured_is_recorded_beside_the_region_that_scored()
    {
        // RUBRIC §11.3's subject is the difference, not the page. Two regions, one rectangle each,
        // disjoint: the chart's 3.0 colour error is N3, and the text region's difference is captured
        // by nothing — M7 and N3 do not reach a text region, N1 needs the erosion to clear it, and
        // no token changed. A page-scoped gate drops the second as soon as the first is recorded,
        // which is the one outcome §11.3 forbids.
        DiffPipelineState state = State(
            [],
            Result(
                [Page(1, 0.998, below: false)],
                [
                    Region(RegionKind.Chart, colourError: 3.0),
                    Region(
                        RegionKind.Text,
                        colourError: 41.2,
                        differing: 5000,
                        erodedDiffering: 4800,
                        bounds: Elsewhere),
                ]));

        IReadOnlyList<PipelineFinding> classified = RubricClassifier.Classify(state);

        classified.Count.ShouldBe(2);
        classified.Select(finding => finding.Code).Distinct(StringComparer.Ordinal)
            .ShouldBe([FindingCodes.MinorColour], customMessage: "N3 and §11.3 share the code");

        PipelineFinding captured = classified[0];
        captured.Region.ShouldBe(Bounds);
        captured.Detail.ShouldNotContain("§11.3", customMessage: "the chart region's own rule fired");

        PipelineFinding backstop = classified[1];
        backstop.Region.ShouldBe(Elsewhere);
        backstop.Detail.ShouldContain("§11.3");
        backstop.Detail.ShouldContain("41.2");

        // Both MINOR, so the band is what the fixture rows say it is either way.
        RubricVerdict.From(classified).Band.ShouldBe('A');
    }

    [Fact]
    public void A_region_a_located_finding_overlaps_takes_no_backstop()
    {
        // The other arm of `Accounted`: a finding measured over a rectangle that meets this one is
        // the same ink seen by another observation, so §11 rule 1 has already had it. The chart
        // region's M7 rectangle overlaps the text region's.
        DiffPipelineState state = State(
            [],
            Result(
                [Page(1, 0.998, below: false)],
                [
                    Region(RegionKind.Chart, colourError: 12.5, bounds: Overlapping),
                    Region(RegionKind.Text, colourError: 41.2, differing: 5000, erodedDiffering: 4800),
                ]));

        PipelineFinding finding = RubricClassifier.Classify(state).ShouldHaveSingleItem();

        finding.Code.ShouldBe(FindingCodes.Colour);
        finding.Region.ShouldBe(Overlapping);
    }

    [Fact]
    public void Two_regions_no_rule_captured_are_two_records_and_not_one_summary()
    {
        // §11 rule 1's unit is the observation and a probed region is one, so two uncaptured
        // differences are two findings — each with its own rectangle, so each is reproducible from
        // the stored rasters on its own (RUBRIC §1.3). One record naming the worst of them would
        // lose the other.
        DiffPipelineState state = State(
            [],
            Result(
                [Page(1, 0.998, below: false)],
                [
                    Region(RegionKind.Text, colourError: 41.2, differing: 5000, erodedDiffering: 4800),
                    Region(
                        RegionKind.Text,
                        colourError: 7.5,
                        differing: 900,
                        erodedDiffering: 700,
                        bounds: Elsewhere),
                ]));

        IReadOnlyList<PipelineFinding> classified = RubricClassifier.Classify(state);

        classified.Select(finding => finding.Region).ShouldBe([Bounds, Elsewhere], ignoreOrder: false);
        classified.ShouldAllBe(finding => finding.Detail.Contains("§11.3", StringComparison.Ordinal));
        RubricVerdict.From(classified).Minors.ShouldBe(2);
    }

    [Fact]
    public void A_page_where_nothing_differs_takes_no_backstop()
    {
        DiffPipelineState state = State(
            [],
            Result(
                [Page(1, 1.0, below: false)],
                [Region(RegionKind.Text, colourError: 0.0, differing: 0, erodedDiffering: 0)]));

        RubricClassifier.Classify(state).ShouldBeEmpty();
    }

    [Fact]
    public void A_finding_over_a_chart_frame_is_chart_attributed()
    {
        // FS-13 §3.1: "a finding whose Region intersects a chart probe box is chart-attributed".
        ScoreFinding finding = Emitted(FindingCodes.Colour, 1, Bounds);

        IReadOnlyList<FindingAttribution> attributed = RubricClassifier.Attribute(
            [finding],
            [new ProbeRegion(1, RegionKind.Chart, Bounds, "workbook-probes")]);

        FindingAttribution entry = attributed.ShouldHaveSingleItem();
        entry.Chart.ShouldBeTrue();
        entry.Cf.ShouldBeFalse();
        entry.Kinds.ShouldBe("chart");
    }

    [Fact]
    public void A_chart_structural_finding_is_chart_attributed_with_no_region_at_all()
    {
        // RUBRIC §2's other arm: "or with code M-CHART-STRUCT". An adjudicated structural finding
        // may have no rectangle — a missing series is not a pixel measurement — and it is still the
        // chart's.
        IReadOnlyList<FindingAttribution> attributed = RubricClassifier.Attribute(
            [Emitted(FindingCodes.ChartStruct, 2, null)],
            []);

        attributed.ShouldHaveSingleItem().Chart.ShouldBeTrue();
    }

    [Fact]
    public void A_finding_that_only_abuts_a_probe_box_is_not_attributed_to_it()
    {
        // Intersection is over area. Two rectangles sharing an edge are next to each other, and an
        // attribution that counted that would put half a densely probed page in the chart bucket.
        var beside = new RectPt(Bounds.RightPt, Bounds.TopPt, 20.0, 20.0);

        RubricClassifier.Attribute(
            [Emitted(FindingCodes.Colour, 1, beside)],
            [new ProbeRegion(1, RegionKind.Chart, Bounds, "workbook-probes")])
            .ShouldBeEmpty();
    }

    [Fact]
    public void A_finding_on_another_page_is_not_attributed_to_a_probe_box_that_overlaps_it()
    {
        RubricClassifier.Attribute(
            [Emitted(FindingCodes.Colour, 2, Bounds)],
            [new ProbeRegion(1, RegionKind.Chart, Bounds, "workbook-probes")])
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_review_report_flags_every_candidate_and_leaves_the_reviewers_fields_empty()
    {
        // FS-13 OPEN-4's documented fallback. The harness flags from region metrics; two reviewers
        // decide. A field this filled in would be the automation the row has not decided on.
        ScoreFinding cf = Emitted(FindingCodes.CfVisual, 1, Bounds);
        ScoreFinding elsewhere = Emitted(FindingCodes.SsimFloor, 1, null);

        AdjudicationReport report = ChartCfAdjudication
            .Build("PUB-0113", [cf, elsewhere], [new ProbeRegion(1, RegionKind.Cf, Bounds, CfSource)])
            .ShouldNotBeNull();

        report.SchemaVersion.ShouldBe(1);
        report.CorpusId.ShouldBe("PUB-0113");
        report.OpenRow.ShouldBe("FS-13 OPEN-4");
        report.Protocol.ShouldContain("two reviewers");

        AdjudicationCandidate candidate = report.Candidates.ShouldHaveSingleItem();
        candidate.Code.ShouldBe(FindingCodes.CfVisual);
        candidate.Attribution.ShouldBe("cf");
        candidate.Detail.ShouldBe(cf.Detail);
        candidate.Region.ShouldBe(Bounds);
        candidate.ReviewerOne.ShouldBeNull();
        candidate.ReviewerTwo.ShouldBeNull();
        candidate.Adjudication.ShouldBeNull();
        candidate.AdjudicatedOn.ShouldBeNull();
    }

    [Fact]
    public void A_file_with_nothing_to_adjudicate_gets_no_review_report()
    {
        ChartCfAdjudication.Build("PUB-0001", [Emitted(FindingCodes.Drift, 1, null)], []).ShouldBeNull();
    }

    [Fact]
    public void An_already_cancelled_token_stops_the_classifier_before_it_classifies_a_page()
    {
        // Classify documents OperationCanceledException and observes the token once on entry and
        // once per page, because step 6 is the step that walks every page of every file a profile
        // names — `score --profile` over a profile and, later, the nightly run over the corpus. A
        // contract that is documented and not honoured is the one that reads as honoured.
        DiffPipelineState state = State(
            [],
            Result([Page(1, 0.9412, below: true), Page(2, 0.9500, below: true)], []));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(
            () => RubricClassifier.Classify(state, cancelled.Token));

        // The control arm, without which the row above would pass over a state that had nothing to
        // say: the same two pages score their two M-SSIM-FLOORs under a live token.
        RubricClassifier.Classify(state, CancellationToken.None)
            .Select(finding => finding.Code)
            .ShouldBe([FindingCodes.SsimFloor, FindingCodes.SsimFloor]);

        // And the stopped shape, which has no page loop to observe the token in: a file that never
        // reached step 4 returns early, so the entry guard is the only thing standing there. Without
        // this arm the two guards are redundant and neither is falsifiable on its own — measured:
        // deleting the entry guard leaves the row above green on the page loop alone.
        DiffPipelineState stopped = State(
            [new PipelineFinding(FindingCodes.PageCount, null, "2 pages against 1")],
            regions: null);

        Should.Throw<OperationCanceledException>(
            () => RubricClassifier.Classify(stopped, cancelled.Token));

        RubricClassifier.Classify(stopped, CancellationToken.None).ShouldHaveSingleItem();
    }

    [Fact]
    public void The_classifier_and_the_attribution_refuse_a_null_argument()
    {
        Should.Throw<ArgumentNullException>(() => RubricClassifier.Classify(null!));
        Should.Throw<ArgumentNullException>(() => RubricClassifier.Attribute(null!, []));
        Should.Throw<ArgumentNullException>(() => RubricClassifier.Attribute([], null!));
        Should.Throw<ArgumentNullException>(() => ChartCfAdjudication.Build(null!, [], []));
    }

    /// <summary>
    /// One finding in the shape a <c>score.json</c> carries it, which is what is attributed.
    /// </summary>
    /// <param name="code">The RUBRIC code.</param>
    /// <param name="page">The 1-based page.</param>
    /// <param name="region">The rectangle it was measured over, or null.</param>
    /// <returns>The finding.</returns>
    private static ScoreFinding Emitted(string code, int page, RectPt? region) =>
        new(
            FindingCodes.SeverityOf(code),
            code,
            page,
            code + " over " + (region?.ToString() ?? "no region"),
            region);

    /// <summary>The rectangle a hand-built region sits on unless a row names another.</summary>
    private static RectPt Bounds { get; } = new(72.0, 240.0, 180.0, 48.0);

    /// <summary>A rectangle that shares no area with <see cref="Bounds"/>.</summary>
    private static RectPt Elsewhere { get; } = new(320.0, 400.0, 100.0, 40.0);

    /// <summary>A rectangle that overlaps <see cref="Bounds"/> without containing it.</summary>
    private static RectPt Overlapping { get; } = new(200.0, 260.0, 120.0, 60.0);

    /// <summary>A run state carrying findings and, optionally, step 4's measurements.</summary>
    private static DiffPipelineState State(
        IReadOnlyList<PipelineFinding> findings,
        RegionAnalysisResult? regions) =>
        new(
            "synthetic",
            null,
            new PageCounts(1, 1),
            [],
            [],
            findings,
            [],
            RasterCacheOutcome.None,
            RasterCacheOutcome.None)
        {
            Regions = regions,
        };

    /// <summary>A step-4 result over hand-built pages and regions.</summary>
    private static RegionAnalysisResult Result(
        IReadOnlyList<PageSsim> pages,
        IReadOnlyList<RegionMeasurement> regions) =>
        new(pages, regions, [new RegionSourceRecord(MaskSource, true, null, regions.Count)]);

    /// <summary>One page's global SSIM.</summary>
    private static PageSsim Page(int page, double ssim, bool below) => new(page, ssim, 1_000L, below);

    /// <summary>
    /// One region measurement. Defaults describe a region that visibly differs with pixels surviving
    /// the erosion, so a row only states the fields its rule is about.
    /// </summary>
    private static RegionMeasurement Region(
        RegionKind kind,
        double? colourError,
        double? regionSsim = 1.0,
        int differing = 400,
        int erodedDiffering = 300,
        int page = 1,
        RectPt? bounds = null) =>
        new(
            page,
            kind,
            kind is RegionKind.Cf or RegionKind.Chart ? CfSource : MaskSource,
            bounds ?? Bounds,
            new PixelRect(150, 500, 375, 100),
            Clipped: false,
            regionSsim,
            SsimWindows: 32_850L,
            MaskPixels: 37_500,
            ErodedPixels: 36_554,
            differing,
            erodedDiffering,
            colourError);
}
