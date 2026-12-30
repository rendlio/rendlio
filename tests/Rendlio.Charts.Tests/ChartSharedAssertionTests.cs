namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §11's shared assertions S1–S8, "all families", over every <c>CHT/</c> render fixture on
/// disk — each held to the numbers its own README computes (<see cref="ChartFixtureCharts"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>One theory per assertion, one row per fixture.</b> A family that lands adds its fixtures to
/// <see cref="ChartFixtureCharts.Fixtures"/> with the charts their READMEs state, and every row below
/// then runs over them unchanged; a fixture that is not in that list is caught by
/// <see cref="Every_render_fixture_on_disk_is_held_to_the_shared_assertions"/>.
/// </para>
/// <para>
/// <b>Beside <c>ChartRenderFixtureTests</c>, not instead of it.</b> Those facts read one fixture each
/// for the property a reader checks first — §10's stack pitch, §3.1's bar widths — and these read
/// every fixture for the properties §11 says every family shares.
/// </para>
/// </remarks>
public sealed class ChartSharedAssertionTests
{
    /// <summary>Every render fixture §11's shared rows run over.</summary>
    public static TheoryData<string> Fixtures => [.. ChartFixtureCharts.Fixtures];

    /// <summary>S1: the chart area — its rectangle, its theme fill and its 0.75 pt border.</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void S1_every_chart_area_is_the_README_rectangle_filled_and_bordered(string fixture) =>
        Each(fixture, ChartFixtureAssertions.S1);

    /// <summary>S2: the title's text, its runs' sizes and colours, and its centring.</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void S2_every_title_is_its_text_in_its_runs_styles_centred_over_the_chart(string fixture) =>
        Each(fixture, ChartFixtureAssertions.S2);

    /// <summary>S3: the legend's side, entry order and sample colours.</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void S3_every_legend_is_on_its_side_in_document_order_in_the_series_colours(string fixture) =>
        Each(fixture, ChartFixtureAssertions.S3);

    /// <summary>S4: the value axis's labels are §5's ticks through FS-02.</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void S4_every_value_axis_labels_the_ticks_section_5_computes(string fixture) =>
        Each(fixture, ChartFixtureAssertions.S4);

    /// <summary>S5: a gridline at every major tick, and no other spanning line but the zero crossing.</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void S5_every_gridline_is_at_a_major_tick(string fixture) =>
        Each(fixture, ChartFixtureAssertions.S5);

    /// <summary>S6: every series' marks in §7's colour, inside the plot's clip.</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void S6_every_series_is_drawn_in_its_cycle_colour(string fixture) =>
        Each(fixture, ChartFixtureAssertions.S6);

    /// <summary>S7: a no-cache series is W4001's, approximated, and nothing else is.</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void S7_every_no_cache_series_and_only_those_raise_W4001(string fixture) =>
        Each(fixture, ChartFixtureAssertions.S7);

    /// <summary>S8: two runs of one workbook produce byte-identical canonical IR.</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void S8_two_runs_produce_byte_identical_IR(string fixture) =>
        ChartFixtureAssertions.S8(fixture);

    /// <summary>The list above is every <c>CHT/</c> fixture that commits a golden.</summary>
    /// <remarks>
    /// A golden is what a render fixture owes and a measurement workbook does not, so the directories
    /// holding one are exactly the render fixtures — and a family that commits one without adding its
    /// charts to <see cref="ChartFixtureCharts"/> is held to nothing here, which is the gap this row
    /// closes.
    /// </remarks>
    [Fact]
    public void Every_render_fixture_on_disk_is_held_to_the_shared_assertions()
    {
        string root = RepoPaths.File("spec/fixtures/CHT");
        List<string> golden =
        [
            .. Directory.EnumerateFiles(root, ChartConversionRun.GoldenName, SearchOption.AllDirectories)
                .Select(path => "CHT/" + Path.GetFileName(Path.GetDirectoryName(path)!))
                .Order(StringComparer.Ordinal),
        ];

        golden.ShouldBe(ChartFixtureCharts.Fixtures.Order(StringComparer.Ordinal));
    }

    private static void Each(string fixture, Action<ChartConversion, ChartExpectation> assertion)
    {
        ChartConversion run = ChartConversionRun.Cached(fixture);
        foreach (ChartExpectation chart in ChartFixtureCharts.For(fixture))
        {
            assertion(run, chart);
        }
    }
}
