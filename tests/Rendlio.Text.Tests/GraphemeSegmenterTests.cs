using System.Globalization;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §9's first step — the UAX #29 extended grapheme cluster boundaries the stack is cut on.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is a census, and it is the standing form of a measurement.</b>
/// <see cref="GraphemeSegmenter"/> takes its boundaries from the runtime's own UAX #29
/// implementation rather than from a table committed here, on the strength of two probes recorded in
/// its remarks: the same answers with ICU switched off entirely
/// (<c>DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1</c>), and the same answers inside
/// <c>mcr.microsoft.com/dotnet/sdk:10.0</c> through <c>tools/linux-gate/linux-gate.ps1 -Probe</c>.
/// Those two are a moment in time; this is what keeps them true. Each row below states the UAX #29
/// rule it exercises, so a runtime whose table moved fails against the annex rather than against a
/// capture — and the engine's linux-gate leg runs these same rows on Ubuntu against these same
/// expectations, which is the cross-OS half.
/// </para>
/// <para>
/// The <see cref="BidiClass"/> counterpart committed its ranges instead, and the difference is which
/// alternative each had: there, the only other route to Bidi_Class was the host's ICU; here the
/// route is a table that ships inside the SDK <c>global.json</c> pins.
/// </para>
/// <para>
/// Every text below is written in escapes rather than as literal characters. Half of these rows turn
/// on a combining mark, a zero-width joiner or a variation selector — characters an editor, a
/// terminal or a normalising round trip can silently move or drop — so a row spelled literally could
/// stop testing its rule without anybody seeing the diff.
/// </para>
/// </remarks>
public sealed class GraphemeSegmenterTests
{
    /// <summary>
    /// The texts the culture sweep runs over: the fixture's own, both spellings of a dotted capital
    /// I, and two multi-code-point clusters.
    /// </summary>
    private static readonly string[] CultureSweep =
    [
        TextFixtures.VerticalStackText,
        "\u0130i",
        "i\u0307",
        "\U0001F468\u200D\U0001F469\u200D\U0001F466",
        "\u1100\u1161\u11A8",
    ];

    /// <summary>
    /// One row per UAX #29 rule the segmentation has to get right, with the cluster lengths in code
    /// units.
    /// </summary>
    /// <remarks>
    /// The expectation is written as a comma-separated list so a failure names the shape it wanted
    /// rather than an array's type name, and every row is stated from the annex's rule rather than
    /// read off a run of this code.
    /// </remarks>
    /// <returns>Rule, text, and the expected cluster lengths.</returns>
    public static TheoryData<string, string, string> Uax29Rules() => new()
    {
        { "GB3 - CR x LF", "\r\n", "2" },
        { "GB4/GB5 - break after LF and before CR", "\n\r", "1,1" },
        { "GB6/GB7 - Hangul L x V x T", "\u1100\u1161\u11A8", "3" },
        { "GB8 - Hangul LVT x T", "\uAC01\u11A8", "2" },
        { "GB9 - do not break before Extend", "e\u0301", "2" },
        { "GB9 - several Extends in a row", "a\u0300\u0301b", "3,1" },
        { "GB9 - do not break before ZWJ", "x\u200D\u0301", "3" },
        { "GB9 - Emoji_Modifier is Extend", "\U0001F926\U0001F3FC", "4" },
        { "GB9a - do not break before SpacingMark", "\u0E01\u0E33", "2" },
        { "GB9b - do not break after Prepend", "\u0600\u0661", "2" },
        { "GB11 - emoji ZWJ sequence", "\U0001F468\u200D\U0001F469\u200D\U0001F466", "8" },
        { "GB11 - modifier and ZWJ together", "\U0001F926\U0001F3FC\u200D\u2642\uFE0F", "7" },
        { "GB12/GB13 - regional indicators pair up", "\U0001F1E6\U0001F1E7", "4" },
        { "GB12/GB13 - and only in pairs", "\U0001F1E6\U0001F1E7\U0001F1E8", "4,2" },
        { "GB999 - otherwise, break everywhere", "abc", "1,1,1" },
        { "GB999 - an astral character is one cluster", "\U0001D400", "2" },
        { "GB999 - an unpaired surrogate is a cluster of its own", "a\uD800b", "1,1,1" },
        { "FS-06 section 9's own fixture text", TextFixtures.VerticalStackText, "2,1,1" },
    };

    [Theory]
    [MemberData(nameof(Uax29Rules))]
    public void The_boundaries_are_UAX_29s(string rule, string text, string expected)
    {
        Lengths(GraphemeSegmenter.Segment(text)).ShouldBe(expected, rule);
    }

    [Theory]
    [MemberData(nameof(Uax29Rules))]
    public void The_clusters_abut_and_cover_the_whole_text(string rule, string text, string expected)
    {
        _ = expected;

        // The invariant every consumer depends on: FS-06 §9 stacks the clusters and nothing else, so
        // a segmentation that dropped or overlapped a code unit would drop or double a glyph.
        List<GraphemeCluster> clusters = GraphemeSegmenter.Segment(text);

        int next = 0;
        foreach (GraphemeCluster cluster in clusters)
        {
            cluster.Start.ShouldBe(next, rule);
            cluster.Length.ShouldBeGreaterThan(0, rule);
            next += cluster.Length;
        }

        next.ShouldBe(text.Length, rule);
        string.Concat(clusters.Select(cluster => text.Substring(cluster.Start, cluster.Length)))
            .ShouldBe(text, rule);
    }

    [Fact]
    public void Empty_text_has_no_clusters()
    {
        GraphemeSegmenter.Segment(string.Empty).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(TestCultures.CommaDecimal)]
    [InlineData(TestCultures.TurkishI)]
    public void The_boundaries_are_the_same_under_every_culture(string culture)
    {
        // UAX #29 states no tailoring for these rules, so the boundaries are a property of the text.
        // tr-TR is the culture that would show it if one had crept in: the dotted and dotless i are
        // where .NET's culture-sensitive text APIs differ from every other culture's.
        foreach (string text in CultureSweep)
        {
            string invariant = TestCultures.In(
                CultureInfo.InvariantCulture.Name,
                () => Lengths(GraphemeSegmenter.Segment(text)));

            TestCultures.In(
                culture,
                () => Lengths(GraphemeSegmenter.Segment(text)).ShouldBe(invariant, text));
        }
    }

    /// <summary>The cluster lengths of one segmentation, comma-separated.</summary>
    /// <param name="clusters">The clusters.</param>
    /// <returns>The lengths, e.g. <c>2,1,1</c>.</returns>
    private static string Lengths(IReadOnlyList<GraphemeCluster> clusters) =>
        string.Join(',', clusters.Select(cluster => cluster.Length.ToString(CultureInfo.InvariantCulture)));
}
