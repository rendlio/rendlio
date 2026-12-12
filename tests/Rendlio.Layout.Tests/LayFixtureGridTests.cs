using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The six committed <c>spec/fixtures/LAY/</c> workbooks measured end to end — bytes through
/// <c>WorksheetReader</c> into <see cref="SheetGridBuilder"/> — against the metrics FS-03 §2.2,
/// §2.3, §2.4, §3.1 and §3.3 state.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this adds over <see cref="SheetGridTests"/>.</b> That class reads each fixture twice: it
/// walks the committed markup and pins it, then hands the builder a <see cref="Sheet"/> written out
/// by hand. <c>Rendlio.Ooxml.Tests.LayoutFixtureTests</c> covers the other half, asserting what
/// <c>WorksheetReader</c> reads those same bytes back as. Both halves are literals, and they agree
/// because one author wrote them from one reading of the bytes — nothing makes them keep agreeing.
/// A change to the reader that altered a stored width, dropped a <c>cols</c> span or re-ordered
/// them would have to be caught by the Ooxml half alone, and a change to either set of literals
/// alone leaves the pair silently describing two different workbooks.
/// </para>
/// <para>
/// This class removes the seam: the model is the one FS-01 actually produced, so the expectation
/// below is the whole chain. It is the FS's own numbers on the left and a committed workbook on the
/// right, with no hand-written model in between.
/// </para>
/// <para>
/// <b>The parse is <see cref="LayoutFixtureRun"/>'s</b>, FS-03 §5's own fixture runner, which
/// already opens a committed workbook through the container guards and the part graph and streams
/// its sheets through <c>WorksheetReader</c> — which is the whole of what a §2/§3.1 case needs from
/// the file. One runner rather than two: a second copy would restate the same stage order and the
/// same three message tables and would then drift from this one silently. What is composed here is
/// only what §2/§3.1 adds to a parsed sheet — the resolved Normal face, the range, and a report
/// builder of its own, for the reason that runner's remarks give: the parse's own faithful entries
/// must not reach an assertion about what the measure recorded.
/// </para>
/// <para>
/// It could not be written until this project referenced <c>Rendlio.Ooxml</c> — FS-04 §3's
/// evaluation front added that edge for the CF fixtures, which is what makes the composition
/// reachable from here. The <see cref="SheetGridBuilder"/> half comes through the
/// <c>InternalsVisibleTo</c> grant this assembly already holds.
/// </para>
/// <para>
/// The expected values are deliberately the same ones <see cref="SheetGridTests"/> asserts. That is
/// the point: same expectations, different route to the model, so a disagreement between the reader
/// and the hand-built model shows up here as a metric that moved.
/// </para>
/// </remarks>
public sealed class LayFixtureGridTests
{
    /// <summary>The Normal font every LAY fixture declares (the Calibri row of FS-03 §2.1 step 2).</summary>
    /// <remarks>
    /// That every committed package really declares it is not assumed here: it is pinned per fixture
    /// by <c>Rendlio.Ooxml.Tests.LayoutFixtureTests</c>, which reads <c>cellStyles</c> through to
    /// font 0. This constant is the other end of that pin.
    /// </remarks>
    private const string NormalFamily = "Calibri";

    /// <summary>The Normal size every LAY fixture declares, in points.</summary>
    private const double NormalSizePt = 11.0;

    /// <summary>Excel's MDW for (Calibri, 11, regular) — one row of FS-03 §2.1 step 2's table.</summary>
    private const int MdwPx = 7;

    /// <summary>§2.3 branch 2's default at MDW 7: <c>8×7+5 = 61 → 64 px → 48 pt</c>.</summary>
    private const double DerivedDefaultWidthPt = 48.0;

    [Fact]
    public void ColWidthMdw_reaches_56_25_points_from_the_committed_bytes()
    {
        // §2.2's worked example, end to end: the stored width 10.7109375 is read off the package by
        // WorksheetReader and lands as 75 px → 56.25 pt. Column B states nothing, so it takes
        // §2.3 branch 2's derived default in the same grid.
        SheetGrid grid = Measure("LAY/col-width-mdw", columns: 2, rows: 1).Grid;

        grid.MdwPx.ShouldBe(MdwPx);
        grid.DefaultColWidthPt.ShouldBe(DerivedDefaultWidthPt);
        grid.Cols.ShouldBe([
            new ColMetric(1, 56.25, Hidden: false),
            new ColMetric(2, DerivedDefaultWidthPt, Hidden: false),
        ]);
    }

    [Fact]
    public void MdwProbes_reaches_the_seven_widths_from_bytes_desktop_Excel_wrote()
    {
        // The same arithmetic as the test above, over stored widths **Excel** chose rather than
        // ones this repository wrote down. `LAY/mdw-probes/input.xlsx` is the Calibri 11 member of
        // FS-03 OPEN-1's sweep: seven columns typed in desktop Excel at 1, 2, 5, 8, 10, 20 and 50
        // characters, saved by Excel, promoted unmodified
        // (the unpublished oracle-probe record FS-03-open-1-mdw §7).
        //
        // That provenance is the whole point of asserting it a second time. Every other width in
        // this class comes from a package this project generated to a width this project chose, so
        // the chain is checked against its own input; here the input is Excel's answer, and column 5
        // lands on **56.25 pt** — §2.2's worked example, reproduced from a width Excel stored rather
        // than from the number the FS prints beside it.
        //
        // There is a golden beside these bytes and it cannot make this assertion: the sheet has no
        // cells, so FS-03 §4.2 trims the printed range to nothing and the IR has no pages at all. A
        // width with no content on it is invisible to a serialized comparison and visible here.
        SheetGrid grid = Measure("LAY/mdw-probes", columns: 7, rows: 1).Grid;

        grid.MdwPx.ShouldBe(MdwPx);

        // No @defaultColWidth and no @baseColWidth in Excel's own save, so §2.3 branch 2 derives the
        // default — the same 48 pt the hand-authored `col-default-base` fixture reaches.
        grid.DefaultColWidthPt.ShouldBe(DerivedDefaultWidthPt);

        grid.Cols.ShouldBe([
            new ColMetric(1, 9.0, Hidden: false),
            new ColMetric(2, 14.25, Hidden: false),
            new ColMetric(3, 30.0, Hidden: false),
            new ColMetric(4, 45.75, Hidden: false),
            new ColMetric(5, 56.25, Hidden: false),
            new ColMetric(6, 108.75, Hidden: false),
            new ColMetric(7, 266.25, Hidden: false),
        ]);
    }

    [Fact]
    public void ColDefaultBase_reaches_48_points_from_the_committed_bytes()
    {
        // §2.3 branch 2, end to end. The fixture is two absences — no @defaultColWidth, no
        // @baseColWidth — so what is being measured is that the reader hands the builder a
        // SheetFormat with BOTH of them null, not merely that the arithmetic is right.
        SheetGrid grid = Measure("LAY/col-default-base", columns: 2, rows: 1).Grid;

        grid.DefaultColWidthPt.ShouldBe(DerivedDefaultWidthPt);
        grid.Cols.ShouldBe([
            new ColMetric(1, DerivedDefaultWidthPt, Hidden: false),
            new ColMetric(2, DerivedDefaultWidthPt, Hidden: false),
        ]);
    }

    [Fact]
    public void ColDefaultExplicit_reaches_52_5_points_from_the_committed_bytes()
    {
        // §2.3 branch 1, end to end: @defaultColWidth="10" → px(10) = 70 → 52.5 pt, with neither
        // the +5 padding nor the rounding to a multiple of 8 that branch 2 applies. 48 and 52.5
        // are the two branches' answers, and this fixture and the one above separate them across
        // the whole chain rather than only inside the arithmetic.
        SheetGrid grid = Measure("LAY/col-default-explicit", columns: 2, rows: 1).Grid;

        grid.DefaultColWidthPt.ShouldBe(52.5);
        grid.Cols.ShouldBe([
            new ColMetric(1, 52.5, Hidden: false),
            new ColMetric(2, 52.5, Hidden: false),
        ]);
    }

    [Fact]
    public void ColHiddenOutline_reaches_the_six_metrics_from_the_committed_bytes()
    {
        // §2.4, end to end, and the one fixture whose answer depends on the ORDER the reader
        // returns the spans in. The package states a span covering E:F at width 255 and then two
        // narrower spans, one per column, that must win; a reader that sorted or de-duplicated the
        // spans would give column 6 the width 1338.75 pt instead of 63 pt, and column 5 a width
        // instead of 0. That is exactly what a hand-built model cannot catch.
        SheetGrid grid = Measure("LAY/col-hidden-outline", columns: 6, rows: 1).Grid;

        grid.Cols.ShouldBe([
            new ColMetric(1, 63.0, Hidden: false),
            new ColMetric(2, 0.0, Hidden: true),
            new ColMetric(3, 0.0, Hidden: true),
            new ColMetric(4, 63.0, Hidden: false),
            new ColMetric(5, 0.0, Hidden: true),
            new ColMetric(6, 63.0, Hidden: false),
        ]);

        // Stated as the thing it is not, so the tie-break cannot pass by coincidence.
        grid.Cols.ShouldAllBe(column => column.WidthPt != 1338.75);
    }

    [Fact]
    public void RowHeights_reaches_the_six_metrics_from_the_committed_bytes()
    {
        // §3.1 and §3.3, end to end. Rows 4 and 6 are the ones that are NOT in the file: they exist
        // in the grid only because @zeroHeight="1" reached the builder, which means the reader has
        // to have carried the flag off sheetFormatPr and to have left the two rows sparse. Row 5
        // states @ht="40" and @hidden="1" together, so the height it does not get is the evidence
        // that @hidden was read.
        (Sheet sheet, SheetGrid grid) = Measure("LAY/row-heights", columns: 1, rows: 6);

        grid.DefaultRowHeightPt.ShouldBe(15.0);
        grid.Rows.ShouldBe([
            new RowMetric(1, 30.0, Hidden: false, AutoGrown: false),
            new RowMetric(2, 24.0, Hidden: false, AutoGrown: false),
            new RowMetric(3, 15.0, Hidden: false, AutoGrown: false),
            new RowMetric(4, 0.0, Hidden: true, AutoGrown: false),
            new RowMetric(5, 0.0, Hidden: true, AutoGrown: false),
            new RowMetric(6, 0.0, Hidden: true, AutoGrown: false),
        ]);

        // The sparseness the three zero-height rows rest on: rows 4 and 6 must be absent from the
        // model the reader produced, or their heights would be an entry's rather than @zeroHeight's.
        sheet.Rows.Select(static row => row.Index1).ShouldBe([1, 2, 3, 5]);

        // §3.2's seam is still open: nothing in §3.1 grows a row.
        grid.Rows.ShouldAllBe(row => !row.AutoGrown);
    }

    /// <summary>Parses a committed LAY fixture through the real FS-01 front and measures its grid.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="columns">Width of the rectangle to describe, from column 1.</param>
    /// <param name="rows">Height of the rectangle to describe, from row 1.</param>
    /// <returns>The sheet FS-01 §4.1 built from the committed bytes, and the grid over it.</returns>
    private static (Sheet Sheet, SheetGrid Grid) Measure(string fixture, int columns, int rows)
    {
        // One sheet per fixture, stated rather than assumed: every expectation below names columns
        // and rows of *the* sheet, and a fixture that grew a second one would otherwise measure the
        // first silently.
        Sheet sheet = LayoutFixtureRun.Read(fixture).Workbook.Sheets.ShouldHaveSingleItem();

        // The resolved face is handed in rather than resolved from the parsed styles because
        // SheetGridBuilder takes it as a parameter: FS-06 owns resolution and FS-03 §2.1 consumes
        // the result. Carlito is what FS-06 §3 substitutes for Calibri, and it is the face every
        // measured expectation in this project is taken over (MdwCalibrationTests).
        SheetGrid grid = SheetGridBuilder.Build(
            sheet,
            new CellRange(new CellRef(1, 1), new CellRef(rows, columns)),
            MdwCalibrationTests.Font(requested: NormalFamily, used: "Carlito"),
            NormalSizePt,
            new ReportBuilder(WarningMessageTable.Empty));

        return (sheet, grid);
    }
}
