using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04's <b>W2509</b> — "Whole-column CF range evaluated over rendered cells only" — at the cadence
/// FS-04 Open 33 records: once per rule the module applies, and for the two shapes a whole-band
/// <c>@sqref</c> can arrive in.
/// </summary>
/// <remarks>
/// <para><b>Two spellings, one range.</b> A file may write a whole column as a band token
/// (<c>C:C</c>) or as the rectangle Excel's own writer emits (<c>C1:C1048576</c>). FS-01 §4.6 expands
/// the first to the second before FS-04 sees either, so this module has one test to make and it is
/// against the expanded extents — which is what <see cref="CfRanges.CoversWholeRowsOrColumns(CellRange)"/>
/// reads and why nothing here has to know which spelling the file used.</para>
/// <para><b>Both axes.</b> The code's name says column and its "when" column says "full
/// rows/columns", so a whole-<em>row</em> <c>@sqref</c> raises it too — which is the case a committed
/// fixture already holds (<c>CF/cap-stats-domain</c>'s <c>A1:XFD300</c>, pinned end to end in
/// <c>CapFixtureTests</c>).</para>
/// <para><b>The rules come from a real parse.</b> Each one below is a rule FS-01 produced for
/// <c>CF/priority-stop</c> with its <c>Ranges</c> replaced — so the shape is one the front actually
/// builds, and only the attribute this code is about differs from the committed file.</para>
/// </remarks>
public sealed class CfWholeColumnRangeTests
{
    /// <summary>A whole column, as Excel's own writer spells one.</summary>
    private static readonly CellRange WholeColumn =
        new(new CellRef(1, 3), new CellRef(CellRef.MaxRow, 3));

    /// <summary>A whole row, the other axis of the same code.</summary>
    private static readonly CellRange WholeRow =
        new(new CellRef(5, 1), new CellRef(5, CellRef.MaxColumn));

    /// <summary>An ordinary rectangle — the control, and the shape almost every rule has.</summary>
    private static readonly CellRange Rectangle = new(new CellRef(1, 2), new CellRef(3, 2));

    [Fact]
    public void A_whole_column_sqref_raises_W2509_once_at_the_severity_the_table_assigns_it()
    {
        // The row, verbatim: info, no hole, and the wording FS-04's table publishes. Once per rule —
        // the cadence W2503 and W2504 already use — because which rows and columns a @sqref covers is
        // a fact about the rule, true before the first cell is looked at.
        IReadOnlyList<ReportWarning> warnings = Collect(Ranged(WholeColumn));

        ReportWarning warning = warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(CfWarnings.WholeColumnRange);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Whole-column CF range evaluated over rendered cells only");

        // FS-09 §2's location is the rule's own FIRST range, as CfRanges.Locate spells it — the whole
        // rectangle and not its anchor, so an operator reading the report sees the range the sentence
        // is about. This is the one place W2509 says which column it means: its template has no hole.
        warning.Location.ShouldNotBeNull().Ref.ShouldBe("C1:C1048576");
    }

    [Fact]
    public void A_whole_row_sqref_raises_it_too_because_the_row_says_full_rows_slash_columns()
    {
        Codes(Collect(Ranged(WholeRow))).ShouldBe([CfWarnings.WholeColumnRange]);
    }

    [Fact]
    public void A_range_covering_the_whole_grid_raises_it_once_and_not_once_per_axis()
    {
        // It is a whole-column range and a whole-row one at the same time, and W2509 says the same
        // thing about it either way — so the count is one, not two.
        Codes(Collect(Ranged(new CellRange(
            new CellRef(1, 1),
            new CellRef(CellRef.MaxRow, CellRef.MaxColumn))))).ShouldBe([CfWarnings.WholeColumnRange]);
    }

    [Fact]
    public void An_ordinary_rectangle_raises_nothing()
    {
        // The control. "No warning" is also what a code wired to nothing produces, which is why the
        // tests above assert the message and this one asserts the silence over the same rule shape,
        // re-ranged and nothing else.
        Collect(Ranged(Rectangle)).ShouldBeEmpty();
    }

    [Fact]
    public void A_rule_stating_a_whole_column_beside_a_rectangle_raises_it_once_for_the_union()
    {
        // §7 walks the same rendered-cell set for every rule, so a rule with cells outside that set
        // in ONE of its @sqref tokens has them — the code is about the rule, and its @sqref is one
        // attribute. Both orders, so the answer is the union's and not the first token's.
        Codes(Collect(Ranged(Rectangle, WholeColumn))).ShouldBe([CfWarnings.WholeColumnRange]);
        Codes(Collect(Ranged(WholeColumn, Rectangle))).ShouldBe([CfWarnings.WholeColumnRange]);
    }

    [Fact]
    public void Three_whole_column_rules_raise_it_three_times_and_the_rectangles_beside_them_none()
    {
        // "Once per rule" in the direction a per-CELL cadence would fail: a whole column holds
        // 1 048 576 cells, so a code raised at the cell would give a count in the millions. Three
        // rules, three entries — and the two rectangles interleaved with them contribute none, so the
        // count is the number of whole-column rules rather than the number of rules.
        CfRunResult run = Run();
        CfRule rule = Applied();

        IReadOnlyList<ReportWarning> warnings = Collect(
            rule with { Priority = 1, Ranges = [WholeColumn] },
            rule with { Priority = 2, Ranges = [Rectangle] },
            rule with { Priority = 3, Ranges = [WholeRow] },
            rule with { Priority = 4, Ranges = [Rectangle] },
            rule with { Priority = 5, Ranges = [WholeColumn] });

        Codes(warnings).ShouldBe(Enumerable.Repeat(CfWarnings.WholeColumnRange, 3));
    }

    [Fact]
    public void A_rule_the_module_does_not_apply_raises_nothing_which_is_Open_33s_documented_fallback()
    {
        // FS-04 Open 33. The row's "when" column names a property of the @sqref alone, while W2509's
        // own template says the range was "EVALUATED over rendered cells only" — and a rule §4
        // withheld is not evaluated over anything. The fallback implemented is the template's reading:
        // the rule is already recorded `unsupported` under its own feature, and a second entry saying
        // where it was evaluated would describe a walk that did not happen.
        //
        // The refusal used is a threshold without a value, because it is settled from the rule alone and
        // needs no cell: W2505 and "rule not applied".
        CfRunResult run = Run();
        CfRule icons = run.Rules.First(static rule => rule.Type == CfRuleType.IconSet);
        IconSetSpec set = icons.IconSet.ShouldNotBeNull();

        IReadOnlyList<ReportWarning> refused = Collect(icons with
        {
            Priority = 1,
            Ranges = [WholeColumn],
            IconSet = set with { Cfvos = [set.Cfvos[0], new Cfvo(CfvoType.Num, null, Gte: true, Formula: null), set.Cfvos[2]] },
        });

        Codes(refused).ShouldBe([CfWarnings.MalformedCfvo]);

        // And its control, which is what makes the silence above the refusal rather than the range:
        // the same rule over the same whole column, with the set it came out of the parse with.
        Codes(Collect(icons with { Priority = 1, Ranges = [WholeColumn] }))
            .ShouldContain(CfWarnings.WholeColumnRange);
    }

    [Fact]
    public void The_test_reads_the_extents_FS01_expands_a_band_token_to()
    {
        // The two spellings meet here. FS-01 §4.6 expands `C:C` to rows 1..1 048 576 and `5:5` to
        // columns 1..16 384, so this module's one test covers the band form as well — asserted
        // against CellRef's own extents rather than against literals, which is the same pair
        // ConditionalFormattingReader.TryReadRange writes.
        CfRanges.CoversWholeRowsOrColumns(
            new CellRange(new CellRef(1, 3), new CellRef(CellRef.MaxRow, 3))).ShouldBeTrue();
        CfRanges.CoversWholeRowsOrColumns(
            new CellRange(new CellRef(5, 1), new CellRef(5, CellRef.MaxColumn))).ShouldBeTrue();

        // One row short of the extent in either axis is not a whole band, which is what stops the
        // test from being a test of "is this range large".
        CfRanges.CoversWholeRowsOrColumns(
            new CellRange(new CellRef(1, 3), new CellRef(CellRef.MaxRow - 1, 3))).ShouldBeFalse();
        CfRanges.CoversWholeRowsOrColumns(
            new CellRange(new CellRef(2, 3), new CellRef(CellRef.MaxRow, 3))).ShouldBeFalse();
        CfRanges.CoversWholeRowsOrColumns(
            new CellRange(new CellRef(5, 1), new CellRef(5, CellRef.MaxColumn - 1))).ShouldBeFalse();

        // Corners either way round, for the reason CfRanges.Contains compares them that way:
        // CellRange is a public struct a consumer can construct inverted, and a test that trusted
        // the order would miss every inverted whole column.
        CfRanges.CoversWholeRowsOrColumns(
            new CellRange(new CellRef(CellRef.MaxRow, 3), new CellRef(1, 3))).ShouldBeTrue();

        // A rule with no range at all covers no whole band — reachable, because FS-01 §4.2 refuses a
        // @sqref token by token.
        CfRanges.CoversWholeRowsOrColumns((IReadOnlyList<CellRange>)[]).ShouldBeFalse();
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.PriorityStop);

    /// <summary>
    /// A rule the module applies — a <c>cellIs</c> with a resolvable dxf — so a silence in
    /// the tests above is about the range and not about a refusal. It names no cell of its own, so it is
    /// the same rule over every range.
    /// </summary>
    private static CfRule Applied() => CfTestRules.Positive("A1", "A1", dxfId: 0);

    private static CfRule[] Ranged(params CellRange[] ranges) =>
        [Applied() with { Priority = 1, Ranges = ranges }];

    /// <summary>
    /// The warnings collecting one sheet's rules records — FS-04 §3's pass, over a sheet whose only
    /// difference from the fixture is the rules it declares.
    /// </summary>
    /// <remarks>
    /// Read off a builder of this test's own and not off <see cref="CfRunResult.Report"/>: the
    /// fixture's own rules record codes of their own, and a count is only evidence when the rules in
    /// scope are the ones the assertion names. The block's <c>@sqref</c> is the union of the rules'
    /// so that nothing in the block disagrees with what its rules state.
    /// </remarks>
    private static IReadOnlyList<ReportWarning> Collect(params CfRule[] rules)
    {
        CfRunResult run = Run();
        var report = new ReportBuilder(CfWarnings.Messages);

        CfEvaluator.Create(
            run.Sheet with
            {
                ConditionalFormatting =
                [
                    new CfBlock([.. rules.SelectMany(static rule => rule.Ranges)], rules, Pivot: false),
                ],
            },
            run.Styles,
            report,
            CfRun.Context,
            CfRun.Limits);

        return CfRun.Seal(report).Warnings;
    }

    private static IEnumerable<string> Codes(IReadOnlyList<ReportWarning> warnings) =>
        warnings.Select(static warning => warning.Code);
}
