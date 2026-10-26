using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfEvaluator"/> at the seams the fixtures do not reach: FS-04 §1's twin-merge
/// pre-pass, determinism, and the argument contract.
/// </summary>
public sealed class CfEvaluatorTests
{
    [Fact]
    public void The_twin_merge_pre_pass_runs_before_the_priority_sort()
    {
        // FS-04 §1's merge is a sibling of this child, so the seam is what has to be right now:
        // it is handed the sheet's rules in *document* order — the order §3 step 2's tie-break is
        // defined over — together with the unmerged x14 carriers and the sheet's name.
        var spy = new RecordingTwinMerge();

        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop, spy);

        spy.Calls.ShouldBe(1);
        spy.SheetName.ShouldBe(CfFixtureNames.PriorityStopSheet);

        // Document order: block by block, priorities as written. The sorted list this run produces
        // is the same rules in a different order, which is what shows the merge saw the other one.
        spy.Seen.Select(static rule => rule.Priority).ShouldBe(
            [1, 2, 7, 3, 6, 2, 4, 10, 11, 12, 13, 14, 20, 21, 22, 30, 31, 40, 41]);
        run.Rules.Select(static rule => rule.Priority).ShouldBe(
            [1, 2, 2, 3, 4, 6, 7, 10, 11, 12, 13, 14, 20, 21, 22, 30, 31, 40, 41]);
    }

    [Fact]
    public void The_pre_pass_can_rewrite_a_rule_without_the_call_sites_changing()
    {
        // What the seam is for: FS-04 §1's merge replaces a rule's DataBar and nothing else. A
        // stand-in that does so here proves the shape carries a merged spec through to the plan
        // slot, so landing the real merge is one implementation and no reshaping.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop, new BarWideningTwinMerge());

        run.At("B2").DataBar.ShouldNotBeNull().Bar.MaxLength.ShouldBe(100);

        // And the classic value is what the identity pass leaves, so the assertion above is a
        // change rather than a coincidence.
        CfRun.Of(CfFixtureNames.PriorityStop).At("B2").DataBar.ShouldNotBeNull().Bar.MaxLength.ShouldBe(90);
    }

    [Fact]
    public void The_identity_pre_pass_returns_the_rules_untouched_and_reports_nothing()
    {
        // Its own contract, asserted directly: FS-04 §1's W2514 belongs to a twin that cannot be
        // matched, and this pass matches none — raising one here would say the file was malformed
        // when what is missing is our own code.
        var report = new ReportBuilder(CfWarnings.Messages);
        IReadOnlyList<CfRule> rules = CfRun.Of(CfFixtureNames.PriorityStop).Rules;

        CfIdentityTwinMerge.Instance.Merge(rules, [], "Sheet1", report).ShouldBeSameAs(rules);
        Seal(report).ShouldBeEmpty();
    }

    [Fact]
    public void The_pre_pass_is_handed_the_sheets_own_x14_carriers()
    {
        // The other half of the seam's contract. FS-01 §3 parses the x14 side into
        // Sheet.ConditionalFormattingExtensions and hands it over unmerged, and §1's twin key is
        // read off those carriers — so a Collect that passed an empty list would leave the merge
        // child with nothing to match and no call site to blame. None of the four committed
        // workbooks carries an extLst (asserted below, so this is not a test of an empty list
        // against an empty list), which is why the carrier here is hand-built.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);
        run.Sheet.ConditionalFormattingExtensions.ShouldBeEmpty();

        var twin = new CfRuleExtension(
            Id: "{00000000-0000-0000-0000-000000000001}",
            Type: CfRuleType.DataBar,
            Ranges: [new CellRange(new CellRef(1, 2), new CellRef(4, 2))],
            DataBar: null,
            CarriesUnreadContent: false);
        var spy = new RecordingTwinMerge();

        var evaluator = CfEvaluator.Create(
            run.Sheet with { ConditionalFormattingExtensions = [twin] },
            run.Styles,
            new ReportBuilder(CfWarnings.Messages),
            spy);

        spy.Twins.ShouldBe([twin]);
        evaluator.Rules.Count.ShouldBe(19);
    }

    [Fact]
    public void Evaluating_the_same_sheet_twice_gives_identical_output()
    {
        // FS-00 §3 R4: "given identical input bytes + options, the IR is byte-identical". Compared
        // through a flattened description, because CfResolvedFacets is a record over
        // IReadOnlyList members and a record's generated Equals compares those by reference.
        foreach (string fixture in CfFixtureNames.All)
        {
            Describe(CfRun.Of(fixture)).ShouldBe(Describe(CfRun.Of(fixture)), fixture);
        }
    }

    [Fact]
    public void Evaluating_the_same_sheet_twice_gives_identical_reports()
    {
        foreach (string fixture in CfFixtureNames.All)
        {
            CompatibilityReportSerializer.ToJson(CfRun.Of(fixture).Report)
                .ShouldBe(CompatibilityReportSerializer.ToJson(CfRun.Of(fixture).Report), fixture);
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Evaluating_under_any_current_culture_changes_nothing(string culture)
    {
        // FS-00 §3 R4 again, against the host rather than against the clock. de-DE reads a decimal
        // comma, tr-TR changes what a culture-sensitive Equals does to `dataBar` and `iconSet`, and
        // ar-SA can select Arabic-Indic digits — all three would show up in this description.
        string invariant = Describe(CfRun.Of(CfFixtureNames.PriorityStop));
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Describe(CfRun.Of(CfFixtureNames.PriorityStop)).ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_sheet_with_no_conditional_formatting_answers_for_every_cell()
    {
        // The empty case, which the fixtures cannot show because each of them has rules: nothing to
        // collect is not an error, and every address answers None rather than throwing.
        CfRunResult run = CfRun.Of(CfFixtureNames.PivotDetect);
        Sheet bare = run.Sheet with { ConditionalFormatting = [] };

        var report = new ReportBuilder(CfWarnings.Messages);
        var evaluator = CfEvaluator.Create(bare, run.Styles, report);

        evaluator.Rules.ShouldBeEmpty();
        evaluator.Evaluate(new CellRef(1, 1)).IsEmpty.ShouldBeTrue();
        evaluator.Candidates(new CellRef(1, 1)).ShouldBeEmpty();
        Seal(report).ShouldBeEmpty();
    }

    [Fact]
    public void An_address_outside_every_range_answers_without_touching_the_sheet()
    {
        // §3 step 3's "if cand.IsEmpty: continue", reachable for an address far outside the used
        // range — which is what FS-03 §4.2(d) will ask about while it is still deciding what the
        // used range is.
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);

        run.Evaluator.Evaluate(new CellRef(CellRef.MaxRow, CellRef.MaxColumn)).IsEmpty.ShouldBeTrue();
        run.Evaluator.Candidates(new CellRef(1_000, 1_000)).ShouldBeEmpty();
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.PivotDetect);
        var report = new ReportBuilder(CfWarnings.Messages);

        Should.Throw<ArgumentNullException>(() => CfEvaluator.Create(null!, run.Styles, report));
        Should.Throw<ArgumentNullException>(() => CfEvaluator.Create(run.Sheet, null!, report));
        Should.Throw<ArgumentNullException>(() => CfEvaluator.Create(run.Sheet, run.Styles, null!));
    }

    /// <summary>
    /// Every rule of the sheet and every cell of its used range, flattened to text — so a
    /// comparison reaches inside the records' list members and never routes a <c>double</c>
    /// through the ambient culture on the way.
    /// </summary>
    private static string Describe(CfRunResult run)
    {
        var text = new StringBuilder();
        foreach (CfRule rule in run.Rules)
        {
            text.Append(CultureInfo.InvariantCulture, $"rule p={rule.Priority} {rule.Type} ");
            text.Append(CultureInfo.InvariantCulture, $"stop={rule.StopIfTrue} dxf={rule.DxfId}\n");
        }

        for (int row = 1; row <= 25; row++)
        {
            for (int column = 1; column <= 8; column++)
            {
                CfResolvedFacets resolved = run.Evaluator.Evaluate(new CellRef(row, column));
                if (resolved.IsEmpty)
                {
                    continue;
                }

                text.Append(CultureInfo.InvariantCulture, $"{new CellRef(row, column).ToA1()} ");
                text.Append(CultureInfo.InvariantCulture, $"matched={Join(resolved.Matched.Select(static r => r.Priority))} ");
                text.Append(CultureInfo.InvariantCulture, $"claims={Join(resolved.Claims.Select(static c => $"{c.Facet}@{c.Priority}"))} ");
                text.Append(CultureInfo.InvariantCulture, $"bar={resolved.DataBar?.Rule.Priority} ");
                text.Append(CultureInfo.InvariantCulture, $"barValue={resolved.DataBar?.Value.ToString("R", CultureInfo.InvariantCulture)} ");
                text.Append(CultureInfo.InvariantCulture, $"icon={resolved.Icon?.Rule.Priority} ");
                text.Append(CultureInfo.InvariantCulture, $"iconValue={resolved.Icon?.Value.ToString("R", CultureInfo.InvariantCulture)} ");
                text.Append(CultureInfo.InvariantCulture, $"suppress={resolved.SuppressTextOps} ");
                text.Append(CultureInfo.InvariantCulture, $"visible={resolved.AppliesVisibleFormatting}\n");
            }
        }

        foreach (ReportWarning warning in run.Warnings)
        {
            text.Append(CultureInfo.InvariantCulture, $"warn {warning.Code} {warning.Severity} {warning.Message} ");
            text.Append(CultureInfo.InvariantCulture, $"{warning.Location?.Sheet}!{warning.Location?.Ref}\n");
        }

        return text.ToString();
    }

    private static string Join<T>(IEnumerable<T> values) =>
        string.Join(',', values.Select(static value => Convert.ToString(value, CultureInfo.InvariantCulture)));

    private static IReadOnlyList<ReportWarning> Seal(ReportBuilder report) => report.Build(
        new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(new string('0', 64), 0, "input.xlsx"),
            new System.Text.Json.Nodes.JsonObject(),
            ReportMode.Diagnose,
            PageCount: 0,
            new FormulaReport(0, 0, RecalcMode.Off, null),
            Timings.Zero,
            TerminalCondition.None)).Warnings;

    /// <summary>A pre-pass that changes nothing and records what it was handed.</summary>
    private sealed class RecordingTwinMerge : ICfTwinMerge
    {
        internal int Calls { get; private set; }

        internal string? SheetName { get; private set; }

        internal IReadOnlyList<CfRule> Seen { get; private set; } = [];

        internal IReadOnlyList<CfRuleExtension> Twins { get; private set; } = [];

        public IReadOnlyList<CfRule> Merge(
            IReadOnlyList<CfRule> rules,
            IReadOnlyList<CfRuleExtension> twins,
            string sheetName,
            ReportBuilder report)
        {
            Calls++;
            Seen = rules;
            Twins = twins;
            SheetName = sheetName;
            return rules;
        }
    }

    /// <summary>
    /// A stand-in for FS-04 §1's merge that does the one thing the real one does — replace a
    /// rule's <see cref="DataBarSpec"/> — so the seam's shape is exercised rather than asserted.
    /// </summary>
    private sealed class BarWideningTwinMerge : ICfTwinMerge
    {
        public IReadOnlyList<CfRule> Merge(
            IReadOnlyList<CfRule> rules,
            IReadOnlyList<CfRuleExtension> twins,
            string sheetName,
            ReportBuilder report) =>
            [
                .. rules.Select(static rule => rule.DataBar is DataBarSpec bar
                    ? rule with { DataBar = bar with { MaxLength = 100 } }
                    : rule),
            ];
    }
}
