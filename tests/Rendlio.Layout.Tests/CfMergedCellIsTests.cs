using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §3's merge substitution composed with §5.1's Δ shift — the two addresses
/// <see cref="CfEvaluator.Evaluate(CellRef)"/> has to keep apart.
/// </summary>
/// <remarks>
/// <para>§3: "Merged cells: the rule is evaluated against the anchor cell's cached value." §5.1:
/// "For evaluated cell C, <c>Δr = C.row − anchor.row</c>, <c>Δc = C.col − anchor.col</c>." Those
/// name different cells and neither is read as implying more than it says — the <em>value</em> is
/// the merge anchor's, the <em>Δ</em> is still measured from C — and the evaluator is the only
/// place the two meet.</para>
/// <para><b>Neither side's own tests can see the composition.</b> No committed workbook states a
/// <c>cellIs</c> rule over a merged region, and <see cref="CfCellIsTests"/> hands §5.1 its C
/// directly, so a reader who collapsed the two readings into one address — measuring Δ from the
/// merge anchor the value came from — would leave every other assertion in this assembly
/// green.</para>
/// <para><b>What each case discriminates.</b> The merged rule below matches G1 only if both
/// readings hold: measured from the merge anchor instead of from C, Δc would be 0 and the operand
/// would resolve to A1's 555; read against G1's own absent value instead of F1's, §5.1 would
/// coerce blank to Number 0. F1 is the control that the operand moves at all, and the unmerged
/// pair separates the two halves so a red names which one broke.</para>
/// <para>The merge is <c>CF/priority-stop</c>'s own F1:G1, which FS-01 really produced
/// (<see cref="PriorityStopFixtureTests"/> pins it against the workbook); the rows are this
/// class's, so every number the comparison turns on is stated here rather than inherited.</para>
/// </remarks>
public sealed class CfMergedCellIsTests
{
    /// <summary>The fixture's merged range, and the rule's — so §5.1's anchor is F1.</summary>
    private static readonly CellRange FThroughG = new(new CellRef(1, 6), new CellRef(1, 7));

    [Fact]
    public void A_merged_cell_takes_its_value_from_the_anchor_and_its_delta_from_the_cell_evaluated()
    {
        CfEvaluator evaluator = Over(merged: true, g1: null);

        // G1 holds nothing of its own, so §3 hands the comparison F1's 7; §5.1 measures Δc = 7 − 6
        // from G1 itself, which shifts the relative operand A1 to B1 — and B1 holds 7.
        evaluator.Evaluate(A1.Parse("G1")).Matched.Count.ShouldBe(1);

        // F1: the same value, Δc = 0, so the operand stays at A1, which holds 555. Without this
        // control "G1 matched" is also what a rule matching everything would say.
        evaluator.Evaluate(A1.Parse("F1")).IsEmpty.ShouldBeTrue();
    }

    [Theory]

    // G1 holding nothing: §5.1 coerces a blank cell by the operand's class, so the comparison is
    // 0 against B1's 7 and the rule declines. This is the half §3's substitution was supplying.
    [InlineData(false, false)]

    // G1 holding 7 of its own: the Δ half stands alone, so the decline above is the missing value
    // and not a Δ that stopped working when the merge went away.
    [InlineData(true, true)]
    public void Without_the_merge_G1_answers_for_its_own_value(bool holdsSeven, bool matched) =>
        Over(merged: false, g1: holdsSeven ? new CellValue.Number(7) : null)
            .Evaluate(A1.Parse("G1"))
            .IsEmpty.ShouldBe(!matched);

    /// <summary>
    /// The fixture's sheet carrying one rule of this class's own — <c>cellIs equal</c> over F1:G1
    /// with the relative operand <c>A1</c> — over a row this class states.
    /// </summary>
    private static CfEvaluator Over(bool merged, CellValue? g1)
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.PriorityStop);

        return CfEvaluator.Create(
            run.Sheet with
            {
                Rows = [Row1(g1)],
                Merges = merged ? [FThroughG] : [],
                ConditionalFormatting = [new CfBlock([FThroughG], [Rule], Pivot: false)],

                // Cleared so the subject is the merge rather than FS-04 §1's twin pre-pass, which
                // would otherwise look for x14 partners among rules this arrangement replaced.
                ConditionalFormattingExtensions = [],
            },
            run.Styles,
            new ReportBuilder(CfWarnings.Messages),
            CfRun.Context,
            CfRun.Limits);
    }

    /// <summary>
    /// Row 1: A1 = 555 (what Δc = 0 resolves to), B1 = 7 (what Δc = 1 resolves to), F1 = 7 (the
    /// merge anchor's cached value), and G1 only when the case states one.
    /// </summary>
    private static Row Row1(CellValue? g1)
    {
        List<Cell> cells =
        [
            new Cell(new CellRef(1, 1), new CellValue.Number(555), null, null),
            new Cell(new CellRef(1, 2), new CellValue.Number(7), null, null),
            new Cell(new CellRef(1, 6), new CellValue.Number(7), null, null),
        ];

        if (g1 is not null)
        {
            cells.Add(new Cell(new CellRef(1, 7), g1, null, null));
        }

        return new Row(
            Index1: 1,
            HeightPt: null,
            Hidden: false,
            CustomHeight: false,
            StyleXf: 0,
            CustomFormat: false,
            OutlineLevel: 0,
            Cells: cells);
    }

    /// <summary>
    /// <c>cellIs @operator="equal"</c> over F1:G1, its one operand the relative <c>A1</c>. No
    /// <c>@dxfId</c>: the subject is which cells match, and §3 step 6's facet claim is
    /// <see cref="CfEvaluatorRuleShapeTests"/>' and the fixtures'.
    /// </summary>
    private static CfRule Rule => new(
        Priority: 1,
        Type: CfRuleType.CellIs,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [FThroughG],
        Operator: CfOperator.Equal,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: true,
        EqualAverage: false,
        StdDev: null,
        Operands: [new CfOperand(CfOperandKind.Reference, null, null, null, new CellRef(1, 1), false, false)],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);
}
