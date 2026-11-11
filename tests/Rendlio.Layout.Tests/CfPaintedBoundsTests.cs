using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfPaintedBounds"/> — FS-03 §4.2(d) as a traversal: which cells it is taken over
/// (OPEN-23), and why a whole-column <c>@sqref</c> cannot make it unbounded.
/// </summary>
/// <remarks>
/// Hand-built sheets, deliberately. The A/B over a committed workbook is
/// <see cref="UsedRangeCfFixtureTests"/>; what these assert is the <em>shape of the walk</em> — a
/// rule aimed past the sheet's cells, a rule aimed at 1 048 576 of them, and the meter that ends the
/// second — and each of those wants a sheet whose extent is stated in one line rather than read out
/// of a package.
/// </remarks>
public sealed class CfPaintedBoundsTests
{
    /// <summary>
    /// The style table the fixture declares: <c>dxfs</c> 0 claims a fill, 1 claims a font and
    /// nothing §4.2(d) names.
    /// </summary>
    private static StyleTable Styles => LayoutFixtures.Styles(LayoutFixtures.UsedRangeCf);

    [Fact]
    public void A_rule_aimed_past_the_sheets_cells_paints_nothing()
    {
        // FS-03 OPEN-23's clip, on its own. The rule's `@sqref` is well outside the extent the
        // sheet's cells span, so under the reading implemented it covers no cell of it — and the
        // trimmed rectangle is the data block, not a rectangle stretched out to D12.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "D10:D12")],
            TestSheets.Text("A1", "Alpha"),
            Number("B2", 7));

        Bounds(sheet).ShouldBeNull();
    }

    [Fact]
    public void A_rule_reaching_inside_the_extent_paints_the_cell_with_no_c_element()
    {
        // The same rule moved inside the extent, over a column whose third cell is not in the file
        // at all. That is the case §4.2's clauses (a) and (b) cannot reach and (d) exists for — and
        // the two cells above it, which do hold values, are the negative that keeps the rectangle
        // to one cell rather than to the whole range.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:A3")],
            TestSheets.Text("A1", "Alpha"),
            Number("A2", 7),
            Number("B3", 1));

        Bounds(sheet).ShouldBe(TestSheets.Range("A3", "A3"));
    }

    [Fact]
    public void A_font_only_dxf_claims_no_facet_4_2_d_names()
    {
        // (d)'s four are "a fill, border, icon, or data bar". A rule that matches every blank cell
        // of the block and claims bold is a rule that changes nothing about an empty cell, which is
        // the same distinction §4.2(b) makes for a cell's own style.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFontOnlyDxf, "A1:B2")],
            TestSheets.Text("A1", "Alpha"),
            Number("B2", 7));

        Bounds(sheet).ShouldBeNull();
    }

    [Fact]
    public void A_whole_column_sqref_costs_the_extent_and_not_the_column()
    {
        // The hazard the seam was left open for, measured. The rule covers 1 048 576 cells; the
        // sheet's extent covers three of them in that column, and the walk pays for three.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:A1048576")],
            TestSheets.Text("A1", "Alpha"),
            Number("B3", 7));

        CfEvaluator evaluator = Evaluator(sheet);

        // A2 and A3 hold no `c` element; A1 holds text, so containsBlanks declines it.
        new CfPaintedBounds(evaluator).PaintedBounds(sheet).ShouldBe(TestSheets.Range("A2", "A3"));

        // One rule × the three rows of the extent that lie in column A. Not 1 048 576, and not a
        // number that grows with the `@sqref`.
        evaluator.Caps.Evaluations.ShouldBe(3);
        evaluator.Caps.Tripped.ShouldBeFalse();
    }

    [Fact]
    public void The_evaluation_budget_ends_a_walk_the_extent_cannot_bound()
    {
        // The other half of the bound, on the one sheet where the clip does not help: a cell in row
        // 1 048 576 makes the extent the whole column, so the rule's own ranges and the extent agree
        // and the candidate set really is a million cells. FS-04 §8's third cap is what stops it,
        // and the assertion is the measured spend against a cap this test lowers so the run is
        // quick — the published 10 000 000 works the same way and takes a thousand times as long.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:A1048576")],
            Blank("A1"),
            Blank("A1048576"));

        ResourceLimits limits = ResourceLimits.Defaults with { MaxCfEvaluations = 500 };
        var report = new ReportBuilder(CfWarnings.Messages);
        CfEvaluator evaluator = Evaluator(sheet, report, limits);

        CellRange? painted = new CfPaintedBounds(evaluator).PaintedBounds(sheet);

        // Every cell the walk reached did paint — they are all blank and the rule covers them all —
        // so the answer is a prefix of the column rather than the whole of it. That it is a prefix
        // is the point: the pass stopped, and said so.
        painted.ShouldNotBeNull();
        painted.Value.From.ShouldBe(TestSheets.Ref("A1"));
        painted.Value.To.Row1.ShouldBeLessThan(CellRef.MaxRow);

        // The bound, stated as the inequality it is: the budget plus the one evaluation that
        // discovers it is spent.
        evaluator.Caps.Evaluations.ShouldBeLessThanOrEqualTo(limits.MaxCfEvaluations + 1);
        evaluator.Caps.Exhausted.ShouldBeTrue();

        // And the breach is reported rather than absorbed — FS-04 §8's W2512, once for the sheet.
        CfRun.Seal(report).Warnings
            .Count(warning => string.Equals(warning.Code, CfWarnings.LimitExceeded, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void A_second_rule_over_a_block_already_painted_costs_no_second_walk()
    {
        // The running-bounds prune, measured. Nine cells and two rules that both cover all of them,
        // so an unpruned walk is 9 cells × 2 rules × 2 walks = 36 rule-by-cell evaluations. What it
        // costs is 10: the first rule's walk stops evaluating a row once the rectangle covers it —
        // A1, B1, C1, A2, A3 and no others — and the second rule's whole range then lies inside the
        // rectangle the first produced, so every row of it is skipped as a unit.
        Sheet sheet = Painted(
            [
                Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:C3"),
                Rule(priority: 2, LayoutFixtures.CfFillDxf, "A1:C3"),
            ],
            Blank("A1"),
            Blank("C3"));

        CfEvaluator evaluator = Evaluator(sheet);

        new CfPaintedBounds(evaluator).PaintedBounds(sheet).ShouldBe(TestSheets.Range("A1", "C3"));
        evaluator.Caps.Evaluations.ShouldBe(10);
    }

    [Fact]
    public void A_rule_that_can_claim_nothing_4_2_d_names_is_never_walked()
    {
        // The prune that matters most, on the sheet where it matters most: a whole-column
        // `expression` rule over an extent that really is a whole column. FS-04 §5 makes such a rule
        // unsupported at M1 and CfMatcher declines it at every cell — but it is *not* marked
        // refused, so without CanPaint the walk would spend 1 048 576 evaluations discovering that
        // one rule cannot match. It spends none.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:A1048576", CfRuleType.Expression)],
            Blank("A1"),
            Blank("A1048576"));

        CfEvaluator evaluator = Evaluator(sheet);

        new CfPaintedBounds(evaluator).PaintedBounds(sheet).ShouldBeNull();
        evaluator.Caps.Evaluations.ShouldBe(0);
    }

    [Fact]
    public void A_font_only_rule_over_a_whole_column_is_never_walked_either()
    {
        // The same prune reading the dxf rather than the type — the shape the committed fixture's
        // negative arm has, at the size that makes skipping it worth stating.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFontOnlyDxf, "A1:A1048576")],
            Blank("A1"),
            Blank("A1048576"));

        CfEvaluator evaluator = Evaluator(sheet);

        new CfPaintedBounds(evaluator).PaintedBounds(sheet).ShouldBeNull();
        evaluator.Caps.Evaluations.ShouldBe(0);
    }

    [Fact]
    public void A_sheet_with_no_cell_at_all_has_no_extent_to_paint_inside()
    {
        Sheet sheet = Painted([Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:C3")]);

        Bounds(sheet).ShouldBeNull();
    }

    [Fact]
    public void The_answer_is_computed_once_however_often_it_is_asked()
    {
        // Not an optimisation: the walk spends FS-04 §8's per-sheet budget, so a second walk would
        // charge §7's paint pass twice for one question — and, once a cap had fired, could answer
        // differently the second time.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:B2")],
            TestSheets.Text("A1", "Alpha"),
            Number("B2", 7));

        CfEvaluator evaluator = Evaluator(sheet);
        var facets = new CfPaintedBounds(evaluator);

        CellRange? first = facets.PaintedBounds(sheet);
        long spent = evaluator.Caps.Evaluations;

        facets.PaintedBounds(sheet).ShouldBe(first);
        evaluator.Caps.Evaluations.ShouldBe(spent);
    }

    [Fact]
    public void The_facets_refuse_a_null_evaluator_a_null_sheet_and_a_sheet_that_is_not_theirs()
    {
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "A1:B2")],
            TestSheets.Text("A1", "Alpha"));

        Should.Throw<ArgumentNullException>(() => new CfPaintedBounds(null!));

        var facets = new CfPaintedBounds(Evaluator(sheet));
        Should.Throw<ArgumentNullException>(() => facets.PaintedBounds(null!));

        // A different instance of the same shape: the guard is on identity, because the rules,
        // statistics and caps behind the answer all belong to the sheet the evaluator was built
        // over and none of them would notice the substitution.
        Should.Throw<ArgumentException>(() => facets.PaintedBounds(sheet with { }));
    }

    [Fact]
    public void The_rectangle_is_unioned_into_4_2s_answer_rather_than_replacing_it()
    {
        // §4.2 end to end with the real seam: the data block is (a)'s and the painted cell is (d)'s,
        // and the rectangle is the union — which is what makes (d) able to extend the range and
        // unable to shrink it.
        Sheet sheet = Painted(
            [Rule(priority: 1, LayoutFixtures.CfFillDxf, "D4:D4")],
            TestSheets.Text("A1", "Alpha"),
            Number("B2", 7),
            Blank("D4"));

        PrintRegions.For(
                sheet,
                [],
                Styles,
                new CfPaintedBounds(Evaluator(sheet)),
                LayoutReport.Builder())
            .Areas.ShouldHaveSingleItem()
            .ShouldBe(TestSheets.Range("A1", "D4"));
    }

    private static CellRange? Bounds(Sheet sheet) =>
        new CfPaintedBounds(Evaluator(sheet)).PaintedBounds(sheet);

    private static CfEvaluator Evaluator(
        Sheet sheet,
        ReportBuilder? report = null,
        ResourceLimits? limits = null) =>
        CfEvaluator.Create(
            sheet,
            Styles,
            report ?? new ReportBuilder(CfWarnings.Messages),
            CfRun.Context,
            limits ?? ResourceLimits.Defaults);

    /// <summary>A sheet holding the given cells, with the given conditional-formatting blocks.</summary>
    private static Sheet Painted(IReadOnlyList<CfBlock> blocks, params Cell[] cells) =>
        TestSheets.Of(
            [
                .. cells
                    .GroupBy(static cell => cell.Ref.Row1)
                    .OrderBy(static row => row.Key)
                    .Select(static row => TestSheets.PlainRow(
                        row.Key,
                        [.. row.OrderBy(static cell => cell.Ref.Col1)])),
            ]) with
        {
            ConditionalFormatting = blocks,
        };

    /// <summary>One block holding one rule over one range — the shape every test here states.</summary>
    private static CfBlock Rule(
        int priority,
        int dxfId,
        string sqref,
        CfRuleType type = CfRuleType.ContainsBlanks)
    {
        string[] corners = sqref.Split(':');
        CellRange range = corners.Length == 2
            ? TestSheets.Range(corners[0], corners[1])
            : TestSheets.Range(corners[0], corners[0]);

        return new CfBlock(
            [range],
            [
                new CfRule(
                    priority,
                    type,
                    StopIfTrue: false,
                    dxfId,
                    [range],
                    Operator: null,
                    Text: null,
                    TimePeriod: null,
                    Rank: null,
                    Percent: false,
                    Bottom: false,
                    AboveAverage: false,
                    EqualAverage: false,
                    StdDev: null,
                    Operands: [],
                    ColorScale: null,
                    DataBar: null,
                    IconSet: null,
                    TwinId: null),
            ],
            Pivot: false);
    }

    private static Cell Blank(string a1) => TestSheets.Blank(a1, style: null);

    private static Cell Number(string a1, double value) => TestSheets.Number(a1, value);
}
