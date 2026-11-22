using System.Globalization;

namespace Rendlio.Harness.Pipeline;

/// <summary>Which kind of shared edge RUBRIC §2 a line is.</summary>
internal enum SharedEdgeKind
{
    /// <summary>A cluster of oracle word left-edges — a column edge line.</summary>
    Column,

    /// <summary>A cluster of oracle word baselines — a row line.</summary>
    Row,

    /// <summary>One of the four page media-box edges.</summary>
    PageEdge,
}

/// <summary>
/// One shared edge grid line and the drift measured on it — RUBRIC §2's two definitions, together.
/// </summary>
/// <param name="Page">The 1-based page.</param>
/// <param name="Kind">Column edge line, row line, or page edge.</param>
/// <param name="Name">
/// What the line is, for a finding's detail: the clustered coordinate for a column or row, the side
/// for a page edge. RUBRIC §1.3 asks that a cited finding be reproducible, and "max edge drift
/// 5.0 pt" without saying which edge is not.
/// </param>
/// <param name="Words">
/// How many oracle words formed the cluster. Zero for a page edge, which is an edge by RUBRIC §2's
/// own sentence rather than by a word count.
/// </param>
/// <param name="MatchedPairs">
/// How many matched pairs the drift was taken over. A column edge line the candidate matched none
/// of has none, and is therefore unmeasured.
/// </param>
/// <param name="Measured">
/// Whether <see cref="DriftPt"/> is a measurement. False for a cluster with no matched pair in it —
/// which is not a drift of zero: a line whose words all went missing has not stayed put, it has
/// gone, and step 5c is what reports that.
/// </param>
/// <param name="DriftPt">
/// The edge drift in points: median absolute delta over the cluster's matched pairs, or the
/// media-box dimension delta for a page edge. Zero and unmeasured when <see cref="Measured"/> is
/// false.
/// </param>
internal sealed record SharedEdge(
    int Page,
    SharedEdgeKind Kind,
    string Name,
    int Words,
    int MatchedPairs,
    bool Measured,
    double DriftPt);

/// <summary>
/// FS-13 §3 step 5e: shared edge grid lines, the drift over each, and RUBRIC §3.2 M1 / §3.3 N2's
/// two thresholds.
/// </summary>
/// <remarks>
/// <para><strong>Every number here is the specification's.</strong> The 0.5 pt clustering
/// tolerance, the three-word minimum, the 4.0 pt MAJOR boundary and the 0.5 pt noise floor are
/// FS-13 §3 step 5e's and RUBRIC §2/§3.2 M1/§3.3 N2's, and each constant below cites the sentence
/// it comes from. None of them is tuned: RUBRIC v1.0.0 is signed before any fidelity result exists
/// (its header), so a threshold moved to fit a measurement is the one thing that document is for.
/// </para>
/// <para><strong>The cluster is the oracle's, the drift is the pairs'.</strong> RUBRIC §2 defines a
/// shared edge grid line as a cluster of <em>oracle</em> word left-edges or baselines, and edge
/// drift as the median absolute delta "of the matched pairs belonging to one shared edge grid
/// line". So membership is decided before the candidate is consulted, and a candidate that dropped
/// a word narrows the median's population without dissolving the line. That is what makes
/// <c>spec/fixtures/HARNESS/harness-missing-word</c> band D and not band B: its column 1 is still a
/// four-word cluster, with three matched pairs in it, all at zero.</para>
/// <para><strong>Clusters are anchored, not chained.</strong> A tolerance says how far a member may
/// be from the cluster, and single-linkage over sorted values would answer "from its neighbour" —
/// which makes a 0.5 pt tolerance admit an arbitrarily wide cluster given enough words in a ladder.
/// Each cluster is measured from the first value that opened it, so no cluster is wider than the
/// tolerance whatever the page holds.</para>
/// <para><strong>The four page edges come from step 2.</strong> FS-13 §3 step 2 feeds "the
/// media-box delta in points" to this rule and RUBRIC §2 makes the page edges shared edges, with
/// "page-edge drift = media-box dimension delta". With a top-left origin the left and top edges are
/// the origin itself and cannot move, so the width delta is the right edge's drift and the height
/// delta is the bottom edge's. All four are reported, because the rule names four and a reader
/// should be able to see the two that are structurally zero rather than wonder whether they were
/// measured.</para>
/// </remarks>
internal static class EdgeDrift
{
    /// <summary>RUBRIC §2: a cluster is formed within 0.5 pt.</summary>
    internal const double ClusterTolerancePt = 0.5;

    /// <summary>RUBRIC §2: a cluster of at least three words is a shared edge grid line.</summary>
    internal const int MinimumWords = 3;

    /// <summary>RUBRIC §3.2 M1: drift above 4.0 pt on a shared edge grid line is MAJOR.</summary>
    internal const double MajorThresholdPt = 4.0;

    /// <summary>RUBRIC §3.3 N2: drift at or below 0.5 pt is measurement noise and is ignored.</summary>
    internal const double NoiseFloorPt = 0.5;

    /// <summary>
    /// Groups values into clusters no wider than a tolerance.
    /// </summary>
    /// <param name="values">The values, in any order.</param>
    /// <param name="tolerancePt">The widest a cluster may be, in points.</param>
    /// <returns>
    /// One list of indices into <paramref name="values"/> per cluster, clusters in ascending value
    /// order and indices ascending within each.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerancePt"/> is negative.</exception>
    internal static IReadOnlyList<IReadOnlyList<int>> Cluster(
        IReadOnlyList<double> values,
        double tolerancePt = ClusterTolerancePt)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentOutOfRangeException.ThrowIfNegative(tolerancePt);

        int[] order = [.. Enumerable.Range(0, values.Count).OrderBy(index => values[index])];

        List<IReadOnlyList<int>> clusters = [];
        List<int> current = [];
        double anchor = 0.0;

        foreach (int index in order)
        {
            if (current.Count == 0 || values[index] - anchor > tolerancePt)
            {
                if (current.Count > 0)
                {
                    current.Sort();
                    clusters.Add(current);
                }

                current = [];
                anchor = values[index];
            }

            current.Add(index);
        }

        if (current.Count > 0)
        {
            current.Sort();
            clusters.Add(current);
        }

        return clusters;
    }

    /// <summary>
    /// The median of a sample.
    /// </summary>
    /// <param name="values">At least one value.</param>
    /// <returns>The middle value, or the mean of the two middle values for an even count.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="values"/> is empty.</exception>
    /// <remarks>
    /// The even case averages rather than picking a side. FS-13 §3 step 5e says "median" and no
    /// more; averaging is the definition that does not depend on which of two equally central
    /// values a sort happened to put first, and a four-word column edge line — the shape every
    /// drift fixture in <c>spec/fixtures/HARNESS/</c> has — is an even sample.
    /// </remarks>
    internal static double Median(IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (values.Count == 0)
        {
            throw new ArgumentException("A median needs at least one value.", nameof(values));
        }

        double[] sorted = [.. values.Order()];
        int middle = sorted.Length / 2;

        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2.0;
    }

    /// <summary>
    /// Every shared edge grid line on one page, with the drift measured on it.
    /// </summary>
    /// <param name="page">The 1-based page.</param>
    /// <param name="oracle">The oracle page's tokens, in step 5a's order.</param>
    /// <param name="candidate">The candidate page's tokens, in step 5a's order.</param>
    /// <param name="matches">The page's matched pairs (step 5b).</param>
    /// <param name="mediaBox">The page's media-box delta from step 2, or null when there is none.</param>
    /// <returns>The column edge lines, the row lines and the four page edges, in that order.</returns>
    /// <exception cref="ArgumentNullException">Any of the three sequences is null.</exception>
    internal static IReadOnlyList<SharedEdge> Edges(
        int page,
        IReadOnlyList<NormalisedToken> oracle,
        IReadOnlyList<NormalisedToken> candidate,
        IReadOnlyList<TokenMatch> matches,
        MediaBoxDelta? mediaBox)
    {
        ArgumentNullException.ThrowIfNull(oracle);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(matches);

        var partner = new Dictionary<int, int>(matches.Count);
        foreach (TokenMatch match in matches)
        {
            partner[match.Oracle] = match.Candidate;
        }

        List<SharedEdge> edges =
        [
            .. Lines(
                page,
                SharedEdgeKind.Column,
                oracle,
                candidate,
                partner,
                static token => token.LeftPt),
            .. Lines(
                page,
                SharedEdgeKind.Row,
                oracle,
                candidate,
                partner,
                static token => token.BaselineTopPt),
        ];

        edges.AddRange(PageEdges(page, mediaBox));

        return edges;
    }

    /// <summary>
    /// RUBRIC §3.2 M1 and §3.3 N2 over the largest drift measured on a page.
    /// </summary>
    /// <param name="edges">The page's shared edges.</param>
    /// <returns>
    /// The worst measured edge and the finding code it earns, or null when the page has no measured
    /// edge or its worst drift is at or below the noise floor.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="edges"/> is null.</exception>
    /// <remarks>
    /// FS-13 §3 step 5e classifies the <em>max</em>: "Max edge drift &gt; 4.0 pt to M-EDGE-DRIFT; in
    /// (0.5, 4.0] to N-DRIFT; at or below 0.5 pt ignored." So a page yields at most one drift
    /// finding, and a page with a 5 pt line and a 2 pt line yields the MAJOR alone — which is also
    /// what RUBRIC §3.3's own preamble asks for ("when no higher rule matches") and what
    /// <c>spec/fixtures/HARNESS/harness-drift-5pt</c> forbids <c>N-DRIFT</c> to pin.
    /// </remarks>
    internal static (SharedEdge Edge, string Code)? Classify(IReadOnlyList<SharedEdge> edges)
    {
        ArgumentNullException.ThrowIfNull(edges);

        SharedEdge? worst = null;
        foreach (SharedEdge edge in edges)
        {
            if (edge.Measured && (worst is null || edge.DriftPt > worst.DriftPt))
            {
                worst = edge;
            }
        }

        if (worst is null || worst.DriftPt <= NoiseFloorPt)
        {
            return null;
        }

        return (worst, worst.DriftPt > MajorThresholdPt ? FindingCodes.EdgeDrift : FindingCodes.Drift);
    }

    /// <summary>The column edge lines or the row lines of one page.</summary>
    /// <param name="page">The 1-based page.</param>
    /// <param name="kind">Which of the two.</param>
    /// <param name="oracle">The oracle page's tokens.</param>
    /// <param name="candidate">The candidate page's tokens.</param>
    /// <param name="partner">Oracle index to candidate index, for the matched pairs.</param>
    /// <param name="coordinate">The coordinate this kind clusters on.</param>
    /// <returns>The lines, in ascending coordinate order.</returns>
    private static List<SharedEdge> Lines(
        int page,
        SharedEdgeKind kind,
        IReadOnlyList<NormalisedToken> oracle,
        IReadOnlyList<NormalisedToken> candidate,
        Dictionary<int, int> partner,
        Func<NormalisedToken, double> coordinate)
    {
        double[] positions = [.. oracle.Select(coordinate)];

        List<SharedEdge> lines = [];
        foreach (IReadOnlyList<int> cluster in Cluster(positions))
        {
            if (cluster.Count < MinimumWords)
            {
                continue;
            }

            List<double> deltas = [];
            foreach (int index in cluster)
            {
                if (partner.TryGetValue(index, out int other))
                {
                    deltas.Add(Math.Abs(coordinate(candidate[other]) - coordinate(oracle[index])));
                }
            }

            lines.Add(new SharedEdge(
                page,
                kind,
                Name(kind, Anchor(positions, cluster)),
                cluster.Count,
                deltas.Count,
                deltas.Count > 0,
                deltas.Count > 0 ? Median(deltas) : 0.0));
        }

        return lines;
    }

    /// <summary>The four page media-box edges of one page.</summary>
    /// <param name="page">The 1-based page.</param>
    /// <param name="mediaBox">The page's media-box delta, or null.</param>
    /// <returns>Left, top, right and bottom.</returns>
    /// <remarks>
    /// Unmeasured when step 2 produced no delta for the page — which happens only where no page was
    /// paired, and there step 5 does not run at all. Stated rather than assumed, because a missing
    /// delta reported as a drift of zero would be the harness claiming a measurement it does not
    /// have.
    /// </remarks>
    private static IEnumerable<SharedEdge> PageEdges(int page, MediaBoxDelta? mediaBox)
    {
        bool measured = mediaBox is not null;
        double width = Math.Abs(mediaBox?.WidthPt ?? 0.0);
        double height = Math.Abs(mediaBox?.HeightPt ?? 0.0);

        yield return new SharedEdge(page, SharedEdgeKind.PageEdge, "page left edge", 0, 0, measured, 0.0);
        yield return new SharedEdge(page, SharedEdgeKind.PageEdge, "page top edge", 0, 0, measured, 0.0);
        yield return new SharedEdge(page, SharedEdgeKind.PageEdge, "page right edge", 0, 0, measured, width);
        yield return new SharedEdge(page, SharedEdgeKind.PageEdge, "page bottom edge", 0, 0, measured, height);
    }

    /// <summary>
    /// The coordinate one cluster opened at.
    /// </summary>
    /// <param name="positions">The coordinates the cluster indexes into.</param>
    /// <param name="cluster">One cluster's member indices.</param>
    /// <returns>The anchor: the smallest coordinate in the cluster.</returns>
    /// <remarks>
    /// <see cref="Cluster"/> walks its input in ascending <em>value</em> order and sorts each
    /// cluster's members by <em>index</em> before returning it, so <c>cluster[0]</c> is the
    /// lowest-indexed member and not the one that opened the cluster. The two differ by less than
    /// the tolerance and no fixture can tell them apart today — every drift pair's column sits at
    /// exactly 72.0 pt — but a name printed in a finding should be the coordinate the rule actually
    /// grouped on. The anchor is the minimum by construction: the walk opens a cluster at the
    /// smallest value it will hold, and every later member is within the tolerance <em>above</em> it.
    /// </remarks>
    private static double Anchor(double[] positions, IReadOnlyList<int> cluster)
    {
        double anchor = positions[cluster[0]];
        foreach (int index in cluster)
        {
            anchor = Math.Min(anchor, positions[index]);
        }

        return anchor;
    }

    /// <summary>What a clustered line is called in a finding's detail.</summary>
    /// <param name="kind">The line's kind.</param>
    /// <param name="positionPt">The coordinate the cluster opened at — its <see cref="Anchor"/>.</param>
    /// <returns>The name.</returns>
    private static string Name(SharedEdgeKind kind, double positionPt) =>
        kind == SharedEdgeKind.Column
            ? string.Create(CultureInfo.InvariantCulture, $"column edge at x = {positionPt:0.###} pt")
            : string.Create(CultureInfo.InvariantCulture, $"row line at y = {positionPt:0.###} pt");
}
