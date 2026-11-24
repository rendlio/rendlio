using System.Globalization;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// A rectangle in points on a top-left origin — FS-00 §6's units, and the only shape a probe region
/// has.
/// </summary>
/// <param name="LeftPt">Distance from the page's left edge.</param>
/// <param name="TopPt">Distance from the page's top edge.</param>
/// <param name="WidthPt">Width.</param>
/// <param name="HeightPt">Height.</param>
/// <remarks>
/// FS-13 §3.1's <c>Finding</c> record names a <c>RectPt</c> and FS-08's IR calls the same shape
/// <c>IrRect</c>; this project references neither, by the rule its csproj states, so it carries its
/// own. The field names are spelled with the unit because everything crossing the region seam is in
/// points and the one place a point becomes a pixel is <see cref="ToPixels"/>.
/// </remarks>
internal readonly record struct RectPt(double LeftPt, double TopPt, double WidthPt, double HeightPt)
{
    /// <summary>The right edge.</summary>
    internal double RightPt => LeftPt + WidthPt;

    /// <summary>The bottom edge.</summary>
    internal double BottomPt => TopPt + HeightPt;

    /// <summary>Whether the rectangle encloses nothing.</summary>
    internal bool IsEmpty => WidthPt <= 0.0 || HeightPt <= 0.0;

    /// <summary>
    /// The rectangle grown by an equal margin on all four sides.
    /// </summary>
    /// <param name="marginPt">The margin, in points.</param>
    /// <returns>The grown rectangle.</returns>
    internal RectPt Inflate(double marginPt) => new(
        LeftPt - marginPt,
        TopPt - marginPt,
        WidthPt + (2.0 * marginPt),
        HeightPt + (2.0 * marginPt));

    /// <summary>
    /// Whether the rectangle and another share any area — FS-13 §3.1's "intersects".
    /// </summary>
    /// <param name="other">The other rectangle.</param>
    /// <returns><see langword="true"/> when the overlap encloses something.</returns>
    /// <remarks>
    /// Touching is not intersecting: two rectangles that share only an edge overlap in nothing, and
    /// §3.1 attributes a finding to a probe box the finding's region is <em>in</em>. Neighbouring CF
    /// ranges share their edges by construction — they are prefix sums over one grid — so the
    /// alternative would attribute a finding on one range to the one next to it as well.
    /// </remarks>
    internal bool Intersects(RectPt other) =>
        Math.Max(LeftPt, other.LeftPt) < Math.Min(RightPt, other.RightPt)
        && Math.Max(TopPt, other.TopPt) < Math.Min(BottomPt, other.BottomPt);

    /// <summary>
    /// The rectangle in raster pixels, at FS-13 §3 step 2's scale.
    /// </summary>
    /// <returns>The pixel rectangle.</returns>
    /// <remarks>
    /// <para><strong>The FS's factor, not the raster's own.</strong> FS-13 §3 step 2 states
    /// <c>1 pt = 150/72 px</c> and states no page extent; pdfium's raster of a 792 pt page comes
    /// back one pixel short of that factor (<see cref="RasterConstants.ToPixels"/> records the
    /// measurement), so the two mappings differ by up to 0.48 pt at the bottom of a page — just
    /// inside RUBRIC §3.3 N2's 0.5 pt noise floor. This uses the stated factor, because the factor
    /// is specification and the shortfall is an artefact of one wrapper's arithmetic that a
    /// rasteriser bump could move again. A rectangle that then runs past the raster is clipped by
    /// <see cref="PixelRect.Intersect"/> at the point of use and the clipping is recorded, rather
    /// than being absorbed into a second, unstated resolution here.</para>
    /// <para>Each of the four edges goes through the same conversion, so a rectangle and its
    /// neighbour sharing an edge in points share it in pixels too.</para>
    /// </remarks>
    internal PixelRect ToPixels()
    {
        int left = RasterConstants.ToPixels(LeftPt);
        int top = RasterConstants.ToPixels(TopPt);

        return new PixelRect(
            left,
            top,
            RasterConstants.ToPixels(RightPt) - left,
            RasterConstants.ToPixels(BottomPt) - top);
    }

    /// <summary>The rectangle, for a diagnostic or a record.</summary>
    /// <returns>Four invariant numbers in points.</returns>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"({LeftPt}, {TopPt}) {WidthPt}×{HeightPt} pt");
}

/// <summary>A rectangle in raster pixels, top-left origin, right and bottom exclusive.</summary>
/// <param name="Left">The first column.</param>
/// <param name="Top">The first row.</param>
/// <param name="Width">Width in pixels.</param>
/// <param name="Height">Height in pixels.</param>
internal readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    /// <summary>One past the last column.</summary>
    internal int Right => Left + Width;

    /// <summary>One past the last row.</summary>
    internal int Bottom => Top + Height;

    /// <summary>Whether the rectangle encloses no pixel.</summary>
    internal bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>How many pixels it encloses.</summary>
    internal int Area => IsEmpty ? 0 : Width * Height;

    /// <summary>
    /// The overlap with another rectangle, or an empty rectangle when they do not overlap.
    /// </summary>
    /// <param name="other">The other rectangle.</param>
    /// <returns>The intersection.</returns>
    internal PixelRect Intersect(PixelRect other)
    {
        int left = Math.Max(Left, other.Left);
        int top = Math.Max(Top, other.Top);
        int right = Math.Min(Right, other.Right);
        int bottom = Math.Min(Bottom, other.Bottom);

        return right <= left || bottom <= top
            ? new PixelRect(left, top, 0, 0)
            : new PixelRect(left, top, right - left, bottom - top);
    }
}

/// <summary>
/// The four kinds of probed region RUBRIC §2 lists — "a text region, table mask, chart frame, or
/// conditional-formatting range mapped to page coordinates".
/// </summary>
/// <remarks>
/// The list is closed there, which is what lets a fixture say a field is on none of it: see
/// <c>spec/fixtures/HARNESS/harness-ssim-degraded/README.md</c>, whose stripe field is a fill and
/// therefore not a region at all. A fifth kind is an amendment to RUBRIC §2 and to FS-13 §3 step 4,
/// not a member added here.
/// </remarks>
internal enum RegionKind
{
    /// <summary>An oracle word box inflated by 1.5 pt (FS-13 §3 step 4).</summary>
    Text,

    /// <summary>A stroked horizontal or vertical rule longer than 36 pt.</summary>
    Table,

    /// <summary>A chart frame, from the workbook probe source.</summary>
    Chart,

    /// <summary>A conditional-formatting range, from the workbook probe source.</summary>
    Cf,
}

/// <summary>One probed region: where it is, what kind it is, and which source produced it.</summary>
/// <param name="Page">The 1-based page it sits on.</param>
/// <param name="Kind">Which of RUBRIC §2's four kinds it is.</param>
/// <param name="Bounds">Its rectangle, in points on a top-left origin.</param>
/// <param name="Source">
/// The <see cref="IRegionSource.Name"/> that produced it. Carried on the region rather than looked
/// up afterwards, because FS-13 §3.1's chart/CF attribution turns a region into a finding code and
/// a reader of that finding has to be able to ask where the region came from.
/// </param>
internal sealed record ProbeRegion(int Page, RegionKind Kind, RectPt Bounds, string Source);

/// <summary>
/// What one region source produced: a set of regions, or the reason it could not produce one.
/// </summary>
/// <param name="Regions">The regions, empty when the source ran and found none.</param>
/// <param name="UnavailableReason">
/// Why the source could not run, or null when it did. <em>Not</em> the same as an empty
/// <paramref name="Regions"/>: a page with no stroked rule has no table mask, and that is a
/// measurement; a workbook nobody can open has an unknown number of chart frames, and that is a
/// gap.
/// </param>
internal sealed record RegionSourceOutcome(
    IReadOnlyList<ProbeRegion> Regions,
    string? UnavailableReason)
{
    /// <summary>Whether the source ran.</summary>
    internal bool Available => UnavailableReason is null;

    /// <summary>An outcome for a source that ran.</summary>
    /// <param name="regions">What it found, possibly nothing.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="regions"/> is null.</exception>
    internal static RegionSourceOutcome Found(IReadOnlyList<ProbeRegion> regions)
    {
        ArgumentNullException.ThrowIfNull(regions);

        return new RegionSourceOutcome(regions, null);
    }

    /// <summary>An outcome for a source that could not run.</summary>
    /// <param name="reason">Why not, in one clause and without a trailing stop.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is null or blank.</exception>
    internal static RegionSourceOutcome Unavailable(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new RegionSourceOutcome([], reason);
    }
}

/// <summary>
/// One of FS-13 §3 step 4's three region sources.
/// </summary>
/// <remarks>
/// <para><strong>The seam is format-agnostic, deliberately.</strong> Step 4 consumes rectangles in
/// points on a top-left origin and knows nothing about where they came from — a PDF's content
/// stream, a committed JSON file, or a workbook loaded through <c>Rendlio.Ooxml</c> +
/// <c>Rendlio.Layout</c>. Nothing xlsx-specific may appear on this side of it, which is what lets
/// the workbook probe source land later without step 4 moving.</para>
/// <para><strong>Three sources, and their names are the provenance.</strong>
/// <see cref="OracleRegionMasks"/> is the PdfPig-derived one; <see cref="FixtureRegionFile"/> is the
/// committed-data one FS-13 §Fixtures row 10 needs, because a HARNESS pair has no workbook; the
/// workbook probe source is <see cref="WorkbookProbeSource"/>, whose own two halves —
/// <see cref="IWorkbookProbeReader"/> and <see cref="ISheetProbeGeometry"/> — are seams for the
/// same reason this one is, and are separately available.</para>
/// </remarks>
internal interface IRegionSource
{
    /// <summary>
    /// What this source is called, in the run record and in an <c>HRN013</c>.
    /// </summary>
    /// <value>
    /// A stable, machine-readable name — the same string for the same source on every run, so a
    /// provenance record can be compared across runs.
    /// </value>
    public string Name { get; }

    /// <summary>
    /// Collects this source's regions.
    /// </summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The regions, or the reason there are none to be had.</returns>
    public RegionSourceOutcome Collect(CancellationToken ct = default);
}

/// <summary>What one source contributed to a run — the provenance step 6 reports beside a finding.</summary>
/// <param name="Name">The source's <see cref="IRegionSource.Name"/>.</param>
/// <param name="Available">Whether it ran.</param>
/// <param name="UnavailableReason">Why it did not, or null.</param>
/// <param name="RegionCount">How many regions it contributed; zero when it did not run.</param>
internal sealed record RegionSourceRecord(
    string Name,
    bool Available,
    string? UnavailableReason,
    int RegionCount);

/// <summary>
/// Every region a run has, with a record of where each source stood.
/// </summary>
/// <param name="Regions">The regions from every available source, in source order then source order within.</param>
/// <param name="Sources">One record per source consulted, in the order they were consulted.</param>
/// <param name="Diagnostics">One <c>HRN013</c> per source that could not run.</param>
internal sealed record RegionSet(
    IReadOnlyList<ProbeRegion> Regions,
    IReadOnlyList<RegionSourceRecord> Sources,
    IReadOnlyList<HarnessDiagnostic> Diagnostics)
{
    /// <summary>The regions on one page.</summary>
    /// <param name="page">The 1-based page.</param>
    /// <returns>Its regions, in collection order.</returns>
    internal IReadOnlyList<ProbeRegion> OnPage(int page) =>
        [.. Regions.Where(region => region.Page == page)];

    /// <summary>
    /// Which probe boxes on one page a finding's region intersects — FS-13 §3.1's chart/CF
    /// attribution, as the geometry half of it.
    /// </summary>
    /// <param name="page">The 1-based page the finding is on.</param>
    /// <param name="region">The finding's region, in points on a top-left origin.</param>
    /// <returns>Whether it intersects a chart probe box, a CF probe box, both, or neither.</returns>
    /// <remarks>
    /// <para><strong>Both flags, not a winner.</strong> §3.1 reads "a finding whose <c>Region</c>
    /// intersects a chart probe box is chart-attributed; likewise CF" and states no order for a
    /// region that intersects one of each — which a chart anchored over a conditionally formatted
    /// range produces. So this reports what was measured and the finding code stays step 6's
    /// choice; §3.1 also makes <c>M-CHART-STRUCT</c> and <c>M-CF-VISUAL</c> adjudication inputs on
    /// a corpus file (OPEN-4), which is the same division of labour.</para>
    /// <para>Text and table masks are not attribution: §3.1 names two kinds and RUBRIC §2's other
    /// two are what a region <em>is</em>, not what a finding over it is about.</para>
    /// </remarks>
    internal RegionAttribution AttributionOf(int page, RectPt region)
    {
        bool chart = false;
        bool cf = false;

        foreach (ProbeRegion probe in Regions)
        {
            if (probe.Page != page || !region.Intersects(probe.Bounds))
            {
                continue;
            }

            chart |= probe.Kind == RegionKind.Chart;
            cf |= probe.Kind == RegionKind.Cf;
        }

        return new RegionAttribution(chart, cf);
    }
}

/// <summary>What FS-13 §3.1's attribution rule found for one finding's region.</summary>
/// <param name="Chart">Whether the region intersects a chart probe box.</param>
/// <param name="Cf">Whether it intersects a conditional-formatting probe box.</param>
internal readonly record struct RegionAttribution(bool Chart, bool Cf)
{
    /// <summary>Whether the region is over neither kind of probe box.</summary>
    internal bool Unattributed => !Chart && !Cf;
}

/// <summary>
/// Composes FS-13 §3 step 4's region sources, and records what each of them did.
/// </summary>
/// <remarks>
/// <para><strong>An absent source is recorded, never silently empty.</strong> A run whose region
/// list is empty because nothing was there and a run whose region list is empty because the source
/// could not be read produce identical measurements and mean opposite things — the first says the
/// page has no probed region, the second says nobody knows. So a source that cannot run contributes
/// an explicitly empty set, a <see cref="RegionSourceRecord"/> carrying its reason, and an
/// <c>HRN013</c>; FS-13's Warning-codes table carries that row and its severity is <c>warn</c>,
/// because the commonest occurrence of it is the entirely legitimate one — a HARNESS pair has no
/// workbook (FS-13 §Fixtures) and so has no chart or CF probe, and a run that failed over it would
/// fail over every fixture in the tree.</para>
/// </remarks>
internal static class RegionSources
{
    /// <summary>The name the workbook probe source records itself under.</summary>
    internal const string WorkbookProbesName = "workbook-probes";

    /// <summary>
    /// Consults every source in order and merges what they give.
    /// </summary>
    /// <param name="corpusId">The file the run is about, for the <c>HRN013</c> that names it.</param>
    /// <param name="sources">The sources, in the order they should be consulted.</param>
    /// <param name="ct">Cancellation, observed before each source.</param>
    /// <returns>The merged set, the provenance and the diagnostics.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">Two sources share a name.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static RegionSet Collect(
        string corpusId,
        IEnumerable<IRegionSource> sources,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(corpusId);
        ArgumentNullException.ThrowIfNull(sources);

        List<ProbeRegion> regions = [];
        List<RegionSourceRecord> records = [];
        List<HarnessDiagnostic> diagnostics = [];
        HashSet<string> seen = new(StringComparer.Ordinal);

        foreach (IRegionSource source in sources)
        {
            ct.ThrowIfCancellationRequested();

            if (!seen.Add(source.Name))
            {
                // Two records under one name would make the provenance unreadable in exactly the
                // case it exists for: a reader asking which source produced a region would get two
                // answers and no way to tell them apart.
                throw new ArgumentException(
                    $"Two region sources are both called '{source.Name}'. A source's name is its "
                        + "provenance, so it has to identify it.",
                    nameof(sources));
            }

            RegionSourceOutcome outcome = source.Collect(ct);

            if (outcome.Available)
            {
                regions.AddRange(outcome.Regions);
                records.Add(new RegionSourceRecord(source.Name, true, null, outcome.Regions.Count));
                continue;
            }

            records.Add(new RegionSourceRecord(source.Name, false, outcome.UnavailableReason, 0));
            diagnostics.Add(Hrn.RegionSource(
                source.Name,
                corpusId,
                outcome.UnavailableReason!));
        }

        return new RegionSet(regions, records, diagnostics);
    }

    /// <summary>
    /// A source that reports itself unavailable, whatever it is asked.
    /// </summary>
    /// <param name="name">The source's name.</param>
    /// <param name="reason">Why it cannot run.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentException">Either argument is null or blank.</exception>
    internal static IRegionSource Unavailable(string name, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new UnavailableSource(name, reason);
    }

    /// <summary>
    /// FS-13 §3 step 4's third region source over one workbook and one supplier of grid metrics and
    /// pagination.
    /// </summary>
    /// <param name="workbook">The reader that supplies the anchors and the <c>@sqref</c>s.</param>
    /// <param name="geometry">The supplier of the grid metrics and the pages.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>
    /// The two halves are separate arguments because they are separately available: step 4 reads
    /// the workbook "in-process through <c>Rendlio.Ooxml</c>" and maps it "through grid metrics and
    /// pagination", and a run can have the first without the second — both are published surfaces
    /// today, but composing the second's arguments needs an FS-01 intake the tool cannot reach (see
    /// <see cref="ISheetProbeGeometry"/>). A source whose geometry half is unavailable still records
    /// what the workbook half read, which is a different fact from a run with no workbook.
    /// </remarks>
    internal static IRegionSource WorkbookProbes(
        IWorkbookProbeReader workbook,
        ISheetProbeGeometry geometry) => new WorkbookProbeSource(workbook, geometry);

    /// <summary>
    /// FS-13 §3 step 4's third region source for a run with no workbook behind it: unavailable, and
    /// recorded as such.
    /// </summary>
    /// <returns>The source.</returns>
    /// <remarks>
    /// <para>The commonest occurrence, and the legitimate one: a HARNESS pair's "inputs are
    /// prepared PDF pairs … not workbooks" (FS-13 §Fixtures), so there is nothing to probe and
    /// <c>HRN013</c>'s severity is <c>warn</c> for exactly this reason. A caller who left the
    /// source out of the list instead would produce a run whose provenance does not mention it,
    /// which is the failure the seam exists to prevent.</para>
    /// <para>It is a factory rather than a constant so that no caller can hold one and compare it
    /// by reference. For a run that <em>does</em> have a workbook, use
    /// <see cref="WorkbookProbes(IWorkbookProbeReader, ISheetProbeGeometry)"/>: the reason recorded
    /// here would be false of it.</para>
    /// </remarks>
    internal static IRegionSource WorkbookProbes() => Unavailable(
        WorkbookProbesName,
        "chart frames and conditional-formatting ranges are computed from the workbook (FS-13 §3 "
            + "step 4), and this run has no workbook to probe");

    /// <summary>The implementation behind <see cref="Unavailable"/>.</summary>
    /// <param name="Name">The source's name.</param>
    /// <param name="Reason">Why it cannot run.</param>
    private sealed record UnavailableSource(string Name, string Reason) : IRegionSource
    {
        /// <inheritdoc/>
        public RegionSourceOutcome Collect(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            return RegionSourceOutcome.Unavailable(Reason);
        }
    }
}
