using System.Globalization;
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

    /// <summary>A code whose literal carries a hard LF, so its display divides into two lines.</summary>
    /// <remarks>
    /// <para>
    /// Rendered over the value <c>0</c>: line 1 is <c>1234</c> (four advances) and line 2 is
    /// <c>12340</c> — the literal's second stretch plus the <c>0</c> placeholder, five advances and
    /// 27.876 pt, which is the one <c>W</c> the trigger compares. Nine advances over the whole
    /// display, which is what the pre-review count would have budgeted for.
    /// </para>
    /// <para>
    /// <b>Five advances and not eleven, since OPEN-57's second bound landed.</b> The budget is the
    /// lesser of <c>n × 0.75</c> and one whole advance, and a display of digits has a 5.5752 pt
    /// narrowest — so for any <c>n</c> from eight up the whole-advance bound is the binding one and
    /// the count would no longer decide anything. At five advances the per-advance bound is 3.75 pt,
    /// under that ceiling, so the LF claim is still observable in what the page draws: the line's own
    /// budget hashes this cell and the display's 6.75 pt would not have.
    /// </para>
    /// </remarks>
    private const int LinesFormatId = 166;

    /// <summary>Its code. The <c>\n</c> is a literal newline inside a quoted literal, which FS-02 passes through.</summary>
    private const string LinesCode = "\"1234\n1234\"0";

    /// <summary>
    /// A code whose two lines carry advances of very different widths — the shape that says §8.1's
    /// whole-advance bound is the <b>display's</b> narrowest and not the compared line's.
    /// </summary>
    /// <remarks>
    /// Line 1 is thirteen <c>M</c>s (9.404785 pt each, 122.2622 pt, and the widest, so it is the `W`
    /// the trigger compares and the <c>n = 13</c> the per-advance bound is 9.75 pt of). Line 2 is
    /// forty-two commas plus the <c>0</c> placeholder — 120.8496 pt over 43 advances, <em>narrower</em>
    /// than `W` and still far wider than the box, whose narrowest advance is the comma's 2.744629 pt.
    /// In a 120 pt column (<c>wIn</c> 117 pt) the widest line is over by 5.2622 pt: inside the
    /// 9.3948 pt a bound read off line 1 alone would allow, and past the 2.7346 pt the display's
    /// narrowest allows. Line 2's own overhang is 3.8496 pt, more than a whole comma — so a bound
    /// taken from the compared line would draw this cell and §8.10 would remove commas whole from its
    /// second line. RE-1435 review round 1 raised the equal-width case; this is the strictly-narrower
    /// one, which the same reading answers.
    /// </remarks>
    private const int TwoWidthsFormatId = 168;

    /// <summary>Its code: thirteen <c>M</c>s, a hard LF, forty-two commas, then the placeholder.</summary>
    private const string TwoWidthsCode = "\"MMMMMMMMMMMMM\n,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,\"0";

    /// <summary>
    /// A 120 pt column (160 px at MDW 7) — <c>wIn</c> 117 pt, which is
    /// <see cref="TwoWidthsFormatId"/>'s two overhangs.
    /// </summary>
    private const double TwoWidthsChars = 22.85;

    /// <summary>§8.1's <c>wIn</c> for that column: <c>120 − 3</c>.</summary>
    private const double TwoWidthsInnerWidthPt = 117.0;

    /// <summary>
    /// A 123 pt column (164 px) — <c>wIn</c> 120 pt, so the same display's widest line is 2.2622 pt
    /// over, inside the 2.7346 pt the display's narrowest advance allows. The control that says the
    /// second bound narrowed rather than vetoed: a comma on line 2 does not stop a cell whose
    /// overhang is under one.
    /// </summary>
    private const double TwoWidthsWideChars = 23.4;

    /// <summary>A code whose literal is a non-BMP codepoint — two <c>char</c>s, one shaped advance.</summary>
    private const int NonBmpFormatId = 167;

    /// <summary>Its code: U+1D7E0 MATHEMATICAL MONOSPACE DIGIT ZERO, then the placeholder.</summary>
    private const string NonBmpCode = "\"\U0001D7E0\"0";

    /// <summary>
    /// A 26.25 pt column (35 px at MDW 7) — <c>wIn</c> 23.25 pt, so <see cref="LinesFormatId"/>'s
    /// widest line overhangs by 4.626 pt: past its own 3.75 pt budget, inside the 5.5652 pt a count
    /// over the display would have given (the whole-advance bound caps that one at a digit).
    /// </summary>
    private const double TwoLineNarrowChars = 5.0;

    /// <summary>
    /// A 27.75 pt column (37 px) — <c>wIn</c> 24.75 pt, overhang 3.126 pt, inside the same 3.75 pt
    /// budget. The control that says the fix narrowed the budget rather than disabling it.
    /// </summary>
    private const double TwoLineWideChars = 5.3;

    /// <summary>
    /// A column wide enough that nothing measured in it reaches §8.1's trigger — for the test whose
    /// subject is the advance <em>count</em> and not any width.
    /// </summary>
    private const double CountProbeChars = 20.0;

    /// <summary>Its code — the same date and nine advances more, in the same column.</summary>
    private const string DateTimeCode = @"yyyy\-mm\-dd hh:mm:ss";

    /// <summary>1 January 2024 as a 1900-system serial — the fixture's first date cell.</summary>
    private const double FirstDateSerial = 45292.0;

    /// <summary>The cells the AutoFitted column holds: six per sheet, three sheets.</summary>
    private const int DateCells = 18;

    /// <summary>The advances a <c>yyyy-mm-dd</c> date is summed from: eight digits and two hyphens.</summary>
    private const int DateAdvances = 10;

    /// <summary>
    /// A digit's advance in this workbook's resolved face at 11 pt, in points — read off the page by
    /// <see cref="The_narrowest_advance_the_budget_is_bounded_by_is_read_off_the_page"/> rather
    /// than assumed here.
    /// </summary>
    private const double DigitAdvancePt = 5.5752;

    /// <summary>
    /// The hyphen's, which is the narrowest advance of a <c>yyyy-mm-dd</c> date and therefore §8.1's
    /// whole-advance bound for every cell of this fixture.
    /// </summary>
    private const double HyphenAdvancePt = 3.3677;

    /// <summary>
    /// An advance wide enough that §8.1's per-advance bound is the lesser of the two for every count
    /// the arithmetic test uses — so that test reads the rate and not the second bound.
    /// </summary>
    private const double WideAdvancePt = 100.0;

    /// <summary>A digit's advance, for the arithmetic test that reads the whole-advance bound.</summary>
    private const double NarrowAdvancePt = DigitAdvancePt;

    /// <summary>
    /// Rows enough that the title-band sheet paginates — a default-height row is 15 pt against a
    /// body of about 700, so this is comfortably over two pages and the test asserts the count
    /// rather than assuming it.
    /// </summary>
    private const int BodyRows = 120;

    /// <summary>The height of the merged row in the OPEN-43 seam tests — one default-height row.</summary>
    private const double MergeRowHeightPt = 15.0;

    /// <summary>§2.1's MDW for this workbook's Calibri 11 <c>Normal</c>, which §2.2 measures columns in.</summary>
    private const int MdwPx = 7;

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

        // The budget here is one hyphen — the narrowest of the ten advances, OPEN-57's second bound
        // being the lesser of the two on a ten-glyph display — and the overhang is under a third of
        // it. That gap is the whole reason this arm exists: a column Excel fitted to the string is
        // over by about a pixel and a half, not by a glyph.
        double budget = CellContentLayout.HintingBudgetPt(DateAdvances, HyphenAdvancePt);
        budget.ShouldBe(HyphenAdvancePt - (2 * LayoutConstants.Eps));
        budget.ShouldBeLessThan(10 * LayoutConstants.HintingBudgetPtPerAdvance);
        overhang.ShouldBeLessThan(budget);

        // And the clip therefore leaves ink of every advance inside the box, which is what the second
        // bound is for: the leading digit is narrowed, not removed.
        overhang.ShouldBeLessThan(date.Glyphs[0].AdvPt);

        // And the count is the drawn op's own, so the budget is bounding this width and not a number
        // arrived at some other way (RE-1368 review round 1's Medium).
        date.Glyphs.Count.ShouldBe(DateAdvances);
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
    public void A_rescued_cell_a_repeated_title_band_draws_on_every_page_is_recorded_once()
    {
        // RE-1368 review round 1's High. `CellContentLayout.Layout` is reached once per
        // (cell × page that draws it): §6.1's repeated title band lays one sheet row out again on
        // every page that repeats it, and §8.9's merged range is drawn by every page its union
        // reaches. `ReportBuilder` de-duplicates neither `Add` nor `Warn`, so writing §8.1's rescue
        // at that site made the F-NUM-hash-fill count and the number of W3022 rows a function of how
        // the sheet paginated — the same workbook at another paper size carrying a different report
        // for identical ink. FS-03's W3022 row says "once per cell it rescues", which is what this
        // pins.
        //
        // Row 1 is the print title and holds the rescued date; the body is long enough to paginate.
        // The body cells are TEXT — a second numeric cell would be a second rescued cell and would
        // make the count below a count of cells rather than of drawings, which is the thing under
        // test. Text is never hashed (FS-02 §17 rule 1) and never reaches §8.1's budget.
        var rows = new List<Row>
        {
            PlainRow(1, new Cell(Ref("A1"), new ModelValue.Number(FirstDateSerial), XfIndex: 0, Formula: null)),
        };
        for (int row = 2; row <= BodyRows; row++)
        {
            rows.Add(PlainRow(row, TestSheets.Text("A" + row.ToString(CultureInfo.InvariantCulture), "x")));
        }

        Sheet sheet = Of(rows, columns: [Column(AutoFitChars)]);
        (LayoutResult result, CompatibilityReport report) = Run(sheet, DateFormatId, [TitleRows(1, 1)]);

        // The premise: more than one page, and the title band really did draw the rescued cell on
        // each of them. Without this the assertions below would hold on a one-page sheet by default.
        result.Ir.Pages.Count.ShouldBeGreaterThan(1);
        result.Ir.Pages
            .Count(static page => page.Ops.OfType<IrTextOp>()
                .Any(static op => string.Equals(op.Unicode, "2024-01-01", StringComparison.Ordinal)))
            .ShouldBe(result.Ir.Pages.Count, "the title row repeats on every page, so every page draws A1");

        // …and the record is one, not one per page.
        FeatureEntry entry = report.Features
            .Where(static feature =>
                string.Equals(feature.Id, Features.F_NUM_HashFill, StringComparison.Ordinal)
                && feature.Status == FeatureStatus.Approximated)
            .ToList()
            .ShouldHaveSingleItem();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().Ref.ShouldBe("A1");

        Codes(report)
            .Count(static code =>
                string.Equals(code, LayoutWarnings.NumericDrawnInsideHintingBudget, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void Two_pages_that_measure_one_anchor_differently_record_the_first_drawings_widths()
    {
        // RE-1368 review round 2's Medium. §8.1's record is once per cell, and for every shape but
        // one that is a distinction without a difference, because each page hands the pass the same
        // `wIn`: a repeated title ROW's cells carry their own column's §2 width, and a merged range
        // carries its union's. FS-03 OPEN-43's shape is the exception — a range spanning a repeated
        // title COLUMN seam has no rect that is both its sheet-space union and the box its drawn
        // members occupy, and `PageAxis.TryProject` answers with the second — so one anchor cell is
        // compared against a different `wIn` on each page. WHICH drawing the one record is taken
        // from is then a choice, and §8.1 states it: the first that takes this arm, in §6.4's page
        // emission order. Both drawings take it here, so this row is the "first in emission order"
        // half; the qualifier is the row below it but one.
        //
        // Title columns A:B and a merged B3:F3 whose anchor is a date. C, D and E are narrow enough
        // that the page drawing only B and F still leaves the cell inside the budget, so BOTH
        // drawings rescue and it is the ledger under test here rather than the trigger. The gap is
        // 1.5 pt rather than the 4.5 pt this row carried before OPEN-57's second bound: that bound
        // is one hyphen (3.3577 pt) for an ISO date, so the seam's `wIn` has to be within a hyphen
        // of the date's width for the second drawing to be rescued at all.
        double[] widths = [10.5, 27.0, 0.5, 0.5, 0.5, 24.75];
        (double union, double seam) = SeamWidths(widths);

        // The premise, read off the projector rather than transcribed: two pages, two widths.
        union.ShouldBe(ColumnWidthPt, LayoutConstants.Eps);
        seam.ShouldBe(51.75, LayoutConstants.Eps);
        seam.ShouldBeLessThan(union);

        (IReadOnlyList<IrTextOp> first, IReadOnlyList<IrTextOp> second, CompatibilityReport report) =
            TwoDrawings(widths, union, seam);

        // Both pages drew the date, so both reached §8.1's rescue and the ledger really did have two
        // writes to collapse. Without this the assertions below could hold by the second never
        // arriving.
        first.ShouldHaveSingleItem().Unicode.ShouldBe(GapDays[0]);
        second.ShouldHaveSingleItem().Unicode.ShouldBe(GapDays[0]);

        FeatureEntry entry = report.Features
            .Where(static feature =>
                string.Equals(feature.Id, Features.F_NUM_HashFill, StringComparison.Ordinal)
                && feature.Status == FeatureStatus.Approximated)
            .ToList()
            .ShouldHaveSingleItem();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().Ref.ShouldBe("B3");

        // …and the tie-break: the widths in the message are the FIRST drawing's. The second's `wIn`
        // is a different number and appears nowhere, which is what makes this an assertion about
        // which drawing was kept rather than about how many.
        ReportWarning warning = report.Warnings
            .Where(static raised => string.Equals(
                raised.Code,
                LayoutWarnings.NumericDrawnInsideHintingBudget,
                StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        warning.Message.ShouldContain(Points(ContentGeometry.InnerWidth(union)));
        warning.Message.ShouldNotContain(Points(ContentGeometry.InnerWidth(seam)));
    }

    [Fact]
    public void A_page_that_hashes_across_the_same_seam_leaves_the_rescue_as_the_only_record()
    {
        // The consequence FS-03 OPEN-43's row and §8.1 now name, as behaviour rather than as prose.
        // The same shape with the gap widened: the page that draws only B and F is past the budget,
        // so it hashes where the other page drew the date. The cell still carries exactly one
        // rescue — once per cell is the cadence, and it is the right one — and nothing in the report
        // says a page drew `#########`.
        //
        // This is pinned as the implemented fallback, not as the wanted end state: what differs
        // between the two pages is the RECT the seam gives, which is OPEN-43's question and not
        // OPEN-57's, and a ruling that gives the range one rect per sheet removes this with it.
        double[] widths = [10.5, 10.5, 10.5, 10.5, 11.25, 10.5];
        (double union, double seam) = SeamWidths(widths);

        union.ShouldBe(ColumnWidthPt, LayoutConstants.Eps);
        seam.ShouldBe(21.0, LayoutConstants.Eps);

        (IReadOnlyList<IrTextOp> first, IReadOnlyList<IrTextOp> second, CompatibilityReport report) =
            TwoDrawings(widths, union, seam);

        first.ShouldHaveSingleItem().Unicode.ShouldBe(GapDays[0]);
        second.ShouldHaveSingleItem().Unicode.ShouldAllBe(static character => character == '#');

        report.Features
            .Where(static feature =>
                string.Equals(feature.Id, Features.F_NUM_HashFill, StringComparison.Ordinal)
                && feature.Status == FeatureStatus.Approximated)
            .ToList()
            .ShouldHaveSingleItem()
            .Count.ShouldBe(1);

        Codes(report)
            .Count(static code =>
                string.Equals(code, LayoutWarnings.NumericDrawnInsideHintingBudget, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void A_drawing_whose_union_fits_the_number_leaves_the_later_rescue_as_the_record()
    {
        // The third order the seam admits, and the one that says why §8.1's record asks the ledger a
        // question of its own. FS-03's W3022 row words the cadence "once per cell it RESCUES", and
        // the drawing that rescues need not be the one that drew the cell first: the page holding
        // the range's middle members measures the anchor against the union's `wIn`, which this date
        // fits outright — no trigger, no arm, nothing to record — while the page that draws only B
        // and F is narrow enough to fire the trigger and shallow enough to be rescued.
        //
        // So the one record is the SECOND drawing's, and gating it on the first drawing of the cell
        // — the gate the per-cell entries whose triggers read the format and the value share
        // (RE-1401) — would publish no record at all for a page that draws a clipped number. That is
        // the silence this budget exists to remove, and it is why `CellRecordLedger` answers
        // `FirstArm(…, CellRecordArm.HintingBudget)` here and `FirstDrawing` for those.
        double[] widths = [10.5, 27.0, 2.0, 2.0, 2.0, 24.75];
        (double union, double seam) = SeamWidths(widths);

        // The premise, read off the projector: two pages, two widths, and the wider one is the
        // drawing the walk reaches first. Whether `W` fits inside each is then read off the page.
        // As in the row above, the seam is 51.75 pt rather than 48.75: OPEN-57's second bound is one
        // hyphen wide, so a seam three points narrower would hash instead of being rescued.
        union.ShouldBe(57.75, LayoutConstants.Eps);
        seam.ShouldBe(51.75, LayoutConstants.Eps);
        seam.ShouldBeLessThan(union);

        (IReadOnlyList<IrTextOp> first, IReadOnlyList<IrTextOp> second, CompatibilityReport report) =
            TwoDrawings(widths, union, seam);

        // Both pages drew the date — the first because the union's box fits it, the second because
        // the budget rescued it. Neither hashed, so the record below can only be the second's.
        first.ShouldHaveSingleItem().Unicode.ShouldBe(GapDays[0]);
        second.ShouldHaveSingleItem().Unicode.ShouldBe(GapDays[0]);

        FeatureEntry entry = report.Features
            .Where(static feature =>
                string.Equals(feature.Id, Features.F_NUM_HashFill, StringComparison.Ordinal)
                && feature.Status == FeatureStatus.Approximated)
            .ToList()
            .ShouldHaveSingleItem();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().Ref.ShouldBe("B3");

        // …and the widths are the SECOND drawing's. The union's `wIn` appears nowhere, which is what
        // makes this an assertion that the first drawing recorded nothing rather than that the two
        // drawings happened to agree.
        ReportWarning warning = report.Warnings
            .Where(static raised => string.Equals(
                raised.Code,
                LayoutWarnings.NumericDrawnInsideHintingBudget,
                StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        warning.Message.ShouldContain(Points(ContentGeometry.InnerWidth(seam)));
        warning.Message.ShouldNotContain(Points(ContentGeometry.InnerWidth(union)));
    }

    [Fact]
    public void The_budget_is_one_pixel_at_96_dpi_for_each_advance_it_is_given()
    {
        // §8.1's arithmetic and nothing else — the count is the measurement's (see the two tests
        // below), so what is left here is that the rate is 1 px at 96 dpi and that a negative count
        // is refused rather than quietly yielding a negative budget that would rescue nothing. A
        // wide narrowest advance throughout, so it is the per-advance bound being read here and not
        // the whole-advance one (which the test below owns).
        CellContentLayout.HintingBudgetPt(0, WideAdvancePt).ShouldBe(0.0);
        CellContentLayout.HintingBudgetPt(1, WideAdvancePt).ShouldBe(0.75);
        CellContentLayout.HintingBudgetPt(10, WideAdvancePt).ShouldBe(7.5);
        CellContentLayout.HintingBudgetPt(10, WideAdvancePt)
            .ShouldBe(10 * LayoutConstants.HintingBudgetPtPerAdvance);

        Should.Throw<ArgumentOutOfRangeException>(static () =>
            CellContentLayout.HintingBudgetPt(-1, WideAdvancePt));
        Should.Throw<ArgumentOutOfRangeException>(static () => CellContentLayout.HintingBudgetPt(1, -1.0));
    }

    [Fact]
    public void The_budget_never_admits_an_overhang_as_wide_as_one_advance_of_the_line()
    {
        // OPEN-57's second bound, as arithmetic. The per-advance bound scales with `n` while the
        // divergence it models is per advance, so on a ten-glyph display it admitted 7.5 pt — more
        // than a whole 5.5752 pt digit — and §8.10 cut that off the LEADING side of a right-aligned
        // number: `8:42:27 AM` was drawn and the page showed `:42:27 AM`. The budget is now the
        // lesser of the two, so the clip can never remove the whole of any advance.
        //
        // Twice EPS below the advance, because the caller's comparison gives one EPS back
        // (`W <= wIn + budget + EPS`): what has to survive is a strict shortfall against the advance,
        // not an equality the clip could satisfy by removing all of it.
        CellContentLayout.HintingBudgetPt(10, NarrowAdvancePt)
            .ShouldBe(NarrowAdvancePt - (2 * LayoutConstants.Eps));
        CellContentLayout.HintingBudgetPt(10, NarrowAdvancePt)
            .ShouldBeLessThan(10 * LayoutConstants.HintingBudgetPtPerAdvance);

        // The per-advance bound still binds where it is the lesser: a short display of wide glyphs
        // is bounded by `n × 0.75` exactly as before, so this is a second ceiling and not a
        // replacement.
        CellContentLayout.HintingBudgetPt(3, NarrowAdvancePt).ShouldBe(2.25);

        // Both ends of the degenerate case answer 0 rather than a negative budget that the caller's
        // `+ EPS` would turn back into a rescue: a line with no advance carrying extent (0), and one
        // whose narrowest is thinner than the tolerance itself.
        CellContentLayout.HintingBudgetPt(10, 0.0).ShouldBe(0.0);
        CellContentLayout.HintingBudgetPt(10, LayoutConstants.Eps).ShouldBe(0.0);
    }

    [Fact]
    public void A_display_divided_by_a_hard_LF_is_budgeted_for_the_line_the_trigger_measured()
    {
        // RE-1368 review round 1's Medium, as behaviour. `W` is the WIDEST LINE's advance
        // (`Pieces.WidestMeasureAt`), and until that round the budget was counted over every segment
        // of the display — so a numeric display carrying a hard LF got a budget for both its lines
        // while the width it was bounding was one line's.
        //
        // This code renders five advances on its widest line (`12340`, 27.876 pt) and nine over the
        // display. In a 26.25 pt column — `wIn` 23.25 pt — the overhang is 4.626 pt: past the widest
        // line's 3.75 pt budget, and inside the 5.5652 pt a count over the display would have given
        // (nine advances would be 6.75 pt, which OPEN-57's whole-advance bound then caps at one
        // digit). So this cell hashes, and hashed only after the fix.
        (IReadOnlyList<IrTextOp> hashed, CompatibilityReport report) = SyntheticOps(
            new ModelValue.Number(0.0),
            LinesFormatId,
            TwoLineNarrowChars);

        hashed.ShouldNotBeEmpty();
        hashed.ShouldAllBe(static op => op.Unicode.All(static character => character == '#'));
        Codes(report).ShouldNotContain(LayoutWarnings.NumericDrawnInsideHintingBudget);

        // The control, and it is the half that says the fix did not simply disable the budget for an
        // LF display: the same display in a 27.75 pt column — `wIn` 24.75 pt, overhang 3.126 pt — is
        // inside that same 3.75 pt budget and is drawn. Both lines of it.
        (IReadOnlyList<IrTextOp> drawn, CompatibilityReport rescued) = SyntheticOps(
            new ModelValue.Number(0.0),
            LinesFormatId,
            TwoLineWideChars);

        drawn.Count.ShouldBe(2);
        drawn.Select(static op => op.Unicode).ShouldBe(["1234", "12340"]);
        Codes(rescued).Count(static code =>
                string.Equals(code, LayoutWarnings.NumericDrawnInsideHintingBudget, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void The_whole_advance_bound_is_the_displays_narrowest_and_not_the_compared_lines()
    {
        // RE-1435 review round 1's Low, as behaviour. §8.10 clips EVERY line the cell draws, and §8.2
        // right-aligns each at `innerLeft + (wIn − indent − lineWidth)`, the indent being zero for the
        // `general` cell this fixture states — so a line narrower than `W` but
        // still wider than the box is clipped by its own, smaller overhang, and loses a whole advance
        // whenever that overhang reaches its own narrowest one. A bound read off the compared line
        // alone does not see it.
        //
        // This code is that shape at both ends (see `TwoWidthsFormatId`): line 1 is thirteen `M`s, so
        // the compared line's narrowest is 9.404785 pt and a bound from it would be 9.3948 pt; line 2
        // is forty-two commas and the placeholder, 1.4 pt narrower than `W`, whose narrowest is
        // 2.744629 pt. The widest line is 5.2622 pt over its box and line 2 is 3.8496 pt over its
        // own — more than a whole comma. So the cell hashes, and hashed only after the fix.
        (IReadOnlyList<IrTextOp> hashed, CompatibilityReport report) = SyntheticOps(
            new ModelValue.Number(0.0),
            TwoWidthsFormatId,
            TwoWidthsChars);

        hashed.ShouldNotBeEmpty();
        hashed.ShouldAllBe(static op => op.Unicode.All(static character => character == '#'));
        Codes(report).ShouldNotContain(LayoutWarnings.NumericDrawnInsideHintingBudget);

        // And the control that says the bound narrowed rather than the column: the same display in a
        // column wide enough that the WIDEST line is inside the display's own bound is drawn — both
        // lines of it — so the comma has not become a cell-wide veto.
        (IReadOnlyList<IrTextOp> drawn, CompatibilityReport rescued) = SyntheticOps(
            new ModelValue.Number(0.0),
            TwoWidthsFormatId,
            TwoWidthsWideChars);

        drawn.Count.ShouldBe(2);
        drawn.ShouldAllBe(static op => !op.Unicode.Contains('#', StringComparison.Ordinal));
        Codes(rescued).Count(static code =>
                string.Equals(code, LayoutWarnings.NumericDrawnInsideHintingBudget, StringComparison.Ordinal))
            .ShouldBe(1);

        // The premise, and it is read off those two ops rather than restated as literals — because the
        // SHAPE is the whole of what this theory tests, and a display whose second line did not
        // overflow its own box at all would satisfy every assertion above while demonstrating
        // nothing. The column is the only thing that differs between the two runs, so the widths
        // measured here are the widths the hashing run compared. RE-1435 review round 2 noted the
        // straddle below was literal against literal; the code the straddle describes carried forty
        // commas rather than the forty-two every document published, and nothing could see it.
        drawn[0].Unicode.ShouldBe(new string('M', 13));
        drawn[1].Unicode.ShouldBe(new string(',', 42) + "0");

        double widest = Advance(drawn[0]);
        double second = Advance(drawn[1]);
        double comparedLineNarrowest = drawn[0].Glyphs.Min(static glyph => glyph.AdvPt);
        double displayNarrowest = drawn.Min(static op => op.Glyphs.Min(static glyph => glyph.AdvPt));

        widest.ShouldBe(13 * 1751.0 * 11.0 / 2048.0, tolerance: 0.000001);
        second.ShouldBe(((42 * 511.0) + 1038.0) * 11.0 / 2048.0, tolerance: 0.000001);
        comparedLineNarrowest.ShouldBe(1751.0 * 11.0 / 2048.0, tolerance: 0.000001);
        displayNarrowest.ShouldBe(511.0 * 11.0 / 2048.0, tolerance: 0.000001);

        // Line 2 is narrower than `W` and still past its OWN box by more than a whole comma, which
        // is FS-03 §8.1's case in one line: the compared-line reading draws this cell, and §8.10 then
        // takes commas off line 2 whole.
        second.ShouldBeLessThan(widest);
        (second - TwoWidthsInnerWidthPt).ShouldBeGreaterThan(displayNarrowest);

        // So the two bounds straddle the widest line's overhang: one read off the compared line
        // would have rescued this very cell, and the display's hashes it. Without this pair the hash
        // above could hold because the cell was past BOTH bounds, which would test nothing.
        double overhang = widest - TwoWidthsInnerWidthPt;

        CellContentLayout.HintingBudgetPt(13, comparedLineNarrowest).ShouldBeGreaterThan(overhang);
        CellContentLayout.HintingBudgetPt(13, displayNarrowest).ShouldBeLessThan(overhang);
    }

    [Fact]
    public void A_surrogate_pair_is_one_advance_of_the_width_and_so_one_of_the_budget()
    {
        // The other half of the same Medium, at the premise rather than at a tuned width. The budget
        // reads its count off the ops the trigger's own measurement produced
        // (`CellContentLayout.ProbeMeasurer`: `ShapedLine.Ops` → `IrTextOp.Glyphs`), so what has to
        // be true is that a shaped non-BMP codepoint is ONE advance where the string is two `char`s —
        // which is exactly what the old count over `OutText.Text.Length` got wrong, and in the
        // direction that over-budgets.
        //
        // Through the engine rather than the shaper, so the op asserted is the one the page draws and
        // the one the trigger measured. A wide column, because what is under test is the count.
        (IReadOnlyList<IrTextOp> drawn, _) = SyntheticOps(
            new ModelValue.Number(0.0),
            NonBmpFormatId,
            CountProbeChars);

        IrTextOp op = drawn.ShouldHaveSingleItem();
        op.Unicode.ShouldBe("\U0001D7E00");
        op.Unicode.Length.ShouldBe(3, "two UTF-16 units for the pair and one for the placeholder");
        op.Glyphs.Count.ShouldBe(
            2,
            "one advance for the surrogate pair — present or .notdef — and one for the '0'. The "
            + "budget counts these, so its per-advance bound is 1.5 pt here; a count over the three "
            + "chars would have been 2.25 pt, bounding a width that was never measured.");
    }

    [Fact]
    public void The_narrowest_advance_the_budget_is_bounded_by_is_read_off_the_page()
    {
        // OPEN-57's second bound reads a width off the same measurement `W` came from, so what has to
        // be true is that the advance it takes is one the display actually draws. Read off the page: a
        // `yyyy-mm-dd` date is eight digits and two hyphens, and the hyphen is the narrowest of the
        // ten — which is why this fixture's 1.0869 pt overhang is still rescued while the seven NUM
        // fixtures' six-point ones are not.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        IrTextOp date = TextOps(run)
            .First(op => string.Equals(op.Unicode, GapDays[0], StringComparison.Ordinal));

        IReadOnlyList<double> advances = [.. date.Glyphs.Select(static glyph => glyph.AdvPt)];
        advances.Count.ShouldBe(DateAdvances);
        advances.Count(static advance => Math.Abs(advance - DigitAdvancePt) <= 0.0005).ShouldBe(8);
        advances.Count(static advance => Math.Abs(advance - HyphenAdvancePt) <= 0.0005).ShouldBe(2);
        advances.Min().ShouldBe(HyphenAdvancePt, tolerance: 0.0005);

        // The unrounded advances, which the fixture README's arithmetic block invites a reader to
        // check by hand: Carlito's em is 2048 units, a digit is 1038 of them and a hyphen 627, so
        // the figures the canonical serializer rounds to 5.5752 and 3.3677 are these — and their sum
        // is 51.336914, which is the 51.3369 W3022 prints rather than the 51.3370 a hand-sum of the
        // rounded pair gives. Pinned to six places because the README publishes them.
        advances.Max().ShouldBe(1038.0 * 11.0 / 2048.0, tolerance: 0.000001);
        advances.Min().ShouldBe(627.0 * 11.0 / 2048.0, tolerance: 0.000001);
        Advance(date).ShouldBe(((8 * 1038.0) + (2 * 627.0)) * 11.0 / 2048.0, tolerance: 0.000001);

        // And the budget the cell was rescued under is that hyphen rather than ten advances' worth:
        // the second bound is the binding one here, and the cell is inside it anyway.
        double budget = CellContentLayout.HintingBudgetPt(DateAdvances, advances.Min());
        budget.ShouldBe(HyphenAdvancePt - (2 * LayoutConstants.Eps), tolerance: 0.0005);
        (Advance(date) - InnerWidthPt).ShouldBeLessThan(budget);
    }

    [Fact]
    public void A_rescued_number_is_drawn_wider_than_its_box_and_still_takes_no_neighbour()
    {
        // §8.8's first precondition, with the witness `spec/fixtures/LAY/spill`'s `Directions!A7`
        // carried between RE-1368 and RE-1435. That row is a fifteen-digit number with two empty
        // neighbours, and while §8.1's budget rescued it the fixture could say something a hashed
        // cell cannot: a number GENUINELY WIDER than its box, beside cells that would admit it,
        // taking neither. OPEN-57's whole-advance bound hashes that cell — 4.978 pt is most of its
        // leading digit — and a hash display fits its box by construction, so the fixture is back to
        // the weaker witness and this is where the stronger one lives now.
        //
        // The same geometry, synthetically: the date in B, with A1 and C1 empty and of the same
        // width, so every §8.8 clause but the first is satisfied and the budget's own arm is what
        // draws the number over its edge. Row 2 holds text in A and C for one reason — to put those
        // two columns inside §4.2's trimmed used range, so that the empty neighbours beside the date
        // are cells a walk could reach rather than columns the page never draws.
        Sheet sheet = Of(
            [
                PlainRow(1, new Cell(Ref("B1"), new ModelValue.Number(FirstDateSerial), XfIndex: 0, Formula: null)),
                PlainRow(2, TestSheets.Text("A2", "x"), TestSheets.Text("C2", "x")),
            ],
            columns: [new ColumnSpan(1, 3, AutoFitChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)]);

        (LayoutResult result, CompatibilityReport report) = Run(sheet, DateFormatId, definedNames: []);
        IReadOnlyList<IrOp> ops = [.. result.Ir.Pages.ShouldHaveSingleItem().Ops];

        // Drawn rather than hashed, and genuinely over its box: this is the claim a `#` display
        // could not make.
        IrTextOp date = ops.OfType<IrTextOp>()
            .Where(op => string.Equals(op.Unicode, GapDays[0], StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        Advance(date).ShouldBeGreaterThan(InnerWidthPt + LayoutConstants.Eps);

        // And §8.8 admitted nothing: the wrapper §8.10 cut it with is one column's inner box — B's
        // own — so the overhang is clipped at B's inner edge rather than allowed into A, which is
        // what "numbers never spill" comes to on the page. One wrapper, and it is not two columns
        // wide.
        IrRect box = ops.OfType<IrClipRectOp>()
            .Select(static clip => clip.Rect)
            .Where(rect => Math.Abs(rect.H - MergeRowHeightPt) <= LayoutConstants.Eps)
            .ToList()
            .ShouldHaveSingleItem();
        box.W.ShouldBe(InnerWidthPt, tolerance: LayoutConstants.Eps);
        box.W.ShouldBeLessThan(ColumnWidthPt + InnerWidthPt);
        date.XPt.ShouldBeLessThan(box.X - LayoutConstants.Eps, "the overhang is on the leading side");

        // The neighbours are there and they are empty: two `x` cells on row 2 put A and C in the used
        // range, and neither column carries ink on row 1.
        ops.OfType<IrTextOp>().Count(static op => string.Equals(op.Unicode, "x", StringComparison.Ordinal))
            .ShouldBe(2);
        ops.OfType<IrTextOp>()
            .Where(op => Math.Abs(op.YBaselinePt - date.YBaselinePt) <= LayoutConstants.Eps)
            .ToList()
            .ShouldHaveSingleItem()
            .Unicode.ShouldBe(GapDays[0]);

        // One rescue, and nothing about a spill: §8.8 raises no code and records no occurrence for a
        // cell its first precondition excluded. (The FS-06 substitution code every run of this
        // synthetic sheet carries is not this section's — `Codes` is filtered to the W3xxx table.)
        Codes(report)
            .Where(static code => code.StartsWith("W3", StringComparison.Ordinal))
            .ShouldBe([LayoutWarnings.NumericDrawnInsideHintingBudget]);
        report.Features
            .Any(static feature => string.Equals(feature.Id, Features.F_LAY_Spill, StringComparison.Ordinal))
            .ShouldBeFalse();
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void Both_widths_are_spelled_with_a_point_under_a_real_foreign_culture(string culture)
    {
        // W3022 is the only warning this module raises whose message holes are **numbers** rather
        // than a reference or a name, and `CellContentLayout.Points` is the single expression
        // standing between them and the ambient culture — its own remarks cite "this module's
        // culture-invariance suites" as what forbids a comma there, so this is the assertion that
        // sentence rests on. It lives here rather than in `MergeSpillCultureInvarianceTests`, which
        // held it from RE-1368 until RE-1435: OPEN-57's whole-advance bound hashes `LAY/spill`'s
        // `Directions!A7`, so this fixture's eighteen rescues are now the only W3022 any committed
        // workbook raises. A de-DE run reproduces the code, the severity and the location exactly
        // while reporting "51,3369 pt in a 50,25 pt inner box" — measured, by flipping `Points` to
        // the ambient culture: this theory reddens on all three locales and nothing else in the file
        // moves.
        //
        // Not a `*CultureInvarianceTests` file of its own, deliberately: `AlignmentCultureInvariance`
        // -Tests' remarks enumerate this project's culture suites by name and scope, and a new file
        // would falsify that prose rather than being covered by it.
        LayoutEngineRunResult foreign = InCulture(culture, () => LayoutEngineRun.Layout(Fixture));

        IReadOnlyList<ReportWarning> rescues =
            foreign.WarningsOf(LayoutWarnings.NumericDrawnInsideHintingBudget);
        rescues.Count.ShouldBe(DateCells, culture);
        rescues[0].Message.ShouldBe(
            "Numeric cell A2 measures 51.3369 pt in a 50.25 pt inner box; drawn clipped inside the "
            + "hinting budget rather than hashed (OPEN-57)",
            customMessage: culture);
        rescues.ShouldAllBe(warning => !warning.Message.Contains(',', StringComparison.Ordinal));

        // And the drawn dates carry their own separators, so the run really did reach FS-02 under the
        // foreign culture rather than short-circuiting before it formatted anything.
        TextOps(foreign).Select(static op => op.Unicode).ShouldContain(GapDays[0], customMessage: culture);
    }

    /// <summary>Runs <paramref name="body"/> under a real named culture, then restores the previous one.</summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="culture">The culture name.</param>
    /// <param name="body">The work to do under it.</param>
    /// <returns>What the body produced.</returns>
    /// <remarks>
    /// Real cultures rather than a hand-built <see cref="NumberFormatInfo"/>, and the assertion that
    /// setting one did something, for the reasons <c>PageSetupCultureInvarianceTests</c> gives: the
    /// ICU build on the Linux runner is not this box's (row 3 of the platform checklist), and a tree
    /// that opted back in to <c>InvariantGlobalization</c> could otherwise pass this vacuously.
    /// </remarks>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            var hostile = new CultureInfo(culture);
            CultureInfo.CurrentCulture = hostile;
            hostile.NumberFormat.NumberDecimalSeparator.ShouldBe(",", culture);
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>A shaped run's width: the sum of its glyph advances, which is rule 2's <c>W</c>.</summary>
    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);

    /// <summary>Every text op of every page the run emitted, in page and paint order.</summary>
    private static IReadOnlyList<IrTextOp> TextOps(LayoutEngineRunResult run) =>
        [.. run.Result.Ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>()];

    /// <summary>Every warning code one conversion recorded, in the report's own order.</summary>
    private static IReadOnlyList<string> Codes(CompatibilityReport report) =>
        [.. report.Warnings.Select(static warning => warning.Code)];

    /// <summary>
    /// One cell in a column of the fixture's own AutoFitted width, under a Calibri Normal — the one
    /// text op its single page drew, and the sealed report.
    /// </summary>
    /// <param name="value">The cell's value.</param>
    /// <param name="numberFormatId">The <c>@numFmtId</c> its xf states.</param>
    /// <returns>The op and the report.</returns>
    private static (IrTextOp Op, CompatibilityReport Report) Synthetic(
        ModelValue value,
        int numberFormatId = DateFormatId)
    {
        (IReadOnlyList<IrTextOp> ops, CompatibilityReport report) = SyntheticOps(value, numberFormatId, AutoFitChars);
        return (ops.ShouldHaveSingleItem(), report);
    }

    /// <summary>The same, for a display that may draw more than one op.</summary>
    /// <param name="value">The cell's value.</param>
    /// <param name="numberFormatId">The <c>@numFmtId</c> its xf states.</param>
    /// <param name="chars">The column's stated <c>@width</c> in character units.</param>
    /// <returns>Every text op the page drew, in paint order, and the report.</returns>
    private static (IReadOnlyList<IrTextOp> Ops, CompatibilityReport Report) SyntheticOps(
        ModelValue value,
        int numberFormatId,
        double chars)
    {
        Sheet sheet = Of(
            [PlainRow(1, new Cell(Ref("A1"), value, XfIndex: 0, Formula: null))],
            columns: [Column(chars)]);

        (LayoutResult result, CompatibilityReport report) = Run(sheet, numberFormatId, definedNames: []);
        return ([.. result.Ir.Pages.ShouldHaveSingleItem().Ops.OfType<IrTextOp>()], report);
    }

    /// <summary>A stated-width column span over column A.</summary>
    private static ColumnSpan Column(double chars) =>
        new(1, 1, chars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0);

    /// <summary>
    /// A sheet-scoped <c>_xlnm.Print_Titles</c> over rows <paramref name="first"/>..<paramref name="last"/>,
    /// already resolved the way FS-01 §4.6 resolves a row range — every column of those rows.
    /// </summary>
    private static DefinedName TitleRows(int first, int last) => new(
        DefinedName.PrintTitles,
        LocalSheetId: 0,
        string.Create(CultureInfo.InvariantCulture, $"Sheet1!${first}:${last}"),
        [
            new NameArea(
                "Sheet1",
                NameAreaKind.RowRange,
                new CellRange(new CellRef(first, 1), new CellRef(last, CellRef.MaxColumn))),
        ]);

    /// <summary>Lays a sheet out through the real engine, under the fixture's Calibri Normal.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="numberFormatId">The <c>@numFmtId</c> every cell's xf states.</param>
    /// <param name="definedNames">The workbook's <c>definedNames</c>.</param>
    /// <returns>The layout and the sealed report.</returns>
    private static (LayoutResult Result, CompatibilityReport Report) Run(
        Sheet sheet,
        int numberFormatId,
        IReadOnlyList<DefinedName> definedNames)
    {
        StyleTable styles = Styles(Xf(numberFormatId: numberFormatId));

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
                    definedNames,
                    DocProps: null,
                    WorkbookDetections.None),
                LayoutEngineRun.Options,
                report);

        return (result, LayoutReport.Seal(report));
    }

    /// <summary>A width in points as W3022's holes print it — <c>CellContentLayout.Points</c>' spelling.</summary>
    /// <param name="value">The width.</param>
    /// <returns>The rendered number.</returns>
    private static string Points(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>
    /// The two widths §8.9 hands one anchor cell across FS-03 OPEN-43's seam, taken from
    /// <c>PageAxis.TryProject</c> itself: the page that draws the range's middle members, and the
    /// page that draws only its two ends.
    /// </summary>
    /// <param name="widths">Column widths in points, ascending from column A.</param>
    /// <returns>The union-width drawing's and the seam drawing's <c>WidthPt</c>.</returns>
    /// <remarks>
    /// Columns A:B are §6.1's repeated titles on both pages and the range is <c>B..(last)</c>, so the
    /// first page's drawn run is contiguous — B through the body's end, with the last column summed
    /// back over the grid, which is the sheet-space union — while the second page draws B and the
    /// last column with a gap between them, and extrapolates nothing because the members outside the
    /// drawn run are the ones the gap holds. The divergence itself is
    /// <c>MergeLayoutTests.A_page_that_repeats_titles_projects_from_the_band_the_range_reaches</c>;
    /// what these two numbers are for is what §8.1 then does with them.
    /// </remarks>
    private static (double Union, double Seam) SeamWidths(double[] widths)
    {
        int last = widths.Length;
        double Extent(int index) => index >= 1 && index <= last ? widths[index - 1] : 0.0;
        var grid = new PageBand(1, last);
        var titles = new PageBand(1, 2);

        PageAxis.Of(titles, new PageBand(3, last - 1), Extent, grid)
            .TryProject(2, last, out PageSpan whole)
            .ShouldBeTrue();
        PageAxis.Of(titles, new PageBand(last, last), Extent, grid)
            .TryProject(2, last, out PageSpan ends)
            .ShouldBeTrue();

        return (whole.ExtentPt, ends.ExtentPt);
    }

    /// <summary>
    /// One merged anchor laid out twice through one pass, as §6.4's page emission order reaches it on
    /// two pages — the ops of each drawing, and the one report both wrote into.
    /// </summary>
    /// <param name="widths">Column widths in points, ascending from column A.</param>
    /// <param name="first">The <c>WidthPt</c> of the drawing the walk reaches first.</param>
    /// <param name="second">The second drawing's.</param>
    /// <returns>Each drawing's text ops, in paint order, and the sealed report.</returns>
    /// <remarks>
    /// Through <see cref="CellContentLayout"/> directly rather than through the engine, because what
    /// has to differ between the two calls is <c>CellSite.WidthPt</c> and nothing else: driving it
    /// from a paginating workbook would need a paper size chosen to cut the seam, and would then be
    /// asserting the pagination as much as the record. The site is <c>PageContent.PaintMerge</c>'s —
    /// the anchor, the range as <c>Merge</c>, and the projected width — so the only thing synthesised
    /// here is which page is which.
    /// </remarks>
    private static (IReadOnlyList<IrTextOp> First, IReadOnlyList<IrTextOp> Second, CompatibilityReport Report)
        TwoDrawings(double[] widths, double first, double second)
    {
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);

        CellFormat format = Xf(numberFormatId: DateFormatId);
        StyleTable styles = Styles(format);
        var pass = new CellContentLayout(
            text.Shaper,
            new CellFonts(styles, text.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt),
            new CellDisplayFormatter(styles, CultureSpec.EnUs, DateSystem.Date1900, builder),
            styles,
            builder);

        var anchor = new Cell(Ref("B3"), new ModelValue.Number(FirstDateSerial), XfIndex: 0, Formula: null);
        var merge = new CellRange(new CellRef(3, 2), new CellRef(3, widths.Length));
        Sheet sheet = Of([PlainRow(3, anchor)], merges: [merge]);
        var grid = new SheetGrid(
            [.. widths.Select(static (width, at) => new ColMetric(at + 1, width, Hidden: false))],
            [new RowMetric(3, MergeRowHeightPt, false, false)],
            ColumnWidthPt,
            MergeRowHeightPt,
            MdwPx);

        CellSite Site(double widthPt) => new(
            sheet,
            sheet.Rows[0],
            anchor,
            format,
            widthPt,
            MergeRowHeightPt,
            FirstColumn: 2,
            LastColumn: widths.Length,
            grid,
            new MergeIndex(sheet.Merges),
            ErrorDisplay.Displayed,
            Merge: merge);

        IReadOnlyList<IrTextOp> Ops(double widthPt) =>
            [.. pass.Layout(Site(widthPt)).ShouldNotBeNull().Ops.OfType<IrTextOp>()];

        // In emission order, and the order is the whole point: the record the ledger keeps is the
        // first of these two that §8.1's budget rescues.
        IReadOnlyList<IrTextOp> drawn = Ops(first);
        IReadOnlyList<IrTextOp> redrawn = Ops(second);

        return (drawn, redrawn, LayoutReport.Seal(builder));
    }

    /// <summary>
    /// This class's workbook styles around one <c>cellXfs</c> entry — the fixture's Calibri
    /// <c>Normal</c> and the four number formats its tests state.
    /// </summary>
    /// <param name="cellXf">The single <c>cellXfs</c> entry, which every cell here addresses as 0.</param>
    /// <returns>The table.</returns>
    private static StyleTable Styles(CellFormat cellXf) =>
        new(
            [cellXf],
            namedFormats: [CellFormat.Default],
            namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
            numberFormats: new Dictionary<int, string>
            {
                [DateFormatId] = DateCode,
                [DateTimeFormatId] = DateTimeCode,
                [LinesFormatId] = LinesCode,
                [TwoWidthsFormatId] = TwoWidthsCode,
                [NonBmpFormatId] = NonBmpCode,
            },
            fonts: [FontRecord.Default],
            fills: [Fill.None],
            borders: [BorderRecord.None],
            differentialFormats: [],
            tableStyleCount: 0,
            IndexedPalette.Default);
}
