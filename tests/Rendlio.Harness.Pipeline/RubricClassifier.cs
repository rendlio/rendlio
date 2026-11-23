using System.Globalization;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// FS-13 §3 step 6's first half: RUBRIC §3's rules over step 4's measurements, under RUBRIC §11's
/// precedence and completeness.
/// </summary>
/// <remarks>
/// <para><strong>Steps 1–3 and step 5 classify as they measure; step 4 does not.</strong> A token
/// difference is a finding at the moment it is seen, and <c>DiffPipeline</c> and
/// <c>TextLayerDiff</c> record it there. Step 4 produces numbers — per-page SSIM, per-region SSIM,
/// mean CIEDE2000, four pixel counts — and RUBRIC §4, §3.2 M4/M6/M7 and §3.3 N1/N3 are what turn
/// those into findings. This is where that happens, once, so the thresholds live at one site and a
/// verdict can be reproduced from the stored rasters (RUBRIC §1.3).</para>
/// <para><strong>RUBRIC §11 rule 1 — one observation, one finding.</strong> A probed region is one
/// observation, so it yields at most one finding and it is the highest-severity rule that matches:
/// a CF range whose colour error is 9.8 is <c>M-CF-VISUAL</c>, not that beside an <c>N-COLOUR</c>.
/// Steps 1–3 and step 5 already apply the same rule to their own observations, each at its own
/// point of decision.</para>
/// <para><strong>RUBRIC §11 rule 2 — a CRITICAL page adds no M6.</strong> A page already carrying a
/// CRITICAL contributes no <c>M-SSIM-FLOOR</c>: the page is band D whatever its SSIM is, and an
/// SSIM finding beside a garbled page would be a second name for the same failure. Every
/// <em>other</em> finding on that page is still recorded — the rule suppresses M6 and nothing else,
/// and its own sentence says so.</para>
/// <para><strong>Text regions carry no colour rule.</strong> RUBRIC M7's scope is "fills, chart
/// regions", M4's is a CF range, and N3 is the same measurement one severity down. FS-13 §Fixtures
/// row 8 fixes band A for a 3.0 pt column drift, and band A admits no MAJOR — so a positional
/// difference inside an oracle word box cannot raise a colour finding, or that row's stated band
/// would be unreachable and RUBRIC N2's whole MINOR band with it. The reading is
/// <c>spec/fixtures/HARNESS/README.md</c> §3's, written there for the pipeline to read: text
/// regions are measured for SSIM and for drift. What that leaves uncovered is RUBRIC §11.3's, and
/// <see cref="Uncaptured"/> is where it goes.</para>
/// <para><strong>M3 is not derived here, and that is FS-13 OPEN-4's boundary.</strong>
/// <c>M-CHART-STRUCT</c> is a missing series, a wrong axis bound or a different chart type — none of
/// which is a pixel measurement — and the automation level for adjudicating chart and CF structure
/// on non-fixture corpus files is an open decision whose documented fallback is a two-reviewer
/// protocol. So this classifier flags candidates from the region metrics it has and
/// <see cref="ChartCfAdjudication"/> carries them to the reviewers; it does not count series marks
/// or parse axis labels.</para>
/// </remarks>
internal static class RubricClassifier
{
    /// <summary>
    /// Applies RUBRIC §3 to one run's step-4 measurements and returns the file's whole finding list.
    /// </summary>
    /// <param name="state">The run state, after steps 1–5 and, where it ran, step 4.</param>
    /// <param name="ct">Cancellation, observed per page.</param>
    /// <returns>
    /// Every finding for the file: the ones steps 1–3 and step 5 recorded, in their own order,
    /// followed by step 6's, page by page.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    internal static IReadOnlyList<PipelineFinding> Classify(
        DiffPipelineState state,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        ct.ThrowIfCancellationRequested();

        if (state.Regions is not { } measured)
        {
            // Step 4 did not run — a file stopped at step 1, 2 or 3, or a caller that measured only
            // the text layer. Its findings are already complete: nothing here has an input.
            return state.Findings;
        }

        List<PipelineFinding> findings = [.. state.Findings];

        foreach (PageSsim page in measured.Pages)
        {
            ct.ThrowIfCancellationRequested();

            int before = findings.Count;
            bool critical = state.Findings.Any(finding =>
                finding.Page == page.Page && finding.Severity == FindingSeverity.Critical);

            if (page.BelowFloor && !critical)
            {
                findings.Add(SsimFloor(page));
            }

            IReadOnlyList<RegionMeasurement> onPage =
                [.. measured.Regions.Where(region => region.Page == page.Page)];

            foreach (RegionMeasurement region in onPage)
            {
                if (Region(region) is { } finding)
                {
                    findings.Add(finding);
                }
            }

            // RUBRIC §11.3, last: whether anything the page produced accounts for what differs on
            // it. Read after the rules rather than beside them, because "captured" means captured by
            // any of them.
            bool anything = findings.Count > before
                || state.Findings.Any(finding => finding.Page == page.Page);

            if (!anything && Uncaptured(onPage) is { } backstop)
            {
                findings.Add(backstop);
            }
        }

        return findings;
    }

    /// <summary>
    /// Every chart- and CF-attributed candidate in a finding list — FS-13 §3.1's attribution rule.
    /// </summary>
    /// <param name="findings">
    /// The document's findings, as <see cref="ScoreDocument.Compose"/> emitted them. The document's
    /// and not the classifier's: a review report is a second view of the <c>score.json</c> beside
    /// it, and reading a list nobody serialised would let the two disagree about what was found.
    /// </param>
    /// <param name="regions">The run's probed regions, from the step-4 seam.</param>
    /// <returns>One entry per attributed finding, in the order the findings were recorded.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <para>FS-13 §3.1: "a finding whose <c>Region</c> intersects a chart probe box is
    /// chart-attributed; likewise CF", and RUBRIC §2 adds the other arm — a finding "with code
    /// <c>M-CHART-STRUCT</c>" is chart-attributed whatever its region says, which is what lets an
    /// adjudicated structural finding be attributed at all when no rectangle was measured for
    /// it.</para>
    /// <para><strong>Intersects, not equals.</strong> A finding measured over a CF range that
    /// overlaps a chart frame is attributed to both, and both attributions are recorded: RUBRIC §9
    /// counts chart-attributed findings per family, and a rule that made the two exclusive would
    /// have to pick a winner on a question the rubric does not ask.</para>
    /// </remarks>
    internal static IReadOnlyList<FindingAttribution> Attribute(
        IReadOnlyList<ScoreFinding> findings,
        IReadOnlyList<ProbeRegion> regions)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(regions);

        List<FindingAttribution> attributed = [];

        foreach (ScoreFinding finding in findings)
        {
            bool chart = string.Equals(finding.Code, FindingCodes.ChartStruct, StringComparison.Ordinal)
                || Intersects(finding, regions, RegionKind.Chart);
            bool cf = string.Equals(finding.Code, FindingCodes.CfVisual, StringComparison.Ordinal)
                || Intersects(finding, regions, RegionKind.Cf);

            if (chart || cf)
            {
                attributed.Add(new FindingAttribution(finding, chart, cf));
            }
        }

        return attributed;
    }

    /// <summary>RUBRIC §3.2 M6 over one page.</summary>
    /// <param name="page">The page's global SSIM.</param>
    /// <returns>The finding.</returns>
    private static PipelineFinding SsimFloor(PageSsim page) => new(
        FindingCodes.SsimFloor,
        page.Page,
        string.Create(
            CultureInfo.InvariantCulture,
            $"page SSIM {page.Ssim!.Value:0.#####} is below RUBRIC §4's floor of "
                + $"{RubricThresholds.SsimFloor:0.0000}, over {page.Windows} window position(s)"));

    /// <summary>
    /// The one finding a probed region yields, or null when nothing about it differs.
    /// </summary>
    /// <param name="region">The measurement.</param>
    /// <returns>The finding, or null.</returns>
    /// <remarks>
    /// The rules are read in RUBRIC's own severity order and the first match wins (§11 rule 1). The
    /// arms are also disjoint on their conditions, which is what makes the order a statement of
    /// precedence rather than a load-bearing accident.
    /// </remarks>
    private static PipelineFinding? Region(RegionMeasurement region)
    {
        // M4 — a CF range, either arm. Read before M7 because a CF range is not "any OTHER probed
        // region": the two rules divide the regions between them and M4 names its own.
        if (region.Kind == RegionKind.Cf)
        {
            if (region.MeanColourError is { } cfError && cfError > RubricThresholds.ColourError)
            {
                return Finding(
                    FindingCodes.CfVisual,
                    region,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"colour error {cfError:0.###} over the conditional-formatting probe is "
                            + $"above RUBRIC M4's {RubricThresholds.ColourError:0.0}"));
            }

            if (region.Ssim is { } cfSsim && cfSsim < RubricThresholds.CfRegionSsimFloor)
            {
                return Finding(
                    FindingCodes.CfVisual,
                    region,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"region SSIM {cfSsim:0.#####} over the conditional-formatting probe is "
                            + $"below RUBRIC M4's {RubricThresholds.CfRegionSsimFloor:0.00}, over "
                            + $"{region.SsimWindows} window position(s)"));
            }
        }

        // M7 — "any other probed region (fills, chart regions)". Text regions are outside the colour
        // rules; see this type's remarks and spec/fixtures/HARNESS/README.md §3 for the reading and
        // the fixture row that forces it.
        if (Coloured(region.Kind)
            && region.Kind != RegionKind.Cf
            && region.MeanColourError is { } error
            && error > RubricThresholds.ColourError)
        {
            return Finding(
                FindingCodes.Colour,
                region,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"colour error {error:0.###} over the {Describe(region.Kind)} region is above "
                        + $"RUBRIC M7's {RubricThresholds.ColourError:0.0}"));
        }

        if (region.DifferingPixels == 0)
        {
            return null;
        }

        // N1 — "pixel diffs eliminated by 1-px erosion". Every kind, this one: an anti-aliased edge
        // inside a word box is the same observation as one inside a fill, and RUBRIC §3.3 N1 says
        // nothing about which region it is over.
        if (region.ErodedDifferingPixels == 0)
        {
            return Finding(
                FindingCodes.AntiAliasing,
                region,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{region.DifferingPixels} of {region.MaskPixels} pixel(s) differ over the "
                        + $"{Describe(region.Kind)} region and none survives the 1-px erosion of "
                        + $"its mask ({region.ErodedPixels} eroded pixel(s))"));
        }

        // N3 — "colour error ≤ 5.0 with a visible pixel diff". Reached only when the colour rules
        // apply to the kind and M4/M7 did not fire, so the error is at or below the threshold.
        return Coloured(region.Kind)
            ? Finding(
                FindingCodes.MinorColour,
                region,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"colour error {region.MeanColourError ?? 0.0:0.###} over the "
                        + $"{Describe(region.Kind)} region is at or below RUBRIC N3's "
                        + $"{RubricThresholds.ColourError:0.0}, with "
                        + $"{region.ErodedDifferingPixels} eroded pixel(s) differing"))
            : null;
    }

    /// <summary>
    /// RUBRIC §11.3 over one page: a difference no rule captured, recorded as MINOR rather than
    /// dropped.
    /// </summary>
    /// <param name="onPage">Every region measured on the page.</param>
    /// <returns>The finding, or null when nothing on the page differs.</returns>
    /// <remarks>
    /// <para><strong>What it is for.</strong> "Any visible difference not captured by rules C1–C6,
    /// M1–M7, N1–N4 is recorded as MINOR with a free-text detail … it never silently disappears."
    /// The case this reaches mechanically is a text region that differs on a page the run scored
    /// nothing for — ink the candidate drew in a different colour at the same place, say, which is
    /// not a token difference, not drift, and outside the colour rules' scope. A page that visibly
    /// differs and produces no finding at all is the one outcome §11.3 forbids, and this is the
    /// backstop that makes that structural rather than a hope about the rules being complete.</para>
    /// <para><strong>The code is <c>N-COLOUR</c>, and it is FS-13 OPEN-23.</strong> §11.3 creates a
    /// MINOR category and FS-13 §3.1's closed finding-code set has no member for it; the set is
    /// closed there and RUBRIC §3 gives each code its severity, so a nineteenth code cannot be
    /// minted from this front. <c>N-COLOUR</c> is the nearest: the observation really is a colour
    /// difference over a probed region with a visible pixel diff, and the one clause of N3 a
    /// stretched record does not satisfy — the 5.0 bound — is written into the detail with the
    /// measured value beside it, so a reader can tell the two apart. Dropping it instead is the
    /// outcome the rule exists to prevent.</para>
    /// </remarks>
    private static PipelineFinding? Uncaptured(IReadOnlyList<RegionMeasurement> onPage)
    {
        RegionMeasurement[] differing = [.. onPage.Where(static region => region.DifferingPixels > 0)];
        if (differing.Length == 0)
        {
            return null;
        }

        RegionMeasurement worst = differing
            .OrderByDescending(static region => region.MeanColourError ?? 0.0)
            .ThenByDescending(static region => region.DifferingPixels)
            .First();

        return Finding(
            FindingCodes.MinorColour,
            worst,
            string.Create(
                CultureInfo.InvariantCulture,
                $"RUBRIC §11.3: {differing.Length} probed region(s) on this page differ and no rule "
                    + $"of C1-C6, M1-M7 or N1-N4 captured the difference; worst is the "
                    + $"{Describe(worst.Kind)} region at {worst.Bounds} with colour error "
                    + $"{worst.MeanColourError ?? 0.0:0.###} over {worst.ErodedDifferingPixels} "
                    + $"eroded differing pixel(s). Recorded under the closed set's nearest MINOR "
                    + $"code (FS-13 OPEN-23), never dropped"));
    }

    /// <summary>Whether RUBRIC's colour rules apply to a region of this kind.</summary>
    /// <param name="kind">The region kind.</param>
    /// <returns><see langword="true"/> for everything but a text region.</returns>
    private static bool Coloured(RegionKind kind) => kind != RegionKind.Text;

    /// <summary>A finding over one region, carrying the rectangle it was measured on.</summary>
    /// <param name="code">The RUBRIC code.</param>
    /// <param name="region">The measurement.</param>
    /// <param name="detail">What was measured.</param>
    /// <returns>The finding.</returns>
    private static PipelineFinding Finding(string code, RegionMeasurement region, string detail) =>
        new(code, region.Page, detail) { Region = region.Bounds };

    /// <summary>A region kind, as a finding's detail names it.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The word.</returns>
    private static string Describe(RegionKind kind) => kind switch
    {
        RegionKind.Text => "text",
        RegionKind.Table => "table-mask",
        RegionKind.Chart => "chart",
        _ => "conditional-formatting",
    };

    /// <summary>Whether a finding's region meets any probe box of one kind.</summary>
    /// <param name="finding">The finding.</param>
    /// <param name="regions">The run's probed regions.</param>
    /// <param name="kind">The kind to test against.</param>
    /// <returns><see langword="true"/> when the two overlap.</returns>
    private static bool Intersects(
        ScoreFinding finding,
        IReadOnlyList<ProbeRegion> regions,
        RegionKind kind) =>
        finding.Region is { } region
        && regions.Any(probe =>
            probe.Kind == kind
            && probe.Page == finding.Page
            && Overlaps(region, probe.Bounds));

    /// <summary>Whether two rectangles share any area.</summary>
    /// <param name="left">One rectangle.</param>
    /// <param name="right">The other.</param>
    /// <returns><see langword="true"/> when they overlap.</returns>
    /// <remarks>
    /// Strict on the edges: two rectangles that meet along a boundary and enclose no common area do
    /// not intersect. A CF range abutting a chart frame is next to it, not inside it, and an
    /// attribution that said otherwise would put every finding on a densely probed page in both
    /// buckets.
    /// </remarks>
    private static bool Overlaps(RectPt left, RectPt right) =>
        left.LeftPt < right.RightPt
        && right.LeftPt < left.RightPt
        && left.TopPt < right.BottomPt
        && right.TopPt < left.BottomPt;
}

/// <summary>
/// One finding and what FS-13 §3.1's attribution rule says about it.
/// </summary>
/// <param name="Finding">The finding.</param>
/// <param name="Chart">Whether it is chart-attributed (RUBRIC §2).</param>
/// <param name="Cf">Whether it is conditional-formatting-attributed.</param>
internal sealed record FindingAttribution(ScoreFinding Finding, bool Chart, bool Cf)
{
    /// <summary>The attribution as an artefact names it: <c>chart</c>, <c>cf</c>, or both.</summary>
    internal string Kinds => Chart && Cf ? "chart+cf" : Chart ? "chart" : "cf";
}
