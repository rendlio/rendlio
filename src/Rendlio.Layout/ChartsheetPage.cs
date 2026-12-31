using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// What FS-03 §4.3 decided for one chartsheet in the selection: its one page, and the chart frame
/// that page draws.
/// </summary>
/// <param name="Frame">
/// The chart frame drawn on the page, or <see langword="null"/> when the page draws none: a chart
/// frame that is hidden, set not to print, anchored to cells, or without an area. Excel prints the
/// page either way (§4.3).
/// </param>
/// <param name="SheetRect">
/// <paramref name="Frame"/>'s rectangle in the chartsheet's own space — <c>xdr:pos</c> and
/// <c>xdr:ext</c> taken directly (§14's third bullet) — or <see langword="null"/> exactly when
/// <paramref name="Frame"/> is. The page maps that space onto §5.4's printable body at scale 1.
/// </param>
/// <param name="Placement">
/// The page's placement: an empty slice (a chartsheet shows no cell), scale 1, and a block that is the
/// printable body itself, anchored at the body's top-left corner — the origin the frame's
/// <c>xdr:pos</c> is measured from.
/// </param>
internal sealed record ChartsheetPage(DrawingFrame? Frame, IrRect? SheetRect, PagePlacement Placement)
{
    /// <summary>
    /// The page transform §4.3 states: the chartsheet's drawing space mapped onto the printable body's
    /// top-left corner at scale 1 — no fit and no fill, because Excel prints the frame at the size its
    /// anchor states.
    /// </summary>
    internal FrameTransform Transform => new(Placement.OriginXPt, Placement.OriginYPt, 1.0);
}

/// <summary>
/// FS-03 §4.3 for a chartsheet: which page it prints, which of its drawing's frames that page draws,
/// and the <c>F-LAY-chartsheet</c> occurrences each of those decisions owes.
/// </summary>
/// <remarks>
/// <para>
/// <b>The rule is Excel's own, measured</b> (RE-1941): a chartsheet prints exactly one page, sized and
/// margined by its own <c>pageSetup</c> and <c>pageMargins</c> (§5). The chart is drawn at the size its
/// <c>xdr:absoluteAnchor</c> states, never fitted, with its corner at the printable body's corner plus
/// <c>xdr:pos</c>, and cut at the body. A chart frame that is hidden, set not to print, or anchored to
/// cells is drawn as nothing on a page that still prints.
/// </para>
/// <para>
/// <b>What stands beside the chart is not drawn, and the report says so.</b> Excel draws a shape of the
/// same drawing, in its place in the document's order; here it is <c>F-LAY-chartsheet</c>
/// <c>unsupported</c>. Excel itself never writes one: what a user draws on a chartsheet it stores in the
/// chart (<c>c:userShapes</c>), which is FS-05's.
/// </para>
/// <para>
/// <b>What Excel does not open, and this engine's reading of it</b> (FS-03 <b>OPEN-64</b>): a chartsheet
/// whose drawing holds no chart, or two charts. Without a chart there is no page; of two charts the
/// first in document order is drawn.
/// </para>
/// <para>
/// <b>Every frame of a chartsheet is decided here and nowhere else</b>: <c>DrawingFrames.Report</c>
/// and the images module both skip a chartsheet, so one frame is named once.
/// </para>
/// </remarks>
public static class Chartsheets
{
    /// <summary>
    /// The one wording for every <c>skipped</c> occurrence: <c>ReportBuilder.Add</c> keeps the first
    /// detail of an (id, status) pair, so the cases are told apart by their locations.
    /// </summary>
    internal const string SkippedDetail =
        "Excel prints nothing here either: an object of a chart sheet that is hidden, set not to print, "
        + "tied to cells or without an area (FS-03 section 4.3).";

    /// <summary>The one wording for every <c>unsupported</c> occurrence, for the same reason.</summary>
    internal const string UnsupportedDetail =
        "A chart sheet prints its chart and nothing else: another object on the sheet is not drawn, and a "
        + "chart sheet in which no chart can be found prints no page (FS-03 section 4.3).";

    /// <summary>
    /// FS-09 §5's diagnose reading of §4.3: the <c>F-LAY-chartsheet</c> occurrences a conversion of
    /// this chartsheet would record, and no page.
    /// </summary>
    /// <param name="sheet">The sheet; anything but a chartsheet records nothing.</param>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// Every decision §4.3 makes is a fact about the chartsheet's markup — which frames its drawing
    /// holds, of which kinds, anchored how — and none needs a page, so a diagnose and a conversion of
    /// one chartsheet record the same entries (FS-09 §5). Public for <c>DrawingLayer.Classify</c>'s
    /// reason: FS-09 §5's pipeline lives in <c>Rendlio.Engine</c>.
    /// </remarks>
    public static void Classify(Sheet sheet, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(report);

        if (sheet.Kind == SheetKind.Chartsheet)
        {
            _ = Choose(sheet, report);
        }
    }

    /// <summary>
    /// Whether a chartsheet prints a page at all — FS-09 §2's <c>printed</c> for a chartsheet the
    /// selection reaches, asked without recording anything.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>
    /// <see langword="true"/> for a chartsheet whose drawing holds a chart frame; <see langword="false"/>
    /// for any other chartsheet and for every sheet of another kind.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    public static bool Prints(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        return sheet.Kind == SheetKind.Chartsheet && FirstChartFrame(sheet) is not null;
    }

    /// <summary>
    /// §4.3 for one chartsheet the selection reaches: its page, or <see langword="null"/> when it prints
    /// none, with every occurrence the decision owes recorded on the way.
    /// </summary>
    /// <param name="sheet">A chartsheet.</param>
    /// <param name="setup">Its page setup, resolved by <see cref="PageSetupResolver"/>.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>The page, or <see langword="null"/>.</returns>
    internal static ChartsheetPage? Decide(Sheet sheet, ResolvedPageSetup setup, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(report);

        (bool prints, DrawingFrame? frame, IrRect? rect) = Choose(sheet, report);
        if (!prints)
        {
            return null;
        }

        IrRect body = PageGeometry.BodyRect(setup);

        // The block a chartsheet's page shows is the printable body itself, and the slice is empty —
        // first row and column 1, last 0 — because there is no cell on the page to name.
        var placement = new PagePlacement(
            new PageSlice(AreaIndex: 0, RowBand: 0, ColStrip: 0, R1: 1, R2: 0, C1: 1, C2: 0, TitleRows: false, TitleCols: false),
            ScaleFactor: 1.0,
            BlockWidthPt: body.W,
            BlockHeightPt: body.H,
            OriginXPt: body.X,
            OriginYPt: body.Y);

        return new ChartsheetPage(frame, rect, placement);
    }

    /// <summary>
    /// The decision itself, shared by the conversion and the diagnose so the two cannot record
    /// different entries for one chartsheet.
    /// </summary>
    private static (bool Prints, DrawingFrame? Frame, IrRect? Rect) Choose(Sheet sheet, ReportBuilder report)
    {
        var location = ReportLocation.ForSheet(sheet.Name);

        if (FirstChartFrame(sheet) is not { } chart)
        {
            // OPEN-64: no chart, no page, and one occurrence for the sheet.
            report.Add(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported, location, UnsupportedDetail);
            return (false, null, null);
        }

        // The page prints whatever becomes of the frame below: Excel prints a hidden or cell-anchored
        // chart frame's page with nothing in it.
        report.Add(Features.F_LAY_Chartsheet, FeatureStatus.Rendered, location);

        // Whatever else the drawing holds is not on the page: a hidden object is none in Excel either,
        // every other one is a loss.
        foreach (DrawingFrame frame in sheet.Drawings)
        {
            if (ReferenceEquals(frame, chart))
            {
                continue;
            }

            bool prints = frame is { Hidden: false, PrintsWithSheet: true };
            report.Add(
                Features.F_LAY_Chartsheet,
                prints ? FeatureStatus.Unsupported : FeatureStatus.Skipped,
                DrawingFrames.Locate(sheet, frame),
                prints ? UnsupportedDetail : SkippedDetail);
        }

        // Measured: a chart frame that is hidden, set not to print, anchored to cells, or without an
        // area prints nothing in Excel. An absolute anchor that states no rectangle has none to draw.
        if (chart is { Hidden: false, PrintsWithSheet: true }
            && AnchorGeometry.AbsoluteRect(chart.Anchor) is { W: > 0.0, H: > 0.0 } rect)
        {
            return (true, chart, rect);
        }

        report.Add(Features.F_LAY_Chartsheet, FeatureStatus.Skipped, DrawingFrames.Locate(sheet, chart), SkippedDetail);
        return (true, null, null);
    }

    /// <summary>The first chart graphic frame of the chartsheet's drawing, in document order.</summary>
    private static DrawingFrame? FirstChartFrame(Sheet sheet)
    {
        foreach (DrawingFrame frame in sheet.Drawings)
        {
            if (frame is { Kind: DrawingFrameKind.GraphicFrame, Graphic: GraphicFrameContent.Chart })
            {
                return frame;
            }
        }

        return null;
    }
}
