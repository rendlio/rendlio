using System.Globalization;
using Rendlio.Harness.Pipeline;
using Rendlio.Layout;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Text;

namespace Rendlio.Harness.Cli;

/// <summary>
/// FS-13 §3 step 4's layout half — "mapped through grid metrics and pagination" — over FS-03
/// §13.1's probe surface.
/// </summary>
/// <remarks>
/// <para><strong>It reads the engine's pagination; it does not re-derive it.</strong>
/// <c>LayoutProbe.Pages</c> runs FS-03 §4–§6 through the same <c>LayoutEngine</c> pass a conversion
/// runs, so the grid metrics here are the ones the document was drawn from and the page boundaries
/// are the ones it was cut at. That is the whole point of the seam: a harness that computed a column
/// width would be a fixture following the code under test, and it would disagree with the render on
/// exactly the workbooks a run is measuring.</para>
/// <para><strong>Probed once per workbook, served per sheet.</strong>
/// <see cref="ISheetProbeGeometry.For"/> is asked once per sheet the workbook half has something on,
/// and <c>LayoutProbe.Pages</c> paginates the whole selection in one call — so calling it inside
/// <see cref="For"/> would re-paginate the workbook once per sheet. The pages are taken on the first
/// ask and grouped by <c>ProbePage.SheetName</c>; there is no locking, because nothing in this tool
/// asks two sheets at once (<c>WorkbookProbeSource.Collect</c> walks them in order, so that the
/// region list is a pure function of the package — FS-00 §3 R4).</para>
/// <para><strong>What is put in a sheet-grid gap, and why it cannot move a rectangle.</strong>
/// <see cref="SheetProbeGrid"/> is one dense-from-index-1 array per sheet and the engine's grid is
/// one per print <em>area</em> (FS-03 §13.1 property 2), so a sheet whose <c>_xlnm.Print_Area</c>
/// lists <c>$H$1:$M$40,$A$1:$F$40</c> is measured over columns 1–6 and 8–13 and no §2 pass ever asks
/// about column 7. This composes the sheet array from the per-page grids and leaves such an index at
/// <b>zero</b> — recorded here, in FS-13 §3 step 4's amendment, and pinned by
/// <c>LayoutProbeGeometryTests</c>, because zero is the same value the seam gives a hidden line and a
/// reader of the array alone could not tell the two apart.
/// It cannot move a rectangle that is emitted, and the reason is FS-03 §13.1's own: every offset
/// <c>WorkbookProbeMapping</c> reads is subtracted from another offset on the same page
/// (<c>left - slice.LeftPt</c>), the mapping clips every range to its page's slice before doing so,
/// and a page's slice lies wholly inside one area — so both ends of every difference are indices the
/// same §2 pass measured, and the collapsed gap cancels. Two areas cannot bleed into one another
/// either: their index ranges are disjoint, so flattening the gap to zero lays them end to end
/// rather than overlapping them.</para>
/// <para><strong>Nothing here names a <c>Rendlio.Report</c> type, and that is a constraint rather
/// than an accident.</strong> The HRN namespace sits outside the engine's W-ranges so that a
/// measuring apparatus cannot write into a user's report, and
/// <c>HrnTableTests.The_tool_cannot_reach_a_compat_report</c> asserts it over the assembly references
/// the compiler emitted. FS-03 §13.1 shaped <c>LayoutProbe.Pages</c> around exactly that — static, no
/// accumulator parameter, no report type on <c>ProbePage</c>. What it does not settle is where the
/// <see cref="WorkbookModel"/> and the <see cref="StyleTable"/> come from: see
/// <see cref="Unhosted"/>.</para>
/// </remarks>
internal sealed class LayoutProbeGeometry : ISheetProbeGeometry
{
    /// <summary>
    /// Why this tool cannot compose the probe's own arguments, in one clause and without a trailing
    /// stop.
    /// </summary>
    /// <remarks>
    /// A constant because two readers need it: the <c>HRN013</c> a run emits, and the tests that
    /// hold that diagnostic against it rather than against a paraphrase. <b>Measured, not inferred
    /// — 2026-11-22:</b> one <c>new ReportBuilder(ParseWarnings.Messages)</c> in this project put
    /// <c>Rendlio.Report</c> into <c>typeof(Program).Assembly.GetReferencedAssemblies()</c> and
    /// reddened <c>HrnTableTests.The_tool_cannot_reach_a_compat_report</c>.
    /// </remarks>
    internal const string UnhostedReason =
        "FS-03 §13.1's probe route is published and this project implements the seam over it "
        + "(LayoutProbeGeometry), but two of LayoutProbe.Pages' six arguments are FS-01 reader "
        + "outputs — WorkbookReader.Read for the model, whose sheets additionally need "
        + "WorksheetReader.Read or Sheet.Print is null for every one of them, and "
        + "StyleTableReader.Read for the style table — and all three take a ReportBuilder, which "
        + "tests/Rendlio.Harness.Cli may not bind "
        + "(HrnTableTests.The_tool_cannot_reach_a_compat_report), so a run has no report-free FS-01 "
        + "intake to compose the call from";

    private readonly WorkbookModel model;
    private readonly RenderOptions options;
    private readonly StyleTable styles;
    private readonly FontResolverOptions fontOptions;
    private readonly ResourceLimits limits;
    private readonly DateOnly cfReferenceDate;

    private Dictionary<string, SheetGeometryOutcome>? probed;
    private string? refused;

    /// <summary>Composes the layout half over one workbook.</summary>
    /// <param name="model">
    /// The FS-01 model, with every worksheet part read into it. A model whose sheets were not
    /// streamed carries no <c>Sheet.Print</c> and paginates to nothing, which this cannot detect and
    /// would report as a sheet that printed no pages.
    /// </param>
    /// <param name="options">
    /// The options the candidate render was invoked with. The same (model, options) that produced
    /// the document produce that document's pages here, in the same order — so a probe page's number
    /// is the rasterised page's number (FS-03 §13.1 property 1).
    /// </param>
    /// <param name="styles">The workbook's style table (FS-01 §6).</param>
    /// <param name="fontOptions">
    /// FS-06 §1's font sources — <b>the render's own</b>, never a default. FS-13 §3 step 1 renders
    /// with "font directory = active profile", and the Normal face decides FS-03 §2.1's MDW, which
    /// decides every column width and so every page boundary: a probe on bundled-only fonts answers
    /// about a different document.
    /// </param>
    /// <param name="limits">The FS-12 §5 registry — the same two layout-stage caps a conversion is charged.</param>
    /// <param name="cfReferenceDate">
    /// FS-04 §5.7's <b>R</b>, from <c>spec/harness-config.yaml</c> rather than a clock. §4.2(d)
    /// paginates a CF sheet over its painted bounds, and a time-period rule's bounds move with it.
    /// </param>
    /// <exception cref="ArgumentNullException">A reference argument is null.</exception>
    internal LayoutProbeGeometry(
        WorkbookModel model,
        RenderOptions options,
        StyleTable styles,
        FontResolverOptions fontOptions,
        ResourceLimits limits,
        DateOnly cfReferenceDate)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(fontOptions);
        ArgumentNullException.ThrowIfNull(limits);

        this.model = model;
        this.options = options;
        this.styles = styles;
        this.fontOptions = fontOptions;
        this.limits = limits;
        this.cfReferenceDate = cfReferenceDate;
    }

    /// <summary>
    /// The layout half for a run that cannot compose the probe's arguments: unavailable, and
    /// recorded as such.
    /// </summary>
    /// <returns>The seam implementation.</returns>
    /// <remarks>
    /// <para><strong>The obstacle is FS-01's intake, not FS-03's surface</strong> — the distinction
    /// matters because the previous occupant of this file said the opposite, and a reader of an
    /// <c>HRN013</c> would have gone looking in the wrong module. <see cref="UnhostedReason"/> states
    /// it; FS-03 §13.1's closing paragraphs record the same gap from the engine's side and name it
    /// FS-01's decision.</para>
    /// <para>A factory rather than a constant, for the reason <c>RegionSources.WorkbookProbes()</c>
    /// is one: no caller can then hold one and compare it by reference. The day a report-free FS-01
    /// intake lands, the only change is that <c>ScoreRun</c> composes a
    /// <see cref="LayoutProbeGeometry"/> instead — the seam, the mapping and this project's
    /// reference list all stay as they are.</para>
    /// </remarks>
    internal static ISheetProbeGeometry Unhosted() => new UnhostedGeometry();

    /// <inheritdoc/>
    public SheetGeometryOutcome For(string sheetName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        ct.ThrowIfCancellationRequested();

        // FS-03 §13.1's route takes no cancellation token: pass 1 is one call and is not
        // interruptible from here. The token is honoured at the boundaries, which is what
        // WorkbookProbeSource's per-sheet walk needs of it.
        probed ??= Probe();

        ct.ThrowIfCancellationRequested();

        if (refused is not null)
        {
            return SheetGeometryOutcome.Unavailable(refused);
        }

        return probed.TryGetValue(sheetName, out SheetGeometryOutcome? outcome)
            ? outcome
            : SheetGeometryOutcome.Unavailable(
                $"the workbook model holds no sheet called '{sheetName}', though the probe's "
                    + "workbook half read one from the package — the two halves disagree about "
                    + "what the file contains, and no rectangle on this sheet is trustworthy");
    }

    /// <summary>Runs the probe once and groups its pages by sheet.</summary>
    /// <returns>One outcome per sheet the model holds, keyed by name.</returns>
    /// <remarks>
    /// Every sheet of the model gets an entry, not only the sheets that printed: a sheet FS-10's
    /// selection excluded, or one FS-03 §4.2 found no significant cells on, appears on no page of the
    /// document and so shows none of its ranges — which is a measurement, and
    /// <c>SheetProbeGeometry.Pages</c> is documented empty for exactly it. Answering
    /// <c>Unavailable</c> there would void every region in the workbook over a sheet that correctly
    /// contributes none.
    /// <para><strong>That reason is only true because the consumer holds up its half.</strong> A
    /// sheet with no pages composes an empty grid — <c>Compose</c> derives the grids from the pages
    /// — so every anchor and every range on it lies past the metrics, and a consumer that refused
    /// over one would void the workbook anyway, just under a diagnostic about grid metrics rather
    /// than about a sheet nobody printed. <c>WorkbookProbeSource.Collect</c> is where that is
    /// settled: both of its arms read an empty page list as the measurement it is. The two halves
    /// of this decision are in different projects and neither is complete alone.</para>
    /// </remarks>
    private Dictionary<string, SheetGeometryOutcome> Probe()
    {
        IReadOnlyList<ProbePage> pages;

        try
        {
            pages = LayoutProbe.Pages(model, options, styles, fontOptions, limits, cfReferenceDate);
        }
        catch (ResourceLimitException limit)
        {
            // FS-12 §5's two layout-stage caps, charged to a probe by the same code that charges a
            // conversion — so a workbook the engine refuses is a workbook this refuses, and the run
            // records that rather than ending over one corpus entry. The engine's own W-code went
            // into the accumulator LayoutProbe.Pages discards; step 1's render of the same workbook
            // publishes it. Recorded for EVERY sheet rather than for the sheets that would have
            // printed: the cap fired during pagination, so which sheets those are is not known.
            refused = "probing the workbook passed an FS-12 §5 layout-stage cap, so no sheet of it "
                + "has grid metrics or pages: " + limit.Message;

            return new Dictionary<string, SheetGeometryOutcome>(StringComparer.Ordinal);
        }

        var grouped = new Dictionary<string, List<ProbePage>>(StringComparer.Ordinal);
        foreach (ProbePage page in pages)
        {
            if (!grouped.TryGetValue(page.SheetName, out List<ProbePage>? sheet))
            {
                sheet = [];
                grouped[page.SheetName] = sheet;
            }

            sheet.Add(page);
        }

        var byName = new Dictionary<string, SheetGeometryOutcome>(StringComparer.Ordinal);
        foreach (Sheet sheet in model.Sheets)
        {
            byName[sheet.Name] = Compose(
                sheet.Name,
                grouped.TryGetValue(sheet.Name, out List<ProbePage>? printed) ? printed : []);
        }

        return byName;
    }

    /// <summary>One sheet's pages as the seam takes them.</summary>
    /// <param name="sheetName">The sheet, for a refusal that has to name it.</param>
    /// <param name="pages">Its probed pages, in page order; empty for a sheet that printed nothing.</param>
    /// <returns>The geometry, or why it could not be composed.</returns>
    private static SheetGeometryOutcome Compose(string sheetName, IReadOnlyList<ProbePage> pages)
    {
        List<SheetGrid> grids = [];
        foreach (ProbePage page in pages)
        {
            // One grid per print area, shared by reference across that area's pages (ProbePage's
            // own contract), so this is at most one entry per rectangle of a §4.1 area list.
            if (!grids.Exists(grid => ReferenceEquals(grid, page.Grid)))
            {
                grids.Add(page.Grid);
            }
        }

        if (!TryAxis(
            sheetName,
            "column",
            [.. grids.SelectMany(static grid => grid.Cols.Select(
                static col => (col.Index, Extent: col.WidthPt)))],
            out double[] widths,
            out string? colConflict))
        {
            return SheetGeometryOutcome.Unavailable(colConflict!);
        }

        if (!TryAxis(
            sheetName,
            "row",
            [.. grids.SelectMany(static grid => grid.Rows.Select(
                static row => (row.Index, Extent: row.HeightPt)))],
            out double[] heights,
            out string? rowConflict))
        {
            return SheetGeometryOutcome.Unavailable(rowConflict!);
        }

        return SheetGeometryOutcome.Found(new SheetProbeGeometry(
            new SheetProbeGrid(widths, heights),

            // Member for member, and no arithmetic: ProbePage's origin is already the BODY corner
            // after §6.1's repeated titles and §6.5's centering and scale, which is what
            // SheetProbePage asks for. A consumer that re-applied either would place every page of
            // a title-repeating sheet twice over.
            [
                .. pages.Select(static page => new SheetProbePage(
                    page.PageNumber,
                    page.Slice.R1,
                    page.Slice.R2,
                    page.Slice.C1,
                    page.Slice.C2,
                    page.BodyOriginXPt,
                    page.BodyOriginYPt,
                    page.ScaleFactor)),
            ]));
    }

    /// <summary>Flattens one axis of a sheet's per-area grids into the seam's dense array.</summary>
    /// <param name="sheetName">The sheet, for a refusal that has to name it.</param>
    /// <param name="axis">"column" or "row", for the same refusal.</param>
    /// <param name="measured">Every (1-based index, extent) pair the sheet's grids state.</param>
    /// <param name="extents">The dense array, index 0 being line 1; empty when nothing was measured.</param>
    /// <param name="conflict">Why not, or null when it composed.</param>
    /// <returns><see langword="false"/> when two areas state different extents for one line.</returns>
    /// <remarks>
    /// <para><strong>The conflict arm is not decoration.</strong> FS-03 §2 resolves a column's width
    /// per grid over that grid's own range and §3.2 grows a row to fit the content it measures, and
    /// nothing in FS-03 states that two print areas covering one line must agree about it. So the
    /// two readings are compared rather than assumed equal, and a disagreement is recorded and
    /// refused: picking either would place every rectangle on one of the two areas' pages against an
    /// extent that area's own pass did not produce. The comparison is exact because both values come
    /// out of the same §2/§3 pass over the same sheet — a tolerance here would hide the case it
    /// exists to catch.</para>
    /// <para>An index no grid states keeps its zero; this type's remarks say what that is and why it
    /// cannot reach a rectangle.</para>
    /// </remarks>
    private static bool TryAxis(
        string sheetName,
        string axis,
        IReadOnlyList<(int Index, double Extent)> measured,
        out double[] extents,
        out string? conflict)
    {
        extents = [];
        conflict = null;

        int last = 0;
        foreach ((int index, double _) in measured)
        {
            last = Math.Max(last, index);
        }

        double[] flattened = new double[last];
        bool[] seen = new bool[last];

        foreach ((int index, double extent) in measured)
        {
            if (seen[index - 1] && flattened[index - 1] != extent)
            {
                conflict = "two print areas of sheet '" + sheetName + "' measured " + axis + " "
                    + index.ToString(CultureInfo.InvariantCulture) + " differently — "
                    + flattened[index - 1].ToString(CultureInfo.InvariantCulture) + " pt and "
                    + extent.ToString(CultureInfo.InvariantCulture) + " pt — so no single "
                    + "sheet-wide grid describes both, and a rectangle on either area's pages "
                    + "would be placed against an extent that area did not produce";

                return false;
            }

            flattened[index - 1] = extent;
            seen[index - 1] = true;
        }

        extents = flattened;

        return true;
    }

    /// <summary>The implementation behind <see cref="Unhosted"/>.</summary>
    private sealed class UnhostedGeometry : ISheetProbeGeometry
    {
        /// <inheritdoc/>
        public SheetGeometryOutcome For(string sheetName, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(sheetName);
            ct.ThrowIfCancellationRequested();

            return SheetGeometryOutcome.Unavailable(UnhostedReason);
        }
    }
}
