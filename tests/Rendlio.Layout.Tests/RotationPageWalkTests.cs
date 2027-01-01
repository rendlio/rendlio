using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.6 step 5's <b>W3017</b> where the page walk is the subject: the shapes that tell a
/// cadence of "the sheet" apart from one of "the drawing".
/// </summary>
/// <remarks>
/// <para>
/// <c>LAY/rotation-45</c> and <c>LAY/rotation-wrap</c> pin what step 5 makes of one angled cell, and
/// <see cref="RotationFixtureTests.Every_angled_cell_is_rendered_once_and_the_sheet_owes_exactly_one_W3017"/>
/// pins the count on the first of them. Neither can reach the question §16's row actually asks,
/// because <see cref="RotationFixtures"/> states A4 portrait and a fixed row height precisely so that
/// <b>each of those sheets is one page</b> — and on a single page every cadence agrees. The cell pass
/// runs per cell <em>and per page</em>: §6.1's repeated title band lays one sheet row out again on
/// every page that repeats it, and §8.9's merged range is drawn by every page its union reaches. So
/// a count taken where the ops are emitted would report a number that depends on how the sheet
/// paginated, and no committed fixture would have noticed.
/// </para>
/// <para>
/// Each row below is a shape whose answer is decided in <see cref="RotatedRunLedger"/> and nowhere
/// else, and each is written so that the number a per-drawing count would produce is <em>different</em>
/// from the number the row states — the ink really is on both pages, and the assertion beside the
/// count says so.
/// </para>
/// <list type="number">
/// <item><description>a rotated cell inside §6.1's <b>repeated title band</b>, drawn on every page
/// and counted once.</description></item>
/// <item><description>a rotated <b>merged range crossing a row-band boundary</b>, laid out again by
/// each page its union reaches and counted once.</description></item>
/// <item><description><b>two sheets</b>, each owing its own row — including the case that a ledger
/// keyed on the cell reference alone would swallow: the same reference rotated on both.</description></item>
/// </list>
/// <para>
/// The models are built by hand in <see cref="MergeSpillPageWalkTests"/>' shape — Letter portrait
/// with the Normal margin preset, which is what a sheet stating no <c>pageSetup</c> resolves to
/// (§5.4). Every row states a fixed height so that a manual break, and not §3.2's auto height over a
/// turned block, is what decides where a page ends.
/// </para>
/// </remarks>
public sealed class RotationPageWalkTests
{
    /// <summary>The height every row of these models states; <c>OnPaper.Row</c> has the printed one.</summary>
    private const double RowPt = 60.0;

    /// <summary>The <c>cellXfs</c> index of the one rotated format these models use.</summary>
    private const int AngledXf = 1;

    [Fact]
    public void A_rotated_cell_in_a_repeated_title_band_is_drawn_on_every_page_and_counted_once()
    {
        // §6.1's band is the cheapest way to draw one sheet cell on two pages: row 1 is repeated at
        // the top of every page, so A1 is laid out — and flattened — once per page. A ledger that
        // counted where the ops are emitted would report three runs for a sheet holding two.
        Sheet sheet = Of(
            [
                Row(1, TestSheets.Text("A1", RotationFixtures.ShortWord, AngledXf)),
                Row(2, TestSheets.Text("A2", "body")),
                Row(3, TestSheets.Text("A3", "body")),
                Row(4, TestSheets.Text("A4", "body")),
                Row(5, TestSheets.Text("A5", RotationFixtures.ShortWord, AngledXf)),
            ],
            columns: 2) with
        {
            Print = Breaks(rowsAfter: 3),
        };

        Run run = Lay([sheet], TitleRows(first: 1, last: 1));

        run.Pages.ShouldBe(2);

        // The precondition the claim rests on: A1's outlines really are on both pages, and A5's are
        // on the second alone.
        run.Paths(0).Count.ShouldBe(1);
        run.Paths(1).Count.ShouldBe(2);

        // The claim. Two runs, not the three that were drawn: A1 is one cell of this sheet however
        // many pages repeat it, and §16 words the row over the sheet.
        ReportWarning outlined = run.Report.Warnings(LayoutWarnings.RotatedRunsOutlined).ShouldHaveSingleItem();
        outlined.Message.ShouldBe("Rotated text emitted as outlines; not text-extractable; runs: 2");
        outlined.Location!.Sheet.ShouldBe("Sheet1");
        outlined.Location.Ref.ShouldBeNull();

        // And the drawing count really is the larger number, so the two readings are told apart here
        // rather than agreeing by accident the way they do on a one-page fixture.
        (run.Paths(0).Count + run.Paths(1).Count).ShouldBe(3);
    }

    [Fact]
    public void A_rotated_merge_crossing_a_row_band_boundary_is_laid_out_by_both_pages_and_counted_once()
    {
        // §8.9's other half of the same trap: "every page draws it clipped to that page's slice", and
        // each of those pages lays the anchor's content out again from the union rect. B2:B5 spans a
        // manual break after row 3, so the range is flattened twice and the sheet still owes one run.
        Sheet sheet = Of(
            [
                Row(1, TestSheets.Text("A1", "body")),
                Row(2, TestSheets.Text("A2", "body"), TestSheets.Text("B2", "a heading that begins on one page and ends on the next", AngledXf)),
                Row(3, TestSheets.Text("A3", "body")),
                Row(4, TestSheets.Text("A4", "body")),
                Row(5, TestSheets.Text("A5", "body")),
            ],
            columns: 2,
            merges: [TestSheets.Range("B2", "B5")]) with
        {
            Print = Breaks(rowsAfter: 3),
        };

        Run run = Lay([sheet]);

        run.Pages.ShouldBe(2);

        // Drawn by both, from two layouts of one sheet-space block: one path on each page, of the letters near it. A
        // letter that is on both is moved by exactly the sheet-space distance between the two page origins for this
        // range — row 2's offset on the first page and its extrapolated offset on the second.
        IrFillPathOp first = run.Paths(0).ShouldHaveSingleItem();
        IrFillPathOp second = run.Paths(1).ShouldHaveSingleItem();
        double[] corner = first.Path[0].Args;
        second.Path.ShouldContain(segment => segment.Args.Length == 2
            && Math.Abs(segment.Args[0] - corner[0]) < LayoutConstants.Eps
            && Math.Abs(corner[1] - segment.Args[1] - (3.0 * OnPaper.Row(RowPt))) < LayoutConstants.Eps);

        // One run for the sheet, not one per page that drew it.
        ReportWarning outlined = run.Report.Warnings(LayoutWarnings.RotatedRunsOutlined).ShouldHaveSingleItem();
        outlined.Message.ShouldBe("Rotated text emitted as outlines; not text-extractable; runs: 1");

        // The range really did cross, which is what made the second drawing happen at all (§8.9).
        run.Report.Warnings(LayoutWarnings.MergeCrossesPageBreak).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_run_that_no_page_shows_is_counted_like_the_others()
    {
        // Two runs of one text at 45 degrees in a row of 60 points: the second one begins far above the row.
        Cell rich = TestSheets.RichCell("A1", string.Concat(Enumerable.Repeat("heading ", 20)), "end") with { XfIndex = AngledXf };

        Run run = Lay([Of([Row(1, rich)], columns: 1)]);

        run.Paths(0).Count.ShouldBe(1);
        run.Report.Warnings(LayoutWarnings.RotatedRunsOutlined).ShouldHaveSingleItem()
            .Message.ShouldBe("Rotated text emitted as outlines; not text-extractable; runs: 2");
    }

    [Fact]
    public void Each_sheet_owes_its_own_row_and_the_same_reference_on_two_sheets_is_two_cells()
    {
        // §16 words the row over the sheet, so a workbook of two owes two — each with its own count
        // and its own location. A1 is rotated on both, which is the shape a ledger keyed on the cell
        // reference alone would lose: the second sheet's A1 would read as a cell already counted.
        // The two counts differ (two cells on the first, one on the second) so that a single
        // bucket for the workbook could not produce this pair by any reading.
        Sheet first = Of(
            [Row(1, TestSheets.Text("A1", RotationFixtures.ShortWord, AngledXf), TestSheets.Text("B1", RotationFixtures.ShortWord, AngledXf))],
            columns: 2);
        Sheet second = Of(
            [Row(1, TestSheets.Text("A1", RotationFixtures.ShortWord, AngledXf))],
            columns: 2,
            name: "Sheet2",
            index: 1);

        Run run = Lay([first, second]);

        run.Pages.ShouldBe(2);

        IReadOnlyList<ReportWarning> outlined = run.Report.Warnings(LayoutWarnings.RotatedRunsOutlined);
        outlined.Count.ShouldBe(2);

        outlined[0].Location!.Sheet.ShouldBe("Sheet1");
        outlined[0].Message.ShouldBe("Rotated text emitted as outlines; not text-extractable; runs: 2");

        outlined[1].Location!.Sheet.ShouldBe("Sheet2");
        outlined[1].Message.ShouldBe("Rotated text emitted as outlines; not text-extractable; runs: 1");
    }

    [Fact]
    public void A_sheet_that_turns_nothing_owes_no_row_beside_one_that_does()
    {
        // The negative half, and it is not the same statement as "an empty workbook is silent": the
        // ledger is one instance for the conversion and the engine flushes it after every sheet, so
        // the flush that follows a sheet drawing no angled cell must write nothing at all. §16's row
        // is about runs that WERE emitted as outlines, and a row saying none were is a row about an
        // absence — which is what a flush writing whatever its lookup returned would produce here.
        Sheet turned = Of([Row(1, TestSheets.Text("A1", RotationFixtures.ShortWord, AngledXf))], columns: 2);
        Sheet upright = Of(
            [Row(1, TestSheets.Text("A1", RotationFixtures.ShortWord))],
            columns: 2,
            name: "Sheet2",
            index: 1);

        Run run = Lay([turned, upright]);

        // The second sheet did draw — it is text where the first is outlines — so the silence below
        // is about the warning and not about an empty page.
        run.Paths(0).ShouldHaveSingleItem();
        run.Paths(1).ShouldBeEmpty();
        run.Ir.Pages[1].Ops.OfType<IrTextOp>().ShouldHaveSingleItem();

        ReportWarning outlined = run.Report.Warnings(LayoutWarnings.RotatedRunsOutlined).ShouldHaveSingleItem();
        outlined.Location!.Sheet.ShouldBe("Sheet1");
        outlined.Message.ShouldBe("Rotated text emitted as outlines; not text-extractable; runs: 1");
    }

    /// <summary>One laid-out hand-built workbook: the document, its pages' ops and the stage's report.</summary>
    /// <param name="Ir">The document.</param>
    /// <param name="Report">The layout stage's report, sealed.</param>
    private sealed record Run(DocumentIr Ir, CompatibilityReport Report)
    {
        /// <summary>How many pages the document holds.</summary>
        internal int Pages => Ir.Pages.Count;

        /// <summary>§8.6 step 5's ops on one page, in paint order.</summary>
        /// <param name="page">The 0-based page index.</param>
        /// <returns>The paths.</returns>
        internal IReadOnlyList<IrFillPathOp> Paths(int page) => [.. Ir.Pages[page].Ops.OfType<IrFillPathOp>()];
    }

    /// <summary>Lays a workbook out through the real engine, under the standing deterministic options.</summary>
    /// <param name="sheets">The sheets, in workbook order.</param>
    /// <param name="names">The workbook's defined names.</param>
    /// <returns>The run.</returns>
    /// <remarks>
    /// The FS-06 stage keeps a builder of its own, as <see cref="MergeSpillPageWalkTests"/> does, so
    /// that the substitution FS-06 §3 makes for the Calibri these models declare does not land in the
    /// report a §8 assertion reads.
    /// </remarks>
    private static Run Lay(IReadOnlyList<Sheet> sheets, params DefinedName[] names)
    {
        ReportBuilder builder = LayoutReport.Builder();
        var model = new WorkbookModel(DateSystem.Date1900, sheets, names, DocProps: null, WorkbookDetections.None);

        using var text = TextStage.Create();
        LayoutResult result = new LayoutEngine(new LayoutInputs(
            TestSheets.Styles([TestSheets.Xf(), Angled()]),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64))).Layout(model, LayoutEngineRun.Options, builder);

        return new Run(result.Ir, LayoutReport.Seal(builder));
    }

    /// <summary>A sheet of uniform columns whose rows all state <see cref="RowPt"/>.</summary>
    private static Sheet Of(
        IReadOnlyList<Row> rows,
        int columns,
        IReadOnlyList<CellRange>? merges = null,
        string name = "Sheet1",
        int index = 0) =>
        TestSheets.Of(
            rows,
            merges,
            [new ColumnSpan(1, columns, PaginationFixtures.TenChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
            name: name,
            index: index);

    /// <summary>A row stating a fixed height — what keeps §3.2's auto height out of the page count.</summary>
    private static Row Row(int index1, params Cell[] cells) => new(
        index1,
        RowPt,
        Hidden: false,
        CustomHeight: true,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    /// <summary>An <c>xf</c> whose only claim is §8.6's angled arm.</summary>
    /// <remarks>
    /// <c>vertical="top"</c> beside it for <see cref="RotationFixtures"/>' reason: the block grows
    /// downwards from a fixed edge, so a second line moves the last one rather than the first.
    /// </remarks>
    private static CellFormat Angled() => new(
        NumberFormatId: 0,
        FontId: 0,
        FillId: 0,
        BorderId: 0,
        CellAlignment.Default with { Vertical = VerticalAlignment.Top, TextRotation = 45 },
        CellProtection.Default,
        StyleXfId: 0);

    /// <summary>§6.1's row band, as a defined name states it.</summary>
    private static DefinedName TitleRows(int first, int last) => new(
        DefinedName.PrintTitles,
        LocalSheetId: 0,
        $"Sheet1!${first}:${last}",
        [new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(first, 1), new CellRef(last, CellRef.MaxColumn)))]);

    /// <summary>Print markup stating one manual row break and nothing else (§6.2).</summary>
    private static PrintSettings Breaks(int rowsAfter) => new(
        FitToPage: null,
        PageSetupRun.EmptyPageSetup,
        PrintOptions: null,
        PageMargins: null,
        HeaderFooter: null,
        [new PageBreak(Id: rowsAfter, Min: 0, Max: CellRef.MaxColumn - 1, Manual: true)],
        ColumnBreaks: []);
}
