using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-00 §3 R4 over FS-04 §9: neither what a group reads out of the part nor what its sparklines
/// draw may move with <see cref="CultureInfo.CurrentCulture"/>.
/// </summary>
/// <remarks>
/// <para><b>Why §9 earns a row of its own next to the six CF suites already here.</b> Those cover
/// sections whose culture-sensitive surface is a number in a warning message or in a geometry. §9
/// adds a third: an attribute that is a <em>decimal</em> in the file. <c>@lineWeight</c> is the one
/// this module reads — <c>CF/sparkline-line</c>'s first group states <c>lineWeight="1.75"</c> — and
/// a culture-sensitive parse of it under de-DE does not fail, it returns <b>175</b>, which is a
/// stroke a hundred times too wide and still perfectly valid IR. §9.1's two other decimals
/// (<c>@manualMin</c>, <c>@manualMax</c>) are read only for their presence, and the cached cell
/// values §9.3 plots come through FS-01's own parse, so this file's claim covers all three by
/// asserting the drawn bytes rather than the attribute.</para>
/// <para><b>Against the invariant run, not against written-out numbers.</b> The pattern
/// <see cref="CfPageTests"/> gives: this file states one thing — "the culture
/// changes nothing" — and never a second copy of §9.4's formulas, which
/// <see cref="SparklineFixtureTests"/> and <see cref="SparklineFlatDataTests"/> own.</para>
/// <para><b>The cultures are the three the CF suites carry</b>, for their reasons: de-DE reads and
/// writes a decimal comma, tr-TR parts <c>i</c> from <c>I</c> in its casing table (and §9.1's
/// <c>@type</c>, <c>@displayEmptyCellsAs</c> and <c>@minAxisType</c> are all compared as text with
/// an <c>i</c> in them — <c>line</c>, <c>individual</c>), and ar-SA has digit shapes that are not
/// ASCII.</para>
/// </remarks>
public sealed class SparklineCultureInvarianceTests
{
    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_committed_fixtures_draw_the_same_ops_under_any_current_culture(string culture)
    {
        foreach (string fixture in SparklineProbe.Fixtures)
        {
            string invariant = Describe(fixture);
            string foreign = InCulture(culture, () => Describe(fixture));

            foreign.ShouldBe(invariant, $"{fixture} under {culture}");
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_line_weight_the_part_states_as_a_decimal_is_the_same_number_under_any_culture(string culture)
    {
        // The single most culture-sensitive value in §9: a decimal point in an attribute. Asserted
        // by name as well as through the bytes above, because a golden comparison says the drawing
        // differs and not that it was `1.75` that became `175`.
        InCulture(culture, static () =>
        {
            SparklineGroup first = CfRun.Of(CfFixtureNames.SparklineLine).Sheet.SparklineGroups[0];
            first.LineWeightPt.ShouldBe(1.75);

            IReadOnlyList<IrOp> ops = SparklineProbe.Build(
                first,
                [1d, 2d, 3d],
                SparklineProbe.Box);
            ops.OfType<IrStrokePathOp>().Single().WidthPt.ShouldBe(1.75);
        });
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_option_families_are_read_the_same_under_any_culture(string culture)
    {
        // §9.1's text-valued attributes, which a casing or comparison done under the ambient culture
        // would move: `@type` (`column`, `stacked`), `@displayEmptyCellsAs` (`gap`, `span`),
        // `@minAxisType` and `@maxAxisType` (`individual`, `custom`), and the two numbers beside them.
        // tr-TR is the arm that can break the words, each with an `i`, an `a` or both.
        string invariant = Options();
        InCulture(culture, () => Options().ShouldBe(invariant));
    }

    [Fact]
    public void The_culture_control_shows_the_host_really_reads_a_decimal_comma()
    {
        // Without this, the theories above could pass on a host where setting the culture does
        // nothing at all — which is what happens under InvariantGlobalization, and why this project
        // opts out of it (Rendlio.Layout.Tests.csproj). The value is §9's own `@lineWeight`.
        InCulture("de-DE", static () =>
        {
            1.75.ToString(CultureInfo.CurrentCulture).ShouldBe("1,75");
            double.Parse("1,75", CultureInfo.CurrentCulture).ShouldBe(1.75);
        });
    }

    /// <summary>
    /// One fixture's whole §9 output: every drawable sparkline's host and its canonical ops.
    /// </summary>
    private static string Describe(string fixture) =>
        string.Join(
            "\n",
            SparklineProbe.Drawn(fixture).Select(static entry =>
                entry.Host + " " + SparklineProbe.Canonical(entry.Ops)));

    /// <summary>
    /// Every fixture group's §9.1 options, written with an explicit invariant format so the
    /// description itself can never be the thing that varies.
    /// </summary>
    private static string Options()
    {
        var text = new System.Text.StringBuilder();
        foreach (string fixture in SparklineProbe.Fixtures)
        {
            foreach (SparklineGroup group in CfRun.Of(fixture).Sheet.SparklineGroups)
            {
                text.Append(CultureInfo.InvariantCulture, $"{fixture} {group.Type} {group.EmptyCells} ");
                text.Append(CultureInfo.InvariantCulture, $"w={group.LineWeightPt:R} ");
                text.Append(CultureInfo.InvariantCulture, $"{group.MinAxis} {group.ManualMin:R} {group.MaxAxis} {group.ManualMax:R} ");
                text.Append(CultureInfo.InvariantCulture, $"marks={group.HasPointMarks} axis={group.DisplayXAxis}\n");
            }
        }

        return text.ToString();
    }

    /// <summary>Runs <paramref name="body"/> with <paramref name="culture"/> current, then restores.</summary>
    private static void InCulture(string culture, Action body) =>
        InCulture(culture, () =>
        {
            body();
            return 0;
        });

    /// <summary>Runs <paramref name="body"/> with <paramref name="culture"/> current, then restores.</summary>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
