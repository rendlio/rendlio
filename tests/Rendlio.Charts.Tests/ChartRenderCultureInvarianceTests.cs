namespace Rendlio.Charts.Tests;

/// <summary>
/// The render half of FS-05's culture story: a whole chart conversion run under a current culture
/// that writes numbers differently must produce the same IR, the same PDF and the same axis labels.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the renderer needs rows of its own.</b> <c>ChartModelCultureInvarianceTests</c> pins the
/// <em>reader</em> — the parse of <c>c:v</c>, <c>c:x</c> and the rest, where a leak turns a number
/// into an absence. Nothing pinned the <em>writer</em>. §5's tick values reach the page as text,
/// through <c>INumberFormatEngine.Compile</c>/<c>Format</c> with the workbook's own
/// <c>CultureSpec</c> (FS-05 §5's number-format paragraph, FS-02 §1), and a path that reached for
/// the ambient culture instead would draw an axis no other assertion in this assembly can see:
/// every one of them runs under the ambient culture, and the ambient culture here is the invariant
/// one.
/// </para>
/// <para>
/// <b>Determinism, not cosmetics.</b> FS-00 §3 R4 makes byte-identical output a product feature and
/// the committed goldens are this change's acceptance. A golden that only reproduces on a host whose
/// culture happens to be invariant is not one — and it is the same claim the no-libm rule makes
/// about the platform, asked of the locale instead.
/// </para>
/// <para>
/// <b>Non-vacuous by construction.</b> <see cref="HostileCulture"/> self-checks that its culture is
/// still hostile on every call, and each of its three traits has a committed label that would
/// visibly change under it: <c>1,000</c> on the column fixture is grouped with a comma where the
/// hostile culture groups with a dot, <c>0.1</c> on the empty chart is a decimal point where the
/// hostile culture's is a comma, and <c>-600</c> on the bar fixture is a negative sign where the
/// hostile culture's is <c>!</c>.
/// </para>
/// </remarks>
public sealed class ChartRenderCultureInvarianceTests
{
    /// <summary>
    /// The three traits, each on the fixture whose committed labels exercise it. The label sets are
    /// <c>ChartFixtureExpectations</c>' own, so a re-baseline moves these rows with everything else
    /// rather than leaving them asserting a superseded string.
    /// </summary>
    public static TheoryData<string, string[], string> Traits => new()
    {
        {
            ChartRenderFixtures.ColumnClusteredBasic,
            [.. ChartFixtureExpectations.ColumnValueLabels],
            "the group separator of 1,000 — the hostile culture groups with '.'"
        },
        {
            ChartRenderFixtures.AxisAutoscaleMatrix,
            [.. ChartFixtureExpectations.EmptyChartLabels],
            "the decimal point of 0.2 — the hostile culture's separator is ','"
        },
        {
            ChartRenderFixtures.BarClusteredNegative,
            [.. ChartFixtureExpectations.BarValueLabels],
            "the negative sign of -600 — the hostile culture's is '!'"
        },
    };

    /// <summary>
    /// The strong form: the canonical IR of every render fixture, produced under the hostile
    /// culture, is still the committed golden byte for byte.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    [Theory]
    [MemberData(nameof(ChartRenderFixtureTests.Fixtures), MemberType = typeof(ChartRenderFixtureTests))]
    public void The_committed_golden_is_still_the_conversion_under_a_comma_decimal_culture(string fixture)
    {
        byte[] hostile = HostileCulture.Run(() => ChartConversionRun.Convert(fixture).Canonical);

        File.ReadAllBytes(ChartConversionRun.GoldenPath(fixture)).ShouldBe(
            hostile,
            $"{fixture}: the canonical IR moved with the ambient culture, so this golden reproduces "
            + "only on an invariant-culture host and FS-00 §3 R4's determinism is host-dependent.");
    }

    /// <summary>
    /// The diagnostic form: which of the hostile culture's three traits leaked, named one at a time.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <param name="expected">The labels FS-05 §5 says it draws.</param>
    /// <param name="trait">The trait this row's labels exercise.</param>
    [Theory]
    [MemberData(nameof(Traits))]
    public void Every_axis_label_is_the_same_string_under_a_comma_decimal_culture(
        string fixture,
        string[] expected,
        string trait)
    {
        IReadOnlyList<string> drawn = HostileCulture.Run(
            () => ChartConversionRun.Convert(fixture).Texts);

        string[] missing = [.. expected.Where(label => !drawn.Contains(label, StringComparer.Ordinal))];

        missing.ShouldBeEmpty($"{fixture}: §5's ticks lost {trait}");
    }

    /// <summary>
    /// The workbooks that have no stored page: what is new on them — the shares of a stack, two scales, the dates and the
    /// data labels — is written and placed the same whatever the host's culture is.
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    /// <param name="label">A text on it that this culture would write otherwise.</param>
    [Theory]
    [InlineData("CHT/data-labels-defaults", "17.5")]
    [InlineData("CHT/data-labels-defaults", "$1,234.50")]
    [InlineData("CHT/stacked-groupings", "-30")]
    [InlineData("CHT/secondary-axis", null)]
    [InlineData("CHT/date-axis", null)]
    [InlineData("CHT/pie-explosion", null)]
    [InlineData("CHT/doughnut-ofpie", null)]
    [InlineData("CHT/radar", null)]
    [InlineData("CHT/stock", null)]
    [InlineData("CHT/category-levels", null)]
    public void A_chart_without_a_stored_page_is_the_same_under_a_comma_decimal_culture(string fixture, string? label)
    {
        ChartConversion ambient = ChartConversionRun.Cached(fixture);
        ChartConversion hostile = HostileCulture.Run(() => ChartConversionRun.Convert(fixture));

        if (label is not null)
        {
            ambient.Texts.ShouldContain(label);
        }

        hostile.Texts.ShouldBe(ambient.Texts);
        hostile.Canonical.ShouldBe(ambient.Canonical, fixture);
        hostile.Pdf.ShouldBe(ambient.Pdf, fixture);
    }

    /// <summary>
    /// And the same claim on the other side of FS-08: a PDF content stream writes its coordinates as
    /// text too, so a chart's geometry has a second way to pick the ambient culture up.
    /// </summary>
    [Fact]
    public void The_PDF_a_chart_is_drawn_into_is_the_same_bytes_under_a_comma_decimal_culture()
    {
        byte[] ambient = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic).Pdf;
        byte[] hostile = HostileCulture.Run(
            () => ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic).Pdf);

        hostile.ShouldBe(ambient, "the PDF bytes moved with the ambient culture");
    }
}
