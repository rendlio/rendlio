using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Every constant in <see cref="SparklineBox"/> and <see cref="SparklinePlot"/>, read back out of
/// the FS-04 §9 sentence that states it.
/// </summary>
/// <remarks>
/// <para>The job <see cref="CfIconBoxFsContractTests"/> does for §5.10's icon box, for §9's marks.
/// The reason is the same and it bites harder here: <b>four</b> of these numbers are provisional.
/// The two insets and the marker side are measured in a raster whose mapping to a cell is FS-04
/// Open 38, and the marker's shape is Open 41 — all four are expected to move when a probe reaches
/// them, and moving one in the FS alone would leave the engine rendering against superseded prose
/// with every other gate in the tree green.</para>
/// <para>Both sides of every other assertion about these numbers are transcriptions:
/// <see cref="SparklineFixtureTests"/> computes its expectations from the constants themselves, so a
/// constant nudged to make a rendered page look better satisfies it. Parsing the value out of §9 is
/// what makes that impossible.</para>
/// <para><b>No open-decision id is written down below</b>, for the reason
/// <see cref="Fs04FixtureWiringTests"/> gives at length: this front's rows are renumbered on every
/// replay, and an id spelled into an assertion addresses whichever row later takes it.</para>
/// </remarks>
public sealed class SparklineBoxFsContractTests
{
    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";

    [Fact]
    public void The_plot_area_insets_are_the_two_the_section_states()
    {
        // §9.4: "inset by `SparklineInsetPt` = **0.72 pt** horizontally and **1.44 pt** vertically".
        // Two numbers from one sentence, so they are pulled with one pattern that requires both in
        // the stated order — a swap would otherwise read as a pass.
        Match match = Find(
            Doc(),
            @"inset by `SparklineInsetPt` = \*\*([\d.]+) pt\*\* horizontally and\s+\*\*([\d.]+) pt\*\* vertically");

        Number(match, 1).ShouldBe(SparklineBox.InsetXPt);
        Number(match, 2).ShouldBe(SparklineBox.InsetYPt);
    }

    [Fact]
    public void The_mark_width_divisor_is_the_gap_width_the_section_states()
    {
        // §9.4: "the mark is `slot / 1.4` wide, centred in its slot — a 40 % gap width." The divisor
        // is the load-bearing half; the percentage is its restatement and is checked with it, so an
        // FS edit that changed one without the other fails here rather than at a reader's desk.
        Number(Find(Doc(), @"the mark is `slot / ([\d.]+)` wide"), 1)
            .ShouldBe(SparklineBox.GapDivisor);

        Doc().ShouldContain("a 40 % gap width", Case.Sensitive);
        (1d / SparklineBox.GapDivisor).ShouldBe(1d / 1.4, 1e-12);
    }

    [Fact]
    public void The_column_floor_and_the_marker_side_are_the_ones_the_section_states()
    {
        // §9.4's `MinColumnPt` and §9.5's `MarkerSidePt`. Both are spelled with their constant's
        // name in the FS, which is what lets this find them without a line number.
        Number(Find(Doc(), @"where `MinColumnPt` = \*\*([\d.]+) pt\*\*"), 1)
            .ShouldBe(SparklineBox.MinColumnPt);

        Number(Find(Doc(), @"a square of side `MarkerSidePt` = \*\*([\d.]+) pt\*\*"), 1)
            .ShouldBe(SparklineBox.MarkerSidePt);
    }

    [Fact]
    public void The_axis_stroke_width_and_the_line_weight_default_are_the_ones_the_section_states()
    {
        Number(Find(Doc(), @"in `Axis`\s*\(§9\.5\), \*\*([\d.]+) pt\*\* wide and solid"), 1)
            .ShouldBe(SparklineBox.AxisWidthPt);

        // §9.1's default column, which is §5's measurement rather than a schema reading.
        Number(Find(Doc(), @"\| `@lineWeight` \| double, pt \| \*\*([\d.]+)\*\*"), 1)
            .ShouldBe(SparklineGroup.DefaultLineWeightPt);
    }

    [Fact]
    public void The_three_colour_fallbacks_are_the_ones_the_section_states()
    {
        // §9.5's table. These are Excel's own written defaults (probe §3) rather than chosen values,
        // so an edit here is a claim about what Excel writes and has to be re-measured, not retyped.
        Doc().ShouldContain("sRGB(55, 96, 146) — `#376092`", Case.Sensitive);
        Doc().ShouldContain("sRGB(208, 0, 0) — `#D00000`", Case.Sensitive);

        SparklinePlot.DefaultSeries.ShouldBe(Rgba.FromRgb(55, 96, 146));
        SparklinePlot.DefaultPointMark.ShouldBe(Rgba.FromRgb(208, 0, 0));
        SparklinePlot.DefaultAxis.ShouldBe(Rgba.FromRgb(0, 0, 0));
    }

    [Fact]
    public void The_section_still_states_that_a_drawn_sparkline_is_approximated()
    {
        // The sentence §9.6's whole reporting behaviour rests on, and the one most likely to be
        // edited the day Open 38 is settled. If it goes, SparklineLayer's status has to move with
        // it — and SparklineLayerTests asserts the code side of the same claim.
        Find(Doc(), @"Status is \*\*`(\w+)`\*\* for every sparkline this module draws")
            .Groups[1]
            .Value
            .ShouldBe("approximated");
    }

    [Fact]
    public void The_section_names_the_three_feature_ids_the_layer_reports_under()
    {
        // §9.6's table, which is also three rows of the registry. Spelled out rather than derived,
        // because the mapping from a group's @type to an id is exactly what a reader of the compat
        // report depends on and exactly what a refactor can silently permute.
        string section = Doc();
        section.ShouldContain("| `line` (or absent) | `F-CF-sparkline-line` |", Case.Sensitive);
        section.ShouldContain("| `column` | `F-CF-sparkline-column` |", Case.Sensitive);
        section.ShouldContain("| `stacked` | `F-CF-sparkline-winloss` |", Case.Sensitive);
    }

    /// <summary>
    /// FS-04 §9's text alone, sliced out so every pattern above is anchored inside the section rather
    /// than against the whole document.
    /// </summary>
    /// <remarks>
    /// The slice matters: §5.9 and §5.10 state their own <c>0.75 pt</c> and their own colours, and a
    /// pattern loose enough to find §9's would find theirs first and pass while §9 said nothing at all.
    /// Same reason <see cref="Fs04FixtureWiringTests"/> reads its Open table by heading.
    /// </remarks>
    private static string Doc()
    {
        string document = LayoutRepoPaths.Doc(Fs04);
        int start = document.IndexOf("## 9. Sparklines", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, "FS-04 no longer has a section 9.");

        int end = document.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }

    /// <summary>One pattern against §9's text.</summary>
    /// <remarks>
    /// <b>No <c>matchTimeout</c></b>, which <c>RegexMatchTimeoutPolicyTests</c> enforces and which
    /// is right here: a wall-clock budget on a linear match over a committed document fires on a
    /// loaded machine and reds the suite-wide gate for a defect that is not there.
    /// </remarks>
    private static Match Find(string section, string pattern) =>
        Regex.Match(section, pattern, RegexOptions.CultureInvariant);

    private static double Number(Match match, int group)
    {
        match.Success.ShouldBeTrue("FS-04 §9 no longer states this number in the shape the test reads.");
        return double.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
    }
}
