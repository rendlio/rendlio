using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/border-conflict</c> — FS-03 §9.1 and §9.3 over one committed workbook: every pair of
/// the fourteen styles on one shared edge, and what is drawn there.
/// </summary>
/// <remarks>
/// The ranks are written down here by hand and held to FS-03's table in <see cref="BorderPrecedenceTests"/>,
/// so an implementation that reorders them disagrees with a list nothing in <c>src/</c> produced. The golden
/// (<see cref="BorderFixtureRegeneration"/>) adds the op order, the dashes and the exact coordinates.
/// </remarks>
public sealed class BorderConflictFixtureTests
{
    private const string Fixture = BorderFixtures.BorderConflict;

    /// <summary>The page x of the content block's left edge: A4's Normal left margin, 0.7 in.</summary>
    private const double OriginXPt = 50.4 + OnPaper.InsetPt;

    /// <summary>The page y of the content block's top edge: A4's Normal top margin, 0.75 in.</summary>
    private const double OriginYPt = 54.0 + OnPaper.InsetPt;

    /// <summary>FS-03 §9.1's rank per <c>ST_BorderStyle</c> token, transcribed from the section's table.</summary>
    private static readonly Dictionary<string, int> Ranks = new(StringComparer.Ordinal)
    {
        ["double"] = 13,
        ["thick"] = 12,
        ["medium"] = 11,
        ["mediumDashed"] = 10,
        ["mediumDashDot"] = 9,
        ["slantDashDot"] = 8,
        ["mediumDashDotDot"] = 7,
        ["thin"] = 6,
        ["dashed"] = 5,
        ["dotted"] = 4,
        ["dashDot"] = 3,
        ["dashDotDot"] = 2,
        ["hair"] = 1,
        ["none"] = 0,
    };

    [Fact]
    public void The_sheet_is_two_strips_of_one_band_and_the_strip_boundary_falls_between_I_and_J()
    {
        // The premise every assertion below stands on: nine 52.08-pt columns are 468.72 pt inside A4 portrait's
        // 494.48 and ten would be 520.8.
        SheetPages pages = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), BorderFixtures.SheetName);
        AreaPages area = pages.Areas.ShouldHaveSingleItem();

        area.Area.ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(BorderFixtures.Rows, BorderFixtures.Columns)));
        area.Pages.Select(static page => (page.Slice.C1, page.Slice.C2, page.Slice.R1, page.Slice.R2)).ShouldBe(
        [
            (1, BorderFixtures.FirstStripLastColumn, 1, BorderFixtures.Rows),
            (BorderFixtures.FirstStripLastColumn + 1, BorderFixtures.Columns, 1, BorderFixtures.Rows),
        ]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Each_page_draws_on_every_edge_the_line_section_9_1_picks_and_no_other(int page)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);
        PageSlice slice = LayoutEngineRun.Paginate(run.Parse, BorderFixtures.SheetName).Pages.ElementAt(page).Slice;
        List<(int Boundary, double Top, double Bottom, uint Rgba)> ink = [.. Body(run.Result.Ir.Pages[page]).Select(Ink)];

        // On the page's own first and last edge there is one cell and not two: on the strip boundary the first
        // page draws what I states and the second what J states (§9.3 step 2).
        for (int boundary = 0; boundary <= slice.C2 - slice.C1 + 1; boundary++)
        {
            int left = boundary == 0 ? 0 : slice.C1 + boundary - 1;
            int right = slice.C1 + boundary > slice.C2 ? 0 : slice.C1 + boundary;
            for (int row = 1; row <= BorderFixtures.Rows; row++)
            {
                double top = OriginYPt + ((row - 1) * OnPaper.LinePt);
                IEnumerable<uint> drawn = ink
                    .Where(it => it.Boundary == boundary
                        && it.Top < top + OnPaper.LinePt - 0.5
                        && it.Bottom > top + 0.5)
                    .Select(static it => it.Rgba)
                    .Distinct();
                drawn.ShouldBe(Winner(row, left, right) is uint winner ? [winner] : [], $"row {row}, edge {boundary}");
            }
        }
    }

    [Fact]
    public void The_sheet_records_its_borders_once_and_nothing_else()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();
        run.Warnings.ShouldBeEmpty("§9 defines no W3xxx row");

        FeatureEntry rendered = run.Feature(Features.F_LAY_Borders, FeatureStatus.Rendered);
        rendered.Count.ShouldBe(1);
        rendered.Locations.ShouldBe([ReportLocation.ForSheet(BorderFixtures.SheetName)]);
        rendered.Detail.ShouldBeNull();
    }

    [Fact]
    public void Two_runs_over_the_same_bytes_produce_byte_identical_IR() =>
        LayoutEngineRun.Layout(Fixture).Canonical.ShouldBe(LayoutEngineRun.Layout(Fixture).Canonical);

    /// <summary>
    /// §9.1 for one edge: the higher rank, and of two equal styles the right cell's, whose blue is darker than
    /// the left cell's red. A hair line is black.
    /// </summary>
    /// <param name="row">The row, whose own style is what the left cell states.</param>
    /// <param name="left">The column on the left, or 0 for none on this page.</param>
    /// <param name="right">The column on the right, or 0; it states the style of the column before it.</param>
    private static uint? Winner(int row, int left, int right)
    {
        int near = left == 0 ? 0 : row;
        int far = right <= 1 ? 0 : right - 1;
        int nearRank = near == 0 ? 0 : Ranks[BorderFixtures.RowStyles[near - 1]];
        int farRank = far == 0 ? 0 : Ranks[BorderFixtures.RowStyles[far - 1]];
        return Math.Max(nearRank, farRank) switch
        {
            0 => null,
            1 => Rgba.Black.Value,
            _ => nearRank > farRank ? BorderFixtures.Red(near).Value : BorderFixtures.Blue(far).Value,
        };
    }

    /// <summary>Where one op puts its ink: the edge, by its number on the page, and how far down.</summary>
    private static (int Boundary, double Top, double Bottom, uint Rgba) Ink(IrOp op)
    {
        (double x, double top, double bottom, uint rgba) = op switch
        {
            IrLineOp line => (line.X1, line.Y1, line.Y2, line.Rgba),
            IrFillPathOp path => (
                path.Path[0].Args[0],
                path.Path.Where(static it => it.Args.Length > 0).Min(static it => it.Args[1]),
                path.Path.Where(static it => it.Args.Length > 0).Max(static it => it.Args[1]),
                path.Rgba),
            _ => throw new InvalidOperationException($"No border is drawn as {op.Op}."),
        };
        return ((int)Math.Round((x - OriginXPt) / BorderFixtures.ColumnWidthPt), top, bottom, rgba);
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
}
