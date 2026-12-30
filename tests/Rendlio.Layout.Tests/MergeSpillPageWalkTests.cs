using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.8–§8.10 where the page walk itself is the subject: the shapes the two committed
/// workbooks cannot carry, driven end to end through <see cref="LayoutEngine"/> over models built by
/// hand.
/// </summary>
/// <remarks>
/// <para>
/// <c>LAY/spill</c> and <c>LAY/merged-layout</c> pin the sections' rules and
/// <see cref="CellSpillTests"/> and <see cref="MergeLayoutTests"/> pin the two modules' own
/// arithmetic. What neither reaches is the <em>wiring</em> between them — which page segment the cell
/// pass is told about, which rows and merged ranges the page walk visits and in what order, and
/// which cells it declines to visit at all. Each row below is a shape whose answer is decided in
/// <see cref="PageContent"/> and nowhere else:
/// </para>
/// <list type="number">
/// <item><description>a merged range crossing a <b>row band</b> boundary. The committed workbook's
/// crossing range spans a column strip, so the second page still walks the anchor's row; here the
/// anchor's row is on the other page entirely, which is what "every page draws it" costs.</description></item>
/// <item><description>a §8.8 spill inside §6.1's <b>repeated title band</b>. The band's columns and
/// the body's are adjacent on the page and not in the sheet, so a walk bounded by the page slice
/// rather than by the segment would paint one cell's text over a column that is not its
/// neighbour.</description></item>
/// <item><description>a <b>hidden row</b>, which §3.3 says paints nothing — so it neither spills nor
/// receives spill, the two halves §8.8's own remarks assert rather than test.</description></item>
/// <item><description>the <b>row-major order</b> §12 states, with ranges and ordinary cells
/// interleaved in one row and a range at the start of another.</description></item>
/// <item><description>§8.9's "interior edges have no gridlines" across a strip boundary, where one
/// of the two cells the edge separates is off the page.</description></item>
/// <item><description>a range whose <b>anchor sits in a hidden column</b> — drawn, where an ordinary
/// cell of that column is not.</description></item>
/// <item><description>the <b>frame round a range</b> that a page break cuts, under a heading row the
/// second page repeats: each page has the sides its own cells state, and the heading its line on
/// both.</description></item>
/// </list>
/// <para>
/// The models are Letter portrait with the Normal margin preset, which is what a sheet stating no
/// <c>pageSetup</c> resolves to (§5.4), and every column is stated at
/// <see cref="PaginationFixtures.TenChars"/> so that a page offset is a count times
/// <see cref="ColumnPt"/>. Nothing here transcribes a shaped advance: where a width matters it is
/// read off the run.
/// </para>
/// </remarks>
public sealed class MergeSpillPageWalkTests
{
    /// <summary>The width of every column of these models, in points at MDW 7.</summary>
    private const double ColumnPt = MergeSpillFixtures.TenCharsPt;

    /// <summary>The height of every row — the default, since none of them states one.</summary>
    private const double RowPt = OnPaper.LinePt;

    /// <summary>The Normal preset's left margin (§5.4), which is the body's left edge on Letter.</summary>
    private const double BodyLeftPt = 50.4 + OnPaper.InsetPt;

    /// <summary>Its top margin — the body's top edge.</summary>
    private const double BodyTopPt = 54.0 + OnPaper.InsetPt;

    /// <summary>§8.1's horizontal inset, spelled once.</summary>
    private const double Inset = LayoutConstants.HorizontalTextInsetPt;

    private const double Eps = LayoutConstants.Eps;

    /// <summary>A string no one column and no two of them can hold at 11 pt.</summary>
    private const string LongText = "this label is far too long for even three of these columns to hold";

    /// <summary>A second one, so that two cells' overflow can be told apart by name.</summary>
    private const string OtherLongText = "and this one is every bit as long as the label above it is";

    /// <summary>The <c>cellXfs</c> index of the one non-default format these models use.</summary>
    private const int MiddleXf = 1;

    [Fact]
    public void A_range_crossing_a_row_band_boundary_is_drawn_on_both_pages_and_warned_once()
    {
        // §8.9: "A merge crossing a strip/band boundary is laid out once in sheet space; every page
        // draws it clipped to that page's slice (W3013 info, once per merge)." B2:B5 spans a manual
        // break after row 3, so the SECOND page has to draw a range whose anchor row — row 2 — its
        // own row walk never reaches. That is the half a column-strip crossing cannot exercise:
        // there, both pages still walk the anchor's row.
        Sheet sheet = Of(
            [
                PlainRow(1, TestSheets.Text("A1", "a")),
                PlainRow(2, TestSheets.Text("A2", "a"), TestSheets.Text("B2", "mid", MiddleXf)),
                PlainRow(3, TestSheets.Text("A3", "a")),
                PlainRow(4, TestSheets.Text("A4", "a")),
                PlainRow(5, TestSheets.Text("A5", "a")),
            ],
            merges: [TestSheets.Range("B2", "B5")],
            columns: 2) with
        {
            Print = Breaks(rowsAfter: 3),
        };

        Run run = Lay(sheet);

        run.Pages.ShouldBe(2);

        // Drawn on both, from one block: the two pens differ by exactly the sheet-space distance
        // between the two page origins for this range — row 2's offset on the first page (15 pt in)
        // and its extrapolated offset on the second (30 pt above the block). "Once in sheet space"
        // is that difference and not the two positions.
        IReadOnlyList<PageText> drawn = run.Ops.AllDrawing("mid");
        drawn.Count.ShouldBe(2);
        drawn[0].Page.ShouldBe(0);
        drawn[1].Page.ShouldBe(1);
        (drawn[0].BaselinePt - drawn[1].BaselinePt).ShouldBe(3.0 * RowPt, Eps);
        drawn[0].XPt.ShouldBe(drawn[1].XPt, Eps);

        // Each page's wrapper is the union's allowed rect cut to that page's slice, and the two are
        // the two halves of a 60 pt union: rows 2–3 on the first page, rows 4–5 on the second. They
        // are adjacent and disjoint in sheet space, which is why no part of the block is drawn twice.
        PageClip first = run.Ops.ClipsOn(0).ShouldHaveSingleItem();
        first.YPt.ShouldBe(BodyTopPt + RowPt, Eps);
        first.HeightPt.ShouldBe(2.0 * RowPt, Eps);

        PageClip second = run.Ops.ClipsOn(1).ShouldHaveSingleItem();
        second.YPt.ShouldBe(BodyTopPt, Eps);
        second.HeightPt.ShouldBe(2.0 * RowPt, Eps);

        // Once per merge, whatever the page count, and naming the range's two corners.
        ReportWarning crossing = run.Report.Warnings(LayoutWarnings.MergeCrossesPageBreak).ShouldHaveSingleItem();
        crossing.Severity.ShouldBe(WarningSeverity.Info);
        crossing.Message.ShouldContain("B2:B5");
        crossing.Location!.Ref.ShouldBe("B2:B5");
        run.Report.Feature(Features.F_LAY_Merge, FeatureStatus.Rendered)!.Count.ShouldBe(1);
    }

    [Fact]
    public void A_spill_inside_a_repeated_title_band_stops_at_the_bands_edge()
    {
        // §8.8 step 2 stops the walk at "the edge of the page strip" and step 3 says "text never
        // crosses a page/strip boundary". A page repeating §6.1's title columns draws two segments
        // that are adjacent on the page and eight columns apart in the sheet — B ends the band and J
        // begins the body, and the seven columns between them are on the first page. So the segment and
        // not the slice is what bounds the walk, and A1's text may reach B and no further there.
        Sheet sheet = Of(
            [PlainRow(1, TestSheets.Text("A1", LongText), TestSheets.Text("D1", "d"), TestSheets.Text("N1", "n"))],
            columns: 14);
        var titles = new DefinedName(
            DefinedName.PrintTitles,
            LocalSheetId: 0,
            "Sheet1!$A:$B",
            [new NameArea("Sheet1", NameAreaKind.ColumnRange, new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 2)))]);

        Run run = Lay(sheet, titles);

        run.Pages.ShouldBe(2);

        // The band really is repeated: the second page draws A1 again and the first page's own
        // columns C–M are not on it, so the two segments are what this page holds.
        run.Ops.OnPage(0).Select(static text => text.Text).ShouldBe([LongText, "d"]);
        run.Ops.OnPage(1).Select(static text => text.Text).ShouldBe([LongText, "n"]);

        // First page: A's segment is the whole body strip, so the walk admits B and C and stops at
        // D's value — the rect runs to D's left edge.
        PageClip body = run.Ops.ClipsOn(0).ShouldHaveSingleItem();
        body.XPt.ShouldBe(BodyLeftPt + Inset, Eps);
        body.RightPt.ShouldBe(BodyLeftPt + (3.0 * ColumnPt), Eps);

        // Second page: the same cell, the same neighbours in the sheet, and a rect one column
        // narrower — because the segment ends at B. A walk bounded by the page slice instead would
        // have run on into the body columns beside it, which are columns J onward.
        PageClip band = run.Ops.ClipsOn(1).ShouldHaveSingleItem();
        band.XPt.ShouldBe(BodyLeftPt + Inset, Eps);
        band.RightPt.ShouldBe(BodyLeftPt + (2.0 * ColumnPt), Eps);
        band.RightPt.ShouldBeLessThan(body.RightPt);
    }

    [Fact]
    public void A_hidden_row_neither_spills_nor_paints_at_all()
    {
        // §3.3: a hidden row paints nothing. Spill runs along a row, so both halves of "hidden rows
        // never spill nor receive spill" are that one sentence — the cells of such a row are never
        // laid out, so none of them can overflow and none of them can be overflowed into.
        Sheet sheet = Of(
            [
                PlainRow(1, TestSheets.Text("A1", LongText), TestSheets.Text("D1", "d")),
                HiddenRow(2, TestSheets.Text("A2", OtherLongText)),
                PlainRow(3, TestSheets.Text("A3", "z")),
            ],
            columns: 4);

        Run run = Lay(sheet);

        // Not vacuous: the model states the row and its cell, so what is absent below is absent from
        // the page rather than from the workbook.
        Row hidden = sheet.Rows.Single(row => row.Index1 == 2);
        hidden.Hidden.ShouldBeTrue();
        hidden.Cells.ShouldHaveSingleItem().Ref.ToA1().ShouldBe("A2");

        run.Ops.AllDrawing(OtherLongText).ShouldBeEmpty();

        // The visible row above it still spills, and its wrapper is the only one on the page — so
        // the hidden row contributed neither a text op nor a §8.10 wrapper of its own.
        run.Ops.AllDrawing(LongText).ShouldHaveSingleItem();
        PageClip clip = run.Ops.ClipsOn(0).ShouldHaveSingleItem();
        clip.YPt.ShouldBe(BodyTopPt, Eps);
        clip.RightPt.ShouldBe(BodyLeftPt + (3.0 * ColumnPt), Eps);
    }

    [Fact]
    public void Merged_ranges_and_ordinary_cells_emit_in_section_12s_row_major_order()
    {
        // §12's layer 6 is "row-major over the page slice", and §8.9's ranges are walked beside the
        // cells rather than through them — so the two sequences have to be interleaved by column for
        // the emitted order still to describe one row-major walk. Row 1 puts a range between two
        // ordinary cells and another after them; row 3 puts one before every cell of its row, which
        // is the case the interleave reaches with no cell painted first.
        Sheet sheet = Of(
            [
                PlainRow(
                    1,
                    TestSheets.Text("A1", "a"),
                    TestSheets.Text("B1", "b"),
                    TestSheets.Text("D1", "d"),
                    TestSheets.Text("E1", "e"),
                    TestSheets.Text("G1", "g")),
                PlainRow(3, TestSheets.Text("A3", "m"), TestSheets.Text("C3", "n")),
            ],
            merges: [TestSheets.Range("B1", "C1"), TestSheets.Range("E1", "F1"), TestSheets.Range("A3", "B3")],
            columns: 7);

        Run run = Lay(sheet);

        run.Pages.ShouldBe(1);
        run.Ops.OnPage(0).Select(static text => text.Text).ShouldBe(["a", "b", "d", "e", "g", "m", "n"]);

        // Every member of a range — the anchor included — is drawn once, by the merge walk. A member
        // reached by the cell walk as well would show as a second op at the same characters.
        run.Ops.AllDrawing("b").ShouldHaveSingleItem();
        run.Ops.AllDrawing("m").ShouldHaveSingleItem();
        run.Report.Feature(Features.F_LAY_Merge, FeatureStatus.Rendered)!.Count.ShouldBe(3);

        // Row-major order is not the pen's order by accident here: the three ranges' anchors are at
        // columns 2, 5 and 1, so a walk that drew the ranges before or after the cells of their row
        // would order them differently while drawing exactly the same seven ops.
        run.Ops.OnPage(0).Where(static text => text.BaselinePt <= BodyTopPt + RowPt)
            .Select(static text => text.XPt)
            .ShouldBeInOrder();
    }

    [Fact]
    public void An_interior_edge_of_a_range_crossing_a_strip_boundary_loses_its_gridline_on_both_pages()
    {
        // §8.9: "interior edges have no borders and no gridlines." An edge is interior on whichever
        // page draws it, so the boundary between H and I — which is also the strip boundary — is
        // interior to G1:I1 from both sides, and on each page one of the two cells it separates is
        // off the slice. Nothing but this rule can take it away: the range carries no border, so
        // §7's own rule (a) has nothing to suppress it with.
        Sheet sheet = Of(
            [PlainRow(1, TestSheets.Text("A1", "a"), TestSheets.Text("G1", "g"), TestSheets.Text("L1", "l"))],
            merges: [TestSheets.Range("G1", "I1")],
            columns: 12) with
        {
            Print = Gridlined(),
        };

        Run run = Lay(sheet);

        run.Pages.ShouldBe(2);

        // Not vacuous: the sheet really prints gridlines, and the boundaries outside the range keep
        // theirs — including the one immediately left of the range's first member.
        run.Verticals(0).ShouldContain(x => Math.Abs(x - (BodyLeftPt + ColumnPt)) <= Eps);
        run.Verticals(0).ShouldContain(x => Math.Abs(x - (BodyLeftPt + (6.0 * ColumnPt))) <= Eps);

        // The two interior boundaries of G1:I1 that the first strip draws — G|H and H|I, the last
        // being the strip's own right edge, where I is off the page and still a member.
        foreach (int boundary in (int[])[7, 8])
        {
            run.Verticals(0).ShouldNotContain(
                x => Math.Abs(x - (BodyLeftPt + (boundary * ColumnPt))) <= Eps,
                $"boundary after column {boundary} is interior to G1:I1");
        }

        // The second strip's left edge is the same sheet edge seen from the other side: H is off
        // this page and still a member, so the edge is still interior. I's right edge is not.
        run.Verticals(1).ShouldNotContain(x => Math.Abs(x - BodyLeftPt) <= Eps);
        run.Verticals(1).ShouldContain(x => Math.Abs(x - (BodyLeftPt + ColumnPt)) <= Eps);
    }

    [Fact]
    public void A_range_whose_anchor_sits_in_a_hidden_column_is_still_drawn_over_the_union()
    {
        // §8.9's union is "the member cell rects (including hidden members' zero sizes)" and its
        // content comes "from the top-left anchor cell only" — with no clause excusing a page from
        // drawing a range whose anchor has no width. So B1:D1 with B hidden is a two-column union
        // the anchor is laid out over, while an ordinary cell of that same column paints nothing
        // (§3.3). The two answers differ, and they are decided in two different places.
        Sheet sheet = Of(
            [
                PlainRow(1, TestSheets.Text("A1", "a"), TestSheets.Text("B1", "anchored")),
                PlainRow(2, TestSheets.Text("B2", "invisible")),
            ],
            merges: [TestSheets.Range("B1", "D1")],
            columns: 4,
            hiddenColumn: 2);

        Run run = Lay(sheet);

        // The union begins at B's offset, which is C's offset too — B contributes its zero size —
        // and the anchor draws from that edge plus §8.1's inset.
        PageText anchor = run.Ops.AllDrawing("anchored").ShouldHaveSingleItem();
        anchor.XPt.ShouldBe(BodyLeftPt + ColumnPt + Inset, Eps);

        // The same column, an ordinary cell, and nothing at all.
        run.Ops.AllDrawing("invisible").ShouldBeEmpty();
        sheet.Rows.Single(row => row.Index1 == 2).Cells.ShouldHaveSingleItem().Ref.ToA1().ShouldBe("B2");
    }

    [Fact]
    public void A_frame_cut_by_a_page_break_is_open_there_and_the_repeated_heading_keeps_its_line()
    {
        // A box over B3:C5 whose first and last rows state their own sides and no other, as Excel writes one, and
        // whose middle row states all four, as a block with all borders keeps them when it is merged. The break
        // after row 4 leaves the bottom to the second page, which begins with row 1 again.
        BorderEdge thin = new(BorderStyle.Thin, Rgba.Black);
        BorderRecord none = BorderRecord.None;
        BorderRecord[] borders =
        [
            none with { Bottom = thin },
            none with { Left = thin, Top = thin },
            none with { Right = thin, Top = thin },
            none with { Left = thin, Right = thin, Top = thin, Bottom = thin },
            none with { Left = thin, Bottom = thin },
            none with { Right = thin, Bottom = thin },
        ];
        StyleTable styles = TestSheets.Styles(
            [TestSheets.Xf(), .. borders.Select(static (_, index) => TestSheets.Xf(borderId: index + 1))],
            borders: [none, .. borders]);
        Sheet sheet = Of(
            [
                PlainRow(1, TestSheets.Text("A1", "a", 1), TestSheets.Text("B1", "b", 1), TestSheets.Text("C1", "c", 1)),
                PlainRow(3, TestSheets.Blank("B3", 2), TestSheets.Blank("C3", 3)),
                PlainRow(4, TestSheets.Blank("B4", 4), TestSheets.Blank("C4", 4)),
                PlainRow(5, TestSheets.Blank("B5", 5), TestSheets.Blank("C5", 6)),
                PlainRow(6, TestSheets.Text("A6", "z")),
            ],
            merges: [TestSheets.Range("B3", "C5")],
            columns: 3) with
        {
            Print = Breaks(rowsAfter: 4),
        };
        var titles = new DefinedName(
            DefinedName.PrintTitles,
            LocalSheetId: 0,
            "Sheet1!$1:$1",
            [new NameArea("Sheet1", NameAreaKind.RowRange, new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn)))]);

        Run run = Lay(sheet, styles, titles);

        run.Pages.ShouldBe(2);
        const double left = BodyLeftPt + ColumnPt;
        const double right = BodyLeftPt + (3.0 * ColumnPt);
        const double heading = BodyTopPt + RowPt;

        // Row 1's line, then the top of the frame and its two sides down rows 3 and 4. Nothing at the break.
        ShouldDrawOnly(
            run.Ops.LinesOn(0),
            (BodyLeftPt, heading, right, heading),
            (left, BodyTopPt + (2.0 * RowPt), right, BodyTopPt + (2.0 * RowPt)),
            (left, BodyTopPt + (2.0 * RowPt), left, BodyTopPt + (4.0 * RowPt)),
            (right, BodyTopPt + (2.0 * RowPt), right, BodyTopPt + (4.0 * RowPt)));

        // Row 1 again, and right below it row 5: two sides and the bottom.
        ShouldDrawOnly(
            run.Ops.LinesOn(1),
            (BodyLeftPt, heading, right, heading),
            (left, heading + RowPt, right, heading + RowPt),
            (left, heading, left, heading + RowPt),
            (right, heading, right, heading + RowPt));

        run.Report.Feature(Features.F_LAY_Borders, FeatureStatus.Rendered)!.Count.ShouldBe(1);
    }

    /// <summary>Holds a page to the lines given and no others, each within the point its corners may add.</summary>
    private static void ShouldDrawOnly(
        IReadOnlyList<IrLineOp> lines, params (double X1, double Y1, double X2, double Y2)[] expected)
    {
        foreach ((double x1, double y1, double x2, double y2) in expected)
        {
            lines.ShouldContain(
                line => Math.Abs(line.X1 - x1) < 1.0
                    && Math.Abs(line.Y1 - y1) < 1.0
                    && Math.Abs(line.X2 - x2) < 1.0
                    && Math.Abs(line.Y2 - y2) < 1.0,
                $"({x1}, {y1}) to ({x2}, {y2})");
        }

        lines.Count.ShouldBe(expected.Length);
    }

    /// <summary>One laid-out hand-built sheet: the IR, its ops indexed, and the layout stage's report.</summary>
    /// <param name="Ops">Every text op, wrapper and stroke of the document.</param>
    /// <param name="Report">The layout stage's report, sealed.</param>
    /// <param name="Pages">How many pages the document holds.</param>
    private sealed record Run(PageOpIndex Ops, CompatibilityReport Report, int Pages)
    {
        /// <summary>The x of every vertical stroke on one page, in emission order.</summary>
        /// <param name="page">The 0-based page index.</param>
        /// <returns>The pen positions.</returns>
        internal IReadOnlyList<double> Verticals(int page) =>
            [.. Ops.LinesOn(page)
                .Where(static line => line.WidthPt == LayoutConstants.GridlineWidthPt && Math.Abs(line.X1 - line.X2) <= Eps)
                .Select(static line => line.X1)];
    }

    /// <summary>Lays one sheet out through the real engine, under the standing deterministic options.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="names">The workbook's defined names.</param>
    /// <returns>The run.</returns>
    /// <remarks>
    /// The FS-06 stage keeps a builder of its own, as <c>GridlineSeamCoverageTests</c> does, so that
    /// the substitution FS-06 §3 makes for the Calibri these models declare does not land in the
    /// report a §8 assertion reads. What is sealed here is the layout stage's own entries.
    /// </remarks>
    private static Run Lay(Sheet sheet, params DefinedName[] names) =>
        Lay(sheet, TestSheets.Styles([TestSheets.Xf(), Middle()]), names);

    /// <summary>The same with a style table of the test's own.</summary>
    private static Run Lay(Sheet sheet, StyleTable styles, params DefinedName[] names)
    {
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        var model = new WorkbookModel(DateSystem.Date1900, [sheet], names, DocProps: null, WorkbookDetections.None);

        using var text = TextStage.Create();
        LayoutResult result = new LayoutEngine(new LayoutInputs(
            styles,
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            LayoutEngineRun.EngineVersion,
            new string('0', 64))).Layout(model, LayoutEngineRun.Options, builder);

        return new Run(PageOpIndex.Of(result.Ir), LayoutReport.Seal(builder), result.Ir.Pages.Count);
    }

    /// <summary>A sheet of uniform columns, with one of them optionally hidden.</summary>
    /// <param name="rows">Its rows.</param>
    /// <param name="columns">How many columns the <c>cols</c> span states a width for.</param>
    /// <param name="merges">Its merged ranges.</param>
    /// <param name="hiddenColumn">The 1-based column stated <c>hidden="1"</c>, or 0 for none.</param>
    /// <returns>The sheet.</returns>
    private static Sheet Of(
        IReadOnlyList<Row> rows,
        int columns,
        IReadOnlyList<CellRange>? merges = null,
        int hiddenColumn = 0) =>
        TestSheets.Of(
            rows,
            merges,
            hiddenColumn == 0
                ? [Span(1, columns, hidden: false)]
                : [
                    .. Spans(1, hiddenColumn - 1),
                    Span(hiddenColumn, hiddenColumn, hidden: true),
                    .. Spans(hiddenColumn + 1, columns),
                  ]);

    /// <summary>A <c>cols</c> span at the standing width, or nothing when the range is empty.</summary>
    private static IReadOnlyList<ColumnSpan> Spans(int min, int max) =>
        min > max ? [] : [Span(min, max, hidden: false)];

    private static ColumnSpan Span(int min, int max, bool hidden) =>
        new(min, max, PaginationFixtures.TenChars, hidden, CustomWidth: true, StyleXf: null, OutlineLevel: 0);

    /// <summary>A row stated <c>hidden="1"</c> — the shape <see cref="TestSheets.PlainRow"/> cannot state.</summary>
    private static Row HiddenRow(int index1, params Cell[] cells) =>
        new(index1, HeightPt: null, Hidden: true, CustomHeight: false, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, cells);

    /// <summary>An <c>xf</c> whose only claim is <c>vertical="center"</c> (§8.3).</summary>
    private static CellFormat Middle() => new(
        NumberFormatId: 0,
        FontId: 0,
        FillId: 0,
        BorderId: 0,
        CellAlignment.Default with { Vertical = VerticalAlignment.Center },
        CellProtection.Default,
        StyleXfId: 0);

    /// <summary>Print markup stating one manual row break and nothing else (§6.2).</summary>
    private static PrintSettings Breaks(int rowsAfter) => new(
        FitToPage: null,
        PageSetupRun.EmptyPageSetup,
        PrintOptions: null,
        PageMargins: null,
        HeaderFooter: null,
        [new PageBreak(Id: rowsAfter, Min: 0, Max: CellRef.MaxColumn - 1, Manual: true)],
        ColumnBreaks: []);

    /// <summary>Print markup stating <c>printOptions/@gridLines="1"</c> and nothing else (§7).</summary>
    private static PrintSettings Gridlined() => new(
        FitToPage: null,
        PageSetupRun.EmptyPageSetup,
        new PrintOptions(null, null, Gridlines: true, Headings: null),
        PageMargins: null,
        HeaderFooter: null,
        RowBreaks: [],
        ColumnBreaks: []);

    private static Row PlainRow(int index1, params Cell[] cells) => TestSheets.PlainRow(index1, cells);
}
