using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §7 over the paths its three sibling files do not reach — each one a clause the section or
/// the layer states and nothing else exercises.
/// </summary>
/// <remarks>
/// <para>
/// <c>GridlineLayerTests</c> drives <see cref="GridlineLayer"/> over one page of a grid that starts
/// at row 1 and column 1, with <see cref="NoCellFacets"/>; <c>GridlinesPrintFixtureTests</c> and
/// <c>GridColorFixtureTests</c> drive the whole engine over workbooks whose every sheet is one page
/// of the trimmed used range. Five clauses fall outside both:
/// </para>
/// <list type="number">
/// <item>
/// <b>Rule (a) says "incl. CF borders" in so many words</b>, and every existing arm passes
/// <see cref="NoCellFacets.Instance"/> — the fixed point that claims nothing — so no test
/// distinguishes a rule (a) that reads §9.3's decision from one that re-resolved §9.1 over the two
/// cells' own <c>xf</c>s. The seam is <see cref="ICellFacets"/>, and the arm below is the only place
/// a CF-declared edge reaches this layer.
/// </item>
/// <item>
/// <b>§7's body region has two readings and only one is exercised.</b> "The page slice of the
/// trimmed used range (auto) or of the full explicit print area": every sheet of
/// <c>LAY/gridlines-print</c> takes the first, and §4.1's areas are "never trimmed"
/// (<see cref="PrintRegions"/>), so an explicit area over a mostly-empty block is where the two
/// readings differ — and the difference is the whole clause.
/// </item>
/// <item>
/// <b>Every page asserted anywhere is its sheet's first and only one.</b> A second page's slice is a
/// sub-rectangle of the same area grid, so it is where a per-page index taken against the wrong
/// origin would show.
/// </item>
/// <item>
/// <b>The grid's first column need not be the slice's</b>, which is that index arithmetic on its own:
/// <see cref="GridlinePage"/> reads a metric by the grid's origin and keeps its per-boundary slots by
/// the slice's, and the two are only ever distinguishable when they differ.
/// </item>
/// <item>
/// <b>The headings flag is a decision <see cref="LayoutEngine"/> takes, not <see cref="PrintHeadings"/>.</b>
/// <c>PrintHeadingsTests</c> calls the reporter directly, so the branch that decides <em>whether</em>
/// to call it — §7's "whether or not any page exists", and §4.3's chartsheet, which has no resolved
/// setup to read the flag from — is asserted by nothing. It is a G1 criterion-2 honest flag, where a
/// missed occurrence is a run that printed a page short of a band and reported success.
/// </item>
/// <item>
/// <b>§7 writes "incl. CF borders" into rule (a) and nothing of the kind into rule (b)</b>, and the
/// asymmetry is the whole of <see cref="SheetFills"/>'s "no conditional formatting" paragraph. Item 1
/// above claims a CF <em>border</em>; nothing claims a CF <em>fill</em>, so nothing distinguishes a
/// rule (b) that reads FS-01 §6.2 alone from one wired to the same seam as rule (a).
/// </item>
/// <item>
/// <b>Nothing on the branch puts a merged range under a gridline</b> — FS-03 <b>OPEN-33</b>, whose
/// two halves are the reading that ships: §7 states no merge carve-out, so a range's interior edges
/// are gridlined where §8.9's mapping leaves them unpainted; and rule (b) is each member's own
/// effective format rather than §8.9's "the anchor's effective fill paints the whole union rect".
/// </item>
/// <item>
/// <b>Every sheet whose <c>F-LAY-gridlines</c> occurrence is counted anywhere has exactly one
/// page</b>, where "once per sheet" and "once per page" are the same number — so the granularity
/// <see cref="GridlineLayer.Report"/>'s remarks state ("a per-page or per-edge tally would be a large
/// number of entries carrying one bit") is asserted by nothing, and neither is its other half through
/// the engine: a sheet that asked and laid out no page records none.
/// </item>
/// </list>
/// </remarks>
public sealed class GridlineSeamCoverageTests
{
    /// <summary>Every column of the hand-built rigs, in points. Not 1 pt, so a coordinate cannot be an index.</summary>
    private const double ColumnPt = 10.0;

    /// <summary>Every row of the hand-built rigs, in points.</summary>
    private const double RowPt = 20.0;

    /// <summary>A sheet format with rows short enough that sixty of them paginate.</summary>
    private static readonly SheetFormat FifteenPointRows = new(
        DefaultRowHeightPt: 15.0,
        CustomHeight: false,
        BaseColumnWidth: null,
        DefaultColumnWidthChars: null,
        ZeroHeight: false);

    /// <summary>
    /// The engine's inputs over one run's FS-06 stage rather than a stage the class shares: §8
    /// resolves a face for every cell it draws and FS-08 §3 numbers a conversion's
    /// <c>IrFontId</c>s densely, so one carried across runs would number the second run's from where
    /// the first stopped.
    /// </summary>
    private static LayoutInputs Inputs(TextStage text) => new(
        Styles([Xf()]),
        MdwCalibrationTests.Font(requested: "Calibri", used: "Carlito"),
        11.0,
        text.Fonts,
        text.Shaper,
        ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate,
        "0.0.0",
        new string('0', 64));

    /// <summary>The one border style the merge arms declare; §9.1's rank does not enter §7's rule (a).</summary>
    private static readonly BorderEdge Thin = new(BorderStyle.Thin, Rgba.Black);

    /// <summary>A fill that paints, for the arms of rule (b) — <c>fills</c> slot 1 wherever it appears.</summary>
    private static readonly Fill Painting = new Fill.Pattern(PatternType.Solid, Rgba.FromRgb(0x00FF00), Rgba.White);

    /// <summary>
    /// The eight edges of the <c>B2:C3</c> merge's own perimeter, in the 4 × 4 block <see cref="Block"/>
    /// states: two top, two bottom, two left, two right.
    /// </summary>
    /// <remarks>
    /// Indices are load-bearing — <c>[0]</c> and <c>[4]</c> are the anchor cell's own top and left,
    /// which is what makes them the pair a fill on the anchor removes.
    /// </remarks>
    private static readonly Segment[] UnionPerimeter =
    [
        new(ColumnPt, RowPt, 2 * ColumnPt, RowPt),
        new(2 * ColumnPt, RowPt, 3 * ColumnPt, RowPt),
        new(ColumnPt, 3 * RowPt, 2 * ColumnPt, 3 * RowPt),
        new(2 * ColumnPt, 3 * RowPt, 3 * ColumnPt, 3 * RowPt),
        new(ColumnPt, RowPt, ColumnPt, 2 * RowPt),
        new(ColumnPt, 2 * RowPt, ColumnPt, 3 * RowPt),
        new(3 * ColumnPt, RowPt, 3 * ColumnPt, 2 * RowPt),
        new(3 * ColumnPt, 2 * RowPt, 3 * ColumnPt, 3 * RowPt),
    ];

    /// <summary>The four edges inside that merge — <c>[0]</c> and <c>[2]</c> being the anchor's own.</summary>
    private static readonly Segment[] UnionInterior =
    [
        new(ColumnPt, 2 * RowPt, 2 * ColumnPt, 2 * RowPt),
        new(2 * ColumnPt, 2 * RowPt, 3 * ColumnPt, 2 * RowPt),
        new(2 * ColumnPt, RowPt, 2 * ColumnPt, 2 * RowPt),
        new(2 * ColumnPt, 2 * RowPt, 2 * ColumnPt, 3 * RowPt),
    ];

    /// <summary>One <c>line</c> op reduced to its endpoints, for set arithmetic over an edge grid.</summary>
    private readonly record struct Segment(double X1, double Y1, double X2, double Y2);

    /// <summary>
    /// §7 rule (a) reaches a border no <c>xf</c> declares — the "incl. CF borders" half, through the
    /// seam §9.3 composes it on.
    /// </summary>
    /// <remarks>
    /// Both arms over one sheet and one style table: the same two plain cells, once with a facet
    /// source that claims <c>A1</c>'s right edge and once with the fixed point that claims nothing.
    /// A rule (a) that re-resolved §9.1 from the cells' own <c>xf</c>s would draw the middle boundary
    /// in both, because neither cell declares a border at all.
    /// </remarks>
    [Fact]
    public void A_border_only_conditional_formatting_declares_suppresses_its_edge()
    {
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0), Blank("B1", 0))]);
        StyleTable styles = Styles([Xf()]);
        var claimed = new ClaimsBorderRight(Ref("A1"), new BorderEdge(BorderStyle.Thin, Rgba.Black));

        // Without the claim: three boundaries, the middle one among them.
        Vertical(Draw(sheet, styles, Slice(1, 1, 1, 2), NoCellFacets.Instance))
            .ShouldBe([0.0, ColumnPt, 2 * ColumnPt]);

        // With it: §9.3 paints that edge, so §7 does not — and only that one.
        List<IrLineOp> ops = Draw(sheet, styles, Slice(1, 1, 1, 2), claimed);
        Vertical(ops).ShouldBe([0.0, 2 * ColumnPt]);
        ops.Count(static op => op.Y1 == op.Y2).ShouldBe(4);
    }

    /// <summary>
    /// §7's body region over an explicit print area is the <em>whole</em> area, not the trim inside it.
    /// </summary>
    /// <remarks>
    /// One cell at <c>C3</c> and an <c>_xlnm.Print_Area</c> of <c>A1:C3</c>. §4.2's trim is
    /// <c>C3:C3</c> and §4.1's area is never trimmed, so the two readings of "the page's body region"
    /// differ by six of the nine cells — and the same sheet with the name removed is the control arm,
    /// asserted in the same test so the difference cannot be read as a count that drifted.
    /// </remarks>
    [Fact]
    public void An_explicit_print_area_is_gridlined_whole_and_the_trim_inside_it_is_not_the_region()
    {
        Sheet sheet = Gridlined(Of([PlainRow(3, TestSheets.Text("C3", "x"))]) with { Format = FifteenPointRows });

        // Auto: §4.2's trimmed used range is C3:C3 — one cell, so 2 x 1 horizontal edges and 1 x 2
        // vertical ones.
        List<IrLineOp> trimmed = Gridlines(Layout(Model([], sheet)));
        trimmed.Count.ShouldBe(4);

        // Explicit: the full A1:C3, so 4 x 3 horizontal edges and 3 x 4 vertical ones.
        List<IrLineOp> whole = Gridlines(Layout(Model([PrintArea(sheet.Index, "A1", "C3")], sheet)));
        whole.Count(static op => op.Y1 == op.Y2).ShouldBe(12);
        whole.Count(static op => op.X1 == op.X2).ShouldBe(12);

        // Both blocks are placed at the page's body origin — §6.5 places the block, not the sheet —
        // so what the region decides is the block's extent, and the explicit one is three cells wide
        // and three tall where the trim is one and one. Stated as a ratio rather than in points
        // because the column's width is §2.3's absence path and this clause does not turn on it.
        whole.Select(static op => op.X1).Min().ShouldBe(50.4);
        whole.Select(static op => op.Y1).Min().ShouldBe(54.0);
        trimmed.Select(static op => op.X1).Min().ShouldBe(50.4);
        trimmed.Select(static op => op.Y1).Min().ShouldBe(54.0);

        double column = trimmed.Select(static op => op.X2).Max() - 50.4;
        column.ShouldBeGreaterThan(0.0);
        whole.Select(static op => op.X2).Max().ShouldBe(50.4 + (3 * column), tolerance: LayoutConstants.Eps);
        trimmed.Select(static op => op.Y2).Max().ShouldBe(54.0 + 15.0, tolerance: LayoutConstants.Eps);
        whole.Select(static op => op.Y2).Max().ShouldBe(54.0 + (3 * 15.0), tolerance: LayoutConstants.Eps);
    }

    /// <summary>Every page of a paginated sheet carries its own slice's grid, and none carries another's.</summary>
    /// <remarks>
    /// <para>
    /// The two invariants below hold for any split, so the assertion does not encode where §6.3 put
    /// the band boundary — which is a pagination fact and this layer's to be independent of. Sixty
    /// rows of one column partition into <c>P</c> pages: each page's horizontal grid is its own rows
    /// plus one, so the total is <c>60 + P</c>, and each row contributes its two vertical boundaries
    /// on exactly the one page it sits on, so that total is 120 whatever <c>P</c> is. A page that
    /// drew nothing, drew a neighbour's rows, or collected the whole sheet's grid on each page fails
    /// one or both.
    /// </para>
    /// <para>
    /// The counts alone cannot see <em>which</em> slice each page was collected against, because a
    /// slice reaches <see cref="GridlinePage"/> for two things only — its per-boundary slots and rule
    /// (b)'s scope — and on a one-column sheet with no fill both answer the same for every page. So
    /// the second arm fills the sheet's <em>last</em> row: the suppression lands on the last page, and
    /// a page collected against another page's slice puts that row outside its own scope and
    /// suppresses nothing.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_paginated_sheet_draws_each_pages_own_slice_and_places_it_at_that_pages_origin()
    {
        Sheet sheet = Gridlined(
            Of([.. Enumerable.Range(1, 60).Select(row => PlainRow(row, TestSheets.Text($"A{row}", "x")))]) with
            {
                Format = FifteenPointRows,
            });

        LayoutResult result = Layout(Model([], sheet));
        int pages = result.PageMaps.ShouldHaveSingleItem().PageCount;
        pages.ShouldBeGreaterThan(1, "the rig has to paginate for this to be about a second page at all");

        List<IrLineOp> all = Gridlines(result);
        all.Count(static op => op.Y1 == op.Y2).ShouldBe(60 + pages);
        all.Count(static op => op.X1 == op.X2).ShouldBe(60 * 2);

        // Every page's block is placed at its own body origin (§6.5), so the second page's grid
        // starts at the top of the body and not where the first page's left off.
        foreach (IrPage page in result.Ir.Pages)
        {
            List<IrLineOp> lines = [.. page.Ops.OfType<IrLineOp>()];
            lines.ShouldNotBeEmpty();
            lines.Select(static op => op.Y1).Min().ShouldBe(54.0);
            lines.Select(static op => op.X1).Min().ShouldBe(50.4);
        }

        // Rule (b) is scoped by the page's own slice, so a fill in the sheet's last row suppresses
        // that cell's four edges — on the last page, and against that page's scope.
        Sheet lastFilled = Gridlined(
            Of([.. Enumerable.Range(1, 60).Select(row => PlainRow(row, TestSheets.Text($"A{row}", "x", row == 60 ? 1 : 0)))]) with
            {
                Format = FifteenPointRows,
            });

        using var text = TextStage.Create();
        LayoutResult suppressed = new LayoutEngine(
                Inputs(text) with
                {
                    Styles = Styles(
                        [Xf(), Xf(fillId: 1)],
                        fills: [Fill.None, new Fill.Pattern(PatternType.Solid, Rgba.FromRgb(0x00FF00), Rgba.White)]),
                })
            .Layout(Model([], lastFilled), LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages));

        suppressed.PageMaps.ShouldHaveSingleItem().PageCount.ShouldBe(pages);
        Gridlines(suppressed).Count.ShouldBe(all.Count - 4);
        suppressed.Ir.Pages[^1].Ops.OfType<IrLineOp>().Count()
            .ShouldBe(result.Ir.Pages[^1].Ops.OfType<IrLineOp>().Count() - 4);
    }

    /// <summary>
    /// A metric is read by the grid's own first entry and a boundary slot by the slice's — the two
    /// origins <see cref="GridlinePage"/> keeps apart.
    /// </summary>
    /// <remarks>
    /// The grid covers columns 3–6 and the page's slice is 4–6, so the two origins differ by one.
    /// Column 5 is the hidden one and its cell is filled, which is FS-03 <b>OPEN-32</b>'s second half
    /// and here also the probe: a metric read at the slice's origin instead of the grid's answers for
    /// column 4, which has width, so the fill would suppress and the two boundaries either side of
    /// the hidden column would vanish. The counterfactual arm — the same fill on a column with width
    /// — is what says the suppression is alive and not merely absent.
    /// </remarks>
    [Fact]
    public void A_slice_that_starts_inside_the_area_grid_reads_each_metric_at_the_grids_own_origin()
    {
        Sheet sheet = Of([PlainRow(3, Blank("D3", 0), Blank("E3", 1), Blank("F3", 0)), PlainRow(4, Blank("D4", 0), Blank("E4", 0), Blank("F4", 0))]);
        StyleTable styles = Styles(
            [Xf(), Xf(fillId: 1)],
            fills: [Fill.None, new Fill.Pattern(PatternType.Solid, Rgba.FromRgb(0x00FF00), Rgba.White)]);

        // Columns 3..6 with 5 hidden; the page is 4..6, so the grid's origin is one left of the slice's.
        List<IrLineOp> ops = Draw(
            sheet,
            styles,
            Slice(3, 4, 4, 6),
            NoCellFacets.Instance,
            OffsetGrid(hiddenColumn: 5));

        // Three edge-rows over the two columns that have width, and four boundaries over both rows:
        // the hidden column's fill paints nothing, so it suppresses nothing.
        ops.Where(static op => op.Y1 == op.Y2).Select(static op => (op.X1, op.X2))
            .ShouldBe(
            [
                (0.0, ColumnPt), (ColumnPt, 2 * ColumnPt),
                (0.0, ColumnPt), (ColumnPt, 2 * ColumnPt),
                (0.0, ColumnPt), (ColumnPt, 2 * ColumnPt),
            ]);
        Vertical(ops).ShouldBe(
        [
            0.0, 0.0,
            ColumnPt, ColumnPt,
            ColumnPt, ColumnPt,
            2 * ColumnPt, 2 * ColumnPt,
        ]);

        // The counterfactual: give column 5 its width back and the same fill takes row 3's two
        // boundaries beside it, leaving row 4's.
        List<IrLineOp> visible = Draw(
            sheet,
            styles,
            Slice(3, 4, 4, 6),
            NoCellFacets.Instance,
            OffsetGrid(hiddenColumn: null));

        visible.Where(static op => op.X1 == op.X2 && op.Y1 == 0.0).Select(static op => op.X1)
            .ShouldBe([0.0, 3 * ColumnPt]);
        visible.Where(static op => op.X1 == op.X2 && op.Y1 == RowPt).Select(static op => op.X1)
            .ShouldBe([0.0, ColumnPt, 2 * ColumnPt, 3 * ColumnPt]);
    }

    /// <summary>
    /// §7's headings flag is earned by a worksheet that asked and printed nothing, and by no
    /// chartsheet.
    /// </summary>
    /// <remarks>
    /// Three sheets in one run, because the claim is about which of them the flag reaches. The
    /// worksheet with no significant cell lays out no page (§4.2) and still asked for the band; the
    /// chartsheet never reaches §5 (§4.3) and so has no resolved setup to have asked with; the
    /// printing worksheet is the arm that says the run is otherwise working. One occurrence, two
    /// locations, and the sheet that has no page among them.
    /// </remarks>
    [Fact]
    public void A_worksheet_that_prints_no_page_still_earns_the_headings_flag_and_a_chartsheet_never_does()
    {
        Sheet empty = Headings(Of(name: "Empty", index: 0));
        Sheet chart = Headings(Of(kind: SheetKind.Chartsheet, name: "Chart", index: 1));
        Sheet printing = Headings(Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Printing", index: 2));

        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create();
        LayoutResult result = new LayoutEngine(Inputs(text))
            .Layout(Model([], empty, chart, printing), LayoutEngineRun.Options, builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        result.PageMaps.Select(static map => (map.SheetName, map.PageCount))
            .ShouldBe([("Empty", 0), ("Chart", 0), ("Printing", 1)]);

        FeatureEntry headings = report.Feature(Features.F_LAY_Headings, FeatureStatus.Unsupported).ShouldNotBeNull();
        headings.Count.ShouldBe(2);
        headings.Locations.ShouldBe([ReportLocation.ForSheet("Empty"), ReportLocation.ForSheet("Printing")]);

        report.Warnings(LayoutWarnings.HeadingsNotSupported).Select(static warning => warning.Location!.Sheet)
            .ShouldBe(["Empty", "Printing"], ignoreOrder: true);

        // What the pair is for: §7's "exit code path 2 per FS-10", reached by this run's own report
        // rather than by a builder holding one hand-made occurrence. FS-09 §4 turns it on the
        // occurrence and not on the warning's severity, which is `warn`.
        report.Result.ExitCode.ShouldBe(2);
        report.Warnings(LayoutWarnings.HeadingsNotSupported)
            .ShouldAllBe(warning => warning.Severity == WarningSeverity.Warn);
    }

    /// <summary>Repeated title columns move the grid's origin exactly as repeated title rows do.</summary>
    /// <remarks>
    /// The x half of FS-03 <b>OPEN-30</b>: §12's body layers are scoped to the page slice and
    /// <see cref="PageSlice"/> excludes the band a page repeats, so the band's reserved extent is left
    /// empty on both axes. <c>GridlineLayerTests</c> asserts the y half.
    /// </remarks>
    [Fact]
    public void The_repeated_title_columns_extent_is_left_empty()
    {
        Sheet sheet = Of([PlainRow(1, Blank("C1", 0))]);
        PagePlacement page = Slice(1, 1, 3, 3, titleCols: true);

        List<IrLineOp> ops = Draw(
            sheet,
            Styles([Xf()]),
            page,
            NoCellFacets.Instance,
            UniformGrid(rows: 1, columns: 3),
            titleWidthPt: 2 * ColumnPt);

        ops.ShouldNotBeEmpty();
        ops.Select(static op => op.X1).Min().ShouldBe(2 * ColumnPt);
    }

    /// <summary>A fill only a conditional format declares suppresses no edge — §7 gives rule (b) no CF clause.</summary>
    /// <remarks>
    /// One source claims both facets on <c>A1</c>, because the claim that <em>does</em> take an edge
    /// is the control for the claim that must not: a facets source nothing consulted would leave
    /// every edge drawn and satisfy the fill half vacuously. §7 writes "incl. CF borders" into rule
    /// (a) alone, and <see cref="SheetFills"/> reads FS-01 §6.2's effective format, where a
    /// <c>dxf</c> never appears — FS-04's own fills are §12's <em>layer 4</em>, painted over layer 2
    /// either way. A rule (b) wired to the same seam as rule (a) takes all four of <c>A1</c>'s edges
    /// here instead of the one.
    /// </remarks>
    [Fact]
    public void A_fill_only_conditional_formatting_declares_suppresses_no_edge()
    {
        Sheet sheet = Of([PlainRow(1, Blank("A1", 0), Blank("B1", 0))]);
        StyleTable styles = Styles([Xf()]);
        var claimed = new ClaimsBorderRightAndFill(Ref("A1"), Thin, Painting);

        List<IrLineOp> ops = Draw(sheet, styles, Slice(1, 1, 1, 2), claimed);

        // The border claim took the middle boundary and the fill claim took nothing: A1's other
        // three edges are all still drawn, and its two horizontal ones are the pair a fill would
        // have removed first.
        Vertical(ops).ShouldBe([0.0, 2 * ColumnPt]);
        ops.Where(static op => op.Y1 == op.Y2).Select(static op => (op.X1, op.Y1))
            .ShouldBe([(0.0, 0.0), (ColumnPt, 0.0), (0.0, RowPt), (ColumnPt, RowPt)]);

        // The counterfactual, without which the four assertions above pass for a rule (b) that had
        // stopped firing altogether: the same fill on A1's own xf, where FS-01 §6.2 does reach it,
        // takes all four of its edges.
        List<IrLineOp> declared = Draw(
            Of([PlainRow(1, Blank("A1", 1), Blank("B1", 0))]),
            Styles([Xf(), Xf(fillId: 1)], fills: [Fill.None, Painting]),
            Slice(1, 1, 1, 2),
            NoCellFacets.Instance);

        Vertical(declared).ShouldBe([2 * ColumnPt]);
        declared.Where(static op => op.Y1 == op.Y2).Select(static op => (op.X1, op.Y1))
            .ShouldBe([(ColumnPt, 0.0), (ColumnPt, RowPt)]);
    }

    /// <summary>
    /// FS-03 <b>OPEN-33</b> half (i): a merged range's interior edges are gridlined, and the same
    /// declaration unmerged paints over two of them.
    /// </summary>
    /// <remarks>
    /// §7 draws "on every interior and boundary cell edge of the page's body region" and states no
    /// merge carve-out, so the interior of a merged range is gridlined like any other block. What
    /// makes that a claim rather than an absence is §8.9's mapping, which this test drives both ways
    /// over one declaration: merged, the anchor's four borders become the <em>union's</em> perimeter
    /// and the interior edges declare nothing, so §7 draws them; unmerged, the same four borders are
    /// the anchor cell's own and two of them are those very interior edges, so §7 does not. A
    /// <see cref="GridlinePage"/> that had grown a merge sweep of its own would leave the four
    /// interior edges out of both arms.
    /// </remarks>
    [Fact]
    public void A_merged_ranges_interior_is_gridlined_where_the_same_declaration_unmerged_paints_over_it()
    {
        StyleTable styles = Styles(
            [Xf(), Xf(borderId: 1)],
            borders:
            [
                BorderRecord.None,
                BorderRecord.None with
                {
                    Left = Thin,
                    Right = Thin,
                    Top = Thin,
                    Bottom = Thin,
                },
            ]);

        HashSet<Segment> merged =
            [.. Geometry(Draw(Of(Block(anchor: 1), merges: [Range("B2", "C3")]), styles, Slice(1, 4, 1, 4), NoCellFacets.Instance))];

        // 5 x 4 horizontal edges and 4 x 5 vertical ones, less the eight the union's perimeter takes.
        merged.Count.ShouldBe(40 - 8);
        foreach (Segment edge in UnionPerimeter)
        {
            merged.ShouldNotContain(edge);
        }

        foreach (Segment edge in UnionInterior)
        {
            merged.ShouldContain(edge);
        }

        // The same four borders on a cell that is not an anchor: they are B2's own edges, so two of
        // them are interior edges of the range that is no longer there, and those two are painted.
        HashSet<Segment> apart =
            [.. Geometry(Draw(Of(Block(anchor: 1)), styles, Slice(1, 4, 1, 4), NoCellFacets.Instance))];

        apart.Count.ShouldBe(40 - 4);
        apart.ShouldNotContain(UnionInterior[0]);
        apart.ShouldNotContain(UnionInterior[2]);
        apart.ShouldContain(UnionInterior[1]);
        apart.ShouldContain(UnionInterior[3]);
    }

    /// <summary>
    /// FS-03 <b>OPEN-33</b> half (ii): rule (b) reads a merge member's own effective fill, not the
    /// anchor's.
    /// </summary>
    /// <remarks>
    /// §8.9's "the anchor's effective fill paints the whole union rect" is a statement about what
    /// layer 3 <em>paints</em>; §7 asks what a cell <em>has</em>, and FS-01 §6.2 answers that per
    /// cell (<see cref="SheetFills"/>). So a fill on the anchor's own <c>@s</c>, with the three other
    /// members left at the plain <c>xf</c>, removes the anchor cell's four edges and no more — where
    /// the union reading would remove all twelve edges of the four members, the range's own perimeter
    /// among them.
    /// </remarks>
    [Fact]
    public void Rule_b_reads_a_merge_members_own_effective_fill_and_not_the_anchors()
    {
        StyleTable styles = Styles([Xf(), Xf(fillId: 1)], fills: [Fill.None, Painting]);

        HashSet<Segment> drawn =
            [.. Geometry(Draw(Of(Block(anchor: 1), merges: [Range("B2", "C3")]), styles, Slice(1, 4, 1, 4), NoCellFacets.Instance))];

        drawn.Count.ShouldBe(40 - 4);

        // B2's own four: its top and left are two of the union's perimeter, its bottom and right two
        // of the union's interior.
        Segment[] anchorEdges = [UnionPerimeter[0], UnionPerimeter[4], UnionInterior[0], UnionInterior[2]];
        foreach (Segment edge in anchorEdges)
        {
            drawn.ShouldNotContain(edge);
        }

        // The other eight of the twelve edges the four members have between them are drawn, so the
        // union rect is not what was asked about — the range's own perimeter survives its anchor's fill.
        Segment[] others = [.. UnionPerimeter.Concat(UnionInterior).Except(anchorEdges)];
        others.Length.ShouldBe(8);
        foreach (Segment edge in others)
        {
            drawn.ShouldContain(edge);
        }

        // The counterfactual, and the shape §8.9's union reading would have produced from the anchor
        // alone: the same fill on all four members takes all twelve of their edges. Without it, "the
        // other eight are drawn" is also what a rule (b) that had stopped reading fills would say.
        HashSet<Segment> every =
            [.. Geometry(Draw(Of(Block(anchor: 1, members: 1), merges: [Range("B2", "C3")]), styles, Slice(1, 4, 1, 4), NoCellFacets.Instance))];

        every.Count.ShouldBe(40 - 12);
        foreach (Segment edge in others)
        {
            every.ShouldNotContain(edge);
        }
    }

    /// <summary>
    /// One <c>F-LAY-gridlines</c> occurrence per sheet that laid out a page — not one per page, and
    /// none at all for a sheet that laid out none.
    /// </summary>
    /// <remarks>
    /// Every arm that counts this entry anywhere else is a sheet of exactly one page, where "once per
    /// sheet" and "once per page" are the same number. Sixty rows paginate, so they are not, and a
    /// record written where the pages are counted rather than after the last of them reports this
    /// sheet <c>P</c> times. The second sheet is the layer's other gate through the engine rather
    /// than through a bare <see cref="GridlineLayer.Report"/> call: it asked for gridlines and §4.2
    /// gave it no page, so there was no page for the request to be honoured on, and the entry's
    /// locations are where that shows.
    /// </remarks>
    [Fact]
    public void A_paginating_sheet_records_one_occurrence_and_a_sheet_with_no_page_records_none()
    {
        Sheet paged = Gridlined(
            Of([.. Enumerable.Range(1, 60).Select(row => PlainRow(row, TestSheets.Text($"A{row}", "x")))]) with
            {
                Format = FifteenPointRows,
            });
        Sheet empty = Gridlined(Of(name: "Empty", index: 1));

        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create();
        LayoutResult result = new LayoutEngine(Inputs(text))
            .Layout(Model([], paged, empty), LayoutEngineRun.Options, builder);

        result.PageMaps.Select(static map => map.SheetName).ShouldBe(["Sheet1", "Empty"]);
        result.PageMaps[0].PageCount
            .ShouldBeGreaterThan(1, "the rig has to paginate for this to be about a second page at all");
        result.PageMaps[1].PageCount.ShouldBe(0);

        FeatureEntry gridlines = LayoutReport.Seal(builder)
            .Feature(Features.F_LAY_Gridlines, FeatureStatus.Rendered).ShouldNotBeNull();
        gridlines.Count.ShouldBe(1);
        gridlines.Locations.ShouldBe([ReportLocation.ForSheet("Sheet1")]);
    }

    /// <summary>An <see cref="ICellFacets"/> that claims one cell's right edge — §7 rule (a)'s CF arm.</summary>
    private sealed class ClaimsBorderRight(CellRef cell, BorderEdge edge) : ICellFacets
    {
        public CfResolvedFacets For(Sheet sheet, CellRef at)
        {
            ArgumentNullException.ThrowIfNull(sheet);
            if (at != cell)
            {
                return CfResolvedFacets.None;
            }

            CfRule rule = MatchingRule();
            DxfRecord dxf = DxfRecord.None with { Border = DxfBorder.None with { Right = edge } };
            return new CfResolvedFacets(
                [rule],
                [new CfFacetClaim(CfFacet.BorderRight, rule, dxf)],
                DataBar: null,
                Icon: null,
                SuppressTextOps: false);
        }
    }

    /// <summary>
    /// An <see cref="ICellFacets"/> that claims one cell's right edge <em>and</em> its fill — §7's
    /// rule (a) beside a rule (b) that has no such clause.
    /// </summary>
    /// <remarks>
    /// One rule claiming two facets rather than two sources, so that the arm which must suppress and
    /// the arm which must not are the same object consulted in the same call: a source
    /// <see cref="SheetBorders"/> never reached would answer both halves at once and say nothing.
    /// </remarks>
    private sealed class ClaimsBorderRightAndFill(CellRef cell, BorderEdge edge, Fill fill) : ICellFacets
    {
        public CfResolvedFacets For(Sheet sheet, CellRef at)
        {
            ArgumentNullException.ThrowIfNull(sheet);
            if (at != cell)
            {
                return CfResolvedFacets.None;
            }

            CfRule rule = MatchingRule();
            return new CfResolvedFacets(
                [rule],
                [
                    new CfFacetClaim(
                        CfFacet.BorderRight,
                        rule,
                        DxfRecord.None with { Border = DxfBorder.None with { Right = edge } }),
                    new CfFacetClaim(CfFacet.Fill, rule, DxfRecord.None with { Fill = fill }),
                ],
                DataBar: null,
                Icon: null,
                SuppressTextOps: false);
        }
    }

    /// <summary>A rule that matched, for a claim whose only interesting member is its <c>dxf</c>.</summary>
    private static CfRule MatchingRule() => new(
        Priority: 1,
        CfRuleType.NotContainsBlanks,
        StopIfTrue: false,
        DxfId: 0,
        Ranges: [],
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
        TwinId: null);

    /// <summary>A 4 × 4 block of plain cells with one <c>xf</c> on <c>B2</c>, the merge's anchor.</summary>
    /// <param name="anchor">The <c>xf</c> index <c>B2</c> carries.</param>
    /// <param name="members">The index the other three members of <c>B2:C3</c> carry.</param>
    /// <remarks>
    /// At <c>members = 0</c> the three non-anchor cells stay plain, which is what separates the two
    /// readings of rule (b): a range formatted through the Excel UI carries the anchor's <c>@s</c> on
    /// every member (FS-03 <b>OPEN-29</b>'s note) and answers the same either way, so the shape that
    /// distinguishes them is the one where it does not. The other setting is that same UI-authored
    /// range, and the counterfactual for it.
    /// </remarks>
    private static IReadOnlyList<Row> Block(int anchor, int members = 0) =>
    [
        PlainRow(1, Blank("A1", 0), Blank("B1", 0), Blank("C1", 0), Blank("D1", 0)),
        PlainRow(2, Blank("A2", 0), Blank("B2", anchor), Blank("C2", members), Blank("D2", 0)),
        PlainRow(3, Blank("A3", 0), Blank("B3", members), Blank("C3", members), Blank("D3", 0)),
        PlainRow(4, Blank("A4", 0), Blank("B4", 0), Blank("C4", 0), Blank("D4", 0)),
    ];

    /// <summary>Every op reduced to its endpoints.</summary>
    private static IEnumerable<Segment> Geometry(IEnumerable<IrLineOp> ops) =>
        ops.Select(static op => new Segment(op.X1, op.Y1, op.X2, op.Y2));

    /// <summary>The x of every vertical op, in emission order.</summary>
    private static IReadOnlyList<double> Vertical(IEnumerable<IrLineOp> ops) =>
        [.. ops.Where(static op => op.X1 == op.X2).Select(static op => op.X1)];

    /// <summary>The sheet with <c>printOptions/@gridLines="1"</c> and nothing else stated.</summary>
    private static Sheet Gridlined(Sheet sheet) => sheet with
    {
        Print = new PrintSettings(
            FitToPage: null,
            PageSetupRun.EmptyPageSetup,
            new PrintOptions(null, null, Gridlines: true, Headings: null),
            PageMargins: null,
            HeaderFooter: null,
            RowBreaks: [],
            ColumnBreaks: []),
    };

    /// <summary>The sheet with <c>printOptions/@headings="1"</c> and no <c>@gridLines</c>.</summary>
    private static Sheet Headings(Sheet sheet) => sheet with
    {
        Print = new PrintSettings(
            FitToPage: null,
            PageSetupRun.EmptyPageSetup,
            new PrintOptions(null, null, Gridlines: null, Headings: true),
            PageMargins: null,
            HeaderFooter: null,
            RowBreaks: [],
            ColumnBreaks: []),
    };

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> over one rectangle, as FS-01 §4.6 resolves it.</summary>
    private static DefinedName PrintArea(int sheetIndex, string from, string to) => new(
        DefinedName.PrintArea,
        sheetIndex,
        $"Sheet1!${from[0]}${from[1..]}:${to[0]}${to[1..]}",
        [new NameArea("Sheet1", NameAreaKind.Rectangle, Range(from, to))]);

    /// <summary>Every <c>line</c> op of every page of a run, in page order.</summary>
    private static List<IrLineOp> Gridlines(LayoutResult result) =>
        [.. result.Ir.Pages.SelectMany(static page => page.Ops.OfType<IrLineOp>())];

    private static LayoutResult Layout(WorkbookModel model)
    {
        using var text = TextStage.Create();
        return new LayoutEngine(Inputs(text)).Layout(model, LayoutEngineRun.Options, new ReportBuilder(LayoutEngineRun.Messages));
    }

    private static WorkbookModel Model(IReadOnlyList<DefinedName> names, params Sheet[] sheets) =>
        new(DateSystem.Date1900, sheets, names, DocProps: null, WorkbookDetections.None);

    /// <summary>
    /// One page's §12 layer-2 ops, produced the way <see cref="LayoutEngine"/> produces them —
    /// through §9.3's walk, because §7's rule (a) is that walk's decision.
    /// </summary>
    private static List<IrLineOp> Draw(
        Sheet sheet,
        StyleTable styles,
        PagePlacement page,
        ICellFacets facets,
        SheetGrid? grid = null,
        double titleWidthPt = 0.0)
    {
        SheetGrid metrics = grid ?? UniformGrid(page.Slice.R2, page.Slice.C2);
        GridlinePage collected = new GridlineLayer(sheet, styles, print: true, MergeIndex.Empty).Page(metrics, page.Slice);

        new BorderLayer(sheet, styles, facets).Page(metrics, page, titleWidthPt, titleHeightPt: 0.0, collected);

        return [.. collected.Ops.Cast<IrLineOp>()];
    }

    /// <summary>A grid of uniform rows and columns, indexed from 1.</summary>
    private static SheetGrid UniformGrid(int rows, int columns) => new(
        [.. Enumerable.Range(1, columns).Select(index => new ColMetric(index, ColumnPt, Hidden: false))],
        [.. Enumerable.Range(1, rows).Select(index => new RowMetric(index, RowPt, Hidden: false, AutoGrown: false))],
        ColumnPt,
        RowPt,
        MdwPx: 7);

    /// <summary>Rows 3–4 and columns 3–6, so a slice at 4–6 has an origin the grid does not share.</summary>
    private static SheetGrid OffsetGrid(int? hiddenColumn) => new(
        [
            .. Enumerable.Range(3, 4).Select(index => new ColMetric(
                index,
                index == hiddenColumn ? 0.0 : ColumnPt,
                index == hiddenColumn)),
        ],
        [.. Enumerable.Range(3, 2).Select(index => new RowMetric(index, RowPt, Hidden: false, AutoGrown: false))],
        ColumnPt,
        RowPt,
        MdwPx: 7);

    /// <summary>A page over one rectangle of the grid.</summary>
    private static PagePlacement Slice(int r1, int r2, int c1, int c2, bool titleCols = false) => new(
        new PageSlice(AreaIndex: 0, RowBand: 0, ColStrip: 0, r1, r2, c1, c2, TitleRows: false, titleCols),
        ScaleFactor: 1.0,
        BlockWidthPt: 0.0,
        BlockHeightPt: 0.0,
        OriginXPt: 0.0,
        OriginYPt: 0.0);
}
