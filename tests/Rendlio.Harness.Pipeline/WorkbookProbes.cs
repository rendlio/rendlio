using System.Globalization;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// FS-00 §6's one conversion between a drawing anchor's unit and this pipeline's.
/// </summary>
/// <remarks>
/// The constant is here rather than in the reader that uses it because it is the seam's unit rule:
/// every rectangle crossing <see cref="IRegionSource"/> is in points, so a producer of anchors owes
/// the conversion and nothing downstream may see an EMU. 914 400 EMU to the inch and 72 pt to the
/// inch give the exact integer 12 700, so the <em>divisor</em> is exact and an offset that is a whole
/// multiple of it converts without residue. The quotient is not exact in general — 1/12 700 is not a
/// dyadic rational, so <see cref="ToPoints"/> of 1 is the nearest <see cref="double"/> — and how
/// often a real producer writes a non-multiple is measured nowhere in this tree, so nothing here
/// assumes it does not. Nothing depends on the difference: FS-00 §6 states this conversion, and a
/// last-bit rounding is below every tolerance FS-13 §3 compares geometry under.
/// </remarks>
internal static class DrawingUnits
{
    /// <summary>English Metric Units per point — FS-00 §6.</summary>
    internal const double EmuPerPoint = 12_700.0;

    /// <summary>One anchor offset in points.</summary>
    /// <param name="emu">The offset as the drawing part states it.</param>
    /// <returns>The offset in points.</returns>
    internal static double ToPoints(long emu) => emu / EmuPerPoint;
}

/// <summary>
/// A rectangle of cells, 1-based and inclusive on all four sides — FS-01 §4.2's addressable shape.
/// </summary>
/// <param name="Row1">The first row.</param>
/// <param name="Col1">The first column (<c>A</c> is 1).</param>
/// <param name="Row2">The last row, at or after <paramref name="Row1"/>.</param>
/// <param name="Col2">The last column, at or after <paramref name="Col1"/>.</param>
/// <remarks>
/// <c>Rendlio.Model.CellRange</c> is the engine's spelling of the same shape and this project
/// references no engine assembly (see the csproj), so the seam carries its own — the reason
/// <see cref="RectPt"/> exists beside <c>IrRect</c>. The corners arrive ordered: an
/// <c>@sqref</c> may write <c>B5:A1</c>, and ordering it at the producer means no consumer has to
/// cope with a first corner past its second.
/// </remarks>
internal readonly record struct CellBox(int Row1, int Col1, int Row2, int Col2)
{
    /// <summary>How many columns the box spans.</summary>
    internal int Columns => Col2 - Col1 + 1;

    /// <summary>How many rows the box spans.</summary>
    internal int Rows => Row2 - Row1 + 1;

    /// <summary>The box, for a diagnostic or a record.</summary>
    /// <returns>Its four 1-based indices.</returns>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"r{Row1}c{Col1}:r{Row2}c{Col2}");
}

/// <summary>
/// One corner of a drawing anchor: the cell it hangs off and its offset inside that cell.
/// </summary>
/// <param name="Col1">The 1-based column. <c>xdr:col</c> counts from zero; the producer adds one.</param>
/// <param name="ColOffPt">The offset from that column's left edge, in points.</param>
/// <param name="Row1">The 1-based row. <c>xdr:row</c> counts from zero; the producer adds one.</param>
/// <param name="RowOffPt">The offset from that row's top edge, in points.</param>
/// <remarks>
/// Points, not EMU, and 1-based, not 0-based: both conversions belong at the parse boundary
/// (FS-00 §6), so a reader of this record is never one unit or one index away from a rectangle in
/// the wrong place.
/// </remarks>
internal readonly record struct AnchorCell(int Col1, double ColOffPt, int Row1, double RowOffPt);

/// <summary>
/// One chart frame as the workbook states it — FS-13 §3 step 4's
/// <c>xdr:twoCellAnchor</c>/<c>xdr:oneCellAnchor</c>, resolved to cells and points.
/// </summary>
/// <param name="SheetName">The sheet the drawing part belongs to, verbatim from <c>sheet/@name</c>.</param>
/// <param name="From">The anchor's <c>xdr:from</c> corner.</param>
/// <param name="To">
/// The anchor's <c>xdr:to</c> corner for a <c>twoCellAnchor</c>, or null for a
/// <c>oneCellAnchor</c>, which states an extent instead.
/// </param>
/// <param name="ExtWidthPt">
/// A <c>oneCellAnchor</c>'s <c>xdr:ext/@cx</c> in points, or null for a <c>twoCellAnchor</c>.
/// </param>
/// <param name="ExtHeightPt">Its <c>xdr:ext/@cy</c> in points, on the same terms.</param>
/// <remarks>
/// <para><strong>Two shapes, because the file has two.</strong> A two-cell anchor's far corner
/// moves with the grid and a one-cell anchor's does not, so collapsing them here would need the
/// grid — which is the next stage's input, not this one's. Exactly one of
/// <paramref name="To"/> and the extent pair is present, and
/// <see cref="WorkbookProbeSet.Validate"/> is where that is enforced.</para>
/// <para><strong>Frame geometry only.</strong> FS-13 §3.1 makes <c>M-CHART-STRUCT</c> an
/// adjudication input (OPEN-4), so nothing about series, axes or chart type is read here: the
/// probe's whole contribution is a box on a page.</para>
/// </remarks>
internal sealed record ChartFrame(
    string SheetName,
    AnchorCell From,
    AnchorCell? To,
    double? ExtWidthPt,
    double? ExtHeightPt)
{
    /// <summary>Whether the frame states a far corner rather than an extent.</summary>
    internal bool IsTwoCell => To is not null;
}

/// <summary>
/// One conditional-formatting range as the workbook states it — FS-13 §3 step 4's
/// <c>conditionalFormatting/@sqref</c>.
/// </summary>
/// <param name="SheetName">The sheet the <c>conditionalFormatting</c> element sits in.</param>
/// <param name="Box">One rectangle of the <c>@sqref</c> list.</param>
/// <remarks>
/// <para>One record per rectangle rather than per element: <c>@sqref</c> is a space-separated list
/// (<c>A1:A8 C1:C4</c>), the two rectangles can land on different pages, and FS-13 §3.1 attributes
/// a finding by the box its region intersects. A record carrying the whole list would have to be
/// split by every consumer.</para>
/// <para><strong>A rectangle stated by two blocks is two records — FS-13 <c>OPEN-25</c>.</strong>
/// Three <c>conditionalFormatting</c> blocks over <c>A1:A6</c> is the shape
/// <c>spec/fixtures/CF/priority-stop</c> has by construction, and step 4 says only that CF ranges
/// come from <c>conditionalFormatting/@sqref</c>. The literal reading is implemented — each element
/// states its own ranges, so each contributes them — because the two readings measure identically
/// and differ only in the region count, and collapsing them here would be a rule about CF the
/// section does not state.</para>
/// </remarks>
internal sealed record CfRange(string SheetName, CellBox Box);

/// <summary>
/// What one workbook contributes to FS-13 §3 step 4: its chart frames and its CF ranges.
/// </summary>
/// <param name="ChartFrames">Every chart frame, in package order.</param>
/// <param name="CfRanges">Every CF rectangle, in package order.</param>
/// <remarks>
/// Package order — sheets in <c>xl/workbook.xml</c> order, anchors and elements in part order — is
/// part of the contract: FS-00 §3 R4 admits no enumeration-order dependence anywhere a measurement
/// can see, and two runs over one workbook have to produce the same region list in the same order.
/// </remarks>
internal sealed record WorkbookProbeSet(
    IReadOnlyList<ChartFrame> ChartFrames,
    IReadOnlyList<CfRange> CfRanges)
{
    /// <summary>A set with nothing in it — a workbook that was read and holds neither.</summary>
    internal static WorkbookProbeSet Empty { get; } = new([], []);

    /// <summary>How many regions the set can contribute before pagination.</summary>
    internal int Count => ChartFrames.Count + CfRanges.Count;

    /// <summary>
    /// Refuses a set no rectangle can be computed from.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// A chart frame states neither a far corner nor an extent, or states both.
    /// </exception>
    /// <remarks>
    /// Checked here rather than trusted, because the alternative failure is silent: a frame with
    /// neither would map to a zero-extent rectangle, which <see cref="RectPt.IsEmpty"/> then drops,
    /// and the run would report one chart frame fewer than the workbook holds with nothing said.
    /// </remarks>
    internal void Validate()
    {
        foreach (ChartFrame frame in ChartFrames)
        {
            bool extent = frame.ExtWidthPt is not null && frame.ExtHeightPt is not null;

            if (frame.IsTwoCell == extent)
            {
                throw new ArgumentException(
                    $"The chart frame on sheet '{frame.SheetName}' anchored at "
                        + $"r{frame.From.Row1}c{frame.From.Col1} states "
                        + (frame.IsTwoCell
                            ? "both a far corner and an extent"
                            : "neither a far corner nor an extent")
                        + ". A twoCellAnchor states the first and a oneCellAnchor the second, and a "
                        + "frame that states no far edge has no rectangle.",
                    nameof(ChartFrames));
            }
        }
    }
}

/// <summary>
/// What a workbook read produced, or the reason there was nothing to read.
/// </summary>
/// <param name="Set">The frames and ranges, or null when the workbook could not be read.</param>
/// <param name="UnavailableReason">Why it could not, or null when it was.</param>
/// <remarks>
/// The same distinction <see cref="RegionSourceOutcome"/> draws one level up, and for the same
/// reason: a workbook with no conditional formatting and a workbook nobody could open both yield
/// no CF range, and the two mean opposite things.
/// </remarks>
internal sealed record WorkbookProbeOutcome(WorkbookProbeSet? Set, string? UnavailableReason)
{
    /// <summary>Whether the workbook was read.</summary>
    internal bool Available => UnavailableReason is null;

    /// <summary>An outcome for a workbook that was read.</summary>
    /// <param name="set">What it holds, possibly nothing.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is null.</exception>
    /// <exception cref="ArgumentException">A chart frame states no far edge.</exception>
    internal static WorkbookProbeOutcome Found(WorkbookProbeSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        set.Validate();

        return new WorkbookProbeOutcome(set, null);
    }

    /// <summary>An outcome for a workbook that could not be read.</summary>
    /// <param name="reason">Why not, in one clause and without a trailing stop.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is null or blank.</exception>
    internal static WorkbookProbeOutcome Unavailable(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new WorkbookProbeOutcome(null, reason);
    }
}

/// <summary>
/// The workbook half of FS-13 §3 step 4's third region source.
/// </summary>
/// <remarks>
/// <para>Separate from <see cref="ISheetProbeGeometry"/> because the two halves have different
/// dependencies, and — until RE-1086 — different availability: step 4 reads the anchors and the
/// <c>@sqref</c>s "in-process through <c>Rendlio.Ooxml</c>" and maps them "through grid metrics and
/// pagination", and for a while only the first of those was a published surface. Both are now, and
/// the split still earns its keep: it is what lets an <c>HRN013</c> say which half could not answer
/// instead of "the workbook source did not run".</para>
/// <para>An implementation lives in <c>tests/Rendlio.Harness.Cli</c>, which is where the
/// <c>Rendlio.Ooxml</c> edge FS-13 §1.5 step 2 and §3 step 4 both call for already is. It cannot
/// live here: this project declares no <c>ProjectReference</c>, and
/// <c>EngineEdgeContainmentTests</c> is what holds that.</para>
/// </remarks>
internal interface IWorkbookProbeReader
{
    /// <summary>What this reader is reading, for the <c>HRN013</c> that names it.</summary>
    /// <value>A repo-relative path or corpus id — something a reader of a CI log can act on.</value>
    public string Describe { get; }

    /// <summary>Reads the workbook's chart frames and CF ranges.</summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What it holds, or why it could not be read.</returns>
    public WorkbookProbeOutcome Read(CancellationToken ct = default);
}

/// <summary>
/// One sheet's resolved grid metrics, as FS-13 §3 step 4 consumes them.
/// </summary>
/// <param name="ColWidthsPt">
/// Column widths in points, left→right from column 1, hidden columns included at zero
/// (FS-03 §2.4 step 2).
/// </param>
/// <param name="RowHeightsPt">
/// Row heights in points, top→bottom from row 1, hidden rows included at zero (FS-03 §3.1).
/// </param>
/// <remarks>
/// <para><strong>Dense from index 1, and that is the contract</strong> — <c>ColWidthsPt[0]</c> is
/// column <c>A</c>, <c>RowHeightsPt[0]</c> is row 1, hidden lines are present at zero, and nothing
/// is skipped. A column past the end of the list is outside the metrics the probe was given and is
/// reported rather than defaulted — see <see cref="WorkbookProbeMapping"/>. The seam carries widths
/// rather than an engine type because this project references no engine assembly.</para>
/// <para><strong>The engine's own grid is not this shape, and an implementation of
/// <see cref="ISheetProbeGeometry"/> owes the difference.</strong> <c>Rendlio.Layout.SheetGrid</c>
/// is ordered, dense and zero-extent-for-hidden as this is, but it is a grid per <em>print area</em>
/// rather than per sheet, and it need not begin at row 1 or column <c>A</c>: it begins where that
/// area does, or at a §6.1 print-title band ahead of it. <c>ColMetric.Index</c> exists, in its own
/// words, "because a <c>SheetGrid</c> may describe a print area rather than the whole sheet", and
/// <c>SheetGridBuilder.Build</c> materialises exactly the range FS-03 §4 chose. A sheet
/// whose <c>_xlnm.Print_Area</c> lists two rectangles (§4.1) therefore has two engine grids, and this
/// record models one. So an adapter owes the sheet's widths and heights for every index from 1, and
/// a multi-range area leaves it indices no §2 pass measured —
/// <c>Areas!$H$1:$M$40,Areas!$A$1:$F$40</c> is measured over columns 1–6 and 8–13 and never asks
/// about column 7.</para>
/// <para><strong>What an adapter owes there is a record, not a refusal, and the front that publishes
/// the layout surface settled it.</strong> This record used to ask for
/// <c>SheetGeometryOutcome.Unavailable</c> at an index the adapter could not resolve, on the reading
/// that an invented extent "moves every rectangle on that area's pages". <b>That reading was wrong,
/// and FS-03 §13.1 property 2 states why:</b> every offset <see cref="WorkbookProbeMapping"/> reads
/// is subtracted from another offset on the same page, the range is clipped to that page's slice
/// first, and a slice lies wholly inside one area — so both ends of every difference are indices one
/// §2 pass measured and the unmeasured index cancels. Refusing instead would void every region on
/// every sheet whose print area does not start at <c>A1</c>, which is the ordinary sheet.
/// <c>LayoutProbeGeometry</c> therefore fills such an index with <b>zero</b> and records it; the one
/// real cost is that a reader of this array alone cannot tell a gap from a hidden line, which is why
/// it is written down there, in FS-13 §3 step 4, and pinned by a test over that fixture rather than
/// left to be rediscovered. What stays mechanical is the other half: a page whose own slice runs past
/// these metrics makes the source unavailable (<c>WorkbookProbeMapping.TryPageWindows</c>), so a grid
/// holding one area's lines and a page slice naming another's is refused rather than mis-placed.</para>
/// <para>Nothing here is a cumulative offset. FS-03 §13 says why: "a stored offset is a second
/// encoding of the same fact, free to disagree with the widths it was derived from", so the prefix
/// sums are computed once per sheet by the consumer that needs them.</para>
/// </remarks>
internal sealed record SheetProbeGrid(
    IReadOnlyList<double> ColWidthsPt,
    IReadOnlyList<double> RowHeightsPt);

/// <summary>
/// One output page's share of a sheet, and where that share lands on the page.
/// </summary>
/// <param name="Page">
/// The 1-based page number in the document the candidate render produced — the same numbering
/// <see cref="ProbeRegion.Page"/> and <see cref="RasterPagePair"/> use, not a per-sheet count.
/// </param>
/// <param name="R1">First body row on the page, 1-based inclusive; excludes repeated title rows.</param>
/// <param name="R2">Last body row on the page, 1-based inclusive.</param>
/// <param name="C1">First body column on the page, 1-based inclusive; excludes repeated title columns.</param>
/// <param name="C2">Last body column on the page, 1-based inclusive.</param>
/// <param name="OriginXPt">
/// The page x, in points from the page's left edge, of the <em>body</em> slice's top-left corner —
/// after FS-03 §6.1's repeated titles and after §6.5's centering and scale.
/// </param>
/// <param name="OriginYPt">The page y of the same corner, from the page's top edge.</param>
/// <param name="Scale">FS-03 §5.3's <c>s/100</c>: sheet-space points per page point on this page.</param>
/// <remarks>
/// <para><strong>The body's corner, not the block's.</strong> FS-03 §6.5 places a content block
/// that is "titles + body slice at final scale", so a page whose slice repeats title rows has its
/// body below the block's own origin. Carrying the body corner means this seam models no title
/// rule at all: whoever computes the geometry applies §6.1 and §6.5, and the mapping below only
/// ever adds a scaled sheet-space delta to a corner it was handed.</para>
/// <para>FS-03 §6.3's slice is deliberately geometry-free and §6.5's placement is the geometry
/// beside it; this record is the pair, because a probe region needs both and the two are always
/// read together.</para>
/// <para><strong>No area index.</strong> FS-03 §6.4 concatenates a sheet's print areas' pages in
/// the order §4.1 listed them, and the engine's own page records carry which area each came from;
/// this one does not, because the mapping never asks — a page is placed from its own slice against
/// the sheet's metrics. That is sound only while <see cref="SheetProbeGrid"/> is one grid for the
/// whole sheet, which is the shape its remarks state and the obligation they put on an adapter.
/// Carrying an area index here is the fuller remedy if a multi-area sheet ever needs one.</para>
/// </remarks>
internal sealed record SheetProbePage(
    int Page,
    int R1,
    int R2,
    int C1,
    int C2,
    double OriginXPt,
    double OriginYPt,
    double Scale);

/// <summary>One sheet's grid metrics and the pages it printed.</summary>
/// <param name="Grid">The resolved column widths and row heights.</param>
/// <param name="Pages">
/// The sheet's pages, in output order (FS-03 §6.4). Empty for a sheet that printed nothing — which
/// is a measurement, not a gap: FS-03 §4.2 emits zero pages for a sheet with no significant cells.
/// </param>
internal sealed record SheetProbeGeometry(
    SheetProbeGrid Grid,
    IReadOnlyList<SheetProbePage> Pages);

/// <summary>
/// One sheet's geometry, or the reason it could not be computed.
/// </summary>
/// <param name="Geometry">The grid and the pages, or null when neither could be had.</param>
/// <param name="UnavailableReason">Why not, or null when it could.</param>
internal sealed record SheetGeometryOutcome(SheetProbeGeometry? Geometry, string? UnavailableReason)
{
    /// <summary>Whether the geometry was computed.</summary>
    internal bool Available => UnavailableReason is null;

    /// <summary>An outcome for a sheet whose geometry was computed.</summary>
    /// <param name="geometry">The grid and the pages.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="geometry"/> is null.</exception>
    internal static SheetGeometryOutcome Found(SheetProbeGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        return new SheetGeometryOutcome(geometry, null);
    }

    /// <summary>An outcome for a sheet whose geometry could not be computed.</summary>
    /// <param name="reason">Why not, in one clause and without a trailing stop.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is null or blank.</exception>
    internal static SheetGeometryOutcome Unavailable(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new SheetGeometryOutcome(null, reason);
    }
}

/// <summary>
/// The layout half of FS-13 §3 step 4's third region source: "grid metrics and pagination".
/// </summary>
/// <remarks>
/// <para><strong>An interface and not a call into <c>Rendlio.Layout</c>, because this project may
/// declare no <c>ProjectReference</c> at all</strong>
/// (<c>EngineEdgeContainmentTests.The_lifted_pipeline_declares_no_project_reference_of_its_own</c>).
/// So the metrics arrive as plain numbers and the implementation lives one project up, in
/// <c>tests/Rendlio.Harness.Cli</c>, where the engine edge already is.</para>
/// <para><strong>What the seam looked like when it was written, and what changed.</strong> RE-637
/// measured <c>src/Rendlio.Layout</c> on 2026-11-21 and found nothing to call: <c>SheetGridBuilder</c>
/// (FS-03 §2/§3), <c>SheetPaginator</c> (§6.3) and <c>PageGeometry</c> (§6.5) were all
/// <see langword="internal"/>, as were the records carrying their output, and the published entry
/// point returned a <c>DocumentIr</c> whose pages carry no sheet, no slice and no grid. So the only
/// implementation was one that recorded its own absence. <b>RE-1073 published the route</b> — FS-03
/// §13.1's <c>LayoutProbe.Pages</c>, static and obliging its caller to name no <c>Rendlio.Report</c>
/// type — and RE-1077 wrote the implementation over it (<c>LayoutProbeGeometry</c>), which is exactly
/// the "second implementation of this interface" this paragraph used to reserve. What a <c>score</c>
/// run could not then do was <em>compose the call</em>: two of that route's six arguments are FS-01
/// reader outputs and reading them took a <c>ReportBuilder</c> the tool may not bind. RE-1086 closed
/// that from FS-01's side — §3.1 publishes a report-free form of the intake — so a run now wires the
/// real geometry and the <c>HRN013</c> for a workbook-backed run is gone. The mapping below was
/// unaffected throughout: it is the harness's own arithmetic over whatever metrics it is
/// given.</para>
/// </remarks>
internal interface ISheetProbeGeometry
{
    /// <summary>Computes one sheet's grid metrics and pages.</summary>
    /// <param name="sheetName">The sheet's name, verbatim from <c>sheet/@name</c>.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>
    /// The geometry, or why it could not be computed. <b>One grid for the sheet, and every page it
    /// printed</b> — not one call per print area: FS-03 §4.1 may give a sheet several, and
    /// <see cref="SheetProbeGrid"/>'s remarks state what an implementation over such a sheet owes.
    /// </returns>
    public SheetGeometryOutcome For(string sheetName, CancellationToken ct = default);
}

/// <summary>
/// FS-13 §3 step 4's "mapped through grid metrics and pagination to per-page rectangles".
/// </summary>
/// <remarks>
/// <para><strong>What this owns, and what it takes as given.</strong> The grid metrics and the page
/// slices are FS-03's and arrive on a <see cref="SheetProbeGeometry"/>; the arithmetic from a cell
/// box or a drawing anchor to a rectangle on each page it paints is step 4's own, and is here. The
/// two are kept apart so that neither can quietly re-derive the other — a harness that computed a
/// column width would be a fixture following the code under test.</para>
/// <para><strong>Prefix sums are computed once per sheet.</strong> FS-03 §13 states them as prefix
/// sums over the grid in index order, and building the two cumulative arrays once means every
/// reference to the offset of column <c>c</c> is the same <see cref="double"/> bit for bit. That is
/// what lets the page-window comparisons below be exact: a range whose right edge is a page
/// boundary and the page whose left edge is that boundary are comparing one number with itself, so
/// no tolerance has to be invented for the case FS-03 §1's tolerance does not cover.</para>
/// </remarks>
internal static class WorkbookProbeMapping
{
    /// <summary>
    /// The cumulative sheet-space offsets of one axis — <c>offsets[i]</c> is the distance from the
    /// sheet origin to the leading edge of the axis's <c>i + 1</c>th entry.
    /// </summary>
    /// <param name="extents">The per-entry extents in points, in index order.</param>
    /// <returns>
    /// <c>extents.Count + 1</c> offsets: the first is zero and the last is the axis's whole extent,
    /// so the trailing edge of the last entry is addressable without a special case.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="extents"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An extent is negative or not finite.</exception>
    internal static double[] Offsets(IReadOnlyList<double> extents)
    {
        ArgumentNullException.ThrowIfNull(extents);

        double[] offsets = new double[extents.Count + 1];
        for (int index = 0; index < extents.Count; index++)
        {
            double extent = extents[index];

            if (!double.IsFinite(extent) || extent < 0.0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(extents),
                    extent,
                    "A grid extent must be a finite, non-negative number of points; FS-03 §2.4 and "
                        + "§3.1 resolve a hidden entry to zero and never below it.");
            }

            offsets[index + 1] = offsets[index] + extent;
        }

        return offsets;
    }

    /// <summary>
    /// The sheet-space rectangle of a cell box: from the leading edge of its first row and column
    /// to the trailing edge of its last.
    /// </summary>
    /// <param name="colOffsets">The column axis's cumulative offsets.</param>
    /// <param name="rowOffsets">The row axis's cumulative offsets.</param>
    /// <param name="box">The cell box, 1-based and inclusive.</param>
    /// <returns>The rectangle in sheet-space points, or null when the box runs past the metrics.</returns>
    /// <remarks>
    /// A box outside the metrics yields null rather than a clamped rectangle: the metrics describe
    /// the grid the probe was given, and a range past its end is a range whose position nobody
    /// knows. <see cref="WorkbookProbeSource.Collect"/> turns that into an <c>HRN013</c> for the
    /// whole source rather than a rectangle in the wrong place — a page whose own slice is
    /// unplaceable goes the same way, through <see cref="TryPageWindows"/>.
    /// </remarks>
    internal static RectPt? SheetRect(double[] colOffsets, double[] rowOffsets, CellBox box)
    {
        ArgumentNullException.ThrowIfNull(colOffsets);
        ArgumentNullException.ThrowIfNull(rowOffsets);

        if (box.Col1 < 1
            || box.Row1 < 1
            || box.Col2 < box.Col1
            || box.Row2 < box.Row1
            || box.Col2 >= colOffsets.Length
            || box.Row2 >= rowOffsets.Length)
        {
            return null;
        }

        double left = colOffsets[box.Col1 - 1];
        double top = rowOffsets[box.Row1 - 1];

        return new RectPt(left, top, colOffsets[box.Col2] - left, rowOffsets[box.Row2] - top);
    }

    /// <summary>
    /// A conditional-formatting range's box, clipped to the extent the metrics describe — FS-13
    /// <c>OPEN-27</c>.
    /// </summary>
    /// <param name="colOffsets">The column axis's cumulative offsets.</param>
    /// <param name="rowOffsets">The row axis's cumulative offsets.</param>
    /// <param name="box">The range's box as the <c>@sqref</c> states it, 1-based and inclusive.</param>
    /// <param name="clipped">
    /// The box cut to the extent, or <see langword="null"/> when the range begins outside it — a
    /// range no page of this sheet shows, and so a region there is none of rather than a gap.
    /// </param>
    /// <returns>
    /// <see langword="false"/> only when <paramref name="box"/> is not a box at all, which the
    /// <c>@sqref</c> grammar cannot produce and the caller refuses.
    /// </returns>
    /// <remarks>
    /// <para><strong>Why a CF range is clipped where a chart frame on a sheet that printed is
    /// refused.</strong> FS-01 §4.6
    /// expands <c>A:A</c> to rows 1..1 048 576 and FS-03 §4.1 clamps to the same sheet limits, so a
    /// whole-column <c>@sqref</c> arrives as a box no grid a sheet is paginated over can hold — and
    /// it is ordinary input, not an exotic shape: <c>ConditionalFormattingReader</c> records that
    /// Excel's own output spells a whole column <c>A1:A1048576</c>, and FS-04's <b>W2509</b> exists
    /// for a "whole-column CF range". The engine does not refuse such a range. It <em>intersects</em>
    /// it: FS-04 §4 intersects a rule's ranges with FS-01 §3's used range, <c>CfDomain</c> implements
    /// that, and W2509's message is what it amounts to — "whole-column CF range evaluated over
    /// rendered cells only". That is the half this method borrows.</para>
    /// <para><strong>The extent is not borrowed, and saying so is the point of this paragraph.</strong>
    /// What arrives here is the grid the sheet was paginated over, which FS-03 §4 builds per print
    /// area: §4.1's <c>_xlnm.Print_Area</c> is "not trimmed", §4.2's rectangle is trimmed on all four
    /// sides, and <c>SheetGridBuilder.Build</c> materialises whichever §4 chose ("a
    /// <c>SheetGrid</c> may describe a print area rather than the whole sheet"). FS-04 §4 names
    /// §4.2's trimmed print range as exactly what its own clip is <em>not</em> — it "would therefore
    /// define a rule's domain in terms of its own output" — so these metrics need not be FS-01 §3's
    /// used range and nothing here claims they are. Two consequences. The clip changes no rectangle
    /// that is <em>emitted</em>: every page slice lies inside these metrics (one that does not
    /// refuses the sheet, through <c>TryPageWindows</c>), so the area cut away is area no page shows,
    /// and clipping rather than refusing differs only in whether one range voids the sheet's whole
    /// region set. And where the extent is wider than the cells the engine paints CF on — a §4.1 area
    /// reaching past them — the box is wider too, and FS-13 §3.1 attributes findings there to CF.
    /// That residual is <c>OPEN-27</c>'s, not this method's: the seam is handed one extent and the
    /// pages are indexed into it, so requiring the used range instead would leave such a print area
    /// unplaceable and refuse the sheet outright.</para>
    /// <para>A chart frame gets the opposite treatment, and the reason for it has narrowed twice —
    /// at RE-1147 and again at RE-1162 phase 4a. The engine <em>does</em> read drawing anchors now —
    /// <c>Rendlio.Ooxml.DrawingReader</c> takes them into <c>Sheet.Drawings</c> and FS-03 §14's
    /// <c>AnchorGeometry</c> resolves each to a rectangle — since RE-1163 §12's layer 7 maps that
    /// rectangle onto the pages that hold it, since phase 4a it draws FS-19's autoshapes,
    /// connectors and groups into it, and since RE-1244 it draws a <em>chart</em> too: that arm
    /// paints through <c>LayoutInputs.ChartPainter</c>, and <c>WorkbookConversion</c> composes one on
    /// every conversion. The premise this refusal used to rest on is therefore gone, and the refusal
    /// stands without it: a frame outside the metrics is on no page at all, so clipping it to them
    /// would not trim a rectangle but move one, onto the edge of the grid where nothing is drawn.
    /// That is a guess whatever the frame's family renders, where the clip above only removes area
    /// no page shows — so on a sheet that <em>printed</em>, an anchor outside the metrics stays a
    /// refusal.
    /// <strong>On a sheet that printed no page it does not</strong>, and that is not a clip either:
    /// such a sheet's grid is empty, so every anchor on it is past the metrics, and there is no page
    /// for the frame to be missing from. <c>WorkbookProbeSource.Collect</c>'s chart arm is where that
    /// is taken, on the same argument the paragraph below makes for a range beginning past the
    /// extent — no region and no diagnostic, because none was missed.</para>
    /// <para><strong>Beginning outside the extent is a measurement, not a gap.</strong> A range whose
    /// first row is past the last row of the grid meets no page of the sheet, so there is no region
    /// to measure and none was missed. That is the one arm of this method that returns null without
    /// the source being refused for it.</para>
    /// <para>FS-13 §3 step 4 states no clip of its own, which is why this is an Open row rather than
    /// a reading taken silently. It is not recorded per region: the harness has no info-severity
    /// code to raise (the HRN table is closed and W2509 is the engine's, not this project's), and a
    /// <c>clipped</c> flag on <see cref="ProbeRegion"/> would widen a seam three sources share for
    /// one producer's benefit. The Open row carries the record, and names that flag as the remedy if
    /// step 6 turns out to need it.</para>
    /// </remarks>
    internal static bool TryClipCfBox(
        double[] colOffsets,
        double[] rowOffsets,
        CellBox box,
        out CellBox? clipped)
    {
        ArgumentNullException.ThrowIfNull(colOffsets);
        ArgumentNullException.ThrowIfNull(rowOffsets);

        clipped = null;

        if (box.Col1 < 1 || box.Row1 < 1 || box.Col2 < box.Col1 || box.Row2 < box.Row1)
        {
            // Not a box, so not clippable either. Refused by the caller: an `@sqref` of this shape
            // never leaves the grammar, so reaching here is a defect rather than a workbook.
            return false;
        }

        // The last addressable line of each axis: `Offsets` is one longer than its extent list, so
        // an eight-column grid has nine offsets and column 8 is the last.
        int lastCol = colOffsets.Length - 1;
        int lastRow = rowOffsets.Length - 1;

        if (box.Col1 <= lastCol && box.Row1 <= lastRow)
        {
            clipped = new CellBox(
                box.Row1,
                box.Col1,
                Math.Min(box.Row2, lastRow),
                Math.Min(box.Col2, lastCol));
        }

        return true;
    }

    /// <summary>
    /// The sheet-space rectangle of a chart frame: its <c>xdr:from</c> corner plus either its
    /// <c>xdr:to</c> corner or its <c>xdr:ext</c>.
    /// </summary>
    /// <param name="colOffsets">The column axis's cumulative offsets.</param>
    /// <param name="rowOffsets">The row axis's cumulative offsets.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>The rectangle in sheet-space points, or null when a corner runs past the metrics.</returns>
    /// <remarks>
    /// The corners are ordered after they are resolved, not before: which of two anchor cells is
    /// the upper-left one is a fact about the grid — a hidden column between them has zero width —
    /// and ordering the cell indices instead would swap the offsets with them.
    /// </remarks>
    internal static RectPt? SheetRect(double[] colOffsets, double[] rowOffsets, ChartFrame frame)
    {
        ArgumentNullException.ThrowIfNull(colOffsets);
        ArgumentNullException.ThrowIfNull(rowOffsets);
        ArgumentNullException.ThrowIfNull(frame);

        if (!Corner(colOffsets, rowOffsets, frame.From, out double fromX, out double fromY))
        {
            return null;
        }

        double toX;
        double toY;

        if (frame.To is { } far)
        {
            if (!Corner(colOffsets, rowOffsets, far, out toX, out toY))
            {
                return null;
            }
        }
        else
        {
            // A oneCellAnchor's extent is an absolute size, so it needs no second cell — which is
            // also why it cannot be ordered against one.
            toX = fromX + (frame.ExtWidthPt ?? 0.0);
            toY = fromY + (frame.ExtHeightPt ?? 0.0);
        }

        return new RectPt(
            Math.Min(fromX, toX),
            Math.Min(fromY, toY),
            Math.Abs(toX - fromX),
            Math.Abs(toY - fromY));
    }

    /// <summary>
    /// Each page's own slice as a sheet-space window — the frame every range on the sheet is
    /// clipped to.
    /// </summary>
    /// <param name="colOffsets">The column axis's cumulative offsets.</param>
    /// <param name="rowOffsets">The row axis's cumulative offsets.</param>
    /// <param name="pages">The sheet's pages, in output order.</param>
    /// <param name="windows">One window per page, in the same order; empty when one is unplaceable.</param>
    /// <param name="unplaceablePage">
    /// The <see cref="SheetProbePage.Page"/> of the first page whose slice runs past the metrics, or
    /// zero when every page placed.
    /// </param>
    /// <returns><see langword="false"/> when a page's own slice is outside the metrics.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>
    /// <para><strong>Computed once per sheet, and that is the point.</strong> A page's window is a
    /// property of the sheet's pagination, not of any range on it, so checking it per range would
    /// ask the same question once per rectangle and — worse — could answer it differently for two
    /// rectangles on one sheet. Hoisting it here means <see cref="Regions"/> takes windows that are
    /// known to exist and has no unplaceable-page arm to get wrong.</para>
    /// <para>A page whose slice runs past the supplied metrics describes a grid this mapping was not
    /// given, and there is no honest rectangle for it. It is the caller's business because the
    /// remedy is to make the whole source unavailable: a page silently contributing nothing is
    /// indistinguishable from a page with nothing on it, which is the one confusion the region seam
    /// exists to prevent.</para>
    /// </remarks>
    internal static bool TryPageWindows(
        double[] colOffsets,
        double[] rowOffsets,
        IReadOnlyList<SheetProbePage> pages,
        out RectPt[] windows,
        out int unplaceablePage)
    {
        ArgumentNullException.ThrowIfNull(colOffsets);
        ArgumentNullException.ThrowIfNull(rowOffsets);
        ArgumentNullException.ThrowIfNull(pages);

        windows = [];
        unplaceablePage = 0;

        var placed = new RectPt[pages.Count];

        for (int index = 0; index < pages.Count; index++)
        {
            SheetProbePage page = pages[index];
            RectPt? window = SheetRect(
                colOffsets,
                rowOffsets,
                new CellBox(page.R1, page.C1, page.R2, page.C2));

            if (window is not { } slice)
            {
                unplaceablePage = page.Page;
                return false;
            }

            placed[index] = slice;
        }

        windows = placed;

        return true;
    }

    /// <summary>
    /// The pages one sheet-space rectangle paints, and its rectangle on each of them.
    /// </summary>
    /// <param name="pages">The sheet's pages, in output order.</param>
    /// <param name="windows">
    /// Their sheet-space windows, from <see cref="TryPageWindows"/> and in the same order.
    /// </param>
    /// <param name="sheetRect">The rectangle in sheet-space points.</param>
    /// <param name="kind">Which kind of probe region it is.</param>
    /// <param name="source">The <see cref="IRegionSource.Name"/> to record on each region.</param>
    /// <returns>One region per page the rectangle paints, in page order.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="windows"/> does not hold one window per page.
    /// </exception>
    /// <remarks>
    /// <para><strong>A range crossing a page break yields a rectangle on each page.</strong> That
    /// is the whole reason this returns a list: FS-13 §3 step 4 measures a region against one
    /// page's raster, and a CF range broken across two pages is two regions, each clipped to its
    /// page's slice. A single rectangle spanning both would measure pixels that are not there.</para>
    /// <para>The clip is against the page's <em>slice</em> in sheet space, not against the page's
    /// paper. FS-03 §6.6 clips a column at the page edge, so the slice is the authority on what the
    /// page shows; the paper is where it landed.</para>
    /// </remarks>
    internal static IReadOnlyList<ProbeRegion> Regions(
        IReadOnlyList<SheetProbePage> pages,
        RectPt[] windows,
        RectPt sheetRect,
        RegionKind kind,
        string source)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(source);

        if (windows.Length != pages.Count)
        {
            // The two lists are read by index, so a mismatch would clip a range to another page's
            // window — a rectangle in the wrong place rather than an exception.
            throw new ArgumentException(
                $"{pages.Count} page(s) were given {windows.Length} window(s). TryPageWindows "
                    + "produces one per page, in the same order.",
                nameof(windows));
        }

        List<ProbeRegion> regions = [];

        for (int index = 0; index < pages.Count; index++)
        {
            SheetProbePage page = pages[index];
            RectPt slice = windows[index];

            double left = Math.Max(sheetRect.LeftPt, slice.LeftPt);
            double top = Math.Max(sheetRect.TopPt, slice.TopPt);
            double right = Math.Min(sheetRect.RightPt, slice.RightPt);
            double bottom = Math.Min(sheetRect.BottomPt, slice.BottomPt);

            if (right <= left || bottom <= top)
            {
                continue;
            }

            regions.Add(new ProbeRegion(
                page.Page,
                kind,
                new RectPt(
                    page.OriginXPt + ((left - slice.LeftPt) * page.Scale),
                    page.OriginYPt + ((top - slice.TopPt) * page.Scale),
                    (right - left) * page.Scale,
                    (bottom - top) * page.Scale),
                source));
        }

        return regions;
    }

    /// <summary>One anchor corner in sheet-space points.</summary>
    /// <param name="colOffsets">The column axis's cumulative offsets.</param>
    /// <param name="rowOffsets">The row axis's cumulative offsets.</param>
    /// <param name="cell">The corner.</param>
    /// <param name="x">Its sheet-space x.</param>
    /// <param name="y">Its sheet-space y.</param>
    /// <returns><see langword="true"/> when the cell is inside the metrics.</returns>
    /// <remarks>
    /// The offset is added to the cell's leading edge and is not clamped to the cell's extent.
    /// ECMA-376 states <c>xdr:colOff</c>/<c>xdr:rowOff</c> as an EMU offset from the cell's origin
    /// and bounds it by nothing, so an offset reaching past its own cell is well-formed input and
    /// clamping it would move the frame rather than report it. How a producer comes to write one is
    /// not established by anything in this tree, and nothing here is claimed about it.
    /// </remarks>
    private static bool Corner(
        double[] colOffsets,
        double[] rowOffsets,
        AnchorCell cell,
        out double x,
        out double y)
    {
        x = 0.0;
        y = 0.0;

        if (cell.Col1 < 1
            || cell.Row1 < 1
            || cell.Col1 > colOffsets.Length
            || cell.Row1 > rowOffsets.Length)
        {
            return false;
        }

        x = colOffsets[cell.Col1 - 1] + cell.ColOffPt;
        y = rowOffsets[cell.Row1 - 1] + cell.RowOffPt;

        return true;
    }
}

/// <summary>
/// FS-13 §3 step 4's third region source: chart frames and CF ranges from the workbook, mapped to
/// per-page rectangles.
/// </summary>
/// <remarks>
/// <para><strong>Two halves, either of which can be missing, and the diagnostic says which.</strong>
/// The source is unavailable — an explicitly empty set, a <see cref="RegionSourceRecord"/> and an
/// <c>HRN013</c> — when the workbook cannot be read, when a sheet's geometry cannot be computed, or
/// when a range falls outside the metrics the geometry supplied. The reason names the half and, for
/// the geometry case, what the workbook had already yielded: "3 chart frames and 2 CF ranges were
/// read, and none could be placed" is a different fact from "there is no workbook", and a run whose
/// region list is empty for the first reason must not read like the second.</para>
/// <para><strong>Never partially available.</strong> A source that returned the sheets it could
/// place and dropped the ones it could not would report a measured empty set for the sheets it
/// dropped, which is the one thing <see cref="RegionSourceOutcome"/> exists to make impossible. So
/// the first sheet that cannot be placed makes the whole source unavailable.</para>
/// <para><strong>A sheet that printed no page is not that case</strong>, and the distinction is the
/// whole reason <see cref="SheetGeometryOutcome"/> separates the two. Such a sheet's geometry is
/// <em>found</em> with an empty <see cref="SheetProbeGeometry.Pages"/> — the geometry half's stated
/// answer for a sheet FS-10's selection excluded or FS-03 §4.2 emitted no page for — so no
/// rectangle on it is on any page of the document, and contributing none is a measurement rather
/// than a drop. Both arms below take that reading where they meet it: a provider that derives its
/// grid from the pages it printed answers such a sheet with an empty grid too, which would
/// otherwise put every anchor and every range on the sheet past the metrics.</para>
/// </remarks>
internal sealed class WorkbookProbeSource : IRegionSource
{
    private readonly IWorkbookProbeReader workbook;
    private readonly ISheetProbeGeometry geometry;

    /// <summary>Composes the two halves of the workbook probe.</summary>
    /// <param name="workbook">The reader that supplies the anchors and the <c>@sqref</c>s.</param>
    /// <param name="geometry">The provider that supplies the grid metrics and the pages.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal WorkbookProbeSource(IWorkbookProbeReader workbook, ISheetProbeGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(geometry);

        this.workbook = workbook;
        this.geometry = geometry;
    }

    /// <inheritdoc/>
    public string Name => RegionSources.WorkbookProbesName;

    /// <inheritdoc/>
    public RegionSourceOutcome Collect(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        WorkbookProbeOutcome read = workbook.Read(ct);

        if (!read.Available)
        {
            return RegionSourceOutcome.Unavailable(read.UnavailableReason!);
        }

        WorkbookProbeSet set = read.Set!;
        List<ProbeRegion> regions = [];

        // Sheet by sheet, in the order the workbook lists them, so the region list is a pure
        // function of the package (FS-00 §3 R4). The geometry provider is asked once per sheet the
        // probe has something on, and never for a sheet it does not.
        foreach (string sheet in Sheets(set))
        {
            ct.ThrowIfCancellationRequested();

            SheetGeometryOutcome outcome = geometry.For(sheet, ct);

            if (!outcome.Available)
            {
                return RegionSourceOutcome.Unavailable(
                    $"sheet '{sheet}' of {workbook.Describe} could not be placed: "
                        + outcome.UnavailableReason
                        + $", so none of the {Summarise(set)} read from the workbook is contributed");
            }

            SheetProbeGeometry placed = outcome.Geometry!;
            double[] colOffsets = WorkbookProbeMapping.Offsets(placed.Grid.ColWidthsPt);
            double[] rowOffsets = WorkbookProbeMapping.Offsets(placed.Grid.RowHeightsPt);

            // The pages' own windows first, once for the sheet. A page whose slice runs past the
            // metrics has no honest rectangle, and every range on the sheet would be clipped to it,
            // so the answer is a recorded refusal rather than a shorter region list — which is what
            // a page contributing nothing looks like from the outside.
            if (!WorkbookProbeMapping.TryPageWindows(
                colOffsets,
                rowOffsets,
                placed.Pages,
                out RectPt[] windows,
                out int unplaceable))
            {
                return RegionSourceOutcome.Unavailable(Outside(
                    sheet,
                    $"page {unplaceable.ToString(CultureInfo.InvariantCulture)}'s own row/column "
                        + "slice"));
            }

            foreach (ChartFrame frame in set.ChartFrames.Where(
                frame => string.Equals(frame.SheetName, sheet, StringComparison.Ordinal)))
            {
                RectPt? rect = WorkbookProbeMapping.SheetRect(colOffsets, rowOffsets, frame);

                if (rect is not { } chart)
                {
                    if (placed.Pages.Count == 0)
                    {
                        // A sheet the document never printed has no page for the frame to be
                        // missing from, and its grid is empty — which puts every anchor past the
                        // metrics. Refusing there would discard every region on every OTHER sheet
                        // of the workbook over a frame that appears nowhere in the document, which
                        // is the opposite of what the geometry half composes an empty page list
                        // for. No region and no diagnostic, exactly as the CF arm below answers a
                        // range beginning past the grid: this is a measurement about the document.
                        //
                        // Ordinary input, not a hostile shape — though since RE-1147 not for the
                        // reason this comment used to give. FS-03 §4.2 clause (e) is implemented:
                        // a drawing anchor's rectangle joins the used range, so a worksheet whose
                        // only content is an embedded chart now DOES have a significant cell and
                        // does paginate. What still reaches this arm is a sheet the document
                        // printed no page of for one of §4.3's own reasons — FS-10's `--sheets`
                        // excluded it, or it is hidden, or nothing on it is significant — while
                        // the workbook half still finds its frame through the drawing
                        // relationship, because that half reads the package and not the pages.
                        //
                        // OPEN-27 is unnarrowed by this. A frame the metrics of a sheet that DID
                        // print do not reach is still refused below, because there a page exists
                        // that the frame is missing from and no clip could say where on it the
                        // chart belongs.
                        continue;
                    }

                    return RegionSourceOutcome.Unavailable(Outside(
                        sheet,
                        "the chart frame anchored at "
                            + $"r{frame.From.Row1}c{frame.From.Col1}"));
                }

                regions.AddRange(WorkbookProbeMapping.Regions(
                    placed.Pages,
                    windows,
                    chart,
                    RegionKind.Chart,
                    Name));
            }

            foreach (CfRange range in set.CfRanges.Where(
                range => string.Equals(range.SheetName, sheet, StringComparison.Ordinal)))
            {
                // Clipped to the extent, not refused over it — FS-13 OPEN-27. The engine
                // intersects a whole-column CF range rather than refusing it (FS-04 §4, W2509);
                // the extent here is the pagination's own grid and not FS-01 §3's used range, and
                // OPEN-27 states what that difference costs. A whole-column `@sqref` is ordinary
                // input, and refusing over one discarded every region in the workbook.
                if (!WorkbookProbeMapping.TryClipCfBox(
                    colOffsets,
                    rowOffsets,
                    range.Box,
                    out CellBox? inExtent))
                {
                    return RegionSourceOutcome.Unavailable(NotABox(sheet, range.Box));
                }

                if (inExtent is not { } box)
                {
                    // The range begins past the grid, so no page of this sheet shows any part of
                    // it. No region, and no diagnostic: this is a measurement about the workbook.
                    continue;
                }

                // No second refusal arm, because no input can reach one: `TryClipCfBox` yields a box
                // whose corners are at least 1, ordered, and capped at `min(…, last)` on both axes,
                // which is every condition `SheetRect` refuses a box for. The throw writes that
                // invariant down; it is not a case this can meet.
                RectPt cf = WorkbookProbeMapping.SheetRect(colOffsets, rowOffsets, box)
                    ?? throw new InvalidOperationException(
                        "The conditional-formatting range " + range.Box.ToString() + " clipped to "
                            + box.ToString() + ", which SheetRect then refused. TryClipCfBox and "
                            + "SheetRect disagree about what the metrics reach, which is a defect "
                            + "in this file rather than anything a workbook can cause.");

                regions.AddRange(WorkbookProbeMapping.Regions(
                    placed.Pages,
                    windows,
                    cf,
                    RegionKind.Cf,
                    Name));
            }
        }

        return RegionSourceOutcome.Found(regions);
    }

    /// <summary>Every sheet the probe set names, in first-mention order.</summary>
    /// <param name="set">The set.</param>
    /// <returns>The sheet names, deduplicated, in package order.</returns>
    private static IEnumerable<string> Sheets(WorkbookProbeSet set)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (string sheet in set.ChartFrames
            .Select(static frame => frame.SheetName)
            .Concat(set.CfRanges.Select(static range => range.SheetName)))
        {
            if (seen.Add(sheet))
            {
                yield return sheet;
            }
        }
    }

    /// <summary>How many frames and ranges a set holds, in words.</summary>
    /// <param name="set">The set.</param>
    /// <returns>A clause for a diagnostic.</returns>
    private static string Summarise(WorkbookProbeSet set) => string.Create(
        CultureInfo.InvariantCulture,
        $"{set.ChartFrames.Count} chart frame(s) and {set.CfRanges.Count} CF range(s)");

    /// <summary>The reason for a rectangle the supplied metrics do not reach.</summary>
    /// <param name="sheet">The sheet it is on.</param>
    /// <param name="what">
    /// Which rectangle it is, as a noun phrase carrying its own article — "the chart frame anchored
    /// at …", "page 2's own row/column slice".
    /// </param>
    /// <returns>A clause for a diagnostic.</returns>
    private string Outside(string sheet, string what) =>
        $"{what} on sheet '{sheet}' of {workbook.Describe} lies outside the grid metrics the "
            + "probe was given, so its position is not known";

    /// <summary>The reason for a CF range whose corners do not describe a rectangle.</summary>
    /// <param name="sheet">The sheet it is on.</param>
    /// <param name="box">The box as the <c>@sqref</c> produced it.</param>
    /// <returns>A clause for a diagnostic.</returns>
    /// <remarks>
    /// Distinct from <see cref="Outside"/> deliberately. Such a box is not somewhere the metrics
    /// cannot reach — it is not a box at all, an unordered pair of corners or an index below 1 — and
    /// "lies outside the grid metrics" would send a reader of the log to look at the grid. The
    /// <c>@sqref</c> grammar orders its corners and refuses a zero index, so reaching this is a
    /// defect in the reader rather than a fact about the workbook, and the box is still named so
    /// that the defect can be found from the log alone.
    /// </remarks>
    private string NotABox(string sheet, CellBox box) =>
        "the conditional-formatting range " + box.ToString() + $" on sheet '{sheet}' of "
            + workbook.Describe + " is not a rectangle — its corners are unordered or an index is "
            + "below 1, which the @sqref grammar cannot produce";
}
