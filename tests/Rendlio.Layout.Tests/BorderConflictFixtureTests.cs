using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/border-conflict</c> — FS-03 §9.1 and §9.3 over one committed workbook: the
/// 14 × 14 conflict grid, every shared edge drawn once with the rank table's winner.
/// </summary>
/// <remarks>
/// <para>
/// <b>The oracle is hand-written here and read out of FS-03 in <see cref="BorderPrecedenceTests"/>,
/// and neither reads the other.</b> This class declares the rank of each of the fourteen tokens
/// from §9.1's table by hand and derives every expected segment from that map plus the fixture's
/// own stated geometry, so the comparison is double entry rather than a tautology: an implementation
/// that reordered the table, that took the wrong side of a tie, or that failed to coalesce would
/// disagree with a list nothing in <c>src/</c> produced.
/// </para>
/// <para>
/// <b>What the golden adds on top.</b> <see cref="BorderFixtureRegeneration"/> pins every byte of
/// the canonical IR, which is where the op <em>order</em> (§9.3's own listing), the dash arrays and
/// the exact coordinates live. The assertions here are the ones a byte-comparison cannot explain:
/// which cell won each edge and why, and that each edge is drawn exactly once per page it belongs
/// to.
/// </para>
/// </remarks>
public sealed class BorderConflictFixtureTests
{
    private const string Fixture = BorderFixtures.BorderConflict;

    /// <summary>The page x of the content block's left edge: A4's Normal left margin, 0.7 in.</summary>
    private const double OriginXPt = 50.4;

    /// <summary>The page y of the content block's top edge: A4's Normal top margin, 0.75 in.</summary>
    private const double OriginYPt = 54.0;

    /// <summary>
    /// FS-03 §9.1's rank per <c>ST_BorderStyle</c> token, transcribed from the section's table.
    /// </summary>
    /// <remarks>
    /// Hand-written from the document, never read back from <see cref="BorderPrecedence"/>: a test
    /// that asked the implementation for the order it is checking would pass whatever the order was.
    /// <see cref="BorderPrecedenceTests"/> is the other half — it holds this table to FS-03's own
    /// markdown — so between them a rank has to agree with the document and with a human's reading
    /// of it.
    /// </remarks>
    private static readonly Dictionary<string, int> Ranks = new(StringComparer.Ordinal)
    {
        ["double"] = 13,
        ["thick"] = 12,
        ["medium"] = 11,
        ["slantDashDot"] = 10,
        ["mediumDashed"] = 9,
        ["mediumDashDot"] = 8,
        ["mediumDashDotDot"] = 7,
        ["thin"] = 6,
        ["dashed"] = 5,
        ["dashDot"] = 4,
        ["dashDotDot"] = 3,
        ["dotted"] = 2,
        ["hair"] = 1,
        ["none"] = 0,
    };

    /// <summary>One expected stroke on one vertical boundary: a colour and a row span.</summary>
    /// <param name="Rgba">The winning colour, as FS-08 §4 packs it.</param>
    /// <param name="FirstRow">First 1-based grid row the run covers.</param>
    /// <param name="LastRow">Last 1-based grid row the run covers.</param>
    private sealed record Expected(uint Rgba, int FirstRow, int LastRow);

    [Fact]
    public void The_sheet_is_two_strips_of_one_band_and_the_strip_boundary_falls_between_J_and_K()
    {
        // The premise every assertion below stands on, stated rather than assumed: ten 48-pt columns
        // are 480 pt inside A4 portrait's 494.48 and eleven would be 528, so the fifteen columns are
        // two strips and the boundary between them is a shared edge §9.3 step 5 draws twice.
        (FirstStripWidthPt <= BorderFixtures.PrintableWidthPt).ShouldBeTrue();
        (FirstStripWidthPt + BorderFixtures.ColumnWidthPt > BorderFixtures.PrintableWidthPt).ShouldBeTrue();

        SheetPages pages = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), BorderFixtures.SheetName);
        AreaPages area = pages.Areas.ShouldHaveSingleItem();

        area.Area.ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(BorderFixtures.Rows, BorderFixtures.Columns)));
        area.Pages.Select(static page => (page.Slice.C1, page.Slice.C2, page.Slice.R1, page.Slice.R2)).ShouldBe(
        [
            (1, BorderFixtures.FirstStripLastColumn, 1, BorderFixtures.Rows),
            (BorderFixtures.FirstStripLastColumn + 1, BorderFixtures.Columns, 1, BorderFixtures.Rows),
        ]);
    }

    [Fact]
    public void Every_op_inside_the_body_clip_is_a_vertical_border_line()
    {
        // No cell declares a top or a bottom, so §9.3 step 1's horizontal edge grid is empty and the
        // whole layer is the vertical one. Said outright because it is what makes the golden's shape
        // interpretable — a horizontal op appearing here would mean an edge was gathered from the
        // wrong side.
        foreach (IrPage page in LayoutEngineRun.Layout(Fixture).Result.Ir.Pages)
        {
            IReadOnlyList<IrOp> body = Body(page);
            body.ShouldAllBe(op => op is IrLineOp);

            foreach (IrLineOp line in body.Cast<IrLineOp>())
            {
                line.Y2.ShouldBeGreaterThan(line.Y1, "a vertical run goes down the page");
                line.X1.ShouldBe(line.X2, tolerance: 1e-9);
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Each_page_draws_exactly_the_strokes_section_9_1_picks_for_its_own_boundaries(int page)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        PageSlice slice = LayoutEngineRun.Paginate(run.Parse, BorderFixtures.SheetName)
            .Pages.ElementAt(page).Slice;

        // Every boundary the page's vertical edge grid holds: §9.3 step 1's `c2−c1+2` of them, from
        // the left of its first column to the right of its last.
        List<(int Boundary, Expected Run)> expected = [];
        for (int boundary = slice.C1 - 1; boundary <= slice.C2; boundary++)
        {
            expected.AddRange(Runs(boundary).Select(stroke => (boundary, stroke)));
        }

        // Actual: the page's line ops, keyed back to a boundary by their x, with their row span read
        // off the fixture's own 15-pt rows.
        List<(int Boundary, Expected Run)> actual = [];
        foreach (IrLineOp line in Body(run.Result.Ir.Pages[page]).Cast<IrLineOp>())
        {
            // A `double` draws two lines at ±0.75 pt; both belong to the boundary in the middle.
            double centre = Snap(line.X1, OriginXPt, BorderFixtures.ColumnWidthPt);
            int boundary = (int)Math.Round((centre - OriginXPt) / BorderFixtures.ColumnWidthPt) + slice.C1 - 1;
            int firstRow = (int)Math.Round((line.Y1 - OriginYPt) / BorderFixtures.DefaultRowHeightPt) + 1;
            int lastRow = (int)Math.Round((line.Y2 - OriginYPt) / BorderFixtures.DefaultRowHeightPt);
            actual.Add((boundary, new Expected(line.Rgba, firstRow, lastRow)));
        }

        // Distinct, because `double` contributes its segment twice and the claim here is about the
        // set of strokes rather than about the op count — which the golden pins byte for byte.
        actual.Distinct().Order(Comparer<(int, Expected)>.Create(Compare)).ShouldBe(
            expected.Distinct().Order(Comparer<(int, Expected)>.Create(Compare)));
    }

    [Fact]
    public void The_strip_boundary_edge_is_drawn_on_both_pages_with_the_same_strokes()
    {
        // §9.3 step 5: "an edge on a strip boundary is drawn on both adjacent pages (each page shows
        // the full boundary of its cells)". The winner is computed from the sheet's two cells, so the
        // two pages have to agree about the stroke and differ only in where it lands.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        // On page 1 the boundary is the right edge of its last column; on page 2 the left edge of
        // its first, which is the body origin.
        (uint Rgba, double WidthPt, double Y1, double Y2)[] first = Strokes(run, 0, OriginXPt + FirstStripWidthPt);
        (uint Rgba, double WidthPt, double Y1, double Y2)[] second = Strokes(run, 1, OriginXPt);

        first.ShouldNotBeEmpty();
        second.ShouldBe(first, "the two pages differ only in where the boundary lands");

        // And the strokes are the ones §9.1 picks for that boundary — a `double` contributing its
        // two lines at one span, which is why the set is compared and not the op sequence.
        second.Select(static stroke => (stroke.Rgba, stroke.Y1, stroke.Y2)).Distinct().ShouldBe(
            Runs(BorderFixtures.FirstStripLastColumn).Select(static stroke => (
                stroke.Rgba,
                OriginYPt + ((stroke.FirstRow - 1) * BorderFixtures.DefaultRowHeightPt),
                OriginYPt + (stroke.LastRow * BorderFixtures.DefaultRowHeightPt))));
    }

    [Fact]
    public void The_slanted_borders_are_recorded_per_cell_and_the_faithful_ones_once_for_the_sheet()
    {
        // §9.2's approximation, at the granularity the section states it — "per occurrence" — with
        // the sheet-level `rendered` beside it for the thirteen styles that are reproduced.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Warnings.ShouldBeEmpty("§9 defines no W3xxx row");

        FeatureEntry rendered = run.Feature(Features.F_LAY_Borders, FeatureStatus.Rendered);
        rendered.Count.ShouldBe(1);
        rendered.Locations.ShouldBe([ReportLocation.ForSheet(BorderFixtures.SheetName)]);
        rendered.Detail.ShouldBeNull();

        // Every cell whose declaration won an edge drawn with the dashDot array in slantDashDot's
        // place, computed from the hand-written rank map: the eleven boundaries the slanted row wins
        // plus the trailing one, and the ten rows the slanted column wins.
        CellRef[] slanted = SlantedCells();
        slanted.Length.ShouldBe(22);

        FeatureEntry approximated = run.Feature(Features.F_LAY_Borders, FeatureStatus.Approximated);
        approximated.Count.ShouldBe(slanted.Length);
        approximated.Detail.ShouldBe(BorderLayer.SlantDashDotDetail);

        // FS-09 §6 keeps twenty locations and flags the rest; the twenty kept are the first twenty
        // recorded, which BorderLayer records in ascending (row, column) order.
        approximated.LocationsTruncated.ShouldBeTrue();
        approximated.Locations.Count.ShouldBe(ReportBuilder.MaxLocations);
        approximated.Locations.ShouldBe(
            slanted.Take(ReportBuilder.MaxLocations)
                .Select(static cell => ReportLocation.ForCell(BorderFixtures.SheetName, cell.ToA1()))
                .Order(ReportLocationComparer.Instance));
    }

    [Fact]
    public void Two_runs_over_the_same_bytes_produce_byte_identical_IR()
    {
        // FS-00 §3 R4 and FS-03 §1: the IR is a pure function of (model, options). The `--deterministic`
        // double-run diff, at the one layer that has an emission order to get wrong.
        LayoutEngineRun.Layout(Fixture).Canonical.ShouldBe(LayoutEngineRun.Layout(Fixture).Canonical);
    }

    /// <summary>
    /// The strokes the fixture's grid puts on one interior boundary, coalesced — the expectation,
    /// derived from <see cref="Ranks"/> and the grid's layout and from nothing in <c>src/</c>.
    /// </summary>
    /// <param name="boundary">
    /// The 1-based column the boundary sits to the right of; <c>0</c> is the left edge of column 1.
    /// </param>
    private static List<Expected> Runs(int boundary)
    {
        List<Expected> runs = [];
        uint? open = null;
        int start = 0;

        for (int row = 1; row <= BorderFixtures.Rows; row++)
        {
            // The left cell declares its row's style in a red; the right cell declares the previous
            // column's style in a blue. Outside the grid neither exists.
            int left = boundary >= 1 ? row : 0;
            int right = boundary >= 1 && boundary < BorderFixtures.Columns ? boundary : 0;
            uint? winner = Winner(left, right);

            if (winner == open)
            {
                continue;
            }

            if (open is uint closing)
            {
                runs.Add(new Expected(closing, start, row - 1));
            }

            open = winner;
            start = row;
        }

        if (open is uint last)
        {
            runs.Add(new Expected(last, start, BorderFixtures.Rows));
        }

        return runs;
    }

    /// <summary>
    /// §9.1 for one edge of the grid: the higher rank wins, a tie goes to the left cell, and rank 0
    /// draws nothing.
    /// </summary>
    /// <param name="left">The left cell's style position in <see cref="BorderFixtures.RowStyles"/>, or 0 for none.</param>
    /// <param name="right">The right cell's, or 0 for none.</param>
    /// <returns>The winning colour, or <see langword="null"/> when nothing draws.</returns>
    private static uint? Winner(int left, int right)
    {
        int leftRank = left == 0 ? 0 : Ranks[BorderFixtures.RowStyles[left - 1]];
        int rightRank = right == 0 ? 0 : Ranks[BorderFixtures.RowStyles[right - 1]];

        if (leftRank == 0 && rightRank == 0)
        {
            return null;
        }

        return leftRank >= rightRank
            ? BorderFixtures.Red(left).Value
            : BorderFixtures.Blue(right).Value;
    }

    /// <summary>
    /// Every cell whose declaration wins an edge drawn as <c>slantDashDot</c>, in ascending
    /// (row, column) order.
    /// </summary>
    private static CellRef[] SlantedCells()
    {
        int slant = BorderFixtures.RowStyles.ToList().IndexOf("slantDashDot") + 1;
        List<CellRef> cells = [];

        for (int row = 1; row <= BorderFixtures.Rows; row++)
        {
            for (int boundary = 1; boundary <= BorderFixtures.Rows + 1; boundary++)
            {
                int left = row;
                int right = boundary < BorderFixtures.Columns ? boundary : 0;
                int leftRank = Ranks[BorderFixtures.RowStyles[left - 1]];
                int rightRank = right == 0 ? 0 : Ranks[BorderFixtures.RowStyles[right - 1]];

                if (leftRank == 0 && rightRank == 0)
                {
                    continue;
                }

                bool leftWins = leftRank >= rightRank;
                int winner = leftWins ? left : right;
                if (winner != slant)
                {
                    continue;
                }

                cells.Add(leftWins
                    ? new CellRef(row, boundary)
                    : new CellRef(row, boundary + 1));
            }
        }

        return [.. cells.Distinct().OrderBy(static cell => cell.Row1).ThenBy(static cell => cell.Col1)];
    }

    /// <summary>Every stroke on one page at one x, top to bottom, stripped of its x.</summary>
    private static (uint Rgba, double WidthPt, double Y1, double Y2)[] Strokes(
        LayoutEngineRunResult run,
        int page,
        double x) =>
    [
        .. Body(run.Result.Ir.Pages[page])
            .Cast<IrLineOp>()
            .Where(line => Math.Abs(Snap(line.X1, OriginXPt, BorderFixtures.ColumnWidthPt) - x) < 1e-9)
            .Select(static line => (line.Rgba, line.WidthPt, line.Y1, line.Y2)),
    ];

    /// <summary>
    /// A line's x snapped back to the boundary it belongs to, undoing <c>double</c>'s ±0.75 pt
    /// offset.
    /// </summary>
    private static double Snap(double x, double origin, double pitch)
    {
        double steps = Math.Round((x - origin) / pitch);
        return origin + (steps * pitch);
    }

    /// <summary>The ops between the body clip and the restore that closes it (§12).</summary>
    private static IReadOnlyList<IrOp> Body(IrPage page)
    {
        page.Ops[0].ShouldBeOfType<IrFillRectOp>();
        page.Ops[1].ShouldBeOfType<IrSaveOp>();
        page.Ops[2].ShouldBeOfType<IrClipRectOp>();
        page.Ops[^1].ShouldBeOfType<IrRestoreOp>();
        return [.. page.Ops.Skip(3).Take(page.Ops.Count - 4)];
    }

    /// <summary>The first strip's width in points: ten default columns.</summary>
    private static double FirstStripWidthPt =>
        BorderFixtures.FirstStripLastColumn * BorderFixtures.ColumnWidthPt;

    private static int Compare((int Boundary, Expected Run) left, (int Boundary, Expected Run) right)
    {
        int boundary = left.Boundary.CompareTo(right.Boundary);
        if (boundary != 0)
        {
            return boundary;
        }

        int first = left.Run.FirstRow.CompareTo(right.Run.FirstRow);
        return first != 0 ? first : left.Run.Rgba.CompareTo(right.Run.Rgba);
    }
}
