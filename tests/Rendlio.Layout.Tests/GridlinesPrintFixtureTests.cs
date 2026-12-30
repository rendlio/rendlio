using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/gridlines-print</c> — FS-03 §7 end to end: which edges are drawn, the two
/// rules that suppress one, the zero-extent clause, and the headings flag.
/// </summary>
/// <remarks>
/// <para>
/// <b>What these add over the golden.</b> <c>expected.ir.json</c> pins every coordinate of every op
/// on all six pages, and would fail if any of them moved — but it says nothing about <em>why</em> a
/// coordinate is or is not there, so a change that moved a rule and a golden together would pass it
/// and pass review. What is asserted below is the rule: the suppressed set is computed from the
/// unsuppressed one, so <c>Borders</c> and <c>Fills</c> are stated as "<c>Plain</c>'s edges less
/// exactly these four", and a suppression that took the wrong edge, or too many, has nowhere to
/// hide.
/// </para>
/// <para>
/// <b>The control arm is a sheet, not an argument.</b> <c>Off</c> is the same block with no
/// <c>printOptions</c> element at all, so every count below is taken against a page that ran the
/// same pagination over the same cells and drew nothing.
/// </para>
/// </remarks>
public sealed class GridlinesPrintFixtureTests
{
    private const string Fixture = "LAY/gridlines-print";

    /// <summary>The printed range's page-space column boundaries: columns of 52.08 pt from the block's left edge.</summary>
    private static readonly double[] X = [.. Enumerable.Range(0, 6).Select(static n => Math.Round(50.88 + (n * OnPaper.DefaultColumnPt), 4))];

    /// <summary>Its row boundaries: rows of 14.52 pt from the block's top edge.</summary>
    private static readonly double[] Y = [.. Enumerable.Range(0, 6).Select(static n => Math.Round(54.48 + (n * OnPaper.LinePt), 4))];

    /// <summary>The four edges of <c>C3</c>, which <c>Borders</c> and <c>Fills</c> each suppress.</summary>
    private static readonly Segment[] MarkedCellEdges =
    [
        new(X[2], Y[2], X[3], Y[2]),
        new(X[2], Y[3], X[3], Y[3]),
        new(X[2], Y[2], X[2], Y[3]),
        new(X[3], Y[2], X[3], Y[3]),
    ];

    private static readonly LayoutEngineRunResult Run = LayoutEngineRun.Layout(Fixture);

    /// <summary>One <c>line</c> op reduced to its geometry, for set arithmetic between sheets.</summary>
    private readonly record struct Segment(double X1, double Y1, double X2, double Y2);

    /// <summary>
    /// §7 over an unsuppressed block: every interior and boundary edge of the region, and nothing
    /// outside it.
    /// </summary>
    /// <remarks>
    /// The block is <c>B2:E5</c> and the sheet's first row and column are empty. §4.2's range begins at
    /// <c>A1</c>, so Excel's lines run round that row and that column too — and round nothing past
    /// <c>E5</c>.
    /// </remarks>
    [Fact]
    public void Plain_draws_every_edge_of_the_used_range_and_none_outside_it()
    {
        IReadOnlyList<IrLineOp> lines = Lines(GridlineFixtures.Plain);

        // 6 edge-rows x 5 columns + 5 rows x 6 boundaries — and in §9.3's listed order, which §7
        // states none of its own and this layer therefore takes: every horizontal edge, edge-row by
        // edge-row from the top and left to right within a row, then every vertical edge, boundary
        // by boundary from the left and top to bottom within a boundary. Ordered rather than a set,
        // because a golden encodes that order (FS-00 §3 R4) and nothing else would state it. The heavier
        // outline of the block is drawn after them.
        lines.Count.ShouldBe(60 + 4);
        lines.Take(60).Select(Geometry).ShouldBe(AllEdges());

        lines.ShouldAllBe(line => line.Rgba == LayoutConstants.GridlineRgba.Value);
        lines.Take(60).ShouldAllBe(line => line.WidthPt == LayoutConstants.GridlineWidthPt);
        lines.Skip(60).ShouldAllBe(line => line.WidthPt == LayoutConstants.BlockOutlineWidthPt);
        lines.ShouldAllBe(line => line.Dash == null);
    }

    /// <summary>§7 rule (a): the four edges a border paints get no gridline, and only those four.</summary>
    [Fact]
    public void Borders_suppress_exactly_the_edges_their_strokes_paint()
    {
        HashSet<Segment> drawn = Gridlines(GridlineFixtures.Borders);

        drawn.Count.ShouldBe(56);
        drawn.ShouldBe(Expected(AllEdges(), MarkedCellEdges), ignoreOrder: true);

        // The four that are gone are exactly the four the border layer paints — the same edges, from
        // the other side, so neither set can drift without the other noticing. A border is half its own
        // width longer than its edge at a corner.
        IReadOnlyList<IrLineOp> strokes =
            [.. Lines(GridlineFixtures.Borders).Where(static line => line.Rgba != LayoutConstants.GridlineRgba.Value)];
        strokes.Count.ShouldBe(4);
        const double half = 0.96 / 2.0;
        strokes.Select(line => Geometry(line.Y1 == line.Y2
                ? line with { X1 = line.X1 + half, X2 = line.X2 - half }
                : line with { Y1 = line.Y1 + half, Y2 = line.Y2 - half }))
            .ShouldBe(MarkedCellEdges, ignoreOrder: true);
        strokes.ShouldAllBe(line => line.Rgba == GridlineFixtures.BorderColor.Value);

        // FS-03 §12 and FS-08 §5: layer 2 before layer 5, on the page as well as in the spec.
        IReadOnlyList<IrOp> ops = Page(GridlineFixtures.Borders).Ops;
        ops.ToList().FindIndex(op => op is IrLineOp line && line.Rgba == GridlineFixtures.BorderColor.Value)
            .ShouldBe(3 + 56);
    }

    /// <summary>§7 rule (b): an effective fill takes the same four edges, with no stroke of its own.</summary>
    /// <remarks>
    /// Equality with <c>Borders</c>' gridline set is the assertion, not a coincidence to note: §7
    /// states the two exceptions as separate clauses, so either alone must remove the edge, and a
    /// rule (b) that had quietly stopped firing would leave this set equal to <c>Plain</c>'s.
    /// </remarks>
    [Fact]
    public void A_fill_suppresses_the_same_four_edges_and_paints_no_stroke()
    {
        HashSet<Segment> drawn = Gridlines(GridlineFixtures.Fills);

        drawn.Count.ShouldBe(56);
        drawn.ShouldBe(Gridlines(GridlineFixtures.Borders), ignoreOrder: true);
        Lines(GridlineFixtures.Fills)
            .ShouldAllBe(line => line.Rgba == LayoutConstants.GridlineRgba.Value);
    }

    /// <summary>
    /// FS-03 <b>OPEN-32</b>: a zero-extent entry has no edges of its own, and suppresses nothing
    /// although it is filled.
    /// </summary>
    [Fact]
    public void A_hidden_row_and_column_lose_their_own_edges_and_suppress_no_others()
    {
        IReadOnlyList<IrLineOp> lines = [.. Lines(GridlineFixtures.Hidden).Where(IsGridline)];
        lines.Count.ShouldBe(48);

        // Column D is 0 pt, so the range's boundaries collapse: the block is one column narrower.
        double[] x = [X[0], X[1], X[2], X[3], X[3], X[4]];
        double[] y = [Y[0], Y[1], Y[2], Y[3], Y[3], Y[4]];

        // 6 edge-rows x the 4 columns with width; the hidden column contributes none.
        List<Segment> horizontal = [];
        for (int edgeRow = 0; edgeRow < y.Length; edgeRow++)
        {
            for (int column = 0; column < x.Length - 1; column++)
            {
                if (x[column + 1] > x[column])
                {
                    horizontal.Add(new Segment(x[column], y[edgeRow], x[column + 1], y[edgeRow]));
                }
            }
        }

        // 6 boundaries x the 4 rows with height; the hidden row contributes none.
        List<Segment> vertical = [];
        for (int boundary = 0; boundary < x.Length; boundary++)
        {
            for (int row = 0; row < y.Length - 1; row++)
            {
                if (y[row + 1] > y[row])
                {
                    vertical.Add(new Segment(x[boundary], y[row], x[boundary], y[row + 1]));
                }
            }
        }

        horizontal.Count.ShouldBe(24);
        vertical.Count.ShouldBe(24);

        // A list and not a set: the two coincident members of each pair are both expected, and a set
        // would call one of them a duplicate and pass with fewer ops.
        lines.Select(Geometry).ShouldBe([.. horizontal, .. vertical], ignoreOrder: true);

        // Both members of the coincident pairs are present, although the hidden row and column that
        // create them are filled. That is the half of OPEN-32 that the counts alone could not show.
        lines.Count(line => Geometry(line) is var at && at.Y1 == Y[3] && at.Y2 == Y[3]).ShouldBe(8);
        lines.Count(line => Geometry(line) is var at && at.X1 == X[3] && at.X2 == X[3]).ShouldBe(8);
    }

    /// <summary>The control arm: no <c>printOptions</c> element, no gridline, no occurrence.</summary>
    [Fact]
    public void A_sheet_that_does_not_ask_draws_nothing_and_records_nothing()
    {
        Lines(GridlineFixtures.Off).ShouldBeEmpty();
        Page(GridlineFixtures.Off).Ops.OfType<IrLineOp>().ShouldBeEmpty();

        Locations(Features.F_LAY_Gridlines, FeatureStatus.Rendered).ShouldNotContain(GridlineFixtures.Off);
    }

    /// <summary>§7's headings half: the honest flag, on the one sheet that asks for the band.</summary>
    /// <remarks>
    /// The pair is what costs the run exit 2 (FS-09 §4, FS-10 §4), and both halves are asserted
    /// against the other five sheets: exactly one <c>W3007</c> in the whole run, at this sheet, and
    /// one <c>unsupported</c> occurrence, at this sheet.
    /// </remarks>
    [Fact]
    public void The_headings_sheet_earns_W3007_and_an_unsupported_occurrence()
    {
        ReportWarning warning = Run.Warning(LayoutWarnings.HeadingsNotSupported);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Location!.Sheet.ShouldBe(GridlineFixtures.Headings);

        FeatureEntry headings = Run.Feature(Features.F_LAY_Headings, FeatureStatus.Unsupported);
        headings.Count.ShouldBe(1);
        headings.Locations.ShouldBe([ReportLocation.ForSheet(GridlineFixtures.Headings)]);
        headings.Detail.ShouldBe(PrintHeadings.HeadingsDetail);

        // The band is not drawn and no space is reserved for it: the page is §12's layer 1 and an
        // empty body clip, exactly like the sheet that asked for nothing.
        Page(GridlineFixtures.Headings).Ops.Count.ShouldBe(Page(GridlineFixtures.Off).Ops.Count);
    }

    /// <summary>One <c>rendered</c> occurrence per sheet that asked, and no other warning in the run.</summary>
    [Fact]
    public void The_report_names_the_four_sheets_that_asked_for_gridlines()
    {
        // FS-09 §6 orders an entry's locations itself, so the four arrive sorted rather than in the
        // workbook's sheet order; asserted as the builder produces them, since that is the order the
        // report publishes.
        FeatureEntry gridlines = Run.Feature(Features.F_LAY_Gridlines, FeatureStatus.Rendered);
        gridlines.Count.ShouldBe(4);
        gridlines.Locations.ShouldBe(
        [
            ReportLocation.ForSheet(GridlineFixtures.Borders),
            ReportLocation.ForSheet(GridlineFixtures.Fills),
            ReportLocation.ForSheet(GridlineFixtures.Hidden),
            ReportLocation.ForSheet(GridlineFixtures.Plain),
        ]);

        // Less FS-06 §3's metric substitution, which every LAY fixture's Calibri raises once now
        // that §8's cell pass resolves fonts: this sheet set owes W3007 and nothing else of its own.
        Run.WarningsBeyondMetricSubstitution.Select(static warning => warning.Code)
            .ShouldBe([LayoutWarnings.HeadingsNotSupported]);
        Run.Result.PageMaps.Select(static map => map.PageCount).ShouldBe([1, 1, 1, 1, 1, 1]);
    }

    /// <summary>FS-00 §3 R4: two runs over the same bytes are byte-identical IR.</summary>
    /// <remarks>
    /// A second run rather than a re-serialization of the first: what has to be deterministic is the
    /// walk that produced the ops — the order the two edge grids are visited in and the order the
    /// horizontal and vertical lists are concatenated in — and re-writing one document twice would
    /// exercise the serializer instead.
    /// </remarks>
    [Fact]
    public void Two_runs_over_the_same_bytes_produce_the_same_canonical_IR()
    {
        LayoutEngineRun.Layout(Fixture).Canonical.ShouldBe(LayoutEngineRun.Layout(Fixture).Canonical);
    }

    /// <summary>Every edge of the 5 x 5 range, in §9.3's order: horizontals first, then verticals.</summary>
    private static List<Segment> AllEdges()
    {
        List<Segment> edges = [];
        for (int edgeRow = 0; edgeRow < Y.Length; edgeRow++)
        {
            for (int column = 0; column < X.Length - 1; column++)
            {
                edges.Add(new Segment(X[column], Y[edgeRow], X[column + 1], Y[edgeRow]));
            }
        }

        for (int boundary = 0; boundary < X.Length; boundary++)
        {
            for (int row = 0; row < Y.Length - 1; row++)
            {
                edges.Add(new Segment(X[boundary], Y[row], X[boundary], Y[row + 1]));
            }
        }

        return edges;
    }

    private static HashSet<Segment> Expected(IEnumerable<Segment> all, IEnumerable<Segment> suppressed)
    {
        HashSet<Segment> set = [.. all];
        foreach (Segment segment in suppressed)
        {
            set.Remove(segment).ShouldBeTrue($"{segment} is not an edge of the block at all");
        }

        return set;
    }

    private static Segment Geometry(IrLineOp line) =>
        new(Math.Round(line.X1, 4), Math.Round(line.Y1, 4), Math.Round(line.X2, 4), Math.Round(line.Y2, 4));

    private static HashSet<Segment> Gridlines(string sheet) =>
    [
        .. Lines(sheet)
            .Where(IsGridline)
            .Select(Geometry),
    ];

    private static bool IsGridline(IrLineOp line) =>
        line.Rgba == LayoutConstants.GridlineRgba.Value && line.WidthPt == LayoutConstants.GridlineWidthPt;

    private static IReadOnlyList<IrLineOp> Lines(string sheet) => [.. Page(sheet).Ops.OfType<IrLineOp>()];

    /// <summary>The one page of a sheet, found through the page maps rather than by index.</summary>
    private static IrPage Page(string sheet)
    {
        int before = 0;
        foreach (SheetPageMap map in Run.Result.PageMaps)
        {
            if (string.Equals(map.SheetName, sheet, StringComparison.Ordinal))
            {
                map.PageCount.ShouldBe(1, sheet);
                return Run.Result.Ir.Pages[before];
            }

            before += map.PageCount;
        }

        throw new InvalidOperationException($"The fixture has no sheet '{sheet}'.");
    }

    private static IReadOnlyList<string> Locations(string feature, FeatureStatus status) =>
    [
        .. Run.Features
            .Where(entry => string.Equals(entry.Id, feature, StringComparison.Ordinal) && entry.Status == status)
            .SelectMany(static entry => entry.Locations)
            .Select(static location => location.Sheet!),
    ];
}
