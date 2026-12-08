using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace Rendlio.Charts.Tests;

/// <summary>
/// The seven Excel-authored M6 probe workbooks under <c>spec/fixtures/CHT/</c> still carry the
/// markup FS-05's M6 sections were measured from — §3.1/§3.2/§3.4's stacked rules, §3.7 doughnut,
/// §3.8 radar, §3.9 stock, and the four refusals of §3.10.
/// </summary>
/// <remarks>
/// <para><b>Why these assertions exist</b> is the reason
/// <see cref="Fs05M4ProbeFixtureTests"/> gives for its own, one milestone earlier: RE-1246 landed
/// these seven as fixtures-before-implementation, no family in them renders yet, and until one does
/// the only questions anything else in the tree asks of them are about the <em>container</em> — a
/// package census, a worksheet-order census, a compression census. A workbook could be re-authored
/// with its charts changed, keep its shape, and leave a dozen normative FS-05 sentences resting on
/// markup no longer in the tree.</para>
/// <para><b>What is deliberately not here.</b> Everything §3.1–§3.10 take off the exported PDF — the
/// stacked extents, the doughnut radii, the radar vertices, the hi-lo line endpoints, and above all
/// §3.10's image census — is a reading of a <em>rendering</em>, and its evidence is
/// <c>docs/internal/oracle-probes/FS-05-m6-families.md</c> plus the rig. Oracle output is never
/// committed (FS-13; URS SEC-07), so asserting a rendering from bytes here would be transcription.
/// What a package proves is the other half: that the constructs those readings were taken over are
/// present, and in the shape the sections describe.</para>
/// <para><b>Two of the assertions below are NEGATIVES</b>, and they are the ones that matter most,
/// because each is the whole of a refusal FS-05 §3.10 states:
/// <see cref="An_ofPie_part_states_its_split_and_nothing_about_where_either_plot_goes"/> and
/// <see cref="A_3D_part_states_a_view_and_no_geometry_and_writes_a_zero_axId_for_its_depth_axis"/>.
/// A negative asserted over an Excel-written part is a claim about Excel; the same sentence in prose
/// is a claim about whoever read it.</para>
/// </remarks>
public sealed class ChartM6FixtureTests
{
    /// <summary>The ChartML namespace, which every <c>c:</c> element named below is in.</summary>
    private static readonly XNamespace C =
        "http://schemas.openxmlformats.org/drawingml/2006/chart";

    private const string Stacked = "CHT/stacked-groupings";
    private const string Doughnut = "CHT/doughnut-ofpie";
    private const string Radar = "CHT/radar";
    private const string Bubble = "CHT/bubble";
    private const string Stock = "CHT/stock";
    private const string Surface = "CHT/surface";
    private const string View3D = "CHT/view3d";

    /// <summary>
    /// One chart part per worksheet, which is the shape every reading in the record was taken
    /// through: one exported PDF page is one chart.
    /// </summary>
    /// <remarks>
    /// The anchor for every other assertion here. Each one below walks a fixture's parts and asserts
    /// something of each; a glob that had stopped matching would walk nothing and every one of them
    /// would pass over an empty sequence. The counts are asserted first, and separately, so a
    /// failure reads as "the fixture changed" rather than as a dozen unrelated ones.
    /// </remarks>
    [Fact]
    public void The_seven_probe_workbooks_hold_the_forty_four_chart_parts_the_M6_sections_were_measured_from()
    {
        (string Fixture, int Parts)[] expected =
        [
            (Stacked, 14),
            (Doughnut, 7),
            (Radar, 4),
            (Bubble, 5),
            (Stock, 4),
            (Surface, 3),
            (View3D, 7),
        ];

        foreach ((string fixture, int parts) in expected)
        {
            Charts(fixture).Count.ShouldBe(parts, fixture);
        }

        expected.Sum(static row => row.Parts).ShouldBe(44);
    }

    /// <summary>
    /// FS-05 §3.1's two measured constants: a stacked or percentStacked bar plot carries
    /// <c>c:overlap val="100"</c> and <c>c:gapWidth val="150"</c> — and the clustered control beside
    /// them carries <c>c:gapWidth val="150"</c> with <b>no</b> <c>c:overlap</c> at all.
    /// </summary>
    /// <remarks>
    /// <para>§3.1 reuses its own clustered bar-width formula for the stacked case and the reuse is
    /// only sound at <c>o = 1</c>. The overlap is therefore not decoration: read 0 (ECMA's default,
    /// which §3.1 states for an absent element) and the three bars of a stack fan out side by
    /// side.</para>
    /// <para><b>The clustered arm is the one worth reading.</b> §3.1's own paragraph says "Excel
    /// writes both explicitly on a new chart (<c>gapWidth</c> 219, <c>overlap</c> −27)"; the control
    /// authored in the same session as the thirteen stacked charts writes 150 and nothing, and so
    /// does every other Excel-authored clustered bar chart under <c>spec/fixtures/CHT/</c>. That
    /// disagreement is FS-05 <b>Open 28</b>, and this assertion is what keeps it from being
    /// re-forgotten: it fails if a re-authoring ever does produce the 219/−27 pair.</para>
    /// </remarks>
    [Fact]
    public void A_stacked_bar_plot_carries_overlap_100_and_gap_width_150()
    {
        IReadOnlyList<ChartPart> parts = Charts(Stacked);

        int bars = 0;
        foreach (ChartPart chart in parts)
        {
            foreach (XElement plot in chart.Root.Descendants(C + "barChart"))
            {
                bars++;
                string? grouping = Val(plot.Element(C + "grouping"));
                string? expectedOverlap = grouping is "clustered" ? null : "100";

                Val(plot.Element(C + "overlap")).ShouldBe(expectedOverlap, $"{chart.Name} ({grouping})");
                Val(plot.Element(C + "gapWidth")).ShouldBe("150", $"{chart.Name} ({grouping})");
            }
        }

        // Seven stacked or percentStacked bar plots and the one clustered control of §9's legend
        // pair. Counted so a fixture that lost the control still fails here.
        bars.ShouldBe(8, "c:barChart plots in the stacked fixture");

        Groupings(parts, "barChart").ShouldBe(
            ["stacked", "percentStacked", "stacked", "percentStacked", "stacked", "stacked", "stacked", "clustered"]);
    }

    /// <summary>
    /// The line and area families carry neither <c>c:overlap</c> nor <c>c:gapWidth</c> in either
    /// stacked grouping — so §3.2 and §3.4's stacked rules have no width element to read, which is
    /// why they state only the cumulative rule.
    /// </summary>
    [Fact]
    public void A_stacked_line_or_area_plot_carries_no_overlap_and_no_gap_width()
    {
        foreach (ChartPart chart in Charts(Stacked))
        {
            foreach (string family in new[] { "lineChart", "areaChart" })
            {
                foreach (XElement plot in chart.Root.Descendants(C + family))
                {
                    plot.Element(C + "overlap").ShouldBeNull($"{chart.Name} {family}");
                    plot.Element(C + "gapWidth").ShouldBeNull($"{chart.Name} {family}");
                }
            }
        }

        Groupings(Charts(Stacked), "lineChart").ShouldBe(["stacked", "percentStacked", "stacked"]);
        Groupings(Charts(Stacked), "areaChart").ShouldBe(["stacked", "percentStacked", "stacked"]);
    }

    /// <summary>
    /// FS-05 §3.1's percentStacked axis sentence: the value axis carries
    /// <c>c:numFmt formatCode="0%" sourceLinked="1"</c>, so the axis is the fraction 0 … 1 and the
    /// format is what prints 0 % … 100 %.
    /// </summary>
    /// <remarks>
    /// Asserted against the <em>category</em> axis of the same part, which carries <c>General</c>:
    /// one axis of a pair reading the other's format is exactly the mistake this pins, and a test
    /// that only looked at the value axis could not see it.
    /// </remarks>
    [Fact]
    public void A_percentStacked_value_axis_carries_a_percentage_number_format()
    {
        int percentAxes = 0;

        foreach (ChartPart chart in Charts(Stacked))
        {
            bool percent = chart.Root.Descendants()
                .Where(static element => element.Name == C + "grouping")
                .Any(static element => (string?)element.Attribute("val") == "percentStacked");

            XElement value = Single(chart.Root.Descendants(C + "valAx"));
            XElement category = Single(chart.Root.Descendants(C + "catAx"));
            string? format = (string?)value.Element(C + "numFmt")?.Attribute("formatCode");

            if (percent)
            {
                percentAxes++;
                format.ShouldBe("0%", chart.Name);
                ((string?)value.Element(C + "numFmt")?.Attribute("sourceLinked"))
                    .ShouldBe("1", chart.Name);
            }
            else
            {
                format.ShouldBe("General", chart.Name);
            }

            ((string?)category.Element(C + "numFmt")?.Attribute("formatCode"))
                .ShouldBe("General", chart.Name);
        }

        percentAxes.ShouldBe(4, "percentStacked parts");
    }

    /// <summary>
    /// FS-05 §3.7's doughnut constants: <c>c:holeSize</c> is written with its default 50 and honours
    /// an explicit 25, <c>c:firstSliceAng</c> is written with its default 0 and honours 90, and a
    /// two-ring chart is two <c>c:ser</c> in ONE <c>c:doughnutChart</c>.
    /// </summary>
    [Fact]
    public void A_doughnut_states_its_hole_size_and_its_rings_are_series_of_one_plot()
    {
        IReadOnlyList<ChartPart> parts = Charts(Doughnut);

        (int Index, string Hole, string Angle, int Series)[] expected =
        [
            (0, "50", "0", 1),
            (1, "50", "0", 2),
            (2, "50", "90", 1),
            (3, "25", "0", 1),
        ];

        foreach ((int index, string hole, string angle, int series) in expected)
        {
            XElement plot = Single(parts[index].Root.Descendants(C + "doughnutChart"));

            Val(plot.Element(C + "holeSize")).ShouldBe(hole, parts[index].Name);
            Val(plot.Element(C + "firstSliceAng")).ShouldBe(angle, parts[index].Name);
            Val(plot.Element(C + "varyColors")).ShouldBe("1", parts[index].Name);
            plot.Elements(C + "ser").Count().ShouldBe(series, parts[index].Name);
        }
    }

    /// <summary>
    /// FS-05 §3.10's ofPie refusal, asserted as the negative it is: the part states the split and
    /// the two sizes, and states <em>nothing</em> about where either plot is drawn.
    /// </summary>
    /// <remarks>
    /// The default <c>c:splitType</c> is asserted ABSENT, which is the reading §3.10 and the record
    /// both rest on — Excel writes the element only when it is asked for, so a consumer meets the
    /// default as an absence rather than as a token.
    /// </remarks>
    [Fact]
    public void An_ofPie_part_states_its_split_and_nothing_about_where_either_plot_goes()
    {
        IReadOnlyList<ChartPart> parts = Charts(Doughnut);

        (int Index, string Type, string? Split, string SecondSize)[] expected =
        [
            (4, "pie", null, "75"),
            (5, "bar", null, "75"),
            (6, "pie", "percent", "60"),
        ];

        foreach ((int index, string type, string? split, string secondSize) in expected)
        {
            ChartPart chart = parts[index];
            XElement plot = Single(chart.Root.Descendants(C + "ofPieChart"));

            Val(plot.Element(C + "ofPieType")).ShouldBe(type, chart.Name);
            Val(plot.Element(C + "splitType")).ShouldBe(split, chart.Name);
            Val(plot.Element(C + "secondPieSize")).ShouldBe(secondSize, chart.Name);
            Val(plot.Element(C + "gapWidth")).ShouldBe("150", chart.Name);
            plot.Element(C + "serLines").ShouldNotBeNull(chart.Name);

            // The refusal, spelled out. None of these exists anywhere in the part, at any scope:
            // no manual layout for either plot, and no element naming a centre or a radius.
            chart.Root.Descendants(C + "manualLayout").ShouldBeEmpty(chart.Name);
        }

        // And the one that IS stated, so the absence above is not simply "the pass found nothing".
        Val(Single(parts[6].Root.Descendants(C + "ofPieChart")).Element(C + "splitPos"))
            .ShouldBe("10", parts[6].Name);
    }

    /// <summary>
    /// FS-05 §3.8's radar reading, including the one that surprises: this Excel writes
    /// <c>c:radarStyle val="marker"</c> for an UNMARKED radar and suppresses the symbol instead, so
    /// the schema's <c>standard</c> token is not what <c>xlRadar</c> produces.
    /// </summary>
    [Fact]
    public void A_plain_radar_is_written_as_marker_style_with_the_symbol_suppressed()
    {
        IReadOnlyList<ChartPart> parts = Charts(Radar);

        Styles(parts).ShouldBe(["marker", "marker", "filled", "marker"]);

        // The unmarked arm: style `marker`, and every series symbol `none`.
        XElement plain = Single(parts[0].Root.Descendants(C + "radarChart"));
        foreach (XElement series in plain.Elements(C + "ser"))
        {
            Val(series.Element(C + "marker")?.Element(C + "symbol")).ShouldBe("none", parts[0].Name);
        }

        // Both axes present and undeleted on every part — §3.8's category spokes and radial value
        // axis are two axis elements, not one, which is what lets §5's scale apply unchanged.
        foreach (ChartPart chart in parts)
        {
            Single(chart.Root.Descendants(C + "catAx")).ShouldNotBeNull(chart.Name);
            Single(chart.Root.Descendants(C + "valAx")).ShouldNotBeNull(chart.Name);
        }

        parts[3].Root.Descendants(C + "ser").Count().ShouldBe(2, parts[3].Name);
    }

    /// <summary>
    /// FS-05 §3.10's bubble paragraph: <c>c:bubbleScale</c> is written with its default 100,
    /// <c>c:sizeRepresents</c> is written ONLY for <c>w</c>, and <c>c:showNegBubbles</c> defaults
    /// to 0.
    /// </summary>
    /// <remarks>
    /// The absent <c>c:sizeRepresents</c> is the load-bearing one: it is why §3.10 states the
    /// default as <em>area</em> and why the two laws it records are keyed on an absence rather than
    /// on a token.
    /// </remarks>
    [Fact]
    public void A_bubble_part_writes_its_scale_and_omits_sizeRepresents_unless_it_is_width()
    {
        IReadOnlyList<ChartPart> parts = Charts(Bubble);

        (int Index, string Scale, string? Represents, string Negative)[] expected =
        [
            (0, "100", null, "0"),
            (1, "50", null, "0"),
            (2, "200", null, "0"),
            (3, "100", "w", "0"),
            (4, "100", null, "1"),
        ];

        foreach ((int index, string scale, string? represents, string negative) in expected)
        {
            ChartPart chart = parts[index];
            XElement plot = Single(chart.Root.Descendants(C + "bubbleChart"));

            Val(plot.Element(C + "bubbleScale")).ShouldBe(scale, chart.Name);
            Val(plot.Element(C + "sizeRepresents")).ShouldBe(represents, chart.Name);
            Val(plot.Element(C + "showNegBubbles")).ShouldBe(negative, chart.Name);

            // c:bubble3D is written on the SERIES, not on the chart-type element — which is where
            // a reader that took it for a plot-level flag would find nothing and default it.
            plot.Element(C + "bubble3D").ShouldBeNull(chart.Name);
            foreach (XElement series in plot.Elements(C + "ser"))
            {
                Val(series.Element(C + "bubble3D")).ShouldBe("0", chart.Name);
                series.Element(C + "bubbleSize").ShouldNotBeNull(chart.Name);
            }

            // Both axes are value axes on a bubble chart — the reason §5's category rules do not
            // apply to either of them.
            chart.Root.Descendants(C + "valAx").Count().ShouldBe(2, chart.Name);
            chart.Root.Descendants(C + "catAx").ShouldBeEmpty(chart.Name);
        }
    }

    /// <summary>
    /// FS-05 §3.9's stock reading: the series roles are positional, the volume column is a separate
    /// <c>c:barChart</c> on its own axis pair, and only the two layouts without up/down bars give
    /// the close series a marker.
    /// </summary>
    [Fact]
    public void A_stock_part_binds_roles_by_position_and_puts_volume_in_its_own_plot()
    {
        IReadOnlyList<ChartPart> parts = Charts(Stock);

        (int Index, int StockSeries, bool Volume, bool UpDown, string CloseSymbol, int Axes)[] expected =
        [
            (0, 3, false, false, "dot", 2),
            (1, 4, false, true, "none", 2),
            (2, 3, true, false, "dot", 4),
            (3, 4, true, true, "none", 4),
        ];

        foreach ((int index, int series, bool volume, bool upDown, string symbol, int axes) in expected)
        {
            ChartPart chart = parts[index];
            XElement stock = Single(chart.Root.Descendants(C + "stockChart"));

            stock.Elements(C + "ser").Count().ShouldBe(series, chart.Name);
            chart.Root.Descendants(C + "barChart").Any().ShouldBe(volume, chart.Name);
            stock.Element(C + "hiLowLines").ShouldNotBeNull(chart.Name);
            (stock.Element(C + "upDownBars") is not null).ShouldBe(upDown, chart.Name);

            // §3.9's marker sentence, on the LAST series of the stock plot — the close, by position.
            XElement close = stock.Elements(C + "ser").Last();
            Val(close.Element(C + "marker")?.Element(C + "symbol")).ShouldBe(symbol, chart.Name);

            // §12's secondary-axis proxy, and it is a true positive on the two volume layouts.
            AxisElements(chart).ShouldBe(axes, chart.Name);
        }

        // The up/down bars carry §3.1's width element, which is what §3.9 reads the 22.5 pt from.
        XElement bars = Single(Charts(Stock)[1].Root.Descendants(C + "upDownBars"));
        Val(bars.Element(C + "gapWidth")).ShouldBe("150");
        bars.Element(C + "upBars").ShouldNotBeNull();
        bars.Element(C + "downBars").ShouldNotBeNull();
    }

    /// <summary>
    /// FS-05 §3.10's surface refusal, and §7.2 of the record: the 3-D arms are
    /// <c>c:surface3DChart</c> and the top view is <c>c:surfaceChart</c> at <c>rotX="90"</c>.
    /// </summary>
    [Fact]
    public void A_surface_part_names_the_3D_element_except_for_the_top_view()
    {
        IReadOnlyList<ChartPart> parts = Charts(Surface);

        (int Index, string Element, string Wireframe, string RotX)[] expected =
        [
            (0, "surface3DChart", "0", "15"),
            (1, "surface3DChart", "1", "15"),
            (2, "surfaceChart", "0", "90"),
        ];

        foreach ((int index, string element, string wireframe, string rotX) in expected)
        {
            ChartPart chart = parts[index];
            XElement plot = Single(chart.Root.Descendants(C + element));

            Val(plot.Element(C + "wireframe")).ShouldBe(wireframe, chart.Name);
            plot.Element(C + "bandFmts").ShouldNotBeNull(chart.Name);

            XElement view = Single(chart.Root.Descendants(C + "view3D"));
            Val(view.Element(C + "rotX")).ShouldBe(rotX, chart.Name);

            foreach (string wall in new[] { "floor", "sideWall", "backWall" })
            {
                chart.Root.Descendants(C + wall).Any().ShouldBeTrue($"{wall} in {chart.Name}");
            }
        }
    }

    /// <summary>
    /// FS-05 §3.10's 3-D refusal, asserted as the negative it is: the part states a view and no
    /// geometry — and §12's <c>c:serAx</c> exclusion is measured here rather than argued.
    /// </summary>
    /// <remarks>
    /// <para>The <c>c:axId</c> of <c>0</c> on a <c>c:bar3DChart</c> is the trap §12's row records: a
    /// secondary-axis counter driven off <c>c:axId</c> rather than off the axis ELEMENTS would see
    /// three ids and report a secondary pair on every 3-D bar chart. Pinned so the row's reason
    /// stays true of the bytes.</para>
    /// </remarks>
    [Fact]
    public void A_3D_part_states_a_view_and_no_geometry_and_writes_a_zero_axId_for_its_depth_axis()
    {
        IReadOnlyList<ChartPart> parts = Charts(View3D);

        (int Index, string Element, string RotX, string RotY, string RightAngle)[] expected =
        [
            (0, "bar3DChart", "15", "20", "0"),
            (1, "bar3DChart", "15", "20", "0"),
            (2, "bar3DChart", "30", "40", "0"),
            (3, "bar3DChart", "0", "0", "1"),
            (4, "line3DChart", "15", "20", "0"),
            (5, "pie3DChart", "15", "0", "0"),
            (6, "area3DChart", "15", "20", "0"),
        ];

        foreach ((int index, string element, string rotX, string rotY, string rightAngle) in expected)
        {
            ChartPart chart = parts[index];
            chart.Root.Descendants(C + element).Any().ShouldBeTrue($"{element} in {chart.Name}");

            XElement view = Single(chart.Root.Descendants(C + "view3D"));
            Val(view.Element(C + "rotX")).ShouldBe(rotX, chart.Name);
            Val(view.Element(C + "rotY")).ShouldBe(rotY, chart.Name);
            Val(view.Element(C + "rAngAx")).ShouldBe(rightAngle, chart.Name);

            // Absent, and that is §3.10's point: a consumer meets c:perspective as a default, not
            // as a value, though Excel's own reader resolves it to 30.
            view.Element(C + "perspective").ShouldBeNull(chart.Name);
        }

        // §12's exclusion, both halves. A 3-D line or area plot declares THREE axis elements, and
        // §12 counts only two of the three kinds — so the proxy does not fire.
        AxisElements(parts[4]).ShouldBe(2, parts[4].Name);
        AxisElements(parts[6]).ShouldBe(2, parts[6].Name);
        parts[4].Root.Descendants(C + "serAx").Count().ShouldBe(1, parts[4].Name);
        parts[6].Root.Descendants(C + "serAx").Count().ShouldBe(1, parts[6].Name);

        // And the other half: a c:bar3DChart writes a third c:axId of 0 with no c:serAx behind it.
        XElement bar3D = Single(parts[1].Root.Descendants(C + "bar3DChart"));
        bar3D.Elements(C + "axId").Select(static id => (string?)id.Attribute("val"))
            .Last().ShouldBe("0", parts[1].Name);
        parts[1].Root.Descendants(C + "serAx").ShouldBeEmpty(parts[1].Name);
    }

    /// <summary>The <c>c:grouping</c> tokens of one family's plots, in document order.</summary>
    /// <param name="parts">The parts to walk.</param>
    /// <param name="family">The chart-type element's local name.</param>
    /// <returns>One token per plot of that family.</returns>
    private static IReadOnlyList<string?> Groupings(IReadOnlyList<ChartPart> parts, string family) =>
    [
        .. parts.SelectMany(part => part.Root.Descendants(C + family))
            .Select(static plot => (string?)plot.Element(C + "grouping")?.Attribute("val")),
    ];

    /// <summary>The <c>c:radarStyle</c> tokens of a fixture's parts, in part order.</summary>
    /// <param name="parts">The parts to walk.</param>
    /// <returns>One token per part.</returns>
    private static IReadOnlyList<string?> Styles(IReadOnlyList<ChartPart> parts) =>
    [
        .. parts.Select(part =>
            (string?)Single(part.Root.Descendants(C + "radarChart"))
                .Element(C + "radarStyle")?.Attribute("val")),
    ];

    /// <summary>
    /// The axis elements FS-05 §12 counts for its secondary-axis proxy — <c>c:valAx</c>,
    /// <c>c:catAx</c> and <c>c:dateAx</c>, and deliberately not <c>c:serAx</c>.
    /// </summary>
    /// <param name="chart">The part.</param>
    /// <returns>How many of them the part declares.</returns>
    private static int AxisElements(ChartPart chart) =>
        chart.Root.Descendants().Count(static element =>
            element.Name.Namespace == C
            && element.Name.LocalName is "valAx" or "catAx" or "dateAx");

    /// <summary>The <c>@val</c> of an element, or null when the element is absent.</summary>
    /// <param name="element">The element, or null.</param>
    /// <returns>Its <c>@val</c>, or null.</returns>
    private static string? Val(XElement? element) => (string?)element?.Attribute("val");

    /// <summary>The one member of a sequence, failing the test when there is not exactly one.</summary>
    /// <typeparam name="T">The member type.</typeparam>
    /// <param name="source">The sequence.</param>
    /// <returns>Its single member.</returns>
    private static T Single<T>(IEnumerable<T> source) => source.ToList().ShouldHaveSingleItem();

    /// <summary>One part, named and parsed.</summary>
    /// <param name="Name">The OPC part name.</param>
    /// <param name="Root">Its root element.</param>
    private sealed record ChartPart(string Name, XElement Root);

    /// <summary>
    /// Every <c>xl/charts/chartN.xml</c> part of a committed probe workbook, in N order.
    /// </summary>
    /// <param name="fixture">The fixture id, forward-slashed.</param>
    /// <returns>Each part, named and parsed.</returns>
    /// <remarks>
    /// Numeric order rather than the archive's, because the record indexes its observed tables by
    /// chart number and every assertion above that reads a part by position means that number — the
    /// same trap the driver hit when a plain name sort put <c>chart10.xml</c> second.
    /// </remarks>
    private static IReadOnlyList<ChartPart> Charts(string fixture)
    {
        using ZipArchive archive = ZipFile.OpenRead(RepoPaths.FixtureFile(fixture, "input.xlsx"));

        return
        [
            .. archive.Entries
                .Select(static entry => (Entry: entry, Number: Number(entry.FullName)))
                .Where(static pair => pair.Number is not null)
                .OrderBy(static pair => pair.Number!.Value)
                .Select(static pair => new ChartPart(pair.Entry.FullName, Load(pair.Entry))),
        ];
    }

    /// <summary>The N of <c>xl/charts/chartN.xml</c>, or null for any other part.</summary>
    /// <param name="name">The part name.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    private static int? Number(string name)
    {
        const string Prefix = "xl/charts/chart";
        const string Suffix = ".xml";

        if (!name.StartsWith(Prefix, StringComparison.Ordinal)
            || !name.EndsWith(Suffix, StringComparison.Ordinal))
        {
            return null;
        }

        return int.TryParse(
            name[Prefix.Length..^Suffix.Length],
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int number)
            ? number
            : null;
    }

    /// <summary>One part, parsed.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Its root element.</returns>
    private static XElement Load(ZipArchiveEntry entry)
    {
        using Stream content = entry.Open();

        return XElement.Load(content);
    }
}
