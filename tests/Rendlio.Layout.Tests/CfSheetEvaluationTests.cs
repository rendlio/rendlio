using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §7's <c>EvaluateSheet</c> as an assembly: the rules collected once, the index queried per
/// cell, the emission for the cells §7 emits for, and the order the caps depend on.
/// </summary>
/// <remarks>
/// <para><b>The cell sequence is injected, and every test here states one.</b> §7 iterates
/// <c>sheet.RenderedCells</c>, which FS-03 §4 and §6 decide and which does not exist on this base —
/// so the pipeline takes the sequence as an argument and these assertions supply it. That is the seam,
/// not a shortcut: the two facts §7 states about the sequence (hidden rows are out of it, and the
/// order is what §8's third cap is spent against) are both assertable against a stated list and
/// neither depends on who produced it.</para>
/// <para><b>The workbooks are the committed fixtures, parsed by the real FS-01 front.</b> A
/// hand-built <see cref="Sheet"/> would assert §7 against a model FS-01 never produced.</para>
/// </remarks>
public sealed class CfSheetEvaluationTests
{
    [Fact]
    public void The_walk_visits_the_injected_cells_in_the_order_it_is_given()
    {
        // §7's loop order is normative and not a convenience: §8's third cap is a budget for the
        // SHEET, so which rule it trips on is a function of the sequence — which is why a capped
        // run's report is reproducible at all. The order out is therefore asserted to be the order
        // in, including for a sequence that is not row-major.
        string[] order = ["B3", "B1", "B2"];

        Bench(CfFixtureNames.PriorityStop).Pipeline
            .Walk(order.Select(A1.Parse))
            .Select(static resolved => resolved.Cell)
            .ShouldBe(order.Select(A1.Parse));
    }

    [Fact]
    public void A_cell_no_rule_covers_is_skipped_and_a_cell_every_rule_declined_is_emitted()
    {
        // §7's `if cand.IsEmpty: continue`, and the distinction it draws. The two states both give
        // CfResolvedFacets.None, so a pipeline that keyed the skip on the RESULT rather than on the
        // candidate list would drop the second — and a consumer could then no longer tell "no rule
        // reaches this cell" from "the rules that reach it said nothing about this value".
        // The bench with one `aboveAverage` rule over A1:D9 — the shape that gives both states on one
        // sheet: A1 = 11 is inside the rule's range and below the mean, so it is a candidate that
        // declined, and Z900 is outside every range.
        CfBench bench = HiddenRowBench();

        CellRef outside = A1.Parse("Z900");
        bench.Pipeline.Evaluator.Candidates(outside).ShouldBeEmpty();
        bench.Pipeline.Walk([outside]).ShouldBeEmpty();

        CellRef declined = A1.Parse("A1");
        bench.Pipeline.Evaluator.Candidates(declined).ShouldHaveSingleItem();
        bench.Pipeline.Evaluator.Evaluate(declined).IsEmpty.ShouldBeTrue();

        // A candidate, an empty record, and an emission. A pipeline that keyed the skip on the
        // RESULT rather than on the candidate list would drop this one.
        CfResolvedCell emitted = bench.Pipeline.Walk([declined]).ShouldHaveSingleItem();
        emitted.Cell.ShouldBe(declined);
        emitted.Facets.IsEmpty.ShouldBeTrue();

        // And the two together in one sequence, so the skip is positional and not a whole-walk
        // decision: only the covered one comes back.
        bench.Pipeline.Walk([outside, declined, outside])
            .Select(static resolved => resolved.Cell)
            .ShouldBe([declined]);
    }

    [Fact]
    public void The_walk_answers_cell_for_cell_what_the_evaluator_answers_on_its_own()
    {
        // The pipeline adds the loop and the emission and must add nothing else: FS-03 §4.2(d) asks
        // the evaluator directly, before it knows which cells are rendered, so the two routes have to
        // agree on every cell or the used-range trim and the paint would disagree about a sheet.
        CfBench walked = Bench(CfFixtureNames.DxfMerge);
        CellRef[] cells = [.. walked.Covered];

        cells.ShouldNotBeEmpty();

        // A second bench over a second parse, because the caps' evaluation counter is spent by the
        // first walk and asking one evaluator both ways would spend it twice.
        CfBench direct = Bench(CfFixtureNames.DxfMerge);

        walked.Pipeline.Walk(cells).Select(Describe).ShouldBe(
            cells.Select(cell => Describe(new CfResolvedCell(cell, direct.Pipeline.Evaluator.Evaluate(cell)))));
    }

    [Fact]
    public void A_hidden_rows_values_are_out_of_the_emission_and_inside_the_thresholds()
    {
        // §7's two-sided contract, on the one committed workbook that states the shape:
        // PARSE/worksheet-stream carries a `<row hidden="1">` holding 21 and 22 and a
        // `<col hidden="1">` holding 49 (CfStatisticsDomainTests reads both off its bytes). The
        // exclusion is the CALLER's — a hidden row is absent from RenderedCells by its construction —
        // and the inclusion is §4's, because CfDomain reads FS-01 §3's used range and knows nothing
        // about visibility.
        //
        // A3 = 32 is what makes the second half a measurement rather than a restatement. The nine
        // values mean 273/9 = 30.33, so `aboveAverage` matches it; drop the hidden row's 21 and 22 and
        // the mean is 230/7 = 32.86, which does not. One cell separates the two readings.
        CfBench bench = HiddenRowBench();
        CfRule rule = bench.Pipeline.Evaluator.Rules.ShouldHaveSingleItem();

        CfRangeStatistics statistics = bench.Pipeline.Evaluator.StatisticsFor(rule);
        statistics.Count.ShouldBe(9);
        statistics.Mean.ShouldNotBeNull().ShouldBe(273d / 9d, 1e-12);

        // The exclusion: row 2 is not in the sequence, so nothing is emitted for it — while every
        // other covered cell is.
        CellRef[] rendered = [.. bench.Covered.Where(static cell => cell.Row1 != 2)];
        IReadOnlyList<CfResolvedCell> emitted = [.. bench.Pipeline.Walk(rendered)];

        emitted.Select(static resolved => resolved.Cell).ShouldBe(rendered);
        emitted.Select(static resolved => resolved.Cell.Row1).ShouldNotContain(2);

        // The inclusion, read off a match: A3 matched, which is only true of a mean the hidden row's
        // values are in.
        emitted.Single(static resolved => resolved.Cell == A1.Parse("A3"))
            .Facets.Matched.ShouldHaveSingleItem().ShouldBe(rule);
    }

    [Fact]
    public void Rendering_the_hidden_row_too_moves_neither_the_thresholds_nor_the_other_cells()
    {
        // The control for the assertion above, and it is load-bearing twice over. It shows that the
        // missing row 2 there is the SEQUENCE and not a filter inside the walk — this walk emits for
        // it — and that the statistics are a function of the file rather than of which cells were
        // asked about, which is what §4's "hidden values are included" means operationally.
        CfBench bench = HiddenRowBench();
        CfRule rule = bench.Pipeline.Evaluator.Rules.ShouldHaveSingleItem();

        CellRef[] rendered = [.. bench.Covered];
        IReadOnlyList<CfResolvedCell> emitted = [.. bench.Pipeline.Walk(rendered)];

        emitted.Select(static resolved => resolved.Cell).ShouldContain(A1.Parse("A2"));
        bench.Pipeline.Evaluator.StatisticsFor(rule).Mean.ShouldNotBeNull().ShouldBe(273d / 9d, 1e-12);

        // A2 = 21 is below the mean and so matches nothing, and A3 = 32 still matches — the same
        // answers the run that omitted row 2 gave for the cells it did visit.
        emitted.Single(static resolved => resolved.Cell == A1.Parse("A2")).Facets.IsEmpty.ShouldBeTrue();
        emitted.Single(static resolved => resolved.Cell == A1.Parse("A3")).Facets.Matched.ShouldHaveSingleItem();
    }

    [Fact]
    public void A_merged_region_is_evaluated_against_its_anchors_value_at_every_cell_of_it()
    {
        // §3: "Merged cells: the rule is evaluated against the anchor cell's cached value", and FS-03
        // applies the formatting to the region. So the pipeline emits for every cell of the region
        // and every one of them carries the anchor's answer — a cell past the anchor holds no value
        // of its own, and testing it directly would make the region read as blank.
        CfBench bench = Bench(CfFixtureNames.PriorityStop);

        // Read off the parse: "the region answered as one" says nothing unless the file is known to
        // state a merge.
        bench.Run.Sheet.Merges.ShouldNotBeEmpty(
            "this assertion needs a fixture with a merged region; CF/priority-stop had one");

        CellRef[] region = [.. Cells(bench.Run.Sheet.Merges[0])];
        region.Length.ShouldBeGreaterThan(1);

        IReadOnlyList<CfResolvedCell> emitted = [.. bench.Pipeline.Walk(region)];
        emitted.Count.ShouldBe(region.Length);

        // Every cell of the region matched the same rules, which is only true if the value came from
        // the anchor: the region's other cells hold no cached value at all, so a direct read would
        // make them blank and answer differently.
        int[] anchorPriorities = [.. emitted[0].Facets.Matched.Select(static rule => rule.Priority)];
        anchorPriorities.ShouldNotBeEmpty();

        foreach (CfResolvedCell resolved in emitted)
        {
            resolved.Facets.Matched.Select(static rule => rule.Priority)
                .ShouldBe(anchorPriorities, customMessage: resolved.Cell.ToA1());
        }
    }

    [Fact]
    public void Every_FS04_occurrence_of_a_multi_rule_workbook_survives_the_pipeline_unchanged()
    {
        // The integration assertion the parent asks for: each sibling reports at collection time, so
        // driving the whole sheet through §7's loop must add no occurrence, move no status, change no
        // count and move no location. Read as a full census of the CF rows rather than as a spot
        // check — a status that flipped or a count that doubled fails naming the row.
        //
        // CF/priority-stop is the workbook for it: interleaved priorities across blocks, a stopIfTrue
        // on each visual kind, two dataBars, two iconSets, two colorScales, an unresolvable @dxfId and
        // a merged region, so several of §5's types and four of FS-04's codes are in one file.
        CfBench before = Bench(CfFixtureNames.PriorityStop);
        string[] collected = [.. Rows(CfRun.Seal(before.Report))];
        string[] warned = [.. CfRun.Seal(before.Report).Warnings.Select(Describe)];

        collected.ShouldNotBeEmpty();
        warned.ShouldNotBeEmpty();

        CfBench after = Bench(CfFixtureNames.PriorityStop);
        int emitted = after.Pipeline.Walk(after.Covered).Count();

        // Non-vacuity: the comparison below is only evidence if the walk did something.
        emitted.ShouldBe(before.Covered.Count);
        emitted.ShouldBeGreaterThan(0);

        CompatibilityReport resealed = CfRun.Seal(after.Report);
        Rows(resealed).ShouldBe(collected);
        resealed.Warnings.Select(Describe).ShouldBe(warned);
    }

    [Fact]
    public void ContextFor_resolves_section_5_7s_precedence_off_the_runs_options()
    {
        // §7's reference-date plumbing: the resolved DateOnly threaded from the engine's options into
        // EvaluateSheet. §5.7's order is "--reference-date if given; else in --deterministic mode
        // 2000-01-01; else the conversion-time UTC date", and all three branches are exercised —
        // including the first winning INSIDE deterministic mode, which is the half FS-03 §11.2
        // disagrees with (FS-04 Open 22).
        var stated = new DateOnly(2024, 1, 17);
        var host = new DateOnly(2026, 8, 31);

        CfSheetEvaluation.ContextFor(Options(deterministic: false), DateSystem.Date1900, stated, host)
            .ReferenceDate.ShouldBe(stated);
        CfSheetEvaluation.ContextFor(Options(deterministic: true), DateSystem.Date1900, stated, host)
            .ReferenceDate.ShouldBe(stated);
        CfSheetEvaluation.ContextFor(Options(deterministic: true), DateSystem.Date1900, null, host)
            .ReferenceDate.ShouldBe(CfReferenceDate.DeterministicReferenceDate);
        CfSheetEvaluation.ContextFor(Options(deterministic: false), DateSystem.Date1900, null, host)
            .ReferenceDate.ShouldBe(host);

        // The date system travels with it, off the workbook and not off the options — reading it
        // wrong shifts every serial in the file by 1 462 days.
        CfSheetEvaluation.ContextFor(Options(deterministic: true), DateSystem.Date1904, null, host)
            .DateSystem.ShouldBe(DateSystem.Date1904);

        // RenderOptions.ReferenceDateTime is deliberately NOT read: FS-10 §7.1 folds "the stated date"
        // and "today UTC" into it before the engine is called, so it cannot separate §5.7's first
        // branch from its third. Asserted by moving it to a date unlike every answer above and
        // getting the host date back regardless.
        var options = new RenderOptions(
            deterministic: false,
            referenceDateTime: new DateTime(1999, 12, 31, 23, 59, 0, DateTimeKind.Utc),
            culture: CultureSpec.EnUs,
            inputFileName: "in.xlsx");

        CfSheetEvaluation.ContextFor(options, DateSystem.Date1900, null, host).ReferenceDate.ShouldBe(host);
    }

    [Fact]
    public void A_threaded_reference_date_reaches_the_timePeriod_matcher_and_W2503s_hole()
    {
        // The plumbing end to end: a context built by ContextFor decides which cells a `timePeriod`
        // rule matches and which date W2503 prints. Two dates a day apart on either side of the
        // fixture's own window, so the answer moves — a context that was built and then ignored gives
        // the same answer to both.
        // The fixture's own pinned date, so the windows the workbook was authored against are the
        // ones being evaluated — the date CF/time-period's README states and TimePeriodFixtureTests
        // reads its expectations from.
        DateOnly pinned = CfFixtureNames.TimePeriodReference;

        CfEvaluationContext stated = CfSheetEvaluation.ContextFor(
            Options(deterministic: false),
            DateSystem.Date1900,
            pinned,
            new DateOnly(2000, 1, 1));

        stated.ReferenceDate.ShouldBe(pinned);
        stated.ReferenceDateText.ShouldBe("2024-01-17");

        CfRunResult run = CfRun.Of(CfFixtureNames.TimePeriod, referenceDate: stated.ReferenceDate);
        run.Evaluator.Context.ShouldBe(stated);

        // W2503 fires for "every timePeriod rule" and the fixture states all ten periods, so the
        // assertion is over every entry rather than over one: a date threaded to some rules and not
        // to others would pass a single-entry read.
        IReadOnlyList<string> printed = Dated(run);
        printed.Count.ShouldBe(run.Rules.Count(static rule => rule.Type == CfRuleType.TimePeriod));
        printed.ShouldAllBe(static message => message.Contains("2024-01-17", StringComparison.Ordinal));

        // And the answer moves with the date, which is what makes the plumbing live rather than
        // merely present: a context built and then ignored gives the same string to both runs.
        var moved = new DateOnly(2024, 1, 10);
        CfRunResult other = CfRun.Of(CfFixtureNames.TimePeriod, referenceDate: moved);
        Dated(other).ShouldAllBe(static message => message.Contains("2024-01-10", StringComparison.Ordinal));

        // The matcher reads it too, not only the report: a week's move changes which cells the ten
        // windows highlight. Read as the whole per-cell vector, so the assertion is about the sheet
        // rather than about a cell chosen because it moved.
        CellRef[] cells =
        [
            .. run.Sheet.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.Ref),
        ];

        cells.ShouldNotBeEmpty();
        cells.Select(cell => run.Evaluator.Evaluate(cell).Matched.Count).ShouldNotBe(
            cells.Select(cell => other.Evaluator.Evaluate(cell).Matched.Count));
    }

    [Fact]
    public void ContextFor_and_Walk_refuse_a_null_argument()
    {
        Should.Throw<ArgumentNullException>(() =>
                CfSheetEvaluation.ContextFor(null!, DateSystem.Date1900, null, default))
            .ParamName.ShouldBe("options");

        Should.Throw<ArgumentNullException>(() => Bench(CfFixtureNames.PriorityStop).Pipeline.Walk(null!))
            .ParamName.ShouldBe("renderedCells");
    }

    [Fact]
    public void Create_refuses_the_five_arguments_the_evaluator_refuses()
    {
        // The pipeline hands them straight to CfEvaluator.Create, so the guard is that type's —
        // asserted here because a factory that swallowed a null would surface it deep inside §3's
        // collection pass naming neither the argument nor the caller.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        var report = new ReportBuilder(CfWarnings.Messages);

        Should.Throw<ArgumentNullException>(() => CfSheetEvaluation.Create(
            null!, run.Styles, report, CfRun.Context, CfRun.Limits)).ParamName.ShouldBe("sheet");
        Should.Throw<ArgumentNullException>(() => CfSheetEvaluation.Create(
            run.Sheet, null!, report, CfRun.Context, CfRun.Limits)).ParamName.ShouldBe("styles");
        Should.Throw<ArgumentNullException>(() => CfSheetEvaluation.Create(
            run.Sheet, run.Styles, null!, CfRun.Context, CfRun.Limits)).ParamName.ShouldBe("report");
        Should.Throw<ArgumentNullException>(() => CfSheetEvaluation.Create(
            run.Sheet, run.Styles, report, null!, CfRun.Limits)).ParamName.ShouldBe("context");
        Should.Throw<ArgumentNullException>(() => CfSheetEvaluation.Create(
            run.Sheet, run.Styles, report, CfRun.Context, null!)).ParamName.ShouldBe("limits");
    }

    [Theory]
    [InlineData(CfFixtureNames.ColorScale)]
    [InlineData(CfFixtureNames.DataBarClassic)]
    [InlineData(CfFixtureNames.DataBarX14)]
    [InlineData(CfFixtureNames.IconSetsAll)]
    [InlineData(CfFixtureNames.DxfMerge)]
    [InlineData(CfFixtureNames.PriorityStop)]
    public void Two_pipelines_over_one_fixture_emit_and_report_identically(string fixture)
    {
        // FS-00 §3 R4 at the pipeline's own level, over the six visual fixtures this front owns: the
        // same bytes and the same cell sequence give the same emission AND the same report. Two
        // pipelines rather than two walks of one, because §8's evaluation counter is spent per walk
        // and a capped sheet's second walk legitimately answers differently — which is what
        // CfSheetEvaluation's own remarks say and what a caller has to know.
        CfBench first = Bench(fixture);
        CellRef[] cells = [.. first.Covered];

        cells.ShouldNotBeEmpty(fixture);

        CfBench second = Bench(fixture);

        string[] left = [.. first.Pipeline.Walk(cells).Select(Describe)];
        string[] right = [.. second.Pipeline.Walk(cells).Select(Describe)];

        left.ShouldNotBeEmpty(fixture);
        left.ShouldBe(right, customMessage: fixture);
        Rows(CfRun.Seal(second.Report)).ShouldBe(Rows(CfRun.Seal(first.Report)), customMessage: fixture);
        CfRun.Seal(second.Report).Warnings.Select(Describe)
            .ShouldBe(CfRun.Seal(first.Report).Warnings.Select(Describe), customMessage: fixture);
    }

    [Fact]
    public void A_second_walk_of_one_pipeline_is_a_second_pass_and_spends_section_8s_budget_again()
    {
        // CfSheetEvaluation's own remarks make this a contract and not an accident: Walk is a
        // streaming iterator, so each enumeration is a fresh §7 pass and the evaluation counter §8
        // meters is spent again by it. It is why
        // `Two_pipelines_over_one_fixture_emit_and_report_identically` builds two pipelines rather
        // than walking one twice — and nothing else in this suite would notice a Walk that cached
        // its answers, because a cached walk emits exactly the same records.
        CfBench bench = Bench(CfFixtureNames.DxfMerge);
        CellRef[] cells = [.. bench.Covered];

        cells.ShouldNotBeEmpty();

        // The candidate queries `Covered` just made spend nothing: §8's third cap counts the
        // (rule × cell) pairs a sheet EVALUATES, and a containment answer is not one of them.
        bench.Pipeline.Evaluator.Caps.Evaluations.ShouldBe(0);

        int first = bench.Pipeline.Walk(cells).Count();
        long spent = bench.Pipeline.Evaluator.Caps.Evaluations;

        first.ShouldBe(cells.Length);
        spent.ShouldBeGreaterThan(0);

        int second = bench.Pipeline.Walk(cells).Count();

        second.ShouldBe(first);
        bench.Pipeline.Evaluator.Caps.Evaluations.ShouldBe(spent * 2);

        // Twice exactly, and not merely more, because no cap moved between the two passes — a
        // capped sheet's second walk legitimately answers differently, which is the whole reason
        // this is worth stating.
        bench.Pipeline.Evaluator.Caps.Tripped.ShouldBeFalse();
    }

    [Fact]
    public void A_walk_abandoned_part_way_has_spent_only_what_it_visited()
    {
        // The other half of "Walk is a streaming iterator": it holds no list of the sheet's rendered
        // cells, so a consumer that stops early has not paid for the rest. A Walk that materialised
        // its answer would spend the whole sheet's budget on a `.First()` — which for a sheet near
        // §8's third cap is the difference between a stopped walk and a tripped one.
        CfBench partial = Bench(CfFixtureNames.DxfMerge);
        CellRef[] cells = [.. partial.Covered];

        cells.Length.ShouldBeGreaterThan(1);

        partial.Pipeline.Walk(cells).First().Cell.ShouldBe(cells[0]);
        long visited = partial.Pipeline.Evaluator.Caps.Evaluations;

        visited.ShouldBeGreaterThan(0);

        // A second pipeline over the same fixture for the whole-walk figure: the first has already
        // spent its budget on the one cell it visited, and asking it again would measure two passes.
        CfBench whole = Bench(CfFixtureNames.DxfMerge);
        whole.Pipeline.Walk(cells).Count().ShouldBe(cells.Length);

        visited.ShouldBeLessThan(whole.Pipeline.Evaluator.Caps.Evaluations);
    }

    [Fact]
    public void A_cell_only_capped_out_rules_cover_is_still_emitted()
    {
        // §7's `if cand.IsEmpty: continue` is §3 step 3's containment and nothing else; §8's skip is
        // a separate thing, and it takes rules out of the WALK rather than out of the candidate
        // list. So a sheet whose whole priority order a cap has skipped still emits one record per
        // covered cell — every one of them empty. A pipeline that derived "covered" from the rules
        // it actually evaluated would emit nothing here, and a capped sheet's consumer could no
        // longer tell a cell CF reaches from one it does not.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        var report = new ReportBuilder(CfRun.Messages);

        // §8's first cap at zero: `rules.Count > 0` trips it while the rules are being bound, before
        // any cell, and the skip point is the cap itself — so rule 0 and everything after it is out
        // of the run. The cap is moved rather than a fixture chosen for it, because what is under
        // test is the pipeline's reading of `covered` and not which cap did the skipping.
        var capped = CfSheetEvaluation.Create(
            run.Sheet,
            run.Styles,
            report,
            CfRun.Context,
            CfRun.Limits with { MaxCfRulesPerSheet = 0 });

        capped.Evaluator.Caps.SkipFrom.ShouldBe(0);

        CellRef[] cells =
        [
            .. run.Sheet.Rows
                .SelectMany(static row => row.Cells)
                .Select(static cell => cell.Ref)
                .Where(cell => capped.Evaluator.Candidates(cell).Count > 0),
        ];

        cells.ShouldNotBeEmpty();

        IReadOnlyList<CfResolvedCell> emitted = [.. capped.Walk(cells)];

        emitted.Select(static resolved => resolved.Cell).ShouldBe(cells);
        emitted.ShouldAllBe(static resolved => resolved.Facets.IsEmpty);

        // And no cell was evaluated to produce them: the emission is the candidate list's answer,
        // not a walk that happened to match nothing.
        capped.Evaluator.Caps.Evaluations.ShouldBe(0);
    }

    /// <summary>One fixture's parse, its §7 pipeline, and the accumulator the pipeline reports into.</summary>
    /// <param name="Run">The parse, for the sheet and the styles.</param>
    /// <param name="Pipeline">The pipeline over that sheet.</param>
    /// <param name="Report">The accumulator, still open.</param>
    private sealed record CfBench(CfRunResult Run, CfSheetEvaluation Pipeline, ReportBuilder Report)
    {
        /// <summary>
        /// The sheet's own cells that some rule's range contains — the stand-in for FS-03's
        /// <c>RenderedCells</c> until its pagination lands.
        /// </summary>
        /// <remarks>
        /// The cells the sheet <em>holds</em>, filtered by containment, rather than every address the
        /// rules' ranges name: a rule may state a whole column, and materialising one here would be
        /// this test inventing the pagination the pipeline exists not to invent. Every cell in it is
        /// significant under FS-03 §4.2(a), so the set is a subset of any rendered-cell set FS-03
        /// could produce for the sheet.
        /// </remarks>
        internal IReadOnlyList<CellRef> Covered =>
        [
            .. Run.Sheet.Rows
                .SelectMany(static row => row.Cells)
                .Select(static cell => cell.Ref)
                .Where(cell => Pipeline.Evaluator.Candidates(cell).Count > 0),
        ];
    }

    private static CfBench Bench(string fixture)
    {
        CfRunResult run = CfRun.Of(fixture);
        var report = new ReportBuilder(CfRun.Messages);

        return new CfBench(
            run,
            CfSheetEvaluation.Create(run.Sheet, run.Styles, report, CfRun.Context, CfRun.Limits),
            report);
    }

    /// <summary>
    /// The one committed workbook that states both of §7's hidden-cell shapes, under a single
    /// <c>aboveAverage</c> rule over its used range.
    /// </summary>
    /// <remarks>
    /// <para><c>PARSE/worksheet-stream</c> rather than a CF fixture, for the reason
    /// <see cref="CfStatisticsDomainTests"/> gives: each CF workbook has a measured Excel verdict
    /// pinned to its bytes in <c>spec/excel-verdicts.json</c>, so adding a hidden row to one would
    /// leave a verdict standing for a file nobody opened.</para>
    /// <para>The rule is <c>aboveAverage</c> because it is the shape whose answer depends on §4's
    /// statistics — which is the half of §7's contract a render-side exclusion could silently break —
    /// and it claims no <c>@dxfId</c>, so <see cref="StyleTable.Synthetic"/> is a complete style table
    /// for it and nothing here depends on a dxf this workbook does not carry.</para>
    /// </remarks>
    private static CfBench HiddenRowBench()
    {
        Sheet parsed = LayoutFixtureRun.Read("PARSE/worksheet-stream").Workbook.Sheets.ShouldHaveSingleItem();

        // Read off the parse rather than assumed: "the hidden row's values counted" says nothing
        // unless a row is known to be hidden.
        parsed.Rows.Single(static row => row.Index1 == 2).Hidden.ShouldBeTrue();
        parsed.Columns.Single(static span => span.Min == 4).Hidden.ShouldBeTrue();

        CellRange range = CfSheet.Range("A1", "D9");
        CfRule rule = new(
            Priority: 1,
            Type: CfRuleType.AboveAverage,
            StopIfTrue: false,
            DxfId: null,
            Ranges: [range],
            Operator: null,
            Text: null,
            TimePeriod: null,
            Rank: null,
            Percent: false,
            Bottom: false,
            AboveAverage: true,
            EqualAverage: false,
            StdDev: null,
            Operands: [],
            ColorScale: null,
            DataBar: null,
            IconSet: null,
            TwinId: null);

        Sheet sheet = parsed with
        {
            ConditionalFormatting = [new CfBlock([range], [rule], Pivot: false)],
        };

        var report = new ReportBuilder(CfRun.Messages);
        StyleTable styles = StyleTable.Synthetic;

        return new CfBench(
            new CfRunResult(
                sheet,
                styles,
                Graph: null,
                CfEvaluator.Create(sheet, styles, report, CfRun.Context, CfRun.Limits),
                CfRun.Seal(report),
                report),
            CfSheetEvaluation.Create(sheet, styles, report, CfRun.Context, CfRun.Limits),
            report);
    }

    /// <summary>Every address a range names, row-major.</summary>
    private static IEnumerable<CellRef> Cells(CellRange range)
    {
        for (int row = Math.Min(range.From.Row1, range.To.Row1);
            row <= Math.Max(range.From.Row1, range.To.Row1);
            row++)
        {
            for (int column = Math.Min(range.From.Col1, range.To.Col1);
                column <= Math.Max(range.From.Col1, range.To.Col1);
                column++)
            {
                yield return new CellRef(row, column);
            }
        }
    }

    /// <summary>Every W2503 message a run recorded — one per <c>timePeriod</c> rule (FS-04's table).</summary>
    private static IReadOnlyList<string> Dated(CfRunResult run) =>
    [
        .. run.Warnings
            .Where(static warning => string.Equals(
                warning.Code,
                CfWarnings.TimePeriodReferenceDate,
                StringComparison.Ordinal))
            .Select(static warning => warning.Message),
    ];

    private static RenderOptions Options(bool deterministic) => new(
        deterministic,
        referenceDateTime: new DateTime(2026, 8, 31, 12, 0, 0, DateTimeKind.Utc),
        culture: CultureSpec.EnUs,
        inputFileName: "in.xlsx");

    /// <summary>The FS-04 feature rows of a report, as comparable text.</summary>
    private static IEnumerable<string> Rows(CompatibilityReport report) =>
        report.Features
            .Where(static entry => entry.Id.StartsWith("F-CF-", StringComparison.Ordinal))
            .Select(static entry => string.Join(
                '|',
                entry.Id,
                entry.Status,
                entry.Count,
                entry.Detail ?? "-",
                string.Join(',', entry.Locations.Select(static location => location.Ref ?? "-"))));

    private static string Describe(ReportWarning warning) =>
        string.Join('|', warning.Code, warning.Severity, warning.Message, warning.Location?.Ref ?? "-");

    /// <summary>
    /// One emitted record as comparable text — the address, the rules that matched, the facets they
    /// claimed and which rule claimed each, the bar and icon that won, and the suppression flag.
    /// </summary>
    /// <remarks>
    /// <b>Not record equality, and it cannot be.</b> <see cref="CfResolvedFacets"/> is a record whose
    /// <c>Matched</c> and <c>Claims</c> are collections, and the compiler generates <em>reference</em>
    /// equality for a collection member — the trap <c>LayoutSeamRecordTests</c> pins for
    /// <see cref="SheetGrid"/> and FS-08 §6 carries for <c>DocumentIr</c>. Two runs over one workbook
    /// build two lists, so comparing the records directly would fail for every cell that matched
    /// anything and pass only for the empty ones, which is the wrong way round.
    /// </remarks>
    private static string Describe(CfResolvedCell resolved) => string.Join(
        '|',
        resolved.Cell.ToA1(),
        string.Join(',', resolved.Facets.Matched.Select(static rule => rule.Priority)),
        string.Join(
            ',',
            resolved.Facets.Claims.Select(static claim => FormattableString.Invariant(
                $"{claim.Facet}@{claim.Priority}={claim.ScaleFill?.ToString() ?? "-"}"))),
        resolved.Facets.DataBar is CfDataBarPlan bar
            ? FormattableString.Invariant($"bar@{bar.Rule.Priority}:{bar.Value}:{bar.BarMin}:{bar.BarMax}")
            : "-",
        resolved.Facets.Icon is CfIconPlan icon
            ? FormattableString.Invariant($"icon@{icon.Rule.Priority}:{icon.Index}:{icon.IconId}")
            : "-",
        resolved.Facets.SuppressTextOps);
}
