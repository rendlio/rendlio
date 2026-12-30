using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 ~~OPEN-51~~'s page-mapping reading as <see cref="SheetAxisMetrics.For"/> publishes it — the
/// grown-height overrides, one shape of map at a time.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why here and not through the engine.</b> <c>DrawingLayer.GrownHeights</c> only ever hands over
/// rows the paginated grid marked <c>AutoGrown</c>, and §3.2 grows none but a <em>stated</em>,
/// visible row — so an engine-level test can reach exactly one of the four behaviours the parameter
/// documents. The other three are the ones a later caller trips over: the map is an argument on an
/// internal contract, and "a silently ignored override is a frame placed at the wrong height with
/// nothing to show for it" is that contract's own sentence.
/// </para>
/// <para>
/// <b>The ladder these are measured against.</b> One sheet, <c>defaultRowHeight="20"</c>, row 2
/// stated at 30 pt and row 5 hidden: the offsets are 0, 14.52, 44.4, 58.92, 73.44, 73.44, 87.96 for rows 1 to 7,
/// which every case below starts from and perturbs by one entry.
/// </para>
/// </remarks>
public sealed class SheetAxisMetricsGrownHeightTests
{
    /// <summary>The sheet's stated <c>sheetFormatPr/@defaultRowHeight</c>, in points.</summary>
    private const double DefaultRowHeightPt = 20.0;

    /// <summary>What row 2 states as <c>@ht</c>, in points.</summary>
    private const double StatedRowHeightPt = 30.0;

    /// <summary>§3.1's own answer for rows 1 to 7 of <see cref="Ladder"/>, in points: 14.52 a row, 29.88 for row 2.</summary>
    private static readonly double[] BaseOffsetsPt = [0.0, 14.52, 44.4, 58.92, 73.44, 73.44, 87.96];

    /// <summary>
    /// No map and an empty map are §3.1's ladder exactly — the reading §4.2(e) keeps.
    /// </summary>
    /// <remarks>
    /// The two are separate arms of <c>Breaks</c> (<c>is null</c> and <c>Count == 0</c>), and both
    /// have to be the walk over <see cref="Sheet.Rows"/> the parameter did not exist for: a merge
    /// path that happened to agree on a sheet with no overrides would pass one of these and not both.
    /// </remarks>
    [Fact]
    public void No_map_and_an_empty_map_are_section_3_1s_own_ladder()
    {
        Offsets(Metrics(grownHeightsPt: null)).ShouldBe(BaseOffsetsPt, tolerance: 1e-9);
        Offsets(Metrics(new Dictionary<int, double>())).ShouldBe(BaseOffsetsPt, tolerance: 1e-9);
    }

    /// <summary>
    /// An override on a stated row replaces §3.1's height for it and moves every row below it by the
    /// difference — including the sheet's own height.
    /// </summary>
    /// <remarks>
    /// This is the one shape §3.2 actually produces, and it is the whole of the page mapping's
    /// reading: a frame anchored below a grown row hangs 15 pt lower because the row above it grew
    /// by 15. The sheet height is asserted alongside the offsets because it is summed on the tail
    /// run rather than read off one, so a merge that dropped an entry after the last stated row
    /// would still answer every offset correctly.
    /// </remarks>
    [Fact]
    public void An_override_on_a_stated_row_replaces_its_height_and_shifts_every_row_below_it()
    {
        SheetAxisMetrics grown = Metrics(new Dictionary<int, double> { [2] = 45.0 });

        Offsets(grown).ShouldBe([0.0, 14.52, 59.52, 74.04, 88.56, 88.56, 103.08], tolerance: 1e-9);
        (SheetHeightPt(grown) - SheetHeightPt(Metrics(grownHeightsPt: null))).ShouldBe(15.12, tolerance: 1e-6);
    }

    /// <summary>
    /// An override on a row the sheet does not state splits the gap run it sits in, rather than
    /// being dropped.
    /// </summary>
    /// <remarks>
    /// Row 4 has no <c>row</c> element, so §3.1 answers for it out of the 3–4 gap run. An override
    /// for it has to break that run in two, and the rows above it must not move: the failure this
    /// guards against is the merge silently ignoring every index <see cref="Sheet.Rows"/> does not
    /// carry, which shows up only as frames placed too high on a sheet nobody thought was unusual.
    /// </remarks>
    [Fact]
    public void An_override_on_a_row_the_sheet_does_not_state_splits_the_gap_run()
    {
        Offsets(Metrics(new Dictionary<int, double> { [4] = 33.0 }))
            .ShouldBe([0.0, 14.52, 44.4, 58.92, 91.92, 91.92, 106.44], tolerance: 1e-9);
    }

    /// <summary>
    /// An override replaces the whole of §3.1's ladder for its row — including <c>@hidden</c>'s zero,
    /// which the ladder applies before any height the entry states.
    /// </summary>
    /// <remarks>
    /// Documented as "an entry replaces §3.1's ladder for that row outright — including its hidden
    /// arm", and it is the arm a caller handing a paginated grid's rows over wholesale would depend
    /// on. §3.2 never produces one, so nothing else in the tree can say which way it goes.
    /// </remarks>
    [Fact]
    public void An_override_replaces_a_hidden_rows_zero()
    {
        Offsets(Metrics(new Dictionary<int, double> { [5] = 25.0 }))
            .ShouldBe([0.0, 14.52, 44.4, 58.92, 73.44, 98.44, 112.96], tolerance: 1e-9);
    }

    /// <summary>The sheet's full height, which <c>RowOffsetPt</c> answers past the last row.</summary>
    private static double SheetHeightPt(SheetAxisMetrics metrics) => metrics.RowOffsetPt(int.MaxValue);

    /// <summary>The top of rows 1 to 7, in points.</summary>
    private static IReadOnlyList<double> Offsets(SheetAxisMetrics metrics) =>
        [.. Enumerable.Range(1, BaseOffsetsPt.Length).Select(metrics.RowOffsetPt)];

    private static SheetAxisMetrics Metrics(IReadOnlyDictionary<int, double>? grownHeightsPt) =>
        SheetAxisMetrics.For(Ladder(), LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt, grownHeightsPt);

    /// <summary>A sheet stating row 2 at 30 pt and row 5 hidden, over a 20 pt default.</summary>
    private static Sheet Ladder() => TestSheets.Of(
    [
        new Row(2, StatedRowHeightPt, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, []),
        new Row(5, HeightPt: null, Hidden: true, CustomHeight: false, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, []),
    ]) with
    {
        Format = new SheetFormat(
            DefaultRowHeightPt,
            CustomHeight: false,
            BaseColumnWidth: null,
            DefaultColumnWidthChars: null,
            ZeroHeight: false),
    };
}
