using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <see cref="ChartReader"/> — FS-05 §1's "structure consumed" list and §2's series extraction,
/// over the committed <c>CHT/detect-families</c> package and over the markup a package cannot
/// carry.
/// </summary>
/// <remarks>
/// <para><b>The eight parts of <c>input.xlsx</c> are the model's fixture.</b> They were authored
/// for §12's detection table, and every construct §1–§2 reads is in them because §12's table
/// covers the same elements: a rich-run title, a legend, an explosion, a manual layout, a marker,
/// two axis kinds with their ids and crossings, a combo of two plots, deleted labels, a smooth
/// flag, and a picture fill on the chart area. What they cannot carry is a themed colour — the
/// package deliberately holds no <c>xl/theme/theme1.xml</c> — so the <c>a:schemeClr</c> rows are
/// driven over markup with a theme supplied, and the resolution itself is
/// <c>Rendlio.Ooxml.Tests.DrawingMlColorsTests</c>'.</para>
/// <para><b>Absence is asserted as often as presence.</b> §1's rule is that the model carries what
/// the file states and applies none of FS-05's defaults, which is only measurable by asserting
/// that an absent <c>c:gapWidth</c> comes back null rather than 150 — 150 being what §3.1's
/// default was measured to resolve to, and the renderer's to apply
/// (the unpublished oracle-probe record FS-05-open-1-13 §4).</para>
/// </remarks>
public sealed class ChartReaderTests
{
    private const string Fixture = "CHT/detect-families";
    private const string Main = "input.xlsx";
    private const string Malformed = "malformed.xlsx";
    private const string Dialect = "dialect.xlsx";

    private const string Chart1 = "xl/charts/chart1.xml";
    private const string Chart2 = "xl/charts/chart2.xml";
    private const string Chart4 = "xl/charts/chart4.xml";
    private const string Chart6 = "xl/charts/chart6.xml";
    private const string Chart7 = "xl/charts/chart7.xml";
    private const string Chart8 = "xl/charts/chart8.xml";

    /// <summary>A theme whose accent1 is the Office 2013+ one, for the <c>a:schemeClr</c> rows.</summary>
    private static readonly ResolvedTheme Theme = new(
        [
            Rgba.FromRgb(0x00_0000u),
            Rgba.FromRgb(0xFF_FFFFu),
            Rgba.FromRgb(0x44_546Au),
            Rgba.FromRgb(0xE7_E6E6u),
            Rgba.FromRgb(0x44_72C4u),
            null,
            null,
            null,
            null,
            null,
            null,
            null,
        ],
        null,
        null);

    [Fact]
    public void Every_well_formed_chart_part_yields_one_model_keyed_by_its_part_name()
    {
        ChartModelRun run = ChartRun.Models(Fixture, Main);

        run.Charts.Keys.Order(StringComparer.Ordinal)
            .ShouldBe(Enumerable.Range(1, 8).Select(static n => $"xl/charts/chart{n}.xml"));

        // The key is the part name, and the model says so itself — which is what lets a layout
        // frame and its chart meet through DrawingFrame.ChartPartName without either side knowing
        // where the other's part sits.
        foreach ((string part, ChartSpace space) in run.Charts)
        {
            space.PartName.ShouldBe(part);
        }
    }

    [Fact]
    public void Chart1_is_a_pie_with_its_title_runs_legend_explosion_and_cached_values()
    {
        ChartSpace chart = ChartRun.Models(Fixture, Main).Chart(Chart1);

        // §4.2: the title's text is its c:rich runs. One run, no rPr of its own, so §7's defaults
        // reach it in full.
        chart.Title.ShouldNotBeNull();
        chart.Title.Runs.ShouldNotBeNull();
        chart.Title.Runs.Count.ShouldBe(1);
        chart.Title.Runs[0].Text.ShouldBe("Revenue share");
        chart.Title.Runs[0].Props.ShouldBeNull();
        chart.Title.Overlay.ShouldBeFalse();

        // The title's OWN manual layout — a different element from §4.5's plot-area one, which
        // this part does not carry.
        chart.Title.Layout.ShouldNotBeNull();
        chart.Title.Layout.X.ShouldBe(0.25);
        chart.Title.Layout.Y.ShouldBe(0.05);
        chart.PlotArea.Layout.ShouldBeNull();

        chart.AutoTitleDeleted.ShouldBeFalse();
        chart.Legend.ShouldNotBeNull();
        chart.Legend.Position.ShouldBe(LegendPosition.Right);
        chart.Legend.Overlay.ShouldBeFalse();
        chart.DispBlanksAs.ShouldBe(DisplayBlanks.Gap);

        ChartPlot plot = chart.PlotArea.Plots.ShouldHaveSingleItem();
        plot.Element.ShouldBe("pieChart");
        plot.VaryColors.ShouldBe(true);
        plot.FirstSliceAng.ShouldBe(0);

        ChartSeries series = plot.Series.ShouldHaveSingleItem();
        series.Idx.ShouldBe(0);
        series.Order.ShouldBe(0);
        series.Name.ShouldBe("revenue");
        series.Explosion.ShouldBe(25);

        // §2's categories: a string cache, its declared count, and its points in document order.
        series.Categories.ShouldNotBeNull();
        series.Categories.HasCache.ShouldBeTrue();
        series.Categories.IsNumeric.ShouldBeFalse();
        series.Categories.PtCount.ShouldBe(3);
        series.Categories.Points.Select(static point => point.Text).ShouldBe(["North", "South", "East"]);
        series.Categories.Points.Select(static point => point.Idx).ShouldBe([0, 1, 2]);

        // §2's values: a numeric cache with the cache-level format code FS-02 will format by.
        series.Values.ShouldNotBeNull();
        series.Values.IsNumeric.ShouldBeTrue();
        series.Values.FormatCode.ShouldBe("General");
        series.Values.Points.Select(static point => point.Number).ShouldBe([1200.0, 980.0, 1540.0]);
        series.Values.Points.ShouldAllBe(point => point.Text == null);

        // §4.8's flags, kept verbatim: this c:dLbls is a live request with a number format of its
        // own, which is a different element from the axis number format §5 reads.
        series.Labels.ShouldNotBeNull();
        series.Labels.Deleted.ShouldBeFalse();
        series.Labels.ShowValue.ShouldBe(true);
        series.Labels.NumberFormat.ShouldBe(new NumberFormat("0.0%", SourceLinked: false));

        // §7.1's picture fill on the chart area, the fill FS-01 §2.1 hands to this module rather than to
        // F-IMG-*. There is no colour to take from a blip.
        chart.AreaFill.ShouldNotBeNull();
        chart.AreaFill.Kind.ShouldBe(FillKind.Picture);
        chart.AreaFill.Solid.ShouldBeNull();
        chart.AreaFill.FirstStopOrForeground.ShouldBeNull();
        string picture = chart.PictureParts.ShouldHaveSingleItem();
        picture.ShouldBe("xl/media/chartfill.bmp");
        chart.AreaFill.Picture.ShouldNotBeNull().ImagePartName.ShouldBe(picture);

        // A pie has no axes, and §5's list is the plot area's own.
        chart.PlotArea.Axes.ShouldBeEmpty();
    }

    [Fact]
    public void Chart2_is_a_clustered_column_whose_axes_carry_their_ids_and_crossings()
    {
        ChartSpace chart = ChartRun.Models(Fixture, Main).Chart(Chart2);

        chart.AutoTitleDeleted.ShouldBeTrue();
        chart.Title.ShouldBeNull();
        chart.Legend.ShouldBeNull();

        ChartPlot plot = chart.PlotArea.Plots.ShouldHaveSingleItem();
        plot.Element.ShouldBe("barChart");
        plot.BarDir.ShouldBe(BarDirection.Column);
        plot.Grouping.ShouldBe(Grouping.Clustered);
        plot.VaryColors.ShouldBe(false);
        plot.GapWidth.ShouldBe(150);

        // §3.1's overlap is absent from this part, and the model says absent rather than 0: the
        // rendering default is 0 — ECMA's, not the −27 Excel writes explicitly, measured by
        // stripping the element from a part Excel had saved
        // (the unpublished oracle-probe record FS-05-open-1-13 §4) — and it is the renderer's to apply,
        // so a model that had substituted it could not tell this file from one that wrote 0.
        plot.Overlap.ShouldBeNull();
        plot.AxisIds.ShouldBe([111111111u, 222222222u]);

        chart.PlotArea.Axes.Count.ShouldBe(2);

        ChartAxis category = chart.PlotArea.Axes[0];
        category.Kind.ShouldBe(AxisKind.Category);
        category.Id.ShouldBe(111111111u);
        category.CrossAxisId.ShouldBe(222222222u);
        category.Position.ShouldBe(AxisPosition.Bottom);
        category.Deleted.ShouldBeFalse();
        category.Scaling.ShouldBe(new AxisScaling(null, null, null, MaxMin: false));
        category.MajorGridlines.ShouldBeFalse();
        category.NumberFormat.ShouldBeNull();

        ChartAxis value = chart.PlotArea.Axes[1];
        value.Kind.ShouldBe(AxisKind.Value);
        value.Id.ShouldBe(222222222u);
        value.CrossAxisId.ShouldBe(111111111u);
        value.Position.ShouldBe(AxisPosition.Left);
        value.MajorGridlines.ShouldBeTrue();
        value.MinorGridlines.ShouldBeFalse();
        value.NumberFormat.ShouldBe(new NumberFormat("#,##0", SourceLinked: false));
    }

    [Fact]
    public void Chart4_carries_the_plot_area_layout_the_marker_the_smooth_flag_and_deleted_labels()
    {
        ChartSpace chart = ChartRun.Models(Fixture, Main).Chart(Chart4);

        // §4.5's manual layout — the plot area's, with all four fractions and their modes.
        // The three modes the part does not state stay absent, which is §4.5's own shape: a mode
        // says how a fraction is measured, and a file that states one and not the others has said
        // exactly that.
        chart.PlotArea.Layout.ShouldBe(
            new ManualLayout(
                LayoutTarget.Inner,
                0.1,
                0.1,
                0.8,
                0.8,
                LayoutMode.Edge,
                null,
                null,
                null));

        ChartPlot plot = chart.PlotArea.Plots.ShouldHaveSingleItem();
        plot.Element.ShouldBe("lineChart");
        plot.Grouping.ShouldBe(Grouping.Standard);

        // c:marker at PLOT level is the show-markers flag; at series level it is a marker spec.
        // Two content models under one name, and the distinction §12's F-CHT-markers row keys its
        // second arm on — a c:marker whose parent is c:ser and which has no c:symbol child
        // (the unpublished oracle-probe record FS-05-open-1-13 §5).
        plot.ShowMarker.ShouldBe(true);
        plot.Labels.ShouldNotBeNull();
        plot.Labels.Deleted.ShouldBeTrue();
        plot.Labels.ShowValue.ShouldBeNull();

        ChartSeries series = plot.Series.ShouldHaveSingleItem();
        series.Marker.ShouldBe(new Marker("circle", 5, null, null));
        series.Smooth.ShouldBe(true);
        series.Labels.ShouldBeNull();
    }

    [Fact]
    public void Chart6_is_a_scatter_whose_x_and_y_caches_are_separate_and_whose_labels_live()
    {
        ChartSpace chart = ChartRun.Models(Fixture, Main).Chart(Chart6);

        ChartPlot plot = chart.PlotArea.Plots.ShouldHaveSingleItem();
        plot.Element.ShouldBe("scatterChart");
        plot.ScatterStyle.ShouldBe(ScatterStyle.SmoothMarker);

        ChartSeries series = plot.Series.ShouldHaveSingleItem();

        // §3.5: x from c:xVal, y from c:yVal — two caches, and the model keeps them apart. The two
        // hold different values in this part, so a reader that had read one into both would fail.
        series.XValues.ShouldNotBeNull();
        series.YValues.ShouldNotBeNull();
        series.XValues.Points.Select(static point => point.Number).ShouldBe([1200.0, 980.0, 1540.0]);
        series.YValues.Points.Select(static point => point.Number).ShouldBe([1540.0, 980.0, 1200.0]);
        series.Values.ShouldBeNull();
        series.Categories.ShouldBeNull();

        // c:symbol val="none" is a stated symbol, not an absent marker: §8 draws nothing for it,
        // and that is a rendering rule rather than a reason to drop the element here.
        series.Marker.ShouldBe(new Marker("none", null, null, null));

        // A per-point c:delete inside a c:dLbl switches off one label and leaves the enclosing
        // element a live request (§4.8) — so Deleted is false and the flag it did state stands.
        series.Labels.ShouldNotBeNull();
        series.Labels.Deleted.ShouldBeFalse();
        series.Labels.ShowValue.ShouldBe(true);

        // A scatter's two value axes are its primary pair.
        chart.PlotArea.Axes.Select(static axis => axis.Kind).ShouldBe([AxisKind.Value, AxisKind.Value]);
    }

    [Fact]
    public void Chart7_is_a_combo_whose_two_plots_keep_document_order_over_four_axes()
    {
        ChartSpace chart = ChartRun.Models(Fixture, Main).Chart(Chart7);

        // §1: every supported chart-type child renders in DOCUMENT ORDER, so the list's order is
        // part of what the model states.
        chart.PlotArea.Plots.Select(static plot => plot.Element).ShouldBe(["areaChart", "lineChart"]);
        chart.PlotArea.Plots[0].AxisIds.ShouldBe([444444444u, 222222222u]);
        chart.PlotArea.Plots[1].AxisIds.ShouldBe([666666666u, 555555555u]);

        chart.PlotArea.Axes.Select(static axis => axis.Kind)
            .ShouldBe([AxisKind.Date, AxisKind.Value, AxisKind.Category, AxisKind.Value]);

        // §4.4: a deleted axis keeps its scale, so the flag is carried and the rest of the record
        // is read anyway.
        ChartAxis date = chart.PlotArea.Axes[0];
        date.Deleted.ShouldBeTrue();
        date.Id.ShouldBe(444444444u);
        date.CrossAxisId.ShouldBe(222222222u);
        date.Position.ShouldBe(AxisPosition.Bottom);

        chart.PlotArea.Plots[1].Series.ShouldHaveSingleItem().Idx.ShouldBe(1);
    }

    [Fact]
    public void Chart8_keeps_the_element_name_of_a_family_no_section_3_row_renders()
    {
        ChartSpace chart = ChartRun.Models(Fixture, Main).Chart(Chart8);

        // W4002's template quotes the element ("Chart type {element} not supported"), which is why
        // the member is the file's own token rather than an enumeration of §3's six.
        ChartPlot plot = chart.PlotArea.Plots.ShouldHaveSingleItem();
        plot.Element.ShouldBe("doughnutChart");
        plot.FirstSliceAng.ShouldBe(0);

        // c:explosion val="0" is stated and is zero, which moves nothing — and telling
        // the two apart is the renderer's job with the value this carries.
        plot.Series.ShouldHaveSingleItem().Explosion.ShouldBe(0);
    }

    [Fact]
    public void Two_reads_of_one_part_yield_equal_models()
    {
        // FS-00 §3 R4. Record equality is structural all the way down, so this compares the whole
        // model rather than a summary of it — a list built in a different order would fail.
        ChartModelRun first = ChartRun.Models(Fixture, Main);
        ChartModelRun second = ChartRun.Models(Fixture, Main);

        first.Charts.Count.ShouldBe(second.Charts.Count);
        foreach ((string part, ChartSpace space) in first.Charts)
        {
            // Serialised rather than compared with ShouldBe: the model's list members make the
            // record's generated equality compare LIST REFERENCES, so two structurally identical
            // reads would fail it and two reads that shared a list would pass it whatever they
            // held. The JSON is a deep, order-sensitive projection of the whole model, which is
            // the property FS-00 §3 R4 is about.
            Canonical(space).ShouldBe(Canonical(second.Charts[part]), part);
        }
    }

    [Fact]
    public void A_malformed_part_yields_no_model_and_still_only_the_codes_section_12_publishes()
    {
        ChartModelRun run = ChartRun.Models(Fixture, Malformed);

        run.Charts.ShouldBeEmpty();

        // §12's sentence is unchanged, and FS-01 §1.4's W1005 is NOT raised: routing the failure
        // through PartReader's optional arm would put a second, differently-worded warning in the
        // report for one broken part.
        run.All(ChartWarnings.ChartXmlMalformed).ShouldHaveSingleItem();
        run.All(ChartWarnings.ChartNotRendered).ShouldHaveSingleItem();
        run.All(ParseWarnings.MalformedOptionalPart).ShouldBeEmpty();
        run.All(ParseWarnings.MalformedRequiredPart).ShouldBeEmpty();
    }

    [Fact]
    public void A_root_outside_ChartML_yields_no_model()
    {
        // The chartEx and later-dialect case. §12 reports it as F-CHT-other from the root alone;
        // the model is absent rather than half-invented, and the c:pieChart the dialect part
        // carries inside it is not read into one either.
        ChartModelRun run = ChartRun.Models(Fixture, Dialect);

        run.Charts.ShouldBeEmpty();
        run.All(ChartWarnings.ChartNotRendered).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_ChartML_root_that_is_not_a_chart_space_yields_no_model()
    {
        ChartRun.Model($"""<c:chart xmlns:c="{ChartParts.ChartNamespace}"><c:plotArea/></c:chart>""")
            .ShouldBeNull();
    }

    [Fact]
    public void Every_element_the_model_calls_a_plot_is_one_section_12_names()
    {
        // The two lists are one list, and this is what holds them together: ChartReader dispatches
        // on ChartParts.ChartTypeElements, and §12's own pass has to recognise every name in it as
        // a chart-type child — which is what W4021's {types} is built from.
        foreach (string element in ChartParts.ChartTypeElements)
        {
            ChartDetection detection = ChartRun.Detect(Wrap($"<c:plotArea><c:{element}/></c:plotArea>"));

            detection.Types.ShouldBe([element], element);

            ChartSpace? model = ChartRun.Model(Wrap($"<c:plotArea><c:{element}/></c:plotArea>"));
            model.ShouldNotBeNull(element);
            model.PlotArea.Plots.ShouldHaveSingleItem().Element.ShouldBe(element);
        }

        // Non-vacuity: an element that is not on the list is not a plot to either of them.
        ChartRun.Model(Wrap("<c:plotArea><c:treemapChart/></c:plotArea>"))
            .ShouldNotBeNull()
            .PlotArea.Plots.ShouldBeEmpty();
    }

    [Fact]
    public void A_cached_value_that_is_not_a_finite_number_is_a_blank_point()
    {
        // §6: Excel writes #N/A into a numeric cache, and it is no number; nor is an overflowing literal.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:lineChart><c:ser><c:val><c:numRef><c:numCache>
            <c:ptCount val="4"/>
            <c:pt idx="0"><c:v>1</c:v></c:pt>
            <c:pt idx="1"><c:v>#N/A</c:v></c:pt>
            <c:pt idx="2"><c:v>1e999</c:v></c:pt>
            <c:pt idx="3"><c:v>NaN</c:v></c:pt>
            </c:numCache></c:numRef></c:val></c:ser></c:lineChart></c:plotArea>
            """));

        DataRef values = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Values.ShouldNotBeNull();

        values.PtCount.ShouldBe(4);
        values.Points.Select(static point => point.Number).ShouldBe([1.0, null, null, null]);

        // The points are still there with their indices: a blank point is a point whose value the
        // cache could not state, and §2's "missing idx = blank" is a different absence.
        values.Points.Select(static point => point.Idx).ShouldBe([0, 1, 2, 3]);
    }

    [Fact]
    public void A_series_error_bars_and_trendline_are_recorded_by_name_and_skipped_whole()
    {
        // FS-05 names neither element, so neither is drawn (OPEN-39(p)): the renderer owes each a
        // report entry, and presence is all that takes. Skipped whole, so the c:numCache inside an
        // error bar's c:plus is not mistaken for the series' own values — the yVal still is.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:scatterChart><c:scatterStyle val="lineMarker"/><c:ser><c:idx val="0"/><c:order val="0"/>
            <c:trendline><c:trendlineType val="linear"/></c:trendline>
            <c:errBars><c:errDir val="x"/><c:errBarType val="plus"/><c:errValType val="cust"/>
            <c:plus><c:numRef><c:numCache><c:ptCount val="1"/><c:pt idx="0"><c:v>15</c:v></c:pt></c:numCache></c:numRef></c:plus>
            </c:errBars>
            <c:errBars><c:errDir val="y"/><c:errBarType val="minus"/><c:errValType val="percentage"/><c:val val="100"/></c:errBars>
            <c:yVal><c:numRef><c:numCache><c:ptCount val="1"/><c:pt idx="0"><c:v>3</c:v></c:pt></c:numCache></c:numRef></c:yVal>
            </c:ser></c:scatterChart></c:plotArea>
            """));

        ChartSeries series = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0];
        series.Decorations.ShouldBe(["trendline", "errBars", "errBars"]);
        series.YValues.ShouldNotBeNull().Points.Select(static point => point.Number).ShouldBe([3.0]);
        series.Values.ShouldBeNull();

        // A series that carries neither has none — the member's default, not a null.
        ChartRun.Model(Wrap("<c:plotArea><c:scatterChart><c:ser/></c:scatterChart></c:plotArea>"))
            .ShouldNotBeNull().PlotArea.Plots[0].Series[0].Decorations.ShouldBeEmpty();
    }

    [Fact]
    public void A_sparse_cache_is_kept_sparse()
    {
        // §2: the cache is sparse and a missing index is a blank point. Materialising the gaps
        // would make a cache of two points in a thousand-point range a thousand records.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:lineChart><c:ser><c:val><c:numRef><c:numCache>
            <c:ptCount val="1000"/>
            <c:pt idx="0"><c:v>1</c:v></c:pt>
            <c:pt idx="999"><c:v>2</c:v></c:pt>
            </c:numCache></c:numRef></c:val></c:ser></c:lineChart></c:plotArea>
            """));

        DataRef values = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Values.ShouldNotBeNull();

        values.PtCount.ShouldBe(1000);
        values.Points.Select(static point => point.Idx).ShouldBe([0, 999]);
    }

    [Fact]
    public void A_line_plots_own_smooth_flag_is_kept_apart_from_its_series_flag()
    {
        // CT_LineChart carries a c:smooth of its own, after the show-markers flag, and a series
        // carries another. The plot's counts for the series that state none (§3.6), so the model keeps
        // both — and a plot that states nothing reads as nothing, not as 0.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:lineChart><c:grouping val="standard"/>
            <c:ser><c:idx val="0"/><c:order val="0"/><c:smooth val="0"/></c:ser>
            <c:marker val="1"/><c:smooth val="1"/>
            <c:axId val="1"/><c:axId val="2"/></c:lineChart></c:plotArea>
            """));

        ChartPlot plot = model.ShouldNotBeNull().PlotArea.Plots.ShouldHaveSingleItem();
        plot.Smooth.ShouldBe(true);
        plot.ShowMarker.ShouldBe(true);
        plot.Series.ShouldHaveSingleItem().Smooth.ShouldBe(false);

        ChartRun.Model(Wrap("<c:plotArea><c:lineChart><c:ser/></c:lineChart></c:plotArea>"))
            .ShouldNotBeNull().PlotArea.Plots[0].Smooth.ShouldBeNull();
    }

    /// <summary>A doughnut's hole and a radar's style are read as they stand, and nothing is made up where they are not.</summary>
    [Theory]
    [InlineData("<c:doughnutChart><c:ser/><c:firstSliceAng val='90'/><c:holeSize val='35'/></c:doughnutChart>", 35, null)]
    [InlineData("<c:doughnutChart><c:ser/><c:holeSize val='35%'/></c:doughnutChart>", null, null)]
    [InlineData("<c:doughnutChart><c:ser/></c:doughnutChart>", null, null)]
    [InlineData("<c:radarChart><c:radarStyle val='filled'/><c:ser/></c:radarChart>", null, RadarStyle.Filled)]
    [InlineData("<c:radarChart><c:radarStyle val='standard'/><c:ser/></c:radarChart>", null, RadarStyle.Standard)]
    [InlineData("<c:radarChart><c:radarStyle val='marker'/><c:ser/></c:radarChart>", null, RadarStyle.Marker)]
    [InlineData("<c:radarChart><c:radarStyle val='spider'/><c:ser/></c:radarChart>", null, RadarStyle.Unknown)]
    [InlineData("<c:radarChart><c:ser/></c:radarChart>", null, null)]
    public void A_doughnuts_hole_and_a_radars_style_are_read(string plot, int? hole, RadarStyle? style)
    {
        ChartPlot read = ChartRun.Model(Wrap("<c:plotArea>" + plot.Replace('\'', '"') + "</c:plotArea>"))
            .ShouldNotBeNull().PlotArea.Plots.ShouldHaveSingleItem();

        read.HoleSize.ShouldBe(hole);
        read.RadarStyle.ShouldBe(style);
        read.Series.Count.ShouldBe(1);
    }

    [Fact]
    public void A_plots_drop_lines_high_low_lines_up_down_bars_and_series_lines_are_recorded_by_name()
    {
        // What stands between the series of a plot is drawn whether it states a look or not (§3.9), so the
        // list says which of them are there, and the members beside it what they are drawn with. By local name,
        // in document order, in CT_LineChart's and CT_BarChart's own sequence. Their content is not the plot's: the
        // c:gapWidth inside c:upDownBars must not become the line plot's gapWidth, and the reader
        // must come back out onto the plot's own children after them.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea>
            <c:lineChart><c:grouping val="standard"/>
            <c:ser><c:idx val="0"/><c:order val="0"/></c:ser>
            <c:dropLines><c:spPr><a:ln w="9525"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln></c:spPr></c:dropLines>
            <c:hiLowLines><c:spPr><a:ln><a:solidFill><a:srgbClr val="00FF00"/></a:solidFill></a:ln></c:spPr></c:hiLowLines>
            <c:upDownBars><c:gapWidth val="300"/><c:upBars/><c:downBars><c:spPr><a:solidFill><a:srgbClr val="112233"/></a:solidFill><a:ln><a:noFill/></a:ln></c:spPr></c:downBars></c:upDownBars>
            <c:marker val="1"/>
            <c:axId val="1"/><c:axId val="2"/></c:lineChart>
            <c:barChart><c:barDir val="col"/><c:grouping val="stacked"/>
            <c:ser><c:idx val="1"/><c:order val="1"/></c:ser>
            <c:gapWidth val="150"/><c:overlap val="100"/>
            <c:serLines><c:spPr><a:ln><a:solidFill><a:srgbClr val="0000FF"/></a:solidFill></a:ln></c:spPr></c:serLines>
            <c:axId val="3"/><c:axId val="4"/></c:barChart>
            </c:plotArea>
            """));

        IReadOnlyList<ChartPlot> plots = model.ShouldNotBeNull().PlotArea.Plots;
        plots.Count.ShouldBe(2);

        plots[0].Decorations.ShouldBe(["dropLines", "hiLowLines", "upDownBars"]);
        plots[0].GapWidth.ShouldBeNull("the c:gapWidth inside c:upDownBars is the bars', not the line plot's");
        plots[0].ShowMarker.ShouldBe(true);
        plots[0].AxisIds.ShouldBe([1u, 2u]);

        plots[0].DropLine.ShouldNotBeNull().WidthPt.ShouldBe(0.75);
        plots[0].DropLine!.Color.ShouldBe(Rgba.FromRgb(0xFF, 0, 0));
        plots[0].HighLowLine.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0, 0xFF, 0));
        UpDownBars bars = plots[0].UpDownBars.ShouldNotBeNull();
        bars.GapWidth.ShouldBe(300);
        (bars.UpFill, bars.UpLine).ShouldBe((null, null), "an element that states nothing takes the chart's style");
        bars.DownFill.ShouldNotBeNull().Solid.ShouldBe(Rgba.FromRgb(0x11, 0x22, 0x33));
        bars.DownLine.ShouldNotBeNull().NoLine.ShouldBeTrue();

        plots[1].Decorations.ShouldBe(["serLines"]);
        plots[1].GapWidth.ShouldBe(150);
        plots[1].AxisIds.ShouldBe([3u, 4u]);

        // A plot that carries none of the four says so with an empty list.
        ChartRun.Model(Wrap("<c:plotArea><c:lineChart><c:ser/></c:lineChart></c:plotArea>"))
            .ShouldNotBeNull().PlotArea.Plots[0].Decorations.ShouldBeEmpty();
    }

    [Fact]
    public void A_series_trendline_and_error_bars_are_recorded_by_name_and_their_content_is_not_the_series()
    {
        // FS-05 names neither, so neither is drawn (OPEN-33, OPEN-34) and the renderer owes each an
        // entry on the series' family id — which only happens if the reader records them. By local
        // name, in CT_LineSer's sequence (c:trendline before c:errBars). Both carry children a
        // series has too — a c:spPr of their own, and in c:errBars a c:val — so the assertions on
        // the series' Fill, Line and Values are what hold that nothing inside them is read as the
        // series' own, which an assertion on the names alone cannot.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:lineChart><c:grouping val="standard"/>
            <c:ser><c:idx val="0"/><c:order val="0"/>
            <c:spPr><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:ln w="28575"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln></c:spPr>
            <c:trendline><c:spPr><a:ln w="12700"><a:solidFill><a:srgbClr val="00FF00"/></a:solidFill></a:ln></c:spPr><c:trendlineType val="linear"/></c:trendline>
            <c:errBars><c:errDir val="y"/><c:errBarType val="both"/><c:errValType val="cust"/>
            <c:plus><c:numRef><c:numCache><c:ptCount val="2"/><c:pt idx="0"><c:v>9</c:v></c:pt><c:pt idx="1"><c:v>9</c:v></c:pt></c:numCache></c:numRef></c:plus>
            <c:val val="5"/>
            <c:spPr><a:solidFill><a:srgbClr val="0000FF"/></a:solidFill><a:ln w="6350"><a:solidFill><a:srgbClr val="0000FF"/></a:solidFill></a:ln></c:spPr></c:errBars>
            <c:val><c:numRef><c:numCache><c:ptCount val="2"/><c:pt idx="0"><c:v>10</c:v></c:pt><c:pt idx="1"><c:v>20</c:v></c:pt></c:numCache></c:numRef></c:val>
            <c:smooth val="0"/></c:ser>
            <c:axId val="1"/><c:axId val="2"/></c:lineChart></c:plotArea>
            """));

        ChartSeries series = model.ShouldNotBeNull().PlotArea.Plots.ShouldHaveSingleItem().Series.ShouldHaveSingleItem();
        series.Decorations.ShouldBe(["trendline", "errBars"]);

        series.Fill.ShouldNotBeNull();
        series.Fill.Solid.ShouldBe(Rgba.FromRgb(0xFF_0000u));

        // 28575 EMU is the series' own 2.25 pt; the trendline's is 1 pt and the error bars' 0.5 pt.
        series.Line.ShouldNotBeNull();
        series.Line.Color.ShouldBe(Rgba.FromRgb(0xFF_0000u));
        series.Line.WidthPt.ShouldBe(2.25);

        series.Values.ShouldNotBeNull();
        series.Values.Points.Select(static point => point.Number).ShouldBe([10.0, 20.0]);
        series.Smooth.ShouldBe(false);

        ChartRun.Model(Wrap("<c:plotArea><c:lineChart><c:ser/></c:lineChart></c:plotArea>"))
            .ShouldNotBeNull().PlotArea.Plots[0].Series[0].Decorations.ShouldBeEmpty();
    }

    [Fact]
    public void A_cached_point_naming_no_position_states_none_rather_than_the_first()
    {
        // @idx is schema-required, so a point without one is hostile input and §2 has no rule for
        // it (FS-05 Open 16 (e)). Reading it as 0 would be the one answer that cannot be right:
        // zero is a real position, and this point would then be indistinguishable from the one the
        // file did place there — two values on one category, with nothing saying which is which.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:lineChart><c:ser><c:val><c:numRef><c:numCache>
            <c:ptCount val="2"/>
            <c:pt idx="0"><c:v>1</c:v></c:pt>
            <c:pt><c:v>2</c:v></c:pt>
            <c:pt idx="notANumber"><c:v>3</c:v></c:pt>
            </c:numCache></c:numRef></c:val></c:ser></c:lineChart></c:plotArea>
            """));

        DataRef values = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Values.ShouldNotBeNull();

        values.Points.Select(static point => point.Idx).ShouldBe([0, null, null]);

        // The values are kept: what the file failed to state is where they go, not what they are.
        values.Points.Select(static point => point.Number).ShouldBe([1.0, 2.0, 3.0]);
    }

    [Fact]
    public void A_series_with_no_cache_states_so_rather_than_stating_an_empty_one()
    {
        // §2's no-data series — W4001, a legend entry and a colour slot and nothing plotted. The
        // reference is present and carries only its c:f, which this module keeps and never plots.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:lineChart><c:ser>
            <c:val><c:numRef><c:f>Sales!$B$2:$B$4</c:f></c:numRef></c:val>
            </c:ser></c:lineChart></c:plotArea>
            """));

        DataRef values = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Values.ShouldNotBeNull();

        values.HasCache.ShouldBeFalse();
        values.Points.ShouldBeEmpty();
        values.PtCount.ShouldBeNull();
        values.Reference.ShouldBe("Sales!$B$2:$B$4");
    }

    /// <summary>What a workbook whose formulas were calculated draws its charts from (FS-11 §3.6).</summary>
    [Fact]
    public void Every_reference_to_cells_is_kept_and_so_is_whether_hidden_ones_count()
    {
        ChartSpace model = ChartRun.Model(Wrap("""
            <c:title><c:tx><c:strRef><c:f>S!$A$1</c:f><c:strCache><c:pt idx="0"><c:v>t</c:v></c:pt></c:strCache></c:strRef></c:tx></c:title>
            <c:plotArea><c:barChart><c:ser>
            <c:tx><c:strRef><c:strCache><c:pt idx="0"><c:v>n</c:v></c:pt></c:strCache><c:f>S!$B$1</c:f></c:strRef></c:tx>
            <c:val><c:numLit><c:pt idx="0"><c:v>1</c:v></c:pt></c:numLit></c:val>
            </c:ser></c:barChart></c:plotArea><c:plotVisOnly val="0"/>
            """)).ShouldNotBeNull();

        model.Title.ShouldNotBeNull().Reference.ShouldBe("S!$A$1");
        ChartSeries series = model.PlotArea.Plots[0].Series[0];
        (series.Name, series.NameReference).ShouldBe(("n", "S!$B$1"));
        series.Values.ShouldNotBeNull().Reference.ShouldBeNull("the numbers stand in the chart itself");
        model.PlotsVisibleOnly.ShouldBeFalse();
        ChartRun.Model(Wrap("<c:plotArea/>")).ShouldNotBeNull().PlotsVisibleOnly.ShouldBeTrue();
    }

    [Fact]
    public void Names_in_several_levels_are_read_from_the_innermost_outwards()
    {
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:cat><c:multiLvlStrRef><c:multiLvlStrCache>
            <c:ptCount val="2"/>
            <c:lvl><c:pt idx="0"><c:v>Jan</c:v></c:pt><c:pt idx="1"><c:v>Feb</c:v></c:pt></c:lvl>
            <c:lvl/>
            <c:lvl><c:pt idx="0"><c:v>2026</c:v></c:pt></c:lvl>
            </c:multiLvlStrCache></c:multiLvlStrRef></c:cat></c:ser></c:barChart></c:plotArea>
            """));

        DataRef categories =
            model.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Categories.ShouldNotBeNull();

        categories.MultiLevel.ShouldBeTrue();
        categories.HasCache.ShouldBeTrue();
        categories.PtCount.ShouldBe(2);
        categories.Points.Select(static point => point.Text).ShouldBe(["Jan", "Feb"]);
        categories.OuterLevels.Select(static level => string.Join(' ', level.Select(static point => $"{point.Idx}:{point.Text}"))).ShouldBe(["", "0:2026"]);

        // Names of a single level are a plain list of names.
        model = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:cat><c:multiLvlStrRef><c:multiLvlStrCache>
            <c:ptCount val="1"/><c:lvl><c:pt idx="0"><c:v>Jan</c:v></c:pt></c:lvl>
            </c:multiLvlStrCache></c:multiLvlStrRef></c:cat></c:ser></c:barChart></c:plotArea>
            """));
        categories = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Categories.ShouldNotBeNull();
        categories.MultiLevel.ShouldBeFalse();
        categories.OuterLevels.ShouldBeEmpty();
    }

    /// <summary>A flag without its value is on, one that is not there is not stated, and a distance is kept as the file has it.</summary>
    [Theory]
    [InlineData("", null, null)]
    [InlineData("""<c:lblOffset val="250"/><c:noMultiLvlLbl val="1"/>""", 250, true)]
    [InlineData("""<c:lblOffset val="-7"/><c:noMultiLvlLbl/>""", -7, true)]
    [InlineData("""<c:lblOffset val="wide"/><c:noMultiLvlLbl val="0"/>""", null, false)]
    [InlineData("""<c:lblOffset/><c:noMultiLvlLbl val="perhaps"/>""", null, false)]
    public void An_axis_says_how_far_its_names_stand_and_whether_their_levels_have_rows(string xml, int? offset, bool? noLevels)
    {
        ChartAxis axis = ChartRun.Model(Wrap($"<c:plotArea><c:catAx><c:axId val=\"1\"/>{xml}</c:catAx></c:plotArea>")).ShouldNotBeNull().PlotArea.Axes.ShouldHaveSingleItem();

        (axis.LabelOffset, axis.NoMultiLevelLabels).ShouldBe((offset, noLevels));
    }

    [Fact]
    public void A_themed_series_fill_resolves_through_the_theme_and_its_transforms()
    {
        // The Office 2013+ theme's "Blue, Accent 1, Lighter 40%". The resolution is
        // DrawingMlColors' and is measured there; what this asserts is that a chart's c:spPr
        // reaches it with the workbook's theme in hand — which is why FS-01 §3.1's read runs
        // before this stage in the engine.
        ChartSpace? model = ChartRun.Model(
            Wrap("""
                <c:plotArea><c:barChart><c:ser><c:spPr><a:solidFill>
                <a:schemeClr val="accent1"><a:lumMod val="60000"/><a:lumOff val="40000"/></a:schemeClr>
                </a:solidFill></c:spPr></c:ser></c:barChart></c:plotArea>
                """),
            Theme);

        FillStyle fill = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Fill.ShouldNotBeNull();

        fill.Kind.ShouldBe(FillKind.Solid);
        fill.Solid.ShouldBe(Rgba.FromRgb(0x8F_AADCu));
        fill.UnappliedTransforms.ShouldBeFalse();
    }

    [Fact]
    public void A_themed_colour_in_a_package_with_no_theme_resolves_to_nothing_rather_than_to_black()
    {
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:spPr><a:solidFill>
            <a:schemeClr val="accent1"/>
            </a:solidFill></c:spPr></c:ser></c:barChart></c:plotArea>
            """));

        FillStyle fill = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Fill.ShouldNotBeNull();

        // The element IS a solid fill — that much the file stated — and §7's accent cycle is what
        // the renderer reaches for when the colour is not there.
        fill.Kind.ShouldBe(FillKind.Solid);
        fill.Solid.ShouldBeNull();
    }

    [Fact]
    public void A_gradient_fill_carries_its_first_stop_and_a_pattern_its_foreground()
    {
        // The one colour of §7.1, for an element or a line that takes no more than one: it stands beside the
        // gradient and the pattern, which are read whole.
        ChartSpace? gradient = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:spPr><a:gradFill><a:gsLst>
            <a:gs pos="0"><a:srgbClr val="112233"/></a:gs>
            <a:gs pos="100000"><a:srgbClr val="445566"/></a:gs>
            </a:gsLst></a:gradFill></c:spPr></c:ser></c:barChart></c:plotArea>
            """));

        FillStyle first = gradient.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Fill.ShouldNotBeNull();
        first.Kind.ShouldBe(FillKind.Gradient);
        first.FirstStopOrForeground.ShouldBe(Rgba.FromRgb(0x11_2233u));
        first.Solid.ShouldBeNull();

        ChartSpace? pattern = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:spPr><a:pattFill prst="pct25">
            <a:fgClr><a:srgbClr val="AABBCC"/></a:fgClr>
            <a:bgClr><a:srgbClr val="DDEEFF"/></a:bgClr>
            </a:pattFill></c:spPr></c:ser></c:barChart></c:plotArea>
            """));

        FillStyle foreground = pattern.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Fill.ShouldNotBeNull();
        foreground.Kind.ShouldBe(FillKind.Pattern);

        // By NAME rather than by position: a:bgClr is a sibling of the same shape, and "the first
        // colour" would be the wrong one on a file that writes them out of schema order.
        foreground.FirstStopOrForeground.ShouldBe(Rgba.FromRgb(0xAA_BBCCu));
    }

    [Fact]
    public void An_unapplied_transform_travels_out_of_the_chart_model()
    {
        // §6.7 names a:satMod without a formula. The flag is how the renderer learns it has a
        // deviation to report rather than a faithful colour to paint (FS-00 §3 R2).
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:spPr>
            <a:solidFill><a:srgbClr val="FF0000"><a:satMod val="150000"/></a:srgbClr></a:solidFill>
            <a:ln w="19050"><a:solidFill><a:srgbClr val="00FF00"><a:alpha val="50000"/></a:srgbClr></a:solidFill></a:ln>
            </c:spPr></c:ser></c:barChart></c:plotArea>
            """));

        ChartSeries series = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0];

        series.Fill.ShouldNotBeNull();
        series.Fill.Solid.ShouldBe(Rgba.FromRgb(0xFF_0000u));
        series.Fill.UnappliedTransforms.ShouldBeTrue();

        series.Line.ShouldNotBeNull();
        series.Line.Color.ShouldBe(new Rgba(0x00FF_0080u), "an a:alpha is applied: it is the colour's own alpha");
        series.Line.UnappliedTransforms.ShouldBeFalse();

        // @w is EMU in the file and points everywhere past the reader: 19050 / 12700 = 1.5 pt.
        series.Line.WidthPt.ShouldBe(1.5);
        series.Line.NoLine.ShouldBeFalse();
    }

    [Fact]
    public void A_substituted_system_colour_travels_out_of_the_chart_model_too()
    {
        // The other half of the flag above, for the base colour rather than for a transform.
        // FS-01 §6.7.2 substitutes 000000 for an a:sysClr name it does not carry and requires the
        // substitution be reported; its W2002 is raised where a theme slot is read, so out here
        // the renderer owes the entry and needs to be told (FS-01 OPEN-41 (d)). Without the flag
        // this fill is indistinguishable from one that asked for windowText.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:spPr>
            <a:solidFill><a:sysClr val="menuBar"/></a:solidFill>
            <a:ln><a:solidFill><a:sysClr val="windowText"/></a:solidFill></a:ln>
            </c:spPr></c:ser></c:barChart></c:plotArea>
            """));

        ChartSeries series = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0];

        series.Fill.ShouldNotBeNull();
        series.Fill.Solid.ShouldBe(ThemeColors.UnknownSystemColorFallback);
        series.Fill.SubstitutedSystemColor.ShouldBeTrue();

        // A name §6.7.2 does carry is the colour the file stated, flag clear — which is what makes
        // the assertion above a measurement rather than a constant.
        series.Line.ShouldNotBeNull();
        series.Line.Color.ShouldBe(Rgba.FromRgb(0x00_0000u));
        series.Line.SubstitutedSystemColor.ShouldBeFalse();
    }

    [Fact]
    public void A_no_fill_outline_states_that_nothing_is_stroked()
    {
        // Different from an absent a:ln, where §7's default width and colour apply instead.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:spPr><a:ln><a:noFill/></a:ln></c:spPr></c:ser></c:barChart></c:plotArea>
            """));

        LineStyle line = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Line.ShouldNotBeNull();

        line.NoLine.ShouldBeTrue();
        line.Color.ShouldBeNull();
        line.WidthPt.ShouldBeNull();
    }

    /// <summary>
    /// What an <c>a:ln</c> says beside its colour and its width: a named or a spelled-out dash pattern in line
    /// widths, whether its ends are flat, that it has no fill at all, and what of it is not drawn.
    /// </summary>
    [Theory]
    [InlineData("""<a:ln cap="flat"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:prstDash val="lgDashDot"/></a:ln>""", "8 3 1 3", true, true, false, false)]
    [InlineData("""<a:ln cap="rnd"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:custDash><a:ds d="500000" sp="150000"/></a:custDash></a:ln>""", "5 1.5", false, false, false, false)]
    [InlineData("""<a:ln><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:custDash><a:ds d="500%" sp="150%"/></a:custDash></a:ln>""", "5 1.5", false, false, false, false)]
    [InlineData("""<a:ln><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:custDash><a:ds d="-1" sp="150000"/></a:custDash><a:headEnd type="none"/></a:ln>""", "", false, false, false, false)]
    [InlineData("""<a:ln w="9525"><a:prstDash val="solid"/><a:tailEnd type="arrow"/></a:ln>""", "", false, false, true, true)]
    [InlineData("""<a:ln w="9525" cmpd="dbl"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill><a:prstDash val="wavy"/></a:ln>""", "", false, false, false, true)]
    [InlineData("""<a:ln><a:gradFill><a:gsLst><a:gs pos="0"><a:srgbClr val="FF0000"/></a:gs><a:gs pos="100000"><a:srgbClr val="0000FF"/></a:gs></a:gsLst></a:gradFill></a:ln>""", "", false, false, false, true)]
    public void A_line_says_how_it_is_drawn(string line, string dash, bool preset, bool flat, bool unfilled, bool simplified)
    {
        LineStyle style = ChartRun.Model(Wrap($"<c:plotArea><c:spPr>{line}</c:spPr></c:plotArea>")).ShouldNotBeNull().PlotArea.Line.ShouldNotBeNull();

        string.Join(' ', (style.Dash ?? []).Select(static length => length.ToString(System.Globalization.CultureInfo.InvariantCulture))).ShouldBe(dash);
        (style.PresetDash, style.FlatCap, style.FillUnstated, style.Simplified).ShouldBe((preset, flat, unfilled, simplified));
        style.Color.ShouldBe(unfilled ? null : Rgba.FromRgb(0xFF_0000u), "a gradient's first colour, too");
        style.NoLine.ShouldBeFalse();
    }

    /// <summary>What a run says about a look that is not drawn, and a title about its turn.</summary>
    [Theory]
    [InlineData("""<a:bodyPr rot="-60000000" vert="horz"/>""", """u="none" strike="noStrike" baseline="0" cap="none" spc="0" """, null, false)]
    [InlineData("""<a:bodyPr/>""", """u="none" baseline="0%" """, null, false)]
    [InlineData("""<a:bodyPr/>""", """u="none" baseline="30%" """, null, true)]
    [InlineData("""<a:bodyPr rot="-2700000"/>""", """u="sng" """, -45.0, true)]
    [InlineData("""<a:bodyPr rot="0" vert="vert270"/>""", """spc="300" """, -90.0, true)]
    [InlineData("""<a:bodyPr vert="wordArtVert"/>""", """cap="all" """, double.NaN, true)]
    [InlineData("""<a:bodyPr/>""", "", null, null)]
    public void A_title_says_how_it_is_turned_and_decorated(string body, string attributes, double? turn, bool? decorated)
    {
        ChartTitle title = ChartRun.Model(Wrap(
            $"<c:chart><c:title><c:tx><c:rich>{body}<a:p><a:r><a:rPr {attributes}/><a:t>T</a:t></a:r></a:p></c:rich></c:tx></c:title><c:plotArea/></c:chart>"))
            .ShouldNotBeNull().Title.ShouldNotBeNull();

        title.TurnDeg.ShouldBe(turn);
        title.Runs.ShouldNotBeNull()[0].Props.ShouldNotBeNull().Decorated.ShouldBe(decorated);
    }

    /// <summary>
    /// §4.8: a label asked for on one point — a <c>c:dLbl</c> with a flag set, and not a deleted one — and labels
    /// taken from cells, in the extension Excel 2013 writes for them, on the series or on the point.
    /// </summary>
    [Theory]
    [InlineData("""<c:dLbl><c:idx val="1"/><c:showVal val="1"/></c:dLbl>""", true)]
    [InlineData("""<c:dLbl><c:idx val="1"/><c:delete val="1"/><c:showVal val="1"/></c:dLbl>""", false)]
    [InlineData("""<c:dLbl><c:idx val="1"/><c:showVal val="0"/></c:dLbl>""", false)]
    [InlineData("""<c:dLbl><c:idx val="1"/><c:showVal val="0"/><c:extLst><c:ext uri="x"><c15:showDataLabelsRange val="1"/></c:ext></c:extLst></c:dLbl>""", true)]
    [InlineData("""<c:extLst><c:ext uri="x"><c15:layout/><c15:showDataLabelsRange val="1"/></c:ext></c:extLst>""", true)]
    [InlineData("""<c:extLst><c:ext uri="x"><c15:showDataLabelsRange val="0"/></c:ext></c:extLst>""", false)]
    [InlineData("""<c:showSerName val="1"/>""", true)]
    [InlineData("", false)]
    public void Labels_are_asked_for_on_a_point_and_from_cells_too(string inside, bool requested)
    {
        DataLabels labels = ChartRun.Model(Wrap($"""
            <c:plotArea><c:barChart><c:ser><c:dLbls xmlns:c15="http://schemas.microsoft.com/office/drawing/2012/chart">{inside}<c:showVal val="0"/><c:showPercent val="0"/></c:dLbls></c:ser></c:barChart></c:plotArea>
            """)).ShouldNotBeNull().PlotArea.Plots[0].Series[0].Labels.ShouldNotBeNull();

        labels.Requested.ShouldBe(requested);
    }

    [Fact]
    public void Text_properties_arrive_in_points_and_degrees()
    {
        // DrawingML measures text in hundredths of a point and rotation in 60 000ths of a degree;
        // FS-00 §6's units are points and degrees, and the conversion happens once, here.
        // §1 puts c:txPr on the chart SPACE, beside c:spPr, rather than inside c:chart.
        ChartSpace? model = ChartRun.Model($"""
            <c:chartSpace xmlns:c="{ChartParts.ChartNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}">
            <c:chart><c:plotArea/></c:chart>
            <c:txPr>
            <a:bodyPr rot="-5400000"/>
            <a:p><a:pPr><a:defRPr sz="1400" b="1" i="0" kern="1200">
            <a:solidFill><a:srgbClr val="595959"/></a:solidFill>
            <a:latin typeface="Calibri Light"/>
            </a:defRPr></a:pPr></a:p>
            </c:txPr></c:chartSpace>
            """);

        TextProps text = model.ShouldNotBeNull().TxPr.ShouldNotBeNull();

        text.SizePt.ShouldBe(14.0);
        text.Bold.ShouldBe(true);
        text.Italic.ShouldBe(false);
        text.Family.ShouldBe("Calibri Light");
        text.Color.ShouldBe(Rgba.FromRgb(0x59_5959u));
        text.RotationDeg.ShouldBe(-90.0);
        text.KerningPt.ShouldBe(12.0);
    }

    /// <summary>A run's own <c>@kern</c> counts, 0 too, and its paragraph's where it states none.</summary>
    [Fact]
    public void A_title_runs_kern_is_its_own_before_its_paragraphs()
    {
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:title><c:tx><c:rich><a:bodyPr/><a:p><a:pPr><a:defRPr kern="1200"/></a:pPr>
            <a:r><a:rPr kern="0"/><a:t>own</a:t></a:r><a:r><a:rPr sz="1400"/><a:t>paragraph</a:t></a:r></a:p>
            <a:p><a:r><a:rPr sz="1400"/><a:t>none</a:t></a:r></a:p></c:rich></c:tx></c:title><c:plotArea/>
            """));

        model.ShouldNotBeNull().Title.ShouldNotBeNull().Runs.ShouldNotBeNull()
            .Where(static run => run.Text.Trim().Length > 0)
            .Select(static run => run.Props?.KerningPt)
            .ShouldBe([0.0, 12.0, null]);
    }

    [Fact]
    public void No_FS_05_default_is_applied_by_the_model()
    {
        // §1's rule in one assertion: the renderer owns every default FS-05 states, so a chart
        // that says almost nothing comes back saying almost nothing.
        ChartSpace? model = ChartRun.Model(Wrap("<c:plotArea><c:barChart><c:ser/></c:barChart></c:plotArea>"));

        ChartSpace chart = model.ShouldNotBeNull();

        chart.DispBlanksAs.ShouldBeNull("§6's default gap is the renderer's");
        chart.Legend.ShouldBeNull("§4.3's default position r is the renderer's");
        chart.Title.ShouldBeNull("§4.2's automatic title is the renderer's");
        chart.AreaFill.ShouldBeNull("§7's theme bg1 is the renderer's");
        chart.AreaLine.ShouldBeNull("§7's 0.75 pt border is the renderer's");
        chart.RoundedCorners.ShouldBeFalse();
        chart.HasStylePart.ShouldBeFalse();

        ChartPlot plot = chart.PlotArea.Plots.ShouldHaveSingleItem();
        plot.GapWidth.ShouldBeNull("§3.1's default 150 is the renderer's");
        plot.Overlap.ShouldBeNull("§3.1's default 0 — ECMA's, measured, not −27 — is the renderer's");
        plot.BarDir.ShouldBeNull();
        plot.Grouping.ShouldBeNull();
        plot.VaryColors.ShouldBeNull("§7's pie default is the renderer's");

        ChartSeries series = plot.Series.ShouldHaveSingleItem();
        series.Name.ShouldBeNull("§2's fallback \"Series N\" is the renderer's");
        series.Marker.ShouldBeNull("§8's default symbol is the renderer's");
        series.Smooth.ShouldBeNull();
        series.Categories.ShouldBeNull("§2's 1..n substitution is the renderer's");

        // The two that are not null, because the schema's own default is what the FS is written
        // against rather than a rendering decision.
        series.Idx.ShouldBe(ChartSeries.Unstated);
        series.Order.ShouldBe(ChartSeries.Unstated);
    }

    [Theory]
    [InlineData("""<c:dispBlanksAs val="notAToken"/>""", "the file said something")]
    public void A_token_outside_the_FS_vocabulary_is_carried_as_unknown(string markup, string because)
    {
        // "The file stated something this module does not read" is a different fact from "the file
        // stated nothing", and every FS-05 rule over these tokens branches on a named value
        // against everything else (FS-05 Open 16).
        ChartSpace? model = ChartRun.Model(Wrap($"<c:chart>{markup}</c:chart>"));

        model.ShouldNotBeNull().DispBlanksAs.ShouldBe(DisplayBlanks.Unknown, because);
    }

    [Fact]
    public void An_empty_layout_element_states_no_manual_layout()
    {
        // What Excel writes for an automatically placed plot, and what §4.5's W4005 must not fire
        // on.
        ChartRun.Model(Wrap("<c:plotArea><c:layout/></c:plotArea>"))
            .ShouldNotBeNull()
            .PlotArea.Layout.ShouldBeNull();
    }

    [Fact]
    public void A_series_name_comes_from_the_first_cached_point_of_its_reference()
    {
        ChartSpace? cached = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:tx><c:strRef><c:f>Sales!$B$1</c:f><c:strCache>
            <c:ptCount val="1"/><c:pt idx="0"><c:v>revenue</c:v></c:pt>
            </c:strCache></c:strRef></c:tx></c:ser></c:barChart></c:plotArea>
            """));

        cached.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Name.ShouldBe("revenue");

        // The literal spelling of the same thing.
        ChartSpace? literal = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:tx><c:v>revenue</c:v></c:tx></c:ser></c:barChart></c:plotArea>
            """));

        literal.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Name.ShouldBe("revenue");

        // A reference with no cache names nothing, and §2's "Series N" fallback is the renderer's.
        ChartSpace? uncached = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:tx><c:strRef><c:f>Sales!$B$1</c:f></c:strRef></c:tx></c:ser></c:barChart></c:plotArea>
            """));

        uncached.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Name.ShouldBeNull();
    }

    /// <summary>A category whose cell holds one blank has a name, and the markup around it has none.</summary>
    [Fact]
    public void A_blank_is_a_name_and_an_empty_point_is_none()
    {
        ChartSpace model = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:ser><c:cat><c:strRef><c:f>S!$A$1:$A$3</c:f><c:strCache>
            <c:ptCount val="3"/>
            <c:pt idx="0"><c:v>Ann</c:v></c:pt>
            <c:pt idx="1"><c:v> </c:v></c:pt>
            <c:pt idx="2"><c:v></c:v></c:pt>
            </c:strCache></c:strRef></c:cat></c:ser></c:barChart></c:plotArea>
            """)).ShouldNotBeNull();

        DataRef names = model.PlotArea.Plots[0].Series[0].Categories.ShouldNotBeNull();
        names.Points.Select(static point => point.Text).ShouldBe(["Ann", " ", string.Empty]);
        CategoryLabels.Of(model.PlotArea.Plots[0].Series, 3, static (_, _) => string.Empty).Counted(1).ShouldBe((3, 2));
    }

    [Fact]
    public void A_data_point_carries_its_own_fill_and_explosion()
    {
        // §3.3's per-point colours and §7's "c:dPt/c:spPr solidFill overrides".
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:pieChart><c:ser>
            <c:dPt><c:idx val="1"/><c:explosion val="15"/>
            <c:spPr><a:solidFill><a:srgbClr val="C00000"/></a:solidFill></c:spPr></c:dPt>
            </c:ser></c:pieChart></c:plotArea>
            """));

        DataPoint point = model.ShouldNotBeNull().PlotArea.Plots[0].Series[0].Points.ShouldHaveSingleItem();

        point.Idx.ShouldBe(1);
        point.Explosion.ShouldBe(15);
        point.Fill.ShouldNotBeNull().Solid.ShouldBe(Rgba.FromRgb(0xC0_0000u));
    }

    [Fact]
    public void An_axis_number_format_is_source_linked_unless_the_file_says_otherwise()
    {
        // §5: "c:numFmt @sourceLinked=1 (or element absent) → formatCode of the first cached point
        // … explicit @formatCode → used directly". An absent ATTRIBUTE on a present element takes
        // the same reading as an absent element.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea>
            <c:valAx><c:axId val="1"/><c:numFmt formatCode="0.00"/></c:valAx>
            <c:catAx><c:axId val="2"/><c:numFmt formatCode="General" sourceLinked="0"/></c:catAx>
            </c:plotArea>
            """));

        IReadOnlyList<ChartAxis> axes = model.ShouldNotBeNull().PlotArea.Axes;

        axes[0].NumberFormat.ShouldBe(new NumberFormat("0.00", SourceLinked: true));
        axes[1].NumberFormat.ShouldBe(new NumberFormat("General", SourceLinked: false));
    }

    /// <summary>
    /// An axis or a label that states an empty code of its own shows no number, as under <c>;;;</c>; linked to the cells it has
    /// their format, like one that states no code (measured).
    /// </summary>
    [Fact]
    public void An_empty_number_format_of_an_axis_or_a_label_hides_its_numbers_unless_it_is_linked()
    {
        PlotArea plot = ChartRun.Model(Wrap("""
            <c:plotArea>
            <c:barChart><c:ser><c:idx val="0"/><c:dLbls><c:numFmt formatCode="" sourceLinked="0"/><c:showVal val="1"/></c:dLbls></c:ser></c:barChart>
            <c:valAx><c:axId val="1"/><c:numFmt formatCode="" sourceLinked="0"/></c:valAx>
            <c:catAx><c:axId val="2"/><c:numFmt formatCode="" sourceLinked="1"/></c:catAx>
            <c:valAx><c:axId val="3"/><c:numFmt formatCode=""/></c:valAx>
            </c:plotArea>
            """)).ShouldNotBeNull().PlotArea;

        plot.Plots[0].Series[0].Labels.ShouldNotBeNull().NumberFormat.ShouldBe(new NumberFormat(";;;", SourceLinked: false));
        plot.Axes.Select(static axis => axis.NumberFormat).ShouldBe(
        [
            new NumberFormat(";;;", SourceLinked: false),
            new NumberFormat(string.Empty, SourceLinked: true),
            new NumberFormat(string.Empty, SourceLinked: true),
        ]);
    }

    [Fact]
    public void An_explicit_axis_scale_is_carried_with_its_orientation_and_log_base()
    {
        // §5 step 8's overrides, including the c:logBase whose W4016 names what was asked for.
        ChartSpace? model = ChartRun.Model(Wrap("""
            <c:plotArea><c:valAx><c:axId val="1"/><c:scaling>
            <c:logBase val="10"/><c:orientation val="maxMin"/><c:max val="500"/><c:min val="-10.5"/>
            </c:scaling><c:majorUnit val="100"/><c:majorTickMark val="cross"/>
            <c:tickLblPos val="low"/><c:crossBetween val="midCat"/><c:tickLblSkip val="3"/>
            </c:valAx></c:plotArea>
            """));

        ChartAxis axis = model.ShouldNotBeNull().PlotArea.Axes.ShouldHaveSingleItem();

        axis.Scaling.ShouldBe(new AxisScaling(-10.5, 500.0, 10.0, MaxMin: true));
        axis.MajorUnit.ShouldBe(100.0);
        axis.MajorTickMark.ShouldBe(TickMark.Cross);
        axis.TickLabelPosition.ShouldBe(TickLabelPosition.Low);
        axis.CrossBetween.ShouldBe(CrossBetween.MidCat);
        axis.TickLabelSkip.ShouldBe(3);
        axis.TickMarkSkip.ShouldBeNull();
    }

    /// <summary>
    /// §4.9: the two marks a chart is completed by are read where they are — Excel 2007's in the workbook part,
    /// and the <c>c14:style</c> in the <c>mc:Choice</c> that every other reading of the part passes over.
    /// </summary>
    [Theory]
    [InlineData("""<fileVersion appName="xl" lastEdited="4" lowestEdited="4" rupBuild="4506"/>""", false, true)]
    [InlineData("""<fileVersion appName="xl" lastEdited="7" lowestEdited="4" rupBuild="22228"/>""", true, false)]
    [InlineData("", false, false)]
    public void The_marks_a_chart_is_completed_by_are_read(string fileVersion, bool style2010, bool excel2007)
    {
        const string Styles = """
            <mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006">
            <mc:Choice Requires="c14" xmlns:c14="http://schemas.microsoft.com/office/drawing/2007/8/2/chart"><c14:style val="104"/></mc:Choice>
            <mc:Fallback><c:style val="4"/></mc:Fallback></mc:AlternateContent>
            """;
        string style = style2010 ? Styles : """<c:style val="4"/>""";
        ChartSpace chart = ChartRun.PackageModel(
            fileVersion,
            Wrap("<c:chart><c:plotArea/></c:chart>").Replace("<c:chart>", style + "<c:chart>", StringComparison.Ordinal));

        chart.LastEditedByExcel2007.ShouldBe(excel2007);
        chart.StatesStyle2010.ShouldBe(style2010);
        chart.Style.ShouldBe(4);
    }

    /// <summary>§4.9: an element that is not there and one that says no are told apart.</summary>
    [Fact]
    public void An_unstated_element_is_not_a_no()
    {
        ChartSpace bare = ChartRun.Model(Wrap("""
            <c:chart><c:title/><c:plotArea><c:catAx><c:axId val="1"/></c:catAx></c:plotArea><c:legend/></c:chart>
            """)).ShouldNotBeNull();
        bare.RoundedCornersUnstated.ShouldBeTrue();
        bare.AutoTitleUnstated.ShouldBeTrue();
        bare.Title.ShouldNotBeNull().OverlayUnstated.ShouldBeTrue();
        bare.Legend.ShouldNotBeNull().OverlayUnstated.ShouldBeTrue();
        bare.PlotArea.Axes[0].DeletedUnstated.ShouldBeTrue();

        ChartSpace stated = ChartRun.Model(Wrap("""
            <c:chart><c:title><c:overlay val="0"/></c:title>
            <c:plotArea><c:catAx><c:axId val="1"/><c:delete/></c:catAx></c:plotArea>
            <c:legend><c:legendEntry><c:idx val="2"/><c:delete val="1"/></c:legendEntry>
            <c:legendEntry><c:idx val="3"/><c:txPr/></c:legendEntry><c:overlay val="0"/></c:legend></c:chart>
            """)).ShouldNotBeNull();
        stated.Title.ShouldNotBeNull().OverlayUnstated.ShouldBeFalse();
        stated.Legend.ShouldNotBeNull().DeletedEntries.ShouldBe([2]);
        stated.PlotArea.Axes[0].Deleted.ShouldBeTrue("an element with no value of its own says yes");
        stated.PlotArea.Axes[0].DeletedUnstated.ShouldBeFalse();
    }

    /// <summary>What §5 and §7 draw or name besides: display units, minor gridlines, a view's turn, effects, a data table, shapes.</summary>
    [Fact]
    public void What_a_chart_states_beside_its_series_is_carried()
    {
        ChartSpace chart = ChartRun.Model(Wrap("""
            <c:chart><c:title><c:tx><c:rich><a:p><a:r><a:t>One</a:t></a:r><a:br/><a:r><a:t>Two</a:t></a:r></a:p></c:rich></c:tx></c:title>
            <c:view3D><c:rotX val="30"/><c:rotY val="75"/></c:view3D>
            <c:plotArea><c:valAx><c:axId val="1"/>
            <c:minorGridlines><c:spPr><a:ln w="12700"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln></c:spPr></c:minorGridlines>
            <c:dispUnits><c:builtInUnit val="millions"/><c:dispUnitsLbl/></c:dispUnits></c:valAx>
            <c:valAx><c:axId val="2"/><c:dispUnits><c:custUnit val="500"/></c:dispUnits></c:valAx>
            <c:valAx><c:axId val="3"/><c:dispUnits><c:custUnit val="500"/><c:dispUnitsLbl><c:tx><c:rich><a:p/></c:rich></c:tx></c:dispUnitsLbl></c:dispUnits></c:valAx>
            <c:catAx><c:axId val="4"/><c:auto val="0"/></c:catAx><c:dateAx><c:axId val="5"/><c:auto/></c:dateAx>
            <c:dTable/><c:spPr><a:effectLst><a:outerShdw/></a:effectLst></c:spPr></c:plotArea></c:chart><c:userShapes/>
            """)).ShouldNotBeNull();

        chart.Title.ShouldNotBeNull().Runs.ShouldNotBeNull().Select(static run => run.Text).ShouldBe(["One", "\n", "Two"]);
        chart.RotationY.ShouldBe(75.0);
        chart.PlotArea.Axes[0].MinorGridlineLine.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0xFF_0000u));
        DisplayUnits units = chart.PlotArea.Axes[0].DisplayUnits.ShouldNotBeNull();
        (units.Divisor, units.Text, units.Label is null).ShouldBe((1e6, "Millions", false));
        units = chart.PlotArea.Axes[1].DisplayUnits.ShouldNotBeNull();
        (units.Divisor, units.Text, units.Label is null).ShouldBe((500.0, "x 500", true));
        chart.PlotArea.Axes[2].DisplayUnits.ShouldNotBeNull().Label.ShouldBeNull("a label of no letter takes no room");
        chart.PlotArea.Axes.Select(static axis => axis.Auto).ShouldBe([null, null, null, false, true]);
        chart.PlotArea.StatesDataTable.ShouldBeTrue();
        chart.StatesUserShapes.ShouldBeTrue();
        chart.StatesEffects.ShouldBeTrue();

        // An empty list of effects states that there is none, and a line that is wholly transparent is no line.
        ChartSpace plain = ChartRun.Model(Wrap("""
            <c:plotArea><c:spPr><a:ln><a:solidFill><a:srgbClr val="FF0000"><a:alpha val="0"/></a:srgbClr></a:solidFill></a:ln><a:effectLst/></c:spPr></c:plotArea>
            """)).ShouldNotBeNull();
        plain.StatesEffects.ShouldBeFalse();
        plain.PlotArea.Line.ShouldNotBeNull().NoLine.ShouldBeTrue();
    }

    /// <summary>
    /// §7: a shape that says which effects it has, if only none, takes no more from the chart's style. Series, markers and
    /// the bars between two series each say it for themselves.
    /// </summary>
    [Theory]
    [InlineData("<a:effectLst/>", true)]
    [InlineData("<a:effectLst><a:outerShdw/></a:effectLst>", true)]
    [InlineData("<a:effectDag/>", true)]
    [InlineData("<a:sp3d/>", false)]
    [InlineData("", false)]
    public void A_shape_that_lists_its_effects_is_read_as_one(string effects, bool listed)
    {
        string with = $"<c:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>{effects}</c:spPr>";
        const string without = "<c:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></c:spPr>";

        ChartSpace chart = ChartRun.Model(Wrap($"""
            <c:plotArea><c:stockChart>
            <c:ser><c:idx val="0"/><c:order val="0"/>{with}<c:marker><c:symbol val="dot"/>{without}</c:marker></c:ser>
            <c:ser><c:idx val="1"/><c:order val="1"/>{without}<c:marker><c:symbol val="dot"/>{with}</c:marker></c:ser>
            <c:upDownBars><c:upBars>{with}</c:upBars><c:downBars>{without}</c:downBars></c:upDownBars>
            </c:stockChart></c:plotArea>
            """)).ShouldNotBeNull();

        ChartPlot plot = chart.PlotArea.Plots.ShouldHaveSingleItem();
        plot.Series.Select(static one => one.StatesEffectList).ShouldBe([listed, false]);
        plot.Series.Select(static one => one.Marker.ShouldNotBeNull().StatesEffectList).ShouldBe([false, listed]);
        UpDownBars bars = plot.UpDownBars.ShouldNotBeNull();
        (bars.UpStatesEffectList, bars.DownStatesEffectList).ShouldBe((listed, false));
        plot.Series.ShouldAllBe(static one => one.Fill != null);

        UpDownBars other = ChartRun.Model(Wrap($"""
            <c:plotArea><c:stockChart>
            <c:upDownBars><c:upBars>{without}</c:upBars><c:downBars>{with}</c:downBars></c:upDownBars>
            </c:stockChart></c:plotArea>
            """)).ShouldNotBeNull().PlotArea.Plots.ShouldHaveSingleItem().UpDownBars.ShouldNotBeNull();
        (other.UpStatesEffectList, other.DownStatesEffectList).ShouldBe((false, listed));
    }

    /// <summary>
    /// §4.8: everything a label of one point may state is read — its text with its fields, its place, its look and
    /// its layout — and the series' own flags beside it; a separator that is nothing but a new line is one.
    /// </summary>
    [Fact]
    public void A_points_own_label_is_read_whole()
    {
        const string C15 = "http://schemas.microsoft.com/office/drawing/2012/chart";
        DataLabels labels = ChartRun.Model(Wrap($"""
            <c:plotArea><c:pieChart><c:ser><c:idx val="0"/><c:dLbls>
            <c:dLbl><c:idx val="2"/>
              <c:layout><c:manualLayout><c:x val="-0.05"/><c:y val="0.1"/></c:manualLayout></c:layout>
              <c:tx><c:rich><a:bodyPr/><a:p>
                <a:fld id="1" type="CELLRANGE"><a:t>[CELLRANGE]</a:t></a:fld><a:r><a:t>: </a:t></a:r><a:fld id="2" type="VALUE"><a:t>[VALUE]</a:t></a:fld>
              </a:p></c:rich></c:tx>
              <c:spPr><a:solidFill><a:srgbClr val="FFFF99"/></a:solidFill><a:ln w="9525"><a:solidFill><a:srgbClr val="000000"/></a:solidFill></a:ln></c:spPr>
              <c:dLblPos val="outEnd"/><c:showVal val="1"/>
              <c:extLst><c:ext uri="x"><c15:showDataLabelsRange xmlns:c15="{C15}" val="1"/></c:ext></c:extLst>
            </c:dLbl>
            <c:dLbl><c:idx val="3"/><c:delete val="1"/></c:dLbl>
            <c:numFmt formatCode="0.0" sourceLinked="0"/>
            <c:showCatName val="1"/><c:showPercent val="1"/><c:separator>
            </c:separator><c:showLeaderLines val="1"/>
            <c:leaderLines><c:spPr><a:ln w="19050"/></c:spPr></c:leaderLines>
            </c:dLbls></c:ser></c:pieChart></c:plotArea>
            """)).ShouldNotBeNull().PlotArea.Plots[0].Series[0].Labels.ShouldNotBeNull();

        labels.Deleted.ShouldBeFalse();
        (labels.ShowCategoryName, labels.ShowPercent, labels.ShowValue).ShouldBe((true, true, null));
        labels.Separator.ShouldNotBeNull().Trim(' ').ShouldBe("\n");
        labels.ShowLeaderLines.ShouldBe(true);
        labels.LeaderLine.ShouldNotBeNull().WidthPt.ShouldBe(1.5);
        labels.NumberFormat.ShouldNotBeNull().FormatCode.ShouldBe("0.0");

        labels.Points.Select(static point => point.Idx).ShouldBe([2, 3]);
        DataLabels own = labels.Points[0].Labels;
        own.ShowRange.ShouldBeTrue();
        own.ShowValue.ShouldBe(true);
        own.Position.ShouldBe("outEnd");
        (own.Layout.ShouldNotBeNull().X, own.Layout.Y).ShouldBe((-0.05, 0.1));
        own.Fill.ShouldNotBeNull().Solid.ShouldBe(Rgba.FromRgb(0xFF, 0xFF, 0x99));
        own.Line.ShouldNotBeNull().WidthPt.ShouldBe(0.75);
        own.Runs.ShouldNotBeNull().Select(static run => (run.Field, run.Field is null ? run.Text : string.Empty))
            .ShouldBe([("CELLRANGE", string.Empty), (null, ": "), ("VALUE", string.Empty)]);
        labels.Points[1].Labels.Deleted.ShouldBeTrue();
    }

    /// <summary>
    /// §4.8: the shape and the size of a label's box are in its extension, and how its text stands in the box in the text
    /// it states, else in its text properties. The chart's word on values past the axis is read, and absent means yes.
    /// </summary>
    [Fact]
    public void The_box_of_a_label_and_the_word_on_values_past_the_axis_are_read()
    {
        const string C15 = "http://schemas.microsoft.com/office/drawing/2012/chart";
        ChartSpace Chart(string after) => ChartRun.Model(Wrap($"""
            <c:plotArea><c:barChart><c:ser><c:dLbls>
            <c:dLbl><c:idx val="0"/>
              <c:tx><c:rich><a:bodyPr rot="-5400000" vert="horz" wrap="none"/><a:p><a:r><a:t>own</a:t></a:r></a:p></c:rich></c:tx>
              <c:txPr><a:bodyPr rot="0" vert="vert270" wrap="square"/><a:p/></c:txPr>
              <c:showVal val="1"/>
              <c:extLst><c:ext uri="x" xmlns:c15="{C15}">
                <c15:spPr><a:prstGeom prst="wedgeEllipseCallout"><a:avLst/></a:prstGeom></c15:spPr>
                <c15:layout><c:manualLayout><c:w val="0.25"/><c:h val="0.125"/></c:manualLayout></c15:layout>
              </c:ext></c:extLst>
            </c:dLbl>
            <c:txPr><a:bodyPr rot="-60000000" vert="wordArtVert" vertOverflow="overflow"/><a:p/></c:txPr>
            <c:showVal val="1"/>
            <c:extLst><c:ext uri="x" xmlns:c15="{C15}"><c15:spPr><a:prstGeom prst="wedgeRectCallout"/><a:noFill/></c15:spPr><c15:layout/></c:ext></c:extLst>
            </c:dLbls></c:ser></c:barChart></c:plotArea>{after}
            """)).ShouldNotBeNull();

        ChartSpace chart = Chart("<c:showDLblsOverMax val=\"0\"/>");
        DataLabels labels = chart.PlotArea.Plots[0].Series[0].Labels.ShouldNotBeNull();
        labels.Shape.ShouldBe("wedgeRectCallout");
        (labels.Size?.W, labels.Size?.H).ShouldBe((null, null));
        labels.Body.ShouldBe(new TextBody(null, "wordArtVert", NoWrap: false, "overflow"));
        DataLabels own = labels.Points.ShouldHaveSingleItem().Labels;
        own.Shape.ShouldBe("wedgeEllipseCallout");
        (own.Size.ShouldNotBeNull().W, own.Size.H).ShouldBe((0.25, 0.125));
        own.Body.ShouldBe(new TextBody(-90.0, "horz", NoWrap: true), "the text's own word goes before the properties'");

        chart.LabelsOverMax.ShouldBeFalse();
        Chart("<c:showDLblsOverMax/>").LabelsOverMax.ShouldBeTrue();
        Chart(string.Empty).LabelsOverMax.ShouldBeTrue();
    }

    /// <summary>
    /// §4.8: beside anything but a pie it is the labels' extension that asks for leader lines, while the element's own
    /// flag is 0; a run of nothing but a new line between two fields is a line's end.
    /// </summary>
    [Fact]
    public void Leader_lines_of_a_label_extension_and_a_run_of_one_new_line_are_read()
    {
        const string C15 = "http://schemas.microsoft.com/office/drawing/2012/chart";
        DataLabels labels = ChartRun.Model(Wrap($"""
            <c:plotArea><c:barChart><c:ser><c:dLbls>
            <c:dLbl><c:idx val="0"/><c:tx><c:rich><a:p><a:fld type="CELLRANGE"><a:t>[CELLRANGE]</a:t></a:fld><a:r><a:t>
            </a:t></a:r><a:fld type="VALUE"><a:t>[VALUE]</a:t></a:fld></a:p></c:rich></c:tx><c:showVal val="1"/></c:dLbl>
            <c:showVal val="1"/><c:showLeaderLines val="0"/>
            <c:extLst><c:ext uri="x" xmlns:c15="{C15}"><c15:showLeaderLines val="1"/><c15:leaderLines><c:spPr><a:ln w="9525"/></c:spPr></c15:leaderLines></c:ext></c:extLst>
            </c:dLbls></c:ser></c:barChart></c:plotArea>
            """)).ShouldNotBeNull().PlotArea.Plots[0].Series[0].Labels.ShouldNotBeNull();

        labels.ShowLeaderLines.ShouldBe(true);
        labels.LeaderLine.ShouldNotBeNull().WidthPt.ShouldBe(0.75);
        IReadOnlyList<ChartTextRun> runs = labels.Points.ShouldHaveSingleItem().Labels.Runs.ShouldNotBeNull();
        runs.Count.ShouldBe(3);
        runs[1].Text.Trim(' ').ShouldBe("\n");
    }

    /// <summary>§3.1: the colour of negative bars stands in the series' extension.</summary>
    [Fact]
    public void The_colour_of_negative_bars_is_read()
    {
        const string C14 = "http://schemas.microsoft.com/office/drawing/2007/8/2/chart";
        ChartSeries series = ChartRun.Model(Wrap($"""
            <c:plotArea><c:barChart><c:ser><c:invertIfNegative val="1"/><c:extLst><c:ext uri="x" xmlns:c14="{C14}">
            <c14:invertSolidFillFmt><c14:spPr><a:solidFill><a:srgbClr val="C04A2C"/></a:solidFill><a:ln><a:noFill/></a:ln></c14:spPr></c14:invertSolidFillFmt>
            </c:ext></c:extLst></c:ser></c:barChart></c:plotArea>
            """)).ShouldNotBeNull().PlotArea.Plots[0].Series[0];

        series.InvertIfNegative.ShouldBe(true);
        series.InvertFill.ShouldNotBeNull().Solid.ShouldBe(Rgba.FromRgb(0xC0, 0x4A, 0x2C));
        series.InvertLine.ShouldNotBeNull().NoLine.ShouldBeTrue();
    }

    /// <summary>§4.8: the texts "Value From Cells" takes its labels from stand in the series' extension.</summary>
    [Fact]
    public void The_cells_a_series_takes_its_labels_from_are_read()
    {
        const string C15 = "http://schemas.microsoft.com/office/drawing/2012/chart";
        ChartSeries series = ChartRun.Model(Wrap($"""
            <c:plotArea><c:barChart><c:ser><c:idx val="0"/><c:extLst><c:ext uri="x"><c15:datalabelsRange xmlns:c15="{C15}">
            <c15:f>Sheet1!$C$2:$C$4</c15:f><c15:dlblRangeCache><c:ptCount val="3"/><c:pt idx="0"><c:v>low</c:v></c:pt><c:pt idx="2"><c:v>high</c:v></c:pt></c15:dlblRangeCache>
            </c15:datalabelsRange></c:ext></c:extLst></c:ser></c:barChart></c:plotArea>
            """)).ShouldNotBeNull().PlotArea.Plots[0].Series[0];

        series.LabelRange.ShouldNotBeNull().Points.Select(static point => (point.Idx, point.Text)).ShouldBe([(0, "low"), (2, "high")]);
        (series.LabelRange.Reference, series.LabelRange.HasCache).ShouldBe(("Sheet1!$C$2:$C$4", true));
    }

    /// <summary>
    /// §4.8: a label can be linked to cells, and a field of its text can name one in the table of its extension, which the id
    /// of the field leads to, however it is written. Where the file holds no copy the cells are named all the same.
    /// </summary>
    [Fact]
    public void The_cells_of_a_linked_label_and_of_a_field_are_read()
    {
        const string C15 = "http://schemas.microsoft.com/office/drawing/2012/chart";
        static string Entry(string id, string cell, string cache) =>
            $"<c15:dlblFTEntry><c15:txfldGUID>{id}</c15:txfldGUID><c15:f>{cell}</c15:f>{cache}</c15:dlblFTEntry>";
        ChartSeries series = ChartRun.Model(Wrap($$"""
            <c:plotArea><c:barChart><c:ser><c:idx val="0"/><c:dLbls>
            <c:dLbl><c:idx val="0"/><c:tx><c:strRef><c:f>Data!$E$4</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>Feb 20 kg</c:v></c:pt></c:strCache></c:strRef></c:tx></c:dLbl>
            <c:dLbl><c:idx val="1"/><c:tx><c:strRef><c:f>Data!$E$5</c:f></c:strRef></c:tx></c:dLbl>
            <c:dLbl><c:idx val="2"/><c:tx><c:rich><a:p>
              <a:fld id="{aa}" type="CELLREF"><a:t>[CELLREF]</a:t></a:fld><a:fld id="{BB}" type="CELLREF"><a:t>[CELLREF]</a:t></a:fld>
              <a:fld id="{CC}" type="CELLREF"><a:t>[CELLREF]</a:t></a:fld><a:fld id="{AA}" type="VALUE"><a:t>[VALUE]</a:t></a:fld>
            </a:p></c:rich></c:tx><c:extLst><c:ext uri="x" xmlns:c15="{{C15}}"><c15:dlblFieldTable>
              {{Entry("{AA}", "Data!$D$4", """<c15:dlblFieldTableCache><c:ptCount val="1"/><c:pt idx="0"><c:v>15</c:v></c:pt></c15:dlblFieldTableCache>""")}}
              {{Entry("{BB}", "Data!$D$5", string.Empty)}}
            </c15:dlblFieldTable></c:ext></c:extLst></c:dLbl>
            </c:dLbls></c:ser></c:barChart></c:plotArea>
            """)).ShouldNotBeNull().PlotArea.Plots[0].Series[0];

        DataLabels labels = series.Labels.ShouldNotBeNull();
        labels.Requested.ShouldBeTrue("a link asks for a label, whatever the flags say");
        labels.Points.Select(static point => (point.Labels.Link?.Reference, point.Labels.Link?.HasCache, point.Labels.Link?.Joined(99)))
            .ShouldBe([("Data!$E$4", true, "Feb 20 kg"), ("Data!$E$5", false, string.Empty), (null, null, null)]);
        labels.Points[2].Labels.Runs.ShouldNotBeNull().Select(static run => (run.Field, run.Cells?.Reference, run.Cells?.Joined(99)))
            .ShouldBe([("CELLREF", "Data!$D$4", "15"), ("CELLREF", "Data!$D$5", string.Empty), ("CELLREF", null, null), ("VALUE", null, null)]);
    }

    /// <summary>
    /// §4.8: a new paragraph behind a field, and a line break, which is what Shift and Enter make of one, is an end of a line and
    /// not that field again (measured).
    /// </summary>
    [Theory]
    [InlineData("</a:p><a:p>")]
    [InlineData("<a:br/>")]
    public void A_line_break_behind_a_field_is_no_field(string lineBreak)
    {
        ChartSeries series = ChartRun.Model(Wrap($$"""
            <c:plotArea><c:barChart><c:ser><c:idx val="0"/><c:dLbls><c:dLbl><c:idx val="0"/><c:tx><c:rich>
            <a:p><a:fld id="{AA}" type="CELLREF"><a:rPr b="1"/><a:t>[CELLREF]</a:t></a:fld>{{lineBreak}}<a:fld type="VALUE"><a:t>[VALUE]</a:t></a:fld>{{lineBreak}}<a:r><a:t>reached</a:t></a:r></a:p>
            </c:rich></c:tx></c:dLbl></c:dLbls></c:ser></c:barChart></c:plotArea>
            """)).ShouldNotBeNull().PlotArea.Plots[0].Series[0];

        IReadOnlyList<ChartTextRun> runs = series.Labels.ShouldNotBeNull().Points.ShouldHaveSingleItem().Labels.Runs.ShouldNotBeNull();
        runs.Select(static run => (run.Text, run.Field, run.FieldId)).ShouldBe(
            [("[CELLREF]", "CELLREF", "{AA}"), ("\n", null, null), ("[VALUE]", "VALUE", null), ("\n", null, null), ("reached", null, null)]);
        runs[1].Props.ShouldBe(runs[0].Props, "a break is as high as what stands before it");
    }

    /// <summary>§5.2: what a date axis counts in, and what its major unit does; a word that is none of the three is the schema's days.</summary>
    [Fact]
    public void The_units_of_a_date_axis_are_read()
    {
        IReadOnlyList<ChartAxis> axes = ChartRun.Model(Wrap("""
            <c:plotArea>
            <c:dateAx><c:axId val="1"/><c:baseTimeUnit val="days"/><c:majorUnit val="3"/><c:majorTimeUnit val="months"/></c:dateAx>
            <c:dateAx><c:axId val="2"/><c:baseTimeUnit val="years"/><c:majorTimeUnit val="weeks"/></c:dateAx>
            <c:dateAx><c:axId val="3"/></c:dateAx>
            </c:plotArea>
            """)).ShouldNotBeNull().PlotArea.Axes;

        axes.Select(static axis => (axis.BaseTimeUnit, axis.MajorTimeUnit, axis.MajorUnit))
            .ShouldBe([(TimeUnit.Days, TimeUnit.Months, 3.0), (TimeUnit.Years, TimeUnit.Days, null), (null, null, null)]);
    }

    /// <summary>§3.1: a plot's <c>c:serLines</c> is kept with the line it states.</summary>
    [Fact]
    public void Series_lines_keep_their_own_line()
    {
        ChartPlot plot = ChartRun.Model(Wrap("""
            <c:plotArea><c:barChart><c:grouping val="stacked"/><c:serLines><c:spPr><a:ln w="12700"><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:ln></c:spPr></c:serLines></c:barChart></c:plotArea>
            """)).ShouldNotBeNull().PlotArea.Plots[0];

        plot.Decorations.ShouldBe(["serLines"]);
        LineStyle line = plot.SeriesLine.ShouldNotBeNull();
        (line.WidthPt, line.Color).ShouldBe((1.0, Rgba.FromRgb(0xFF_0000u)));
    }

    /// <summary>One model as a deep, order-sensitive string, for the determinism row.</summary>
    private static string Canonical(ChartSpace chart) =>
        System.Text.Json.JsonSerializer.Serialize(chart);

    /// <summary>A whole chart part around <paramref name="body"/>, with both namespaces declared.</summary>
    /// <remarks>
    /// The body may be a <c>c:chart</c> or the <c>c:plotArea</c> alone; the latter is wrapped in a
    /// chart so the rows read as the markup they are about rather than as three nested elements.
    /// </remarks>
    private static string Wrap(string body)
    {
        string content = body.Contains("<c:chart>", StringComparison.Ordinal)
            ? body
            : $"<c:chart>{body}</c:chart>";

        return $"""
            <c:chartSpace xmlns:c="{ChartParts.ChartNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}">{content}</c:chartSpace>
            """;
    }
}
