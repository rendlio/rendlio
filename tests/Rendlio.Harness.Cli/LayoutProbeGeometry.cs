using System.Globalization;
using Rendlio.Harness.Pipeline;
using Rendlio.Layout;
using Rendlio.Model;
using Rendlio.NumberFormats;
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
/// accumulator parameter, no report type on <c>ProbePage</c> — and FS-01 §3.1 completed it from the
/// other end: <c>WorkbookIntakeReader.ReadWithoutReport</c> produces the
/// <see cref="WorkbookModel"/> and the <see cref="StyleTable"/> the route takes, composing the
/// accumulator those readers need behind its own signature.
/// <see cref="Hosted(string, CandidateRenderOptions)"/> is where the two
/// meet, and it is what a <c>score</c> run wires.</para>
/// </remarks>
internal sealed class LayoutProbeGeometry : ISheetProbeGeometry
{
    private readonly Func<CancellationToken, (WorkbookModel Model, StyleTable Styles)> intake;
    private readonly RenderOptions options;
    private readonly FontResolverOptions fontOptions;
    private readonly ResourceLimits limits;
    private readonly DateOnly cfReferenceDate;

    private Dictionary<string, SheetGeometryOutcome>? probed;
    private string? refused;

    /// <summary>Composes the layout half over a workbook that has already been read.</summary>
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
        : this(Given(model, styles), options, fontOptions, limits, cfReferenceDate)
    {
    }

    private LayoutProbeGeometry(
        Func<CancellationToken, (WorkbookModel Model, StyleTable Styles)> intake,
        RenderOptions options,
        FontResolverOptions fontOptions,
        ResourceLimits limits,
        DateOnly cfReferenceDate)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(fontOptions);
        ArgumentNullException.ThrowIfNull(limits);

        this.intake = intake;
        this.options = options;
        this.fontOptions = fontOptions;
        this.limits = limits;
        this.cfReferenceDate = cfReferenceDate;
    }

    /// <summary>
    /// Composes the layout half over a workbook this has not read yet — the shape a <c>score</c>
    /// run wires, which holds a path and not a model.
    /// </summary>
    /// <param name="workbookPath">The corpus entry's workbook; it need not exist.</param>
    /// <param name="options">The options the candidate render was invoked with; see the constructor.</param>
    /// <param name="fontOptions">FS-06 §1's font sources — the render's own; see the constructor.</param>
    /// <param name="limits">
    /// The FS-12 §5 registry. Charged twice over, once by FS-01 §3.1's read and once by pagination,
    /// which is what a conversion of the same workbook is charged.
    /// </param>
    /// <param name="cfReferenceDate">FS-04 §5.7's <b>R</b>; see the constructor.</param>
    /// <returns>The seam implementation.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is null.</exception>
    /// <remarks>
    /// <para><strong>The read is deferred to the first ask, and that is not laziness for its own
    /// sake.</strong> <c>WorkbookProbeSource.Collect</c> asks the geometry once per sheet the
    /// <em>workbook</em> half named, so a workbook holding neither a chart frame nor a CF range never
    /// asks at all (FS-13 §3 step 4, consequence (a)) — and reading its every worksheet up front to
    /// answer a question nobody puts would double the parse cost of an ordinary corpus entry. It also
    /// puts the read inside the one place that can report a failure the seam's own way: a package
    /// that cannot be opened becomes an <c>HRN013</c> naming it rather than an exception out of a
    /// composition root.</para>
    /// <para><strong>It obliges this project to name no <c>Rendlio.Report</c> type.</strong> FS-01
    /// §3.1's report-free form composes the accumulator its readers need and discards it, which is
    /// safe for the reason that section gives and FS-13 §3 step 1 supplies: the same workbook is
    /// rendered through the CLI with report emission on, over the same options, so every entry this
    /// read drops is published by the run it is measuring.</para>
    /// </remarks>
    internal static ISheetProbeGeometry Hosted(
        string workbookPath,
        RenderOptions options,
        FontResolverOptions fontOptions,
        ResourceLimits limits,
        DateOnly cfReferenceDate)
    {
        ArgumentNullException.ThrowIfNull(workbookPath);
        ArgumentNullException.ThrowIfNull(limits);

        return new LayoutProbeGeometry(
            ct => Read(workbookPath, limits, ct),
            options,
            fontOptions,
            limits,
            cfReferenceDate);
    }

    /// <summary>
    /// The same, composed from the pins the candidate render was invoked with — the overload a
    /// <c>score</c> run wires, because those pins are the only thing it holds.
    /// </summary>
    /// <param name="workbookPath">The corpus entry's workbook.</param>
    /// <param name="render">
    /// FS-13 §3 step 1's pins for this entry, as <c>ActiveFontProfile.RenderOptions</c> built them
    /// and <c>RendlioSheetsCli.Arguments</c> turns them into the CLI's argument vector.
    /// </param>
    /// <returns>The seam implementation, or an unavailable one naming what could not be mapped.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// <para><strong>Every value below is the render's, and the mapping is the point of this
    /// method.</strong> FS-03 §13.1 makes the font sources a parameter rather than a default because
    /// the Normal face decides §2.1's MDW and therefore every column width and every page boundary;
    /// the same reasoning covers the culture, the reference date and the deterministic flag. So this
    /// reads them off the one record the argument vector is also built from, rather than restating
    /// the CLI's flags — a second reading of them could differ from the render on exactly the
    /// workbooks a run is measuring.</para>
    /// <para><strong>Three of <c>RenderOptions</c>' seven members are deliberately left at their
    /// defaults, and none of them can move a page boundary.</strong> <c>Sheets</c> is null because
    /// the vector passes no <c>--sheets</c>, so the run renders FS-10 §4.3's default selection.
    /// <c>Title</c> reaches FS-08 §3's IR metadata and no geometry.</para>
    /// <para><strong>Limits are <c>ResourceLimits.Defaults</c>, matching
    /// <c>WorkbookProbeReader</c>.</strong> The vector passes no limit flag, and reading
    /// <c>RENDLIO_MAX_*</c> off the environment here would make two runs over one corpus disagree
    /// with each other rather than agree with the render.</para>
    /// <para><strong>An unmappable culture is recorded, not defaulted.</strong> The sidecar's
    /// <c>locale</c> is free text (FS-13 §1.3) and FS-02 §15.4's snapshot is a closed set, so a tag
    /// outside it is a tag the candidate render itself refused with FS-10 §4's exit 3 — step 1
    /// records that as a fidelity result, and substituting <c>en-US</c> here would answer about a
    /// document nobody produced.</para>
    /// </remarks>
    internal static ISheetProbeGeometry Hosted(string workbookPath, CandidateRenderOptions render)
    {
        ArgumentNullException.ThrowIfNull(workbookPath);
        ArgumentNullException.ThrowIfNull(render);

        if (!EngineCultures.TryGet(render.Culture, out CultureSpec? culture))
        {
            return Unavailable(
                "the entry's meta.yaml locale '" + render.Culture + "' is not one of FS-02 §15.4's "
                    + "engine cultures, so no probe can be run under the culture the candidate "
                    + "render was invoked with — and that render was itself refused for the same "
                    + "reason (FS-10 §4, exit 3)");
        }

        return Hosted(
            workbookPath,
            ProbeOptions(workbookPath, render, culture),
            ProbeFonts(render),
            ResourceLimits.Defaults,
            render.ReferenceDate);
    }

    /// <summary>
    /// FS-03's half of the mapping: one candidate render's pins as <see cref="RenderOptions"/>.
    /// </summary>
    /// <param name="workbookPath">The workbook, whose file name is FS-03 §11.2's <c>&amp;F</c>.</param>
    /// <param name="render">The pins.</param>
    /// <param name="culture">The render's culture, already resolved through FS-02 §15.4's snapshot.</param>
    /// <returns>The options the probe paginates under.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// A named member rather than an expression inside
    /// <see cref="Hosted(string, CandidateRenderOptions)"/> so that every field of the mapping is
    /// assertable one by one: a dropped pin is what makes a probe answer about a different document,
    /// and on any one committed fixture two of the four would produce identical pages — which is
    /// exactly the mutation a behavioural test cannot see.
    /// </remarks>
    internal static RenderOptions ProbeOptions(
        string workbookPath,
        CandidateRenderOptions render,
        CultureSpec culture)
    {
        ArgumentNullException.ThrowIfNull(workbookPath);
        ArgumentNullException.ThrowIfNull(render);
        ArgumentNullException.ThrowIfNull(culture);

        return new RenderOptions(
            // The vector passes --deterministic unconditionally (RendlioSheetsCli.Arguments), which
            // is what makes candidate bytes a pure function of (input, options, engine version).
            deterministic: true,
            referenceDateTime: render.ReferenceDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            culture: culture,
            inputFileName: Path.GetFileName(workbookPath));
    }

    /// <summary>
    /// FS-06's half of the same mapping: the render's font sources.
    /// </summary>
    /// <param name="render">The pins.</param>
    /// <returns>The sources the probe resolves faces through.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="render"/> is null.</exception>
    /// <remarks>
    /// One directory and no OS set, because that is what the argument vector states: FS-13 §2.5's
    /// two profiles differ by their font sets and by nothing else, and
    /// <c>RendlioSheetsCli.SystemFontsOption</c> is asserted absent from it so machine state cannot
    /// leak into a score. A probe that admitted the OS set would resolve faces the render did not
    /// have.
    /// </remarks>
    internal static FontResolverOptions ProbeFonts(CandidateRenderOptions render)
    {
        ArgumentNullException.ThrowIfNull(render);

        return new FontResolverOptions
        {
            FontDirectories = [render.FontsDirectory],
            UseSystemFonts = false,
        };
    }

    /// <summary>
    /// The layout half for a run that could not compose the probe's arguments at all: unavailable,
    /// with the reason recorded.
    /// </summary>
    /// <param name="reason">Why not, in one clause and without a trailing stop.</param>
    /// <returns>The seam implementation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is empty or whitespace.</exception>
    /// <remarks>
    /// Distinct from the refusals <see cref="For"/> itself produces: those are decided after the
    /// arguments exist, by a read or a pagination that was refused, and they carry the engine's own
    /// message. This one is for the caller that never got that far.
    /// </remarks>
    internal static ISheetProbeGeometry Unavailable(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new RefusedGeometry(reason);
    }

    /// <inheritdoc/>
    public SheetGeometryOutcome For(string sheetName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sheetName);
        ct.ThrowIfCancellationRequested();

        // FS-03 §13.1's route takes no cancellation token: pass 1 is one call and is not
        // interruptible from here. The token is honoured at the boundaries, which is what
        // WorkbookProbeSource's per-sheet walk needs of it — and it is the token FS-01 §3.1's read
        // runs its governor under, which is the one stage here that CAN be interrupted.
        probed ??= Probe(ct);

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

    /// <summary>
    /// Reads FS-01 §3.1's intake for the deferred half of
    /// <see cref="Hosted(string, RenderOptions, FontResolverOptions, ResourceLimits, DateOnly)"/>.
    /// </summary>
    /// <param name="workbookPath">The workbook.</param>
    /// <param name="limits">The run's FS-12 §5 registry.</param>
    /// <param name="ct">The token the governor runs under.</param>
    /// <returns>The model with its sheets streamed, and the style table beside it.</returns>
    /// <remarks>
    /// The package is closed before this returns: the intake has materialised everything the probe
    /// reads, so holding the container open for the rest of a scoring run would keep a file handle
    /// on a corpus entry for no gain. The limits are the run's own — the same registry
    /// <c>WorkbookProbeReader</c> opens the same file under, so the two halves of step 4 agree about
    /// what the file is allowed to be.
    /// </remarks>
    private static (WorkbookModel Model, StyleTable Styles) Read(
        string workbookPath,
        ResourceLimits limits,
        CancellationToken ct)
    {
        using var governor = new ResourceGovernor(limits, ct);
        using var package = GuardedPackage.Open(workbookPath, governor);

        WorkbookIntake intake = WorkbookIntakeReader.ReadWithoutReport(package, governor);

        return (intake.Workbook, intake.Styles);
    }

    /// <summary>Reads the workbook, runs the probe once, and groups its pages by sheet.</summary>
    /// <param name="ct">The token FS-01 §3.1's read runs its governor under.</param>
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
    private Dictionary<string, SheetGeometryOutcome> Probe(CancellationToken ct)
    {
        WorkbookModel model;
        StyleTable styles;

        try
        {
            (model, styles) = intake(ct);
        }
        catch (ContainerGuardException guard)
        {
            // FS-01 §1.4's structural refusals and FS-12 §5's parse-stage caps, both raised by the
            // same readers a conversion of this workbook goes through. Kept apart from the
            // pagination arm below because the two say different things about the file, and an
            // operator reading one HRN013 has to know which stage refused: a package this cannot
            // open is a package the render could not have opened either, and step 1's own
            // C-RENDER-FAIL is where that shows up as a fidelity result.
            refused = "FS-01 §3.1's read of the workbook was refused, so no sheet of it has a "
                + "model, grid metrics or pages: " + guard.Message;

            return Empty();
        }
        catch (IOException read)
        {
            refused = "the workbook could not be read for FS-01 §3.1's intake, so no sheet of it "
                + "has grid metrics or pages: " + read.Message;

            return Empty();
        }
        catch (UnauthorizedAccessException denied)
        {
            refused = "the workbook could not be read for FS-01 §3.1's intake, so no sheet of it "
                + "has grid metrics or pages: " + denied.Message;

            return Empty();
        }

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

            return Empty();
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

    /// <summary>The map a refused probe returns — every sheet answers from <c>refused</c>.</summary>
    /// <returns>An empty map.</returns>
    private static Dictionary<string, SheetGeometryOutcome> Empty() =>
        new(StringComparer.Ordinal);

    /// <summary>The eager half of the model-in-hand constructor, validated before it is captured.</summary>
    /// <param name="model">The model.</param>
    /// <param name="styles">Its style table.</param>
    /// <returns>A source that hands both back and reads nothing.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// A method rather than a lambda in the constructor body, so the two null checks run at
    /// construction: a caller that passed null would otherwise not hear about it until the first
    /// sheet was asked for, by which time the stack no longer names the argument.
    /// </remarks>
    private static Func<CancellationToken, (WorkbookModel Model, StyleTable Styles)> Given(
        WorkbookModel model,
        StyleTable styles)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(styles);

        return _ => (model, styles);
    }

    /// <summary>The implementation behind <see cref="Unavailable"/>.</summary>
    /// <param name="reason">Why every sheet is unavailable.</param>
    private sealed class RefusedGeometry(string reason) : ISheetProbeGeometry
    {
        /// <inheritdoc/>
        public SheetGeometryOutcome For(string sheetName, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(sheetName);
            ct.ThrowIfCancellationRequested();

            return SheetGeometryOutcome.Unavailable(reason);
        }
    }
}
