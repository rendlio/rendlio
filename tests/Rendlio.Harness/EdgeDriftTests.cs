using System.Globalization;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 5e and RUBRIC §2/§3.2 M1/§3.3 N2: clustering, the median, and the two thresholds.
/// </summary>
/// <remarks>
/// The two drift fixtures bracket the 4.0 pt boundary and nothing else — one column, four words,
/// one distance each. Everything the rule says that those two pairs cannot say is here: that a
/// cluster below three words is not an edge line, that drift at or below the noise floor emits
/// nothing, that a cluster is bounded by its tolerance rather than chained through it, and that the
/// four page edges are measured from step 2's media-box delta rather than from any token.
/// </remarks>
public sealed class EdgeDriftTests
{
    /// <summary>The three constants below the thresholds, as RUBRIC §2 and §3 fix them.</summary>
    [Fact]
    public void The_constants_are_the_rubrics()
    {
        EdgeDrift.ClusterTolerancePt.ShouldBe(0.5);
        EdgeDrift.MinimumWords.ShouldBe(3);
        EdgeDrift.MajorThresholdPt.ShouldBe(4.0);
        EdgeDrift.NoiseFloorPt.ShouldBe(0.5);
    }

    /// <summary>A cluster admits values within the tolerance of the one that opened it.</summary>
    [Fact]
    public void A_cluster_is_bounded_by_its_tolerance()
    {
        IReadOnlyList<IReadOnlyList<int>> clusters = EdgeDrift.Cluster([72.0, 72.5, 72.4, 216.0]);

        clusters.Count.ShouldBe(2);
        clusters[0].ShouldBe([0, 1, 2]);
        clusters[1].ShouldBe([3]);
    }

    /// <summary>
    /// A ladder of values each inside the tolerance of the last is not one cluster.
    /// </summary>
    /// <remarks>
    /// Single-linkage clustering over sorted values chains: these five span 1.2 pt and would come
    /// back as one column edge line 0.5 pt could never contain. Every member is measured from the
    /// value that opened its cluster, so no cluster is ever wider than the tolerance — which is
    /// what makes "a cluster within 0.5 pt" mean the same thing on a sparse page and a dense one.
    /// </remarks>
    [Fact]
    public void A_ladder_inside_the_tolerance_does_not_chain_into_one_cluster()
    {
        double[] ladder = [0.0, 0.3, 0.6, 0.9, 1.2];
        IReadOnlyList<IReadOnlyList<int>> clusters = EdgeDrift.Cluster(ladder);

        clusters.Count.ShouldBe(3);
        clusters[0].ShouldBe([0, 1]);
        clusters[1].ShouldBe([2, 3]);
        clusters[2].ShouldBe([4]);
        foreach (IReadOnlyList<int> cluster in clusters)
        {
            double[] values = [.. cluster.Select(index => ladder[index])];
            (values.Max() - values.Min()).ShouldBeLessThanOrEqualTo(EdgeDrift.ClusterTolerancePt + 1e-9);
        }
    }

    /// <summary>Clustering is a function of the values, not of the order they arrive in.</summary>
    [Fact]
    public void Clustering_does_not_depend_on_input_order()
    {
        double[] ordered = [72.0, 72.2, 72.4, 216.0, 216.1];
        double[] shuffled = [216.1, 72.4, 72.0, 216.0, 72.2];

        static string Shape(IReadOnlyList<double> values) => string.Join(
            "|",
            EdgeDrift.Cluster(values).Select(cluster => string.Join(
                ",",
                cluster
                    .Select(index => values[index].ToString("0.###", CultureInfo.InvariantCulture))
                    .Order(StringComparer.Ordinal))));

        Shape(shuffled).ShouldBe(Shape(ordered));
    }

    /// <summary>
    /// A line is named for the coordinate its cluster opened at, not for its lowest-indexed member.
    /// </summary>
    /// <remarks>
    /// <see cref="EdgeDrift.Cluster"/> sorts each cluster's members by index before returning it, so
    /// the two differ whenever the members do not arrive in ascending coordinate order — which is
    /// every real page, because step 5a orders tokens line-major and a column's words are on
    /// different lines. Here the first-drawn word is the rightmost of the three, so a name taken
    /// from <c>cluster[0]</c> would read 72.4 and the anchor is 72.
    /// </remarks>
    [Fact]
    public void A_line_is_named_for_the_coordinate_its_cluster_opened_at()
    {
        List<NormalisedToken> oracle =
        [
            Token(0, 72.4, 96.0),
            Token(1, 72.0, 116.0),
            Token(2, 72.2, 136.0),
        ];
        List<TokenMatch> matches = [new TokenMatch(0, 0), new TokenMatch(1, 1), new TokenMatch(2, 2)];
        List<NormalisedToken> candidate = [.. oracle.Select(token => token with { LeftPt = token.LeftPt + 9.0 })];

        SharedEdge column = EdgeDrift.Edges(1, oracle, candidate, matches, Delta(0.0, 0.0))
            .First(static edge => edge.Kind == SharedEdgeKind.Column);

        column.Words.ShouldBe(3);
        column.Name.ShouldBe("column edge at x = 72 pt");
    }

    [Fact]
    public void Clustering_refuses_a_null_sample_and_a_negative_tolerance()
    {
        Should.Throw<ArgumentNullException>(() => EdgeDrift.Cluster(null!));
        Should.Throw<ArgumentOutOfRangeException>(() => EdgeDrift.Cluster([1.0], -0.1));
    }

    /// <summary>The median, on an odd and an even sample.</summary>
    /// <param name="values">The sample, comma-separated.</param>
    /// <param name="median">Its median.</param>
    /// <remarks>
    /// The even case averages the two middle values. Every column edge line in
    /// <c>spec/fixtures/HARNESS/</c> has four words, so the even case is the one the fixtures
    /// actually take, and a median that picked a side would depend on which of two equal values a
    /// sort put first.
    /// </remarks>
    [Theory]
    [InlineData("5", 5.0)]
    [InlineData("1,2,3", 2.0)]
    [InlineData("3,1,2", 2.0)]
    [InlineData("1,2,3,4", 2.5)]
    [InlineData("5,5,5,5", 5.0)]
    [InlineData("0,0,4,8", 2.0)]
    public void The_median_is_the_middle_or_the_mean_of_the_two_middles(string values, double median)
    {
        double[] sample = [.. values.Split(',').Select(value => double.Parse(value, CultureInfo.InvariantCulture))];

        EdgeDrift.Median(sample).ShouldBe(median, 1e-9);
    }

    [Fact]
    public void The_median_of_nothing_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => EdgeDrift.Median(null!));
        Should.Throw<ArgumentException>(() => EdgeDrift.Median([]));
    }

    /// <summary>
    /// A cluster of fewer than three oracle words is never a shared edge grid line.
    /// </summary>
    /// <param name="words">How many oracle words share a left edge.</param>
    /// <param name="lines">How many column edge lines that makes.</param>
    /// <remarks>
    /// The drift is 9 pt on every row, well past RUBRIC M1 — so a two-word column that formed a
    /// line would produce a MAJOR, and that is what this rules out for every count below three.
    /// </remarks>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    public void A_cluster_below_three_words_is_not_an_edge_line(int words, int lines)
    {
        (IReadOnlyList<NormalisedToken> oracle, IReadOnlyList<NormalisedToken> candidate, List<TokenMatch> matches) =
            Column(words, driftPt: 9.0);

        IReadOnlyList<SharedEdge> edges = EdgeDrift.Edges(1, oracle, candidate, matches, Delta(0.0, 0.0));

        edges.Count(static edge => edge.Kind == SharedEdgeKind.Column).ShouldBe(lines);

        // And the finding follows the line: no line, no drift, whatever the tokens did.
        (EdgeDrift.Classify(edges) is null).ShouldBe(lines == 0);
    }

    /// <summary>
    /// RUBRIC §3.2 M1 and §3.3 N2, on both sides of both boundaries.
    /// </summary>
    /// <param name="driftPt">The distance every word in the column moved.</param>
    /// <param name="code">The code the page earns, or the empty string for none.</param>
    [Theory]
    [InlineData(0.0, "")]
    [InlineData(0.5, "")]
    [InlineData(0.5001, "N-DRIFT")]
    [InlineData(3.0, "N-DRIFT")]
    [InlineData(4.0, "N-DRIFT")]
    [InlineData(4.0001, "M-EDGE-DRIFT")]
    [InlineData(5.0, "M-EDGE-DRIFT")]
    public void The_thresholds_are_exclusive_at_both_ends(double driftPt, string code)
    {
        (IReadOnlyList<NormalisedToken> oracle, IReadOnlyList<NormalisedToken> candidate, List<TokenMatch> matches) =
            Column(4, driftPt);

        IReadOnlyList<SharedEdge> edges = EdgeDrift.Edges(1, oracle, candidate, matches, Delta(0.0, 0.0));
        (SharedEdge Edge, string Code)? classified = EdgeDrift.Classify(edges);

        if (code.Length == 0)
        {
            classified.ShouldBeNull(string.Create(CultureInfo.InvariantCulture, $"{driftPt} pt"));
            return;
        }

        classified.ShouldNotBeNull();
        classified.Value.Code.ShouldBe(code, string.Create(CultureInfo.InvariantCulture, $"{driftPt} pt"));
        classified.Value.Edge.DriftPt.ShouldBe(driftPt, 1e-6);
    }

    /// <summary>
    /// The classification is over the largest measured drift on the page, so a page yields one.
    /// </summary>
    /// <remarks>
    /// FS-13 §3 step 5e says "max edge drift", which is why
    /// <c>spec/fixtures/HARNESS/harness-drift-5pt</c> can forbid <c>N-DRIFT</c>: the 2 pt row lines
    /// on the same page are not a second, MINOR observation beside the MAJOR.
    /// </remarks>
    [Fact]
    public void One_page_yields_at_most_one_drift_finding_and_it_is_the_worst_edge()
    {
        IReadOnlyList<SharedEdge> edges =
        [
            new SharedEdge(1, SharedEdgeKind.Column, "column edge at x = 72 pt", 4, 4, true, 2.0),
            new SharedEdge(1, SharedEdgeKind.Column, "column edge at x = 216 pt", 3, 3, true, 5.0),
            new SharedEdge(1, SharedEdgeKind.Row, "row line at y = 96 pt", 3, 3, true, 0.1),
        ];

        (SharedEdge Edge, string Code) classified = EdgeDrift.Classify(edges).ShouldNotBeNull();

        classified.Code.ShouldBe(FindingCodes.EdgeDrift);
        classified.Edge.Name.ShouldBe("column edge at x = 216 pt");
    }

    /// <summary>
    /// A cluster the candidate matched nothing in is unmeasured, and is not a drift of zero.
    /// </summary>
    /// <remarks>
    /// It is the difference between "the column did not move" and "the column is not there". The
    /// second is step 5c's to report, and letting it into the maximum as a zero would also let it
    /// suppress nothing and claim a measurement the run does not have.
    /// </remarks>
    [Fact]
    public void A_cluster_with_no_matched_pair_is_unmeasured()
    {
        (IReadOnlyList<NormalisedToken> oracle, IReadOnlyList<NormalisedToken> candidate, _) = Column(4, driftPt: 0.0);

        IReadOnlyList<SharedEdge> edges = EdgeDrift.Edges(1, oracle, candidate, [], Delta(0.0, 0.0));

        SharedEdge column = edges.First(static edge => edge.Kind == SharedEdgeKind.Column);
        column.Words.ShouldBe(4);
        column.MatchedPairs.ShouldBe(0);
        column.Measured.ShouldBeFalse();
        column.DriftPt.ShouldBe(0.0);
    }

    /// <summary>
    /// RUBRIC §2's four page edges: the width delta is the right edge, the height delta the bottom.
    /// </summary>
    [Fact]
    public void The_four_page_edges_come_from_the_media_box_delta()
    {
        (IReadOnlyList<NormalisedToken> oracle, IReadOnlyList<NormalisedToken> candidate, List<TokenMatch> matches) =
            Column(4, driftPt: 0.0);

        IReadOnlyList<SharedEdge> edges = EdgeDrift.Edges(1, oracle, candidate, matches, Delta(-6.0, 1.5));
        SharedEdge[] pageEdges = [.. edges.Where(static edge => edge.Kind == SharedEdgeKind.PageEdge)];

        pageEdges.Select(static edge => edge.Name).ShouldBe(
            ["page left edge", "page top edge", "page right edge", "page bottom edge"]);
        pageEdges.ShouldAllBe(edge => edge.Measured);

        // Absolute: a page 6 pt narrow and a page 6 pt wide are the same distance off the grid.
        pageEdges[0].DriftPt.ShouldBe(0.0);
        pageEdges[1].DriftPt.ShouldBe(0.0);
        pageEdges[2].DriftPt.ShouldBe(6.0);
        pageEdges[3].DriftPt.ShouldBe(1.5);

        (SharedEdge Edge, string Code) classified = EdgeDrift.Classify(edges).ShouldNotBeNull();
        classified.Code.ShouldBe(FindingCodes.EdgeDrift);
        classified.Edge.Name.ShouldBe("page right edge");
    }

    /// <summary>A page with no media-box delta has no page-edge measurement to report.</summary>
    [Fact]
    public void Without_a_media_box_delta_the_page_edges_are_unmeasured()
    {
        (IReadOnlyList<NormalisedToken> oracle, IReadOnlyList<NormalisedToken> candidate, List<TokenMatch> matches) =
            Column(4, driftPt: 0.0);

        EdgeDrift.Edges(1, oracle, candidate, matches, mediaBox: null)
            .Where(static edge => edge.Kind == SharedEdgeKind.PageEdge)
            .ShouldAllBe(edge => !edge.Measured);
    }

    /// <summary>Row lines are clustered on baselines and measured on the vertical delta.</summary>
    [Fact]
    public void A_row_line_is_three_baselines_and_its_drift_is_the_vertical_one()
    {
        List<NormalisedToken> oracle =
        [
            Token(0, 72.0, 96.0),
            Token(0, 216.0, 96.0),
            Token(0, 360.0, 96.0),
        ];
        List<NormalisedToken> candidate = [.. oracle.Select(token => token with { BaselineTopPt = 98.5 })];
        List<TokenMatch> matches = [new TokenMatch(0, 0), new TokenMatch(1, 1), new TokenMatch(2, 2)];

        IReadOnlyList<SharedEdge> edges = EdgeDrift.Edges(1, oracle, candidate, matches, Delta(0.0, 0.0));

        SharedEdge row = edges
            .Where(static edge => edge.Kind == SharedEdgeKind.Row)
            .ToList()
            .ShouldHaveSingleItem();
        row.Words.ShouldBe(3);
        row.DriftPt.ShouldBe(2.5, 1e-9);

        // The three left edges are 144 pt apart, so no column edge line forms from them.
        edges.ShouldNotContain(static edge => edge.Kind == SharedEdgeKind.Column);
    }

    [Fact]
    public void The_edge_scan_refuses_nulls()
    {
        Should.Throw<ArgumentNullException>(() => EdgeDrift.Edges(1, null!, [], [], null));
        Should.Throw<ArgumentNullException>(() => EdgeDrift.Edges(1, [], null!, [], null));
        Should.Throw<ArgumentNullException>(() => EdgeDrift.Edges(1, [], [], null!, null));
        Should.Throw<ArgumentNullException>(() => EdgeDrift.Classify(null!));
    }

    /// <summary>One column of words at x = 72 pt, and a candidate that moved them all sideways.</summary>
    /// <param name="words">How many words the column holds.</param>
    /// <param name="driftPt">How far the candidate drew each of them to the right.</param>
    /// <returns>The two token sequences and the matched pairs between them.</returns>
    private static (IReadOnlyList<NormalisedToken> Oracle, IReadOnlyList<NormalisedToken> Candidate, List<TokenMatch> Matches)
        Column(int words, double driftPt)
    {
        List<NormalisedToken> oracle =
        [
            .. Enumerable.Range(0, words).Select(row => Token(row, 72.0, 96.0 + (row * 20.0))),
        ];
        List<NormalisedToken> candidate =
        [
            .. oracle.Select(token => token with { LeftPt = token.LeftPt + driftPt }),
        ];

        return (oracle, candidate, [.. Enumerable.Range(0, words).Select(static index => new TokenMatch(index, index))]);
    }

    /// <summary>One token at a stated place; the text and the box do not enter step 5e.</summary>
    /// <param name="line">The line index.</param>
    /// <param name="leftPt">Its left edge.</param>
    /// <param name="baselineTopPt">Its baseline, from the page's top edge.</param>
    /// <returns>The token.</returns>
    private static NormalisedToken Token(int line, double leftPt, double baselineTopPt) => new(
        1,
        line,
        "t" + line.ToString(CultureInfo.InvariantCulture),
        leftPt,
        baselineTopPt,
        new RectPt(leftPt, baselineTopPt - 8.0, 30.0, 10.0));

    /// <summary>A media-box delta for page 1.</summary>
    /// <param name="widthPt">Candidate width minus oracle width.</param>
    /// <param name="heightPt">Candidate height minus oracle height.</param>
    /// <returns>The delta.</returns>
    private static MediaBoxDelta Delta(double widthPt, double heightPt) => new(1, widthPt, heightPt);
}
