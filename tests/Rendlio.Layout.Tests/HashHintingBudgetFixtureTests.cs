using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/hash-hinting-budget</c> — FS-03 §8.1's hinting budget over the one column in
/// this tree that <b>Excel itself</b> sized: an AutoFit (<c>@bestFit="1"</c>) width of
/// <c>10.07421875</c> fitted to eighteen <c>yyyy\-mm\-dd</c> cells.
/// </summary>
/// <remarks>
/// <para>
/// The fixture is the whole of the defect and the whole of the fix. Excel fitted that column with
/// GDI-hinted, whole-pixel advances and this module measures the same string with unhinted ones, so
/// FS-02 §17 rule 4's trigger fired on a column Excel had just fitted to the string it fired about,
/// and all eighteen dates rendered as hash repeats while rule 4's own sentence kept the report
/// silent about it. OPEN-57 owns the measurement; §8.1's budget is what ships meanwhile.
/// </para>
/// <para>
/// <b>Both widths are read off the page rather than transcribed.</b> <c>W</c> is the drawn date's
/// own glyph advances and <c>wIn</c> is the <c>clipRect</c> §8.10 wrapped it in — which for a numeric
/// cell is the cell's own inner box, since §8.8 excludes numbers from the spill walk and nothing
/// widened it. So the one number this class states, <c>wIn</c> = 50.25 pt (the fixture README's §2.2
/// arithmetic over the width Excel wrote), is a conclusion the engine reached rather than an
/// assumption this class made.
/// </para>
/// <para>
/// <b>The controls are synthetic on purpose.</b> A "was it the font substitution?" control needs the
/// same geometry under a <em>Calibri</em> Normal, and a "is the budget a threshold?" control needs a
/// display past it. Both would otherwise be hand-edited packages — bytes no Excel has opened, which
/// <c>spec/excel-verdicts.json</c> could only carry a claim about. They are built here instead, on
/// the same stated column width, through the same engine.
/// </para>
/// </remarks>
public sealed class HashHintingBudgetFixtureTests
{
    private const string Fixture = "LAY/hash-hinting-budget";

    /// <summary>The <c>@width</c> Excel's AutoFit wrote, quoted from the committed package.</summary>
    private const double AutoFitChars = 10.07421875;

    /// <summary>§2.2's <c>pt(px(10.07421875))</c> at MDW 7 — 71 px. The README derives it.</summary>
    private const double ColumnWidthPt = 53.25;

    /// <summary>§8.1's <c>wIn</c> for that column: <c>53.25 − 3</c>.</summary>
    private const double InnerWidthPt = 50.25;

    /// <summary>The workbook's own <c>numFmtId</c>.</summary>
    private const int DateFormatId = 164;

    /// <summary>The code that id carries.</summary>
    private const string DateCode = @"yyyy\-mm\-dd";

    /// <summary>A second id, for the control whose display is past the budget.</summary>
    private const int DateTimeFormatId = 165;

    /// <summary>Its code — the same date and nine advances more, in the same column.</summary>
    private const string DateTimeCode = @"yyyy\-mm\-dd hh:mm:ss";

    /// <summary>1 January 2024 as a 1900-system serial — the fixture's first date cell.</summary>
    private const double FirstDateSerial = 45292.0;

    /// <summary>The cells the AutoFitted column holds: six per sheet, three sheets.</summary>
    private const int DateCells = 18;

    /// <summary>The dates the two <c>gap-days</c> sheets carry, in row order.</summary>
    private static readonly string[] GapDays =
        ["2024-01-01", "2024-01-02", "2024-01-03", "2024-01-10", "2024-01-11", "2024-01-12"];

    /// <summary>The month ends the third sheet carries.</summary>
    private static readonly string[] MonthEnds =
        ["2024-01-31", "2024-02-29", "2024-03-31", "2024-04-30", "2024-05-31", "2024-06-30"];

    [Fact]
    public void Not_one_cell_of_the_column_Excel_fitted_draws_a_hash_and_every_date_is_drawn()
    {
        // The defect, negated: before §8.1's budget all eighteen of these cells rendered as hash
        // repeats in a column Excel had AutoFitted to the dates themselves.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        IReadOnlyList<IrTextOp> drawn = TextOps(run);

        drawn.ShouldNotBeEmpty();
        drawn.ShouldAllBe(op => !op.Unicode.StartsWith('#'));

        // And the dates are there, rather than merely the hashes being absent — a cell that drew
        // nothing at all would satisfy the line above.
        IReadOnlyList<string> strings = [.. drawn.Select(static op => op.Unicode)];
        foreach (string date in GapDays)
        {
            strings.Count(candidate => string.Equals(candidate, date, StringComparison.Ordinal))
                .ShouldBe(2, date);
        }

        foreach (string date in MonthEnds)
        {
            strings.ShouldContain(date);
        }
    }

    [Fact]
    public void Every_rescued_cell_is_one_approximated_occurrence_and_one_W3022()
    {
        // FS-03 §8.1: the arm records `F-NUM-hash-fill` approximated and W3022 "naming the cell and
        // both widths". Eighteen cells, so eighteen of each — the count is what says the entry is
        // per cell rather than per sheet or per run.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        FeatureEntry entry = run.Feature(Features.F_NUM_HashFill, FeatureStatus.Approximated);
        entry.Count.ShouldBe(DateCells);
        entry.Detail.ShouldBe(CellContentLayout.HashBudgetApproximatedDetail);

        // …and no other status on the id. A hashed cell still reports nothing (FS-02 §17 rule 4),
        // so these occurrences are the whole of its count.
        run.Features
            .Where(static feature => string.Equals(feature.Id, Features.F_NUM_HashFill, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        IReadOnlyList<ReportWarning> warnings = run.WarningsOf(LayoutWarnings.NumericDrawnInsideHintingBudget);
        warnings.Count.ShouldBe(DateCells);
        LayoutWarnings.Severity(LayoutWarnings.NumericDrawnInsideHintingBudget).ShouldBe(WarningSeverity.Warn);

        // Both widths, formatted invariantly, in the message the reader is given — and the cell,
        // so a reader can find the one the sentence is about.
        warnings[0].Message.ShouldBe(
            "Numeric cell A2 measures 51.3369 pt in a 50.25 pt inner box; drawn clipped inside the "
            + "hinting budget rather than hashed (OPEN-57)");
        warnings.ShouldAllBe(static warning => warning.Location!.Ref != null && warning.Location.Sheet != null);

        // W3022 is the only W3xxx this workbook raises: nothing here is oversized, clamped or
        // unprintable, so a second code would be a fact about the fixture nobody stated.
        run.LayoutWarnings
            .Select(static warning => warning.Code)
            .Distinct(StringComparer.Ordinal)
            .ShouldBe([LayoutWarnings.NumericDrawnInsideHintingBudget]);
    }

    [Fact]
    public void The_overhang_the_engine_measures_is_inside_the_budget_and_the_box_is_section_2_2s()
    {
        // §8.1's two widths, both read off the emitted page. `W` is the drawn date's own advances;
        // `wIn` is the wrapper §8.10 put around it, whose rect for a numeric cell is the cell's own
        // inner box — §8.8 excludes numbers from the spill walk, so nothing widened it.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        List<IrOp> ops = [.. run.Result.Ir.Pages.SelectMany(static page => page.Ops)];

        int at = ops.FindIndex(op =>
            op is IrTextOp text && string.Equals(text.Unicode, GapDays[0], StringComparison.Ordinal));
        at.ShouldBeGreaterThan(0, GapDays[0]);

        var date = (IrTextOp)ops[at];
        IrRect box = ops[at - 1].ShouldBeOfType<IrClipRectOp>().Rect;

        double formattedWidth = Advance(date);
        double overhang = formattedWidth - box.W;

        formattedWidth.ShouldBe(51.3369, tolerance: 0.0005);
        box.W.ShouldBe(InnerWidthPt, tolerance: LayoutConstants.Eps);
        (box.W + (2.0 * LayoutConstants.HorizontalTextInsetPt))
            .ShouldBe(ColumnWidthPt, tolerance: LayoutConstants.Eps);

        // §8.2's `right` row, which is where the overhang goes: a line wider than the box starts at
        // `innerLeft + (wIn − W)`, so the cell loses its LEADING ink to the wrapper rather than its
        // trailing. That is the trade this arm makes against a column of hashes, and it is visible
        // in the geometry rather than only in the warning.
        date.XPt.ShouldBe(box.X + box.W - formattedWidth, tolerance: LayoutConstants.Eps);
        overhang.ShouldBeGreaterThan(LayoutConstants.Eps);

        // One wrapper per rescued cell and no more: every other cell on these sheets fits.
        ops.OfType<IrClipRectOp>()
            .Count(rect => Math.Abs(rect.Rect.W - InnerWidthPt) <= LayoutConstants.Eps)
            .ShouldBe(DateCells);

        // The budget is ten advances wide — eight digits and two hyphens — and the overhang is a
        // seventh of it. That gap is the whole reason this arm exists: a column Excel fitted to the
        // string is over by about a pixel and a half, not by a glyph.
        double budget = CellContentLayout.HintingBudgetPt(Display(GapDays[0]));
        budget.ShouldBe(10 * LayoutConstants.HintingBudgetPtPerAdvance);
        overhang.ShouldBeLessThan(budget);
    }

    [Fact]
    public void The_same_geometry_under_a_Calibri_normal_is_rescued_the_same_way()
    {
        // The control that rules out FS-06 §3's substitution as the cause: this sheet's Normal — and
        // so its cell font — is Calibri, which §2.1's table also puts at MDW 7, and whose resolved
        // face is Carlito as a metric-compatible match rather than the fixture's Aptos Narrow
        // fallback. Same column, same date, same rescue.
        (IrTextOp op, CompatibilityReport report) = Synthetic(new ModelValue.Number(FirstDateSerial));

        op.Unicode.ShouldBe(GapDays[0]);
        Advance(op).ShouldBeGreaterThan(InnerWidthPt + LayoutConstants.Eps);
        report.Warnings
            .Count(static warning => string.Equals(
                warning.Code,
                LayoutWarnings.NumericDrawnInsideHintingBudget,
                StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void A_display_past_the_budget_still_hashes_and_still_reports_nothing()
    {
        // The budget is a threshold, not a licence: §8.1 hashes anything past it, and FS-02 §17
        // rule 4's silence is untouched there. The same serial in the same AutoFitted column under a
        // longer code — nineteen advances instead of ten, so a 14.25 pt budget against an overhang
        // of about 41 pt. What moves is the display, which is the side §8.1 measures.
        (IrTextOp op, CompatibilityReport report) = Synthetic(
            new ModelValue.Number(FirstDateSerial),
            numberFormatId: DateTimeFormatId);

        op.Unicode.ShouldNotBeEmpty();
        op.Unicode.ShouldAllBe(static character => character == '#');
        report.Warnings.Select(static warning => warning.Code)
            .ShouldNotContain(LayoutWarnings.NumericDrawnInsideHintingBudget);
        report.Features
            .Any(static feature => string.Equals(feature.Id, Features.F_NUM_HashFill, StringComparison.Ordinal))
            .ShouldBeFalse();
    }

    [Fact]
    public void The_budget_counts_the_advances_FS02_rule_2_sums_and_no_others()
    {
        // §8.1: `n` counts exactly what rule 2's `W` sums — one per OutText character and one per
        // OutSkip, a fill contributing none — which is `SegmentFillResolver.FixedWidth`'s three
        // arms. A budget counted over segments, or over a display with its fill expanded, would be a
        // different number from the width it bounds.
        CellContentLayout.HintingBudgetPt([]).ShouldBe(0.0);
        CellContentLayout.HintingBudgetPt([new OutText("12")])
            .ShouldBe(2 * LayoutConstants.HintingBudgetPtPerAdvance);
        CellContentLayout.HintingBudgetPt([new OutText("12"), new OutSkip(' '), new OutText("3")])
            .ShouldBe(4 * LayoutConstants.HintingBudgetPtPerAdvance);
        CellContentLayout.HintingBudgetPt([new OutText("12"), new OutFill('*')])
            .ShouldBe(2 * LayoutConstants.HintingBudgetPtPerAdvance);

        Should.Throw<ArgumentNullException>(static () => CellContentLayout.HintingBudgetPt(null!));
    }

    /// <summary>The display §8.1 measures for a date string — one <c>OutText</c>, as FS-02 renders it.</summary>
    private static IReadOnlyList<OutSegment> Display(string date) => [new OutText(date)];

    /// <summary>A shaped run's width: the sum of its glyph advances, which is rule 2's <c>W</c>.</summary>
    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);

    /// <summary>Every text op of every page the run emitted, in page and paint order.</summary>
    private static IReadOnlyList<IrTextOp> TextOps(LayoutEngineRunResult run) =>
        [.. run.Result.Ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>()];

    /// <summary>
    /// One date cell in a column of the fixture's own AutoFitted width, under a Calibri Normal.
    /// </summary>
    /// <param name="value">The cell's value.</param>
    /// <param name="numberFormatId">The <c>@numFmtId</c> its xf states.</param>
    /// <returns>The one text op the page drew, and the sealed report.</returns>
    private static (IrTextOp Op, CompatibilityReport Report) Synthetic(
        ModelValue value,
        int numberFormatId = DateFormatId)
    {
        Sheet sheet = Of(
            [PlainRow(1, new Cell(Ref("A1"), value, XfIndex: 0, Formula: null))],
            columns:
            [
                new ColumnSpan(
                    1,
                    1,
                    AutoFitChars,
                    Hidden: false,
                    CustomWidth: true,
                    StyleXf: null,
                    OutlineLevel: 0),
            ]);

        var styles = new StyleTable(
            [Xf(numberFormatId: numberFormatId)],
            namedFormats: [CellFormat.Default],
            namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
            numberFormats: new Dictionary<int, string>
            {
                [DateFormatId] = DateCode,
                [DateTimeFormatId] = DateTimeCode,
            },
            fonts: [FontRecord.Default],
            fills: [Fill.None],
            borders: [BorderRecord.None],
            differentialFormats: [],
            tableStyleCount: 0,
            IndexedPalette.Default);

        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        LayoutResult result = new LayoutEngine(
            new LayoutInputs(
                styles,
                LayoutEngineRun.NormalFace,
                LayoutEngineRun.NormalSizePt,
                text.Fonts,
                text.Shaper,
                ResourceLimits.Defaults,
                CfReferenceDate.DeterministicReferenceDate,
                LayoutEngineRun.EngineVersion,
                new string('0', 64)))
            .Layout(
                new WorkbookModel(
                    DateSystem.Date1900,
                    [sheet],
                    DefinedNames: [],
                    DocProps: null,
                    WorkbookDetections.None),
                LayoutEngineRun.Options,
                report);

        IrTextOp op = result.Ir.Pages.ShouldHaveSingleItem().Ops.OfType<IrTextOp>().ToList().ShouldHaveSingleItem();
        return (op, LayoutReport.Seal(report));
    }
}
