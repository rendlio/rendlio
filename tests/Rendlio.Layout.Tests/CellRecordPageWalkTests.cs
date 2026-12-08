using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8's opening paragraph where the page walk is the subject: the shapes that tell a cadence
/// of "the cell" apart from one of "the drawing", for the per-cell records the section writes.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="RotationPageWalkTests"/> asks this of <b>W3017</b>, whose cadence §16 words over the
/// sheet. These rows ask it of everything else §8 records — the entries whose cadence is the cell —
/// and no committed fixture can, for that suite's reason: a fixture stating A4 portrait and a fixed
/// row height is <b>one page</b>, and on a single page every cadence agrees. The pass runs per cell
/// <em>and per page</em>, so a count taken where the ops are emitted would make every number this
/// section contributes a property of the paper: the same sheet at another <c>@paperSize</c>,
/// <c>@scale</c> or print area would publish different counts for identical ink.
/// </para>
/// <para>
/// Each row is written so that the number a per-drawing count would produce is <em>different</em>
/// from the number the row states, and each asserts the drawing count beside the record count — the
/// ink really is on both pages, and the assertion says so rather than leaving the two readings to
/// agree by accident. The answer is decided in <see cref="CellRecordLedger"/> and
/// <see cref="CellRecord"/> and nowhere else.
/// </para>
/// <para>
/// <c>F-LAY-halign</c> and <c>F-LAY-valign</c> are the probes because §8.2 and §8.3 record them for
/// <em>every</em> drawn cell, which makes the expected count a cell census of the sheet and leaves
/// no room for a shape that happens to record nothing. The last row moves to the pair of records
/// that could not be fixed by de-duplicating entries — <b>W3010</b>, which one cell legitimately
/// owes twice.
/// </para>
/// <para>
/// The models are built by hand in <see cref="RotationPageWalkTests"/>' shape — Letter portrait with
/// the Normal margin preset, every row stating a fixed height so that a manual break, and not §3.2's
/// auto height, decides where a page ends.
/// </para>
/// </remarks>
public sealed class CellRecordPageWalkTests
{
    /// <summary>The height every row of these models states.</summary>
    private const double RowPt = 60.0;

    /// <summary>The <c>cellXfs</c> index of the one justified format these models use.</summary>
    private const int JustifiedXf = 1;

    [Fact]
    public void A_cell_in_a_repeated_title_band_is_drawn_on_every_page_and_recorded_once()
    {
        // §6.1's band is the cheapest way to draw one sheet cell on two pages: row 1 is repeated at
        // the top of every page, so A1 is laid out — and recorded — once per page. The sheet holds
        // five cells and the pages draw six.
        Sheet sheet = Sheet5() with { Print = Breaks(rowsAfter: 3) };

        Run run = Lay([sheet], TitleRows(first: 1, last: 1));

        run.Pages.ShouldBe(2);

        // The precondition the claim rests on: A1's ink really is on both pages. Rows 1-3 on the
        // first, the repeated band plus rows 4-5 on the second.
        run.Texts(0).Count.ShouldBe(3);
        run.Texts(1).Count.ShouldBe(3);

        // The claim. Five cells, not the six that were drawn.
        run.Count(Features.F_LAY_Halign).ShouldBe(5);
        run.Count(Features.F_LAY_Valign).ShouldBe(5);

        // And the drawing count really is the larger number, so the two readings are told apart here
        // rather than agreeing by accident the way they do on a one-page fixture.
        (run.Texts(0).Count + run.Texts(1).Count).ShouldBe(6);
    }

    [Fact]
    public void A_merge_crossing_a_row_band_boundary_is_laid_out_by_both_pages_and_recorded_once()
    {
        // §8.9's other half of the same trap: "every page draws it clipped to that page's slice", and
        // each of those pages lays the anchor's content out again from the union rect. B2:B5 spans a
        // manual break after row 3, so the anchor is laid out twice and the sheet still holds six
        // cells — A1-A5 and the anchor B2.
        Sheet sheet = TestSheets.Of(
            [
                Row(1, TestSheets.Text("A1", "body")),
                Row(2, TestSheets.Text("A2", "body"), TestSheets.Text("B2", "merged")),
                Row(3, TestSheets.Text("A3", "body")),
                Row(4, TestSheets.Text("A4", "body")),
                Row(5, TestSheets.Text("A5", "body")),
            ],
            [TestSheets.Range("B2", "B5")],
            Columns(2)) with
        {
            Print = Breaks(rowsAfter: 3),
        };

        Run run = Lay([sheet]);

        run.Pages.ShouldBe(2);

        // The range really did cross, which is what made the second layout of B2 happen at all (§8.9).
        run.Report.Warnings(LayoutWarnings.MergeCrossesPageBreak).ShouldHaveSingleItem();

        // B2's ink is on both pages: rows 1-3 plus the anchor on the first, rows 4-5 plus the anchor
        // again on the second.
        run.Texts(0).Count.ShouldBe(4);
        run.Texts(1).Count.ShouldBe(3);

        // Six cells, not the seven that were drawn.
        run.Count(Features.F_LAY_Halign).ShouldBe(6);
        run.Count(Features.F_LAY_Valign).ShouldBe(6);
    }

    [Fact]
    public void The_same_reference_on_two_sheets_is_two_cells()
    {
        // The shape a ledger keyed on the cell reference alone would swallow: one A1 reference names
        // a cell on every sheet of the workbook, so the second sheet's A1 would read as a cell
        // already recorded and the workbook would publish one occurrence where it owes two.
        Sheet first = TestSheets.Of([Row(1, TestSheets.Text("A1", "body"))], columns: Columns(2));
        Sheet second = TestSheets.Of(
            [Row(1, TestSheets.Text("A1", "body"))],
            columns: Columns(2),
            name: "Sheet2",
            index: 1);

        Run run = Lay([first, second]);

        run.Pages.ShouldBe(2);
        run.Count(Features.F_LAY_Halign).ShouldBe(2);

        // And each occurrence is attributed to its own sheet, which is the half a bare count cannot
        // show: two entries at one location would also count two.
        FeatureEntry halign = run.Report.Feature(Features.F_LAY_Halign, FeatureStatus.Rendered)!;
        halign.Locations.Select(where => where.Sheet).ShouldBe(["Sheet1", "Sheet2"]);
        halign.Locations.Select(where => where.Ref).ShouldBe(["A1", "A1"]);
    }

    [Fact]
    public void A_cell_owing_W3010_on_both_axes_writes_the_pair_once_and_not_once_per_page()
    {
        // The record a fix that de-duplicated *entries* would break instead of mend. §8.2 and §8.3
        // each own their axis, so a cell whose horizontal AND vertical alignment both take their M4
        // fallback owes W3010 twice — two rows at one location, naming two different fallbacks — and
        // `F-LAY-halign-justify` once, the id covering "horizontal & vertical". Put that cell in
        // §6.1's band and the two readings separate: a per-drawing count writes four rows, a set of
        // (code, location) pairs writes one, and the section's own cadence writes two.
        Sheet sheet = TestSheets.Of(
            [
                Row(1, TestSheets.Text("A1", "justified", JustifiedXf)),
                Row(2, TestSheets.Text("A2", "body")),
                Row(3, TestSheets.Text("A3", "body")),
                Row(4, TestSheets.Text("A4", "body")),
                Row(5, TestSheets.Text("A5", "body")),
            ],
            columns: Columns(2)) with
        {
            Print = Breaks(rowsAfter: 3),
        };

        Run run = Lay([sheet], TitleRows(first: 1, last: 1));

        run.Pages.ShouldBe(2);

        // A1 is drawn on both pages, as the band and as its own row.
        (run.Texts(0).Count + run.Texts(1).Count).ShouldBe(6);

        // Two rows, one per axis, and the fallbacks are the two the section names — so this is the
        // legitimate pair and not one row counted twice.
        IReadOnlyList<ReportWarning> fallbacks = run.Report.Warnings(LayoutWarnings.AlignmentApproximated);
        fallbacks.Count.ShouldBe(2);
        fallbacks[0].Message.ShouldContain(CellContentLayout.HorizontalFallback);
        fallbacks[1].Message.ShouldContain(CellContentLayout.VerticalFallback);
        fallbacks.Select(warning => warning.Location!.Ref).ShouldBe(["A1", "A1"]);

        // One occurrence of the id however many axes fell back, and once for the cell however many
        // pages drew it.
        run.Report.Feature(Features.F_LAY_HalignJustify, FeatureStatus.Approximated)!.Count.ShouldBe(1);

        // The four cells that aligned normally still each record their own, so the gate drops
        // repeats rather than everything after the first cell.
        run.Count(Features.F_LAY_Halign).ShouldBe(4);
    }

    /// <summary>One laid-out hand-built workbook: the document, its pages' ops and the stage's report.</summary>
    /// <param name="Ir">The document.</param>
    /// <param name="Report">The layout stage's report, sealed.</param>
    private sealed record Run(DocumentIr Ir, CompatibilityReport Report)
    {
        /// <summary>How many pages the document holds.</summary>
        internal int Pages => Ir.Pages.Count;

        /// <summary>The <c>text</c> ops on one page — one per cell this page drew.</summary>
        /// <param name="page">The 0-based page index.</param>
        /// <returns>The ops.</returns>
        internal IReadOnlyList<IrTextOp> Texts(int page) => [.. Ir.Pages[page].Ops.OfType<IrTextOp>()];

        /// <summary>How many occurrences one <c>rendered</c> feature id was recorded for.</summary>
        /// <param name="featureId">A generated <see cref="Features"/> constant.</param>
        /// <returns>The count, or <c>0</c> where the id has no entry at all.</returns>
        internal int Count([FeatureId] string featureId) =>
            Report.Feature(featureId, FeatureStatus.Rendered)?.Count ?? 0;
    }

    /// <summary>Lays a workbook out through the real engine, under the standing deterministic options.</summary>
    /// <param name="sheets">The sheets, in workbook order.</param>
    /// <param name="names">The workbook's defined names.</param>
    /// <returns>The run.</returns>
    /// <remarks>
    /// The FS-06 stage keeps a builder of its own, as <see cref="RotationPageWalkTests"/> does, so
    /// that the substitution FS-06 §3 makes for the Calibri these models declare does not land in the
    /// report a §8 assertion reads.
    /// </remarks>
    private static Run Lay(IReadOnlyList<Sheet> sheets, params DefinedName[] names)
    {
        ReportBuilder builder = LayoutReport.Builder();
        var model = new WorkbookModel(DateSystem.Date1900, sheets, names, DocProps: null, WorkbookDetections.None);

        using var text = TextStage.Create();
        LayoutResult result = new LayoutEngine(new LayoutInputs(
            TestSheets.Styles([TestSheets.Xf(), Justified()]),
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

    /// <summary>Five rows of one cell each — the sheet the title-band row paginates.</summary>
    private static Sheet Sheet5() => TestSheets.Of(
        [
            Row(1, TestSheets.Text("A1", "body")),
            Row(2, TestSheets.Text("A2", "body")),
            Row(3, TestSheets.Text("A3", "body")),
            Row(4, TestSheets.Text("A4", "body")),
            Row(5, TestSheets.Text("A5", "body")),
        ],
        columns: Columns(2));

    /// <summary>Uniform columns of the width the pagination fixtures state.</summary>
    private static IReadOnlyList<ColumnSpan> Columns(int count) =>
        [new ColumnSpan(1, count, PaginationFixtures.TenChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)];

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

    /// <summary>An <c>xf</c> whose only claim is §8.2's and §8.3's M4 values, on both axes.</summary>
    private static CellFormat Justified() => new(
        NumberFormatId: 0,
        FontId: 0,
        FillId: 0,
        BorderId: 0,
        CellAlignment.Default with
        {
            Horizontal = HorizontalAlignment.Justify,
            Vertical = VerticalAlignment.Justify,
        },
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
