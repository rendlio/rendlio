using System.Text.RegularExpressions;
using System.Xml;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §12's detection table, row by row: the markup each row keys on, the markup each row must
/// <em>not</em> fire on, and the feature id each construct is recorded under.
/// </summary>
/// <remarks>
/// <para><b>The matrix is FS-05's own table, and it is checked against it.</b>
/// <see cref="The_matrix_covers_every_row_of_the_FS_detection_table"/> parses §12 out of the
/// normative document and holds the theory data below to it in both directions: a row added to §12
/// with no drive here fails, and a drive here whose feature id §12 does not list fails. Without
/// that, the matrix would be a transcription — the failure mode
/// <c>Rendlio.Ooxml.Tests.Fs01HonestFlaggingTests</c> discloses for §4.9's eight bullets and avoids
/// for §2.2's table by parsing it.</para>
/// <para><b>Every negative arm is driven too.</b> Five of §12's rows carry a condition — an
/// ancestor, an attribute value, a count — and a rule with a condition is only pinned when the case
/// it must ignore is measured as well: a detection that fired on everything would satisfy every
/// positive row in the table.</para>
/// </remarks>
public sealed class ChartPartsTests
{
    /// <summary>The committed package, for the boundary arms that need a real graph to reach.</summary>
    private const string Fixture = "CHT/detect-families";

    private const string Main = "input.xlsx";

    /// <summary>
    /// One row per FS-05 §12 construct: what to call it, the construct, the feature id §12's table
    /// gives it, and a chart part that carries it.
    /// </summary>
    public static TheoryData<string, ChartConstruct, string, string> Matrix => new()
    {
        {
            "barChart col + grouping clustered",
            ChartConstruct.ColumnClustered,
            Features.F_CHT_ColumnClustered,
            Plot("""<c:barChart><c:barDir val="col"/><c:grouping val="clustered"/></c:barChart>""")
        },
        {
            "barChart with no barDir and no grouping",
            ChartConstruct.ColumnClustered,
            Features.F_CHT_ColumnClustered,
            Plot("<c:barChart/>")
        },
        {
            "barChart bar",
            ChartConstruct.BarClustered,
            Features.F_CHT_BarClustered,
            Plot("""<c:barChart><c:barDir val="bar"/></c:barChart>""")
        },
        {
            "lineChart standard",
            ChartConstruct.Line,
            Features.F_CHT_Line,
            Plot("""<c:lineChart><c:grouping val="standard"/></c:lineChart>""")
        },
        { "pieChart", ChartConstruct.Pie, Features.F_CHT_Pie, Plot("<c:pieChart/>") },
        {
            "areaChart standard",
            ChartConstruct.Area,
            Features.F_CHT_Area,
            Plot("""<c:areaChart><c:grouping val="standard"/></c:areaChart>""")
        },
        { "scatterChart", ChartConstruct.Scatter, Features.F_CHT_Scatter, Plot("<c:scatterChart/>") },
        {
            "barChart with grouping stacked",
            ChartConstruct.Stacked,
            Features.F_CHT_Stacked,
            Plot("""<c:barChart><c:barDir val="col"/><c:grouping val="stacked"/></c:barChart>""")
        },
        {
            "lineChart with grouping percentStacked",
            ChartConstruct.Stacked,
            Features.F_CHT_Stacked,
            Plot("""<c:lineChart><c:grouping val="percentStacked"/></c:lineChart>""")
        },
        { "doughnutChart", ChartConstruct.Other, Features.F_CHT_Other, Plot("<c:doughnutChart/>") },
        { "bar3DChart", ChartConstruct.Other, Features.F_CHT_Other, Plot("<c:bar3DChart/>") },
        {
            "bar3DChart with grouping stacked",
            ChartConstruct.Stacked,
            Features.F_CHT_Stacked,
            Plot("""<c:bar3DChart><c:barDir val="col"/><c:grouping val="stacked"/></c:bar3DChart>""")
        },
        {
            "area3DChart with grouping percentStacked",
            ChartConstruct.Stacked,
            Features.F_CHT_Stacked,
            Plot("""<c:area3DChart><c:grouping val="percentStacked"/></c:area3DChart>""")
        },
        {
            "area3DChart with grouping percentStacked, which is another family as well",
            ChartConstruct.Other,
            Features.F_CHT_Other,
            Plot("""<c:area3DChart><c:grouping val="percentStacked"/></c:area3DChart>""")
        },
        { "valAx", ChartConstruct.AxisValue, Features.F_CHT_AxisValue, Plot("<c:valAx/>") },
        { "catAx", ChartConstruct.AxisCategory, Features.F_CHT_AxisCategory, Plot("<c:catAx/>") },
        { "dateAx", ChartConstruct.DateAxis, Features.F_CHT_DateAxis, Plot("<c:dateAx/>") },
        {
            "three axis elements in one plotArea",
            ChartConstruct.SecondaryAxis,
            Features.F_CHT_SecondaryAxis,
            Plot("<c:catAx/><c:valAx/><c:valAx/>")
        },
        {
            "majorGridlines",
            ChartConstruct.Gridlines,
            Features.F_CHT_Gridlines,
            Plot("<c:valAx><c:majorGridlines/></c:valAx>")
        },
        {
            "legend",
            ChartConstruct.Legend,
            Features.F_CHT_Legend,
            Chart("""<c:plotArea><c:layout/></c:plotArea><c:legend><c:legendPos val="r"/></c:legend>""")
        },
        { "title", ChartConstruct.Title, Features.F_CHT_Title, Chart("<c:title/><c:plotArea/>") },
        {
            "axis title",
            ChartConstruct.Title,
            Features.F_CHT_Title,
            Plot("<c:valAx><c:title/></c:valAx>")
        },
        {
            "symbol other than none",
            ChartConstruct.Markers,
            Features.F_CHT_Markers,
            Plot("""<c:lineChart><c:ser><c:marker><c:symbol val="circle"/></c:marker></c:ser></c:lineChart>""")
        },
        {
            "numFmt inside a value axis",
            ChartConstruct.AxisNumberFormat,
            Features.F_CHT_AxisNumfmt,
            Plot("""<c:valAx><c:numFmt formatCode="#,##0" sourceLinked="0"/></c:valAx>""")
        },
        {
            "numFmt inside a date axis",
            ChartConstruct.AxisNumberFormat,
            Features.F_CHT_AxisNumfmt,
            Plot("""<c:dateAx><c:numFmt formatCode="yyyy" sourceLinked="0"/></c:dateAx>""")
        },
        {
            // §12's row names all three axis elements as parents, and `AxisElements` is the only
            // reader of the set — the c:valAx and c:dateAx arms above go through their own switch
            // cases, so dropping `catAx` from the set reddens nothing without this row.
            "numFmt inside a category axis",
            ChartConstruct.AxisNumberFormat,
            Features.F_CHT_AxisNumfmt,
            Plot("""<c:catAx><c:numFmt formatCode="mmm" sourceLinked="0"/></c:catAx>""")
        },
        {
            "ser",
            ChartConstruct.SeriesColors,
            Features.F_CHT_SeriesColors,
            Plot("<c:pieChart><c:ser/></c:pieChart>")
        },
        {
            "smooth set",
            ChartConstruct.Smooth,
            Features.F_CHT_Smooth,
            Plot("""<c:lineChart><c:ser><c:smooth val="1"/></c:ser></c:lineChart>""")
        },
        {
            "no smooth on a line series",
            ChartConstruct.Smooth,
            Features.F_CHT_Smooth,
            Plot("<c:lineChart><c:ser/></c:lineChart>")
        },
        {
            "no smooth on a scatter series beside one that says no",
            ChartConstruct.Smooth,
            Features.F_CHT_Smooth,
            Plot("""<c:scatterChart><c:ser><c:smooth val="0"/></c:ser><c:ser><c:idx val="1"/></c:ser></c:scatterChart>""")
        },
        {
            "smooth without a value",
            ChartConstruct.Smooth,
            Features.F_CHT_Smooth,
            Plot("<c:lineChart><c:ser><c:smooth/></c:ser></c:lineChart>")
        },
        {
            "the plot's own smooth without a value",
            ChartConstruct.Smooth,
            Features.F_CHT_Smooth,
            Plot("<c:lineChart><c:ser/><c:smooth/></c:lineChart>")
        },
        {
            "a second plot's series, where the first plot says no",
            ChartConstruct.Smooth,
            Features.F_CHT_Smooth,
            Plot("""<c:lineChart><c:ser/><c:smooth val="0"/></c:lineChart><c:lineChart><c:ser/></c:lineChart>""")
        },
        {
            "no smooth on a line series beside a filtered one that says no",
            ChartConstruct.Smooth,
            Features.F_CHT_Smooth,
            Plot("""<c:lineChart><c:ser/><c:extLst><c:ext uri="x"><c15:filteredLineSeries xmlns:c15="http://schemas.microsoft.com/office/drawing/2012/chart"><c15:ser><c:smooth val="0"/></c15:ser></c15:filteredLineSeries></c:ext></c:extLst></c:lineChart>""")
        },
        {
            "manualLayout under plotArea/layout",
            ChartConstruct.ManualLayout,
            Features.F_CHT_ManualLayout,
            Chart("""<c:plotArea><c:layout><c:manualLayout><c:x val="0.1"/></c:manualLayout></c:layout></c:plotArea>""")
        },
        {
            "dLbls with no delete",
            ChartConstruct.DataLabels,
            Features.F_CHT_DataLabels,
            Plot("""<c:pieChart><c:dLbls><c:showVal val="1"/></c:dLbls></c:pieChart>""")
        },
        {
            "empty dLbls",
            ChartConstruct.DataLabels,
            Features.F_CHT_DataLabels,
            Plot("<c:pieChart><c:dLbls/></c:pieChart>")
        },
        {
            "dLbls whose one point asks",
            ChartConstruct.DataLabels,
            Features.F_CHT_DataLabels,
            Plot("""<c:pieChart><c:dLbls><c:dLbl><c:idx val="0"/><c:showPercent val="1"/></c:dLbl><c:showLegendKey val="0"/><c:showVal val="0"/><c:showCatName val="0"/><c:showSerName val="0"/><c:showPercent val="0"/><c:showBubbleSize val="0"/></c:dLbls></c:pieChart>""")
        },
        {
            "dLbls with labels from cells",
            ChartConstruct.DataLabels,
            Features.F_CHT_DataLabels,
            Plot("""<c:pieChart><c:dLbls><c:showLegendKey val="0"/><c:showVal val="0"/><c:showCatName val="0"/><c:showSerName val="0"/><c:showPercent val="0"/><c:showBubbleSize val="0"/><c:extLst><c:ext uri="x"><c15:showDataLabelsRange xmlns:c15="http://schemas.microsoft.com/office/drawing/2012/chart" val="1"/></c:ext></c:extLst></c:dLbls></c:pieChart>""")
        },
        {
            "dLbls with the size of a bubble",
            ChartConstruct.DataLabels,
            Features.F_CHT_DataLabels,
            Plot("""<c:bubbleChart><c:ser><c:dLbls><c:showLegendKey val="0"/><c:showVal val="0"/><c:showCatName val="0"/><c:showSerName val="0"/><c:showPercent val="0"/><c:showBubbleSize val="1"/></c:dLbls></c:ser></c:bubbleChart>""")
        },
        {
            "dLbls with the size of one bubble",
            ChartConstruct.DataLabels,
            Features.F_CHT_DataLabels,
            Plot("""<c:bubbleChart><c:ser><c:dLbls><c:dLbl><c:idx val="0"/><c:showLegendKey val="0"/><c:showVal val="0"/><c:showCatName val="0"/><c:showSerName val="0"/><c:showPercent val="0"/><c:showBubbleSize val="1"/></c:dLbl><c:showLegendKey val="0"/><c:showVal val="0"/><c:showCatName val="0"/><c:showSerName val="0"/><c:showPercent val="0"/><c:showBubbleSize val="0"/></c:dLbls></c:ser></c:bubbleChart>""")
        },
        {
            "a plot's dLbls for the one series that has none",
            ChartConstruct.DataLabels,
            Features.F_CHT_DataLabels,
            Plot("""<c:barChart><c:ser><c:dLbls><c:delete val="1"/></c:dLbls></c:ser><c:ser/><c:dLbls><c:showVal val="1"/></c:dLbls></c:barChart>""")
        },
        {
            "a second plot's dLbls, where the series of the first have their own",
            ChartConstruct.DataLabels,
            Features.F_CHT_DataLabels,
            Plot("""<c:barChart><c:ser><c:dLbls/></c:ser></c:barChart><c:lineChart><c:ser/><c:dLbls><c:showVal val="1"/></c:dLbls></c:lineChart>""")
        },
        {
            "a doughnut's dLbls behind a pie whose series have their own",
            ChartConstruct.DataLabels,
            Features.F_CHT_DataLabels,
            Plot("""<c:pieChart><c:ser><c:dLbls/></c:ser></c:pieChart><c:doughnutChart><c:ser/><c:ser><c:dLbls/></c:ser><c:dLbls><c:showVal val="1"/></c:dLbls></c:doughnutChart>""")
        },
        {
            "what stands behind a dLbls",
            ChartConstruct.PieExplosion,
            Features.F_CHT_PieExplosion,
            Plot("""<c:pieChart><c:ser><c:dLbls/><c:explosion val="25"/></c:ser></c:pieChart>""")
        },
        {
            "explosion above zero",
            ChartConstruct.PieExplosion,
            Features.F_CHT_PieExplosion,
            Plot("""<c:pieChart><c:ser><c:explosion val="25"/></c:ser></c:pieChart>""")
        },
    };

    /// <summary>
    /// One row per condition §12 attaches to a rule: markup that looks like the row and is not
    /// detected — because the condition excludes it, or (the marker row) because the pass does not
    /// key on that arm of the row yet.
    /// </summary>
    public static TheoryData<string, ChartConstruct, string> NegativeArms => new()
    {
        {
            "a symbol of none draws no marker",
            ChartConstruct.Markers,
            Plot("""<c:lineChart><c:ser><c:marker><c:symbol val="none"/></c:marker></c:ser></c:lineChart>""")
        },
        {
            "a marker with no symbol is §12's measured second arm, which the pass does not key on yet",
            ChartConstruct.Markers,
            Plot("""<c:lineChart><c:marker val="1"/><c:ser><c:marker/></c:ser></c:lineChart>""")
        },
        {
            "a numFmt inside a dLbls is a label format, not an axis format",
            ChartConstruct.AxisNumberFormat,
            Plot("""<c:pieChart><c:dLbls><c:numFmt formatCode="0.0%" sourceLinked="0"/></c:dLbls></c:pieChart>""")
        },
        {
            "a numFmt inside a ser is not an axis format either",
            ChartConstruct.AxisNumberFormat,
            Plot("""<c:pieChart><c:ser><c:numFmt formatCode="0" sourceLinked="0"/></c:ser></c:pieChart>""")
        },
        {
            "a title's manualLayout is not the plot area's",
            ChartConstruct.ManualLayout,
            Chart("""<c:title><c:layout><c:manualLayout><c:x val="0.1"/></c:manualLayout></c:layout></c:title><c:plotArea><c:layout/></c:plotArea>""")
        },
        {
            "an axis title's manualLayout is not the plot area's, though it sits inside it",
            ChartConstruct.ManualLayout,
            Plot("""<c:valAx><c:title><c:layout><c:manualLayout><c:x val="0.1"/></c:manualLayout></c:layout></c:title></c:valAx>""")
        },
        {
            "a legend's manualLayout is not the plot area's",
            ChartConstruct.ManualLayout,
            Chart("""<c:plotArea><c:layout/></c:plotArea><c:legend><c:layout><c:manualLayout><c:x val="0.1"/></c:manualLayout></c:layout></c:legend>""")
        },
        {
            "a dLbls deleted by its own direct child is not a request for labels",
            ChartConstruct.DataLabels,
            Plot("""<c:pieChart><c:dLbls><c:delete val="1"/></c:dLbls></c:pieChart>""")
        },
        {
            "a smooth of zero is not a smoothed line",
            ChartConstruct.Smooth,
            Plot("""<c:lineChart><c:ser><c:smooth val="0"/></c:ser></c:lineChart>""")
        },
        {
            "a smooth scatterStyle decides nothing where the series says no",
            ChartConstruct.Smooth,
            Plot("""<c:scatterChart><c:scatterStyle val="smoothMarker"/><c:ser><c:smooth val="0"/></c:ser></c:scatterChart>""")
        },
        {
            "a line chart that says no for the series that say nothing",
            ChartConstruct.Smooth,
            Plot("""<c:lineChart><c:ser/><c:smooth val="0"/></c:lineChart>""")
        },
        {
            "a column series has no curve to leave out, and a straight line beside it is none",
            ChartConstruct.Smooth,
            Plot("""<c:barChart><c:ser/></c:barChart><c:lineChart><c:ser><c:smooth val="0"/></c:ser></c:lineChart>""")
        },
        {
            "the dLbls Excel saves with every chart asks for nothing",
            ChartConstruct.DataLabels,
            Plot("""<c:barChart><c:dLbls><c:showLegendKey val="0"/><c:showVal val="0"/><c:showCatName val="0"/><c:showSerName val="0"/><c:showPercent val="0"/><c:showBubbleSize val="0"/></c:dLbls></c:barChart>""")
        },
        {
            "a deleted dLbls asks for nothing, whatever its flags say",
            ChartConstruct.DataLabels,
            Plot("""<c:pieChart><c:dLbls><c:delete val="1"/><c:showVal val="1"/></c:dLbls></c:pieChart>""")
        },
        {
            "the size of a bubble is no label beside columns",
            ChartConstruct.DataLabels,
            Plot("""<c:barChart><c:dLbls><c:showLegendKey val="0"/><c:showVal val="0"/><c:showCatName val="0"/><c:showSerName val="0"/><c:showPercent val="0"/><c:showBubbleSize val="1"/></c:dLbls></c:barChart>""")
        },
        {
            "the size of a bubble is no label of a doughnut",
            ChartConstruct.DataLabels,
            Plot("""<c:doughnutChart><c:dLbls><c:showLegendKey val="0"/><c:showVal val="0"/><c:showCatName val="0"/><c:showSerName val="0"/><c:showPercent val="0"/><c:showBubbleSize val="1"/></c:dLbls></c:doughnutChart>""")
        },
        {
            "a plot's dLbls where every series says no",
            ChartConstruct.DataLabels,
            Plot("""<c:barChart><c:ser><c:dLbls><c:delete val="1"/></c:dLbls></c:ser><c:ser><c:dLbls><c:showLegendKey val="0"/><c:showVal val="0"/><c:showCatName val="0"/><c:showSerName val="0"/><c:showPercent val="0"/><c:showBubbleSize val="0"/></c:dLbls></c:ser><c:dLbls><c:showVal val="1"/></c:dLbls></c:barChart>""")
        },
        {
            "the dLbls of a series Excel filters out",
            ChartConstruct.DataLabels,
            Plot("""<c:barChart><c:ser/><c:extLst><c:ext uri="x"><c15:filteredBarSeries xmlns:c15="http://schemas.microsoft.com/office/drawing/2012/chart"><c15:ser><c:dLbls><c:showVal val="1"/></c:dLbls></c15:ser></c15:filteredBarSeries></c:ext></c:extLst></c:barChart>""")
        },
        {
            "a deleted dLbls of a bubble chart asks for no size either",
            ChartConstruct.DataLabels,
            Plot("""<c:bubbleChart><c:dLbls><c:delete val="1"/><c:showBubbleSize val="1"/></c:dLbls></c:bubbleChart>""")
        },
        {
            "an explosion of zero is not an explosion",
            ChartConstruct.PieExplosion,
            Plot("""<c:pieChart><c:ser><c:explosion val="0"/></c:ser></c:pieChart>""")
        },
        {
            "a scatter chart's two value axes are its primary pair",
            ChartConstruct.SecondaryAxis,
            Plot("<c:scatterChart/><c:valAx/><c:valAx/>")
        },
        {
            "a category and a value axis are the primary pair",
            ChartConstruct.SecondaryAxis,
            Plot("<c:catAx/><c:valAx/>")
        },
        {
            "an axis deleted with c:delete keeps its scale, so its dLbls sibling stays a request",
            ChartConstruct.DataLabels,
            Plot("""<c:valAx><c:delete val="1"/></c:valAx>""")
        },
        {
            "a per-point delete inside a dLbl leaves nothing to detect on its own",
            ChartConstruct.Markers,
            Plot("""<c:pieChart><c:dLbls><c:dLbl><c:idx val="0"/><c:delete val="1"/></c:dLbl><c:showVal val="1"/></c:dLbls></c:pieChart>""")
        },
        {
            "DrawingML inside a chart part decides nothing",
            ChartConstruct.Title,
            Plot("""<c:pieChart><c:ser><c:spPr><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></c:spPr></c:ser></c:pieChart>""")
        },
    };

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Every_row_of_the_detection_table_is_found_and_recorded_under_its_own_id(
        string label,
        ChartConstruct construct,
        string featureId,
        string body)
    {
        ChartDetection detection = ChartRun.Detect(body);

        detection.Failure.ShouldBeNull(label);
        detection.Constructs.ShouldContain(construct, label);

        // And the construct reaches the report under the id §12's table gives it — driven one
        // construct at a time, because over a whole package only the union of the ids is
        // observable and a union cannot see two arms whose ids were swapped.
        var builder = new ReportBuilder(ChartRun.Messages);
        ChartParts.Add(
            builder,
            ReportLocation.ForObject(null, "xl/charts/chart1.xml"),
            construct,
            FeatureStatus.Unsupported,
            ChartParts.NotRenderedDetail);

        FeatureEntry entry = builder.Build(Envelope()).Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(featureId, label);

        // RUBRIC §8, spelled: an entry, a status that is not `rendered`, and a count that says the
        // construct was really there.
        entry.Status.ShouldBe(FeatureStatus.Unsupported, label);
        entry.Count.ShouldBeGreaterThanOrEqualTo(1, label);
        entry.Locations.ShouldNotBeEmpty(label);
        entry.Detail.ShouldNotBeNullOrWhiteSpace(label);
    }

    [Theory]
    [MemberData(nameof(NegativeArms))]
    public void Markup_a_condition_excludes_is_not_detected(string label, ChartConstruct construct, string body)
    {
        ChartDetection detection = ChartRun.Detect(body);

        detection.Failure.ShouldBeNull(label);
        detection.Constructs.ShouldNotContain(construct, label);
    }

    /// <summary>
    /// §4.9: a series that states no <c>c:smooth</c> is straight in a workbook Excel 2007 saved last and a
    /// curve in any other, a <c>c:dLbls</c> without a flag shows nothing there and everything in any other, and
    /// the pass names what is drawn.
    /// </summary>
    [Theory]
    [InlineData("""<fileVersion appName="xl" lastEdited="4"/>""", false)]
    [InlineData("""<fileVersion appName="xl" lastEdited="7"/>""", true)]
    [InlineData("", true)]
    public void What_a_series_leaves_unsaid_goes_by_who_saved_the_workbook(string fileVersion, bool said)
    {
        CompatibilityReport report = ChartRun.PackageReport(fileVersion, Plot("<c:lineChart><c:ser><c:dLbls/></c:ser></c:lineChart>"));

        report.Features.ShouldContain(static entry => entry.Id == Features.F_CHT_Line);
        report.Features.Any(static entry => entry.Id == Features.F_CHT_Smooth).ShouldBe(said);
        report.Features.Any(static entry => entry.Id == Features.F_CHT_DataLabels).ShouldBe(said);
    }

    /// <summary>Who saved the workbook is asked before the workbook part is read for itself, and that read says what is wrong with it.</summary>
    [Theory]
    [InlineData("<fileVersion")]
    [InlineData(null)]
    public void A_workbook_part_that_cannot_be_read_costs_no_chart_its_row(string? workbook) =>
        ChartRun.PackageReport(workbook ?? $"""<fileVersion appName="{new string('x', 40_000)}"/>""", Plot("<c:lineChart><c:ser/></c:lineChart>"))
            .Warnings.Select(static warning => warning.Code)
            .ShouldBe([ChartWarnings.ChartNotRendered]);

    [Fact]
    public void The_matrix_covers_every_row_of_the_FS_detection_table()
    {
        // The completeness half, in both directions. §12's table is read out of the normative
        // document, so a row added there without a drive here fails and a drive here whose id §12
        // does not list fails.
        IReadOnlyList<string> published = TableFeatureIds();

        published.Count.ShouldBeGreaterThanOrEqualTo(20, "the §12 table parser matched almost nothing");
        published.ShouldContain(Features.F_CHT_Pie);
        published.ShouldContain(Features.F_CHT_SecondaryAxis);

        IReadOnlyList<string> driven =
            [.. Matrix.Select(static row => (string)row[2]!).Distinct(StringComparer.Ordinal)];

        driven.Order(StringComparer.Ordinal)
            .ShouldBe(published.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_declared_construct_has_a_row_and_a_distinct_id()
    {
        // The enum is the pass's vocabulary and the switch in ChartParts.Add is its mapping. A
        // member with no drive above would be a construct §12 declares and nothing measures; two
        // members sharing an id would be a report that cannot tell them apart.
        ChartConstruct[] declared = Enum.GetValues<ChartConstruct>();

        foreach (ChartConstruct construct in declared)
        {
            Matrix.Select(static row => (ChartConstruct)row[1]!)
                .ShouldContain(construct, construct.ToString());
        }

        var ids = new List<string>();
        foreach (ChartConstruct construct in declared)
        {
            var builder = new ReportBuilder(ChartRun.Messages);
            ChartParts.Add(
                builder,
                ReportLocation.ForObject(null, "xl/charts/chart1.xml"),
                construct,
                FeatureStatus.Unsupported,
                ChartParts.NotRenderedDetail);
            ids.Add(builder.Build(Envelope()).Features.ShouldHaveSingleItem().Id);
        }

        ids.Distinct(StringComparer.Ordinal).Count().ShouldBe(declared.Length);
    }

    [Fact]
    public void A_construct_the_switch_does_not_know_is_refused_rather_than_dropped()
    {
        // The `default:` arm. A construct the pass found and the report silently dropped is exactly
        // the silence FS-00 §7 forbids, so the arm throws — and this is what proves it does, since
        // no declared member can reach it.
        var builder = new ReportBuilder(ChartRun.Messages);

        Should.Throw<ArgumentOutOfRangeException>(() => ChartParts.Add(
                builder,
                ReportLocation.ForObject(null, "xl/charts/chart1.xml"),
                (ChartConstruct)9999,
                FeatureStatus.Unsupported,
                ChartParts.NotRenderedDetail))
            .ParamName.ShouldBe("construct");
    }

    [Fact]
    public void A_root_outside_ChartML_is_the_other_families_row_and_stops_the_pass()
    {
        // FS-05 §1's chartEx row, reached without naming the chartex URI. That stays deliberate now
        // that the URI is written down —
        // `http://schemas.microsoft.com/office/2014/relationships/chartEx`, identical across all six
        // chartEx kinds Excel offers (the unpublished oracle-probe record FS-05-open-1-13 §13), stated by
        // FS-01 §2.1 and committed as `CHT/chartex` — because deciding from "the root is not
        // ChartML" generalises to any later dialect, where a namespace test would need a new branch
        // for each. The `c:pieChart` buried inside is deliberate too: a pass that kept walking a
        // dialect it does not read would report a pie chart that is not there.
        ChartDetection detection = ChartRun.Detect(
            """<cx:chartSpace xmlns:cx="urn:rendlio-tests:chart-dialect" xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><cx:chart><c:pieChart/></cx:chart></cx:chartSpace>""");

        detection.Constructs.ShouldBe([ChartConstruct.Other]);
        detection.Types.ShouldBe(["chartSpace"]);
        detection.Failure.ShouldBeNull();
    }

    [Fact]
    public void A_malformed_part_reports_its_position_and_keeps_what_it_had_already_read()
    {
        // FS-05 §12: W4020's detail is a position, and the constructs found before it still stand
        // because they were in the file. A pass that threw the partial result away would report a
        // chart with a pie plot as a chart with nothing in it.
        ChartDetection detection = ChartRun.Detect(
            """<c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart><c:plotArea><c:pieChart/><c:barChart>""");

        detection.Failure.ShouldNotBeNull();
        detection.Failure.ShouldStartWith("not well-formed XML at line ");
        detection.Constructs.ShouldContain(ChartConstruct.Pie);

        // Never the parser's own words: XmlException.Message is localised from .NET's resources and
        // can quote the offending markup, which FS-09 §5 forbids a detail from carrying.
        detection.Failure.ShouldNotContain("barChart");
    }

    [Fact]
    public void The_types_a_warning_names_are_the_chart_type_children_in_document_order()
    {
        ChartDetection detection = ChartRun.Detect(
            Plot("<c:barChart/><c:lineChart/><c:doughnutChart/><c:barChart/>"));

        // Distinct, in document order — the second barChart is the same plot family and not a
        // second sentence.
        detection.Types.ShouldBe(["barChart", "lineChart", "doughnutChart"]);
        detection.TypeList.ShouldBe("barChart, lineChart, doughnutChart");
    }

    [Fact]
    public void In_a_combo_plot_each_family_is_decided_from_its_own_direction_and_grouping()
    {
        // §12 settles a chart type's family at that element's END, from `c:barDir` and `c:grouping`
        // children the pass saw while it was open — so the two fields have to be cleared when the
        // NEXT one opens. A combo plot area is where that matters and it is not hypothetical:
        // chart7 of the fixture is a real combo (area on one axis pair, line on a second), and
        // FS-05's scope table gives stacked a row of its own rather than a variant of the clustered
        // row, so a leak does not merely mislabel — it drops a §12 row from the report.
        //
        // Two arms, one per field, each with the other absent — otherwise one leaked field would
        // mask the other and a single assertion could not say which had leaked.
        //
        // Each field is cleared at TWO sites, `Open`'s and `Finish`'s, and they are redundant: with
        // either one alone the arms below stay green, because a plot that closes normally is
        // finished before the next one opens. Measured, both ways round — removing both
        // `_barDirection = null` reds this test and nothing else (76 of 77 still pass), and so does
        // removing both `_grouping = null`. So the arms are not vacuous and they are the only thing
        // standing on the behaviour; what they do not do is pin either site on its own.

        // `c:barDir` alone. Second plot has neither child: §3.1's "col or absent" row, which is
        // column-clustered. Leak the direction and the second plot is bar-clustered too, and
        // F-CHT-column-clustered is never reported for a package that carries one.
        ChartRun.Detect(Plot("""<c:barChart><c:barDir val="bar"/></c:barChart><c:barChart/>"""))
            .Constructs
            .ShouldBe([ChartConstruct.ColumnClustered, ChartConstruct.BarClustered]);

        // `c:grouping` alone. Leak it and the second plot is stacked as well — the M6 row standing
        // in for an M1S one, which is the direction that hides a family rather than inventing one.
        ChartRun.Detect(
                Plot("""<c:barChart><c:grouping val="stacked"/></c:barChart><c:barChart><c:barDir val="col"/></c:barChart>"""))
            .Constructs
            .ShouldBe([ChartConstruct.ColumnClustered, ChartConstruct.Stacked]);
    }

    [Fact]
    public void A_chart_part_with_nothing_recognised_is_still_named_and_still_reported()
    {
        // §12: a part reached by a `chart` relationship is reported even when the pass recognises
        // nothing in it, because something was going to be drawn in that frame and nothing is.
        ChartDetection detection = ChartRun.Detect(
            """<c:chartSpace xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:chart><c:plotArea><c:layout/></c:plotArea></c:chart></c:chartSpace>""");

        detection.Constructs.ShouldBeEmpty();
        detection.Types.ShouldBeEmpty();
        detection.TypeList.ShouldBe(ChartParts.UnknownType);
        ChartParts.UnknownType.ShouldBe("unknown");
    }

    [Fact]
    public void The_constructs_come_back_in_enum_order_however_the_part_is_written()
    {
        // FS-00 §3 R4: two orderings of the same constructs produce the same list, so the report a
        // chart yields does not depend on the order its author wrote the elements in.
        ChartDetection first = ChartRun.Detect(
            Plot("""<c:pieChart><c:ser/></c:pieChart><c:valAx><c:majorGridlines/></c:valAx>"""));
        ChartDetection second = ChartRun.Detect(
            Plot("""<c:valAx><c:majorGridlines/></c:valAx><c:pieChart><c:ser/></c:pieChart>"""));

        first.Constructs.ShouldBe(second.Constructs);
        first.Constructs.ShouldBe(
        [
            ChartConstruct.Pie,
            ChartConstruct.AxisValue,
            ChartConstruct.Gridlines,
            ChartConstruct.SeriesColors,
        ]);
    }

    /// <summary>
    /// A chart is <c>skipped</c> when every sheet it stands on was left out, and missing as soon as one of
    /// them prints (FS-05 §12).
    /// </summary>
    /// <remarks>
    /// The first chart is on a drawing that both sheets share, the second on a drawing of the second sheet
    /// alone, the third on both drawings. The fourth hangs on the second sheet without a drawing, so nothing
    /// says that it stands there, and it is never called left out.
    /// </remarks>
    [Theory]
    [InlineData("", "")]
    [InlineData("1", "")]
    [InlineData("2", "2")]
    [InlineData("1 2", "1 2 3")]
    public void A_chart_is_left_out_only_with_every_sheet_it_stands_on(string leftOut, string skipped)
    {
        CompatibilityReport report = ChartRun.LeftOut(
            Names(leftOut, "xl/worksheets/sheet").ToHashSet(StringComparer.Ordinal),
            Package(
                [("rId1", "drawing", "../drawings/drawing1.xml")],
                [
                    ("rId1", "drawing", "../drawings/drawing1.xml"),
                    ("rId2", "drawing", "../drawings/drawing2.xml"),
                    ("rId3", "chart", "../charts/chart4.xml"),
                ],
                [("rId1", "chart", "../charts/chart1.xml"), ("rId2", "chart", "../charts/chart3.xml")],
                [("rId1", "chart", "../charts/chart2.xml"), ("rId2", "chart", "../charts/chart3.xml")])).Report;

        string[] expected = Names(skipped, "xl/charts/chart");
        Of(FeatureStatus.Skipped).ShouldBe(expected, ignoreOrder: true);
        Of(FeatureStatus.Unsupported).ShouldBe(Names("1 2 3 4", "xl/charts/chart").Except(expected), ignoreOrder: true);

        string[] Of(FeatureStatus status) =>
        [
            .. report.Features
                .Where(entry => entry.Id == Features.F_CHT_Pie && entry.Status == status)
                .SelectMany(static entry => entry.Locations)
                .Select(static location => location.ObjectId!),
        ];

        static string[] Names(string numbers, string before) =>
            [.. numbers.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(number => $"{before}{number}.xml")];
    }

    /// <summary>
    /// A file of twenty kilobytes can name one drawing thousands of times, and one chart on it as often.
    /// The stage reads each list by itself: the pairs of the two would be nine million here, and took
    /// gigabytes for a file of 119 KB.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_drawing_and_a_chart_named_thousands_of_times_cost_no_pairs(bool leftOut)
    {
        const int Times = 3_000;
        (string Name, string Content)[] parts = Package(
            Repeated("drawing", "../drawings/drawing1.xml"),
            [],
            Repeated("chart", "../charts/chart1.xml"),
            []);

        (CompatibilityReport report, long allocated) = ChartRun.LeftOut(
            leftOut ? new HashSet<string>(StringComparer.Ordinal) { "xl/worksheets/sheet1.xml" } : [],
            parts);

        allocated.ShouldBeLessThan(4_000_000);
        FeatureEntry entry = report.Features.Where(static entry => entry.Id == Features.F_CHT_Pie).ShouldHaveSingleItem();
        entry.Count.ShouldBe(1);
        entry.Status.ShouldBe(leftOut ? FeatureStatus.Skipped : FeatureStatus.Unsupported);

        static (string Id, string Kind, string Target)[] Repeated(string kind, string target) =>
            [.. Enumerable.Range(1, Times).Select(number => ($"rId{number}", kind, target))];
    }

    [Fact]
    public void The_arguments_are_checked_at_the_boundary()
    {
        var builder = new ReportBuilder(ChartRun.Messages);

        // One arm per parameter, each with the other three real, and the ParamName asserted. Four
        // nulls in one call only ever proves the FIRST guard fires: `package` throws and the other
        // three are never reached, so they could be missing entirely and this test would pass.
        // `MediaPartsTests` splits its two guards for the same reason.
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(RepoPaths.FixtureFile(Fixture, Main), governor);
        var graph = OpcPartGraph.Build(package, governor, builder);

        using var bytes = new MemoryStream("<a/>"u8.ToArray());
        using XmlReader reader = GuardedXml.CreateReader(bytes, governor, "xl/charts/chart1.xml");
        Should.Throw<ArgumentNullException>(() => ChartParts.Detect(null!, governor))
            .ParamName.ShouldBe("reader");
        Should.Throw<ArgumentNullException>(() => ChartParts.Detect(reader, null!))
            .ParamName.ShouldBe("governor");

        Should.Throw<ArgumentNullException>(() => ChartParts.Report(null!, graph, governor, builder))
            .ParamName.ShouldBe("package");
        Should.Throw<ArgumentNullException>(() => ChartParts.Report(package, null!, governor, builder))
            .ParamName.ShouldBe("graph");
        Should.Throw<ArgumentNullException>(() => ChartParts.Report(package, graph, null!, builder))
            .ParamName.ShouldBe("governor");
        Should.Throw<ArgumentNullException>(() => ChartParts.Report(package, graph, governor, null!))
            .ParamName.ShouldBe("report");
    }

    /// <summary>Two sheets, two drawings and four pie charts, with the relationships a test gives them.</summary>
    private static (string Name, string Content)[] Package(
        (string Id, string Kind, string Target)[] sheet1,
        (string Id, string Kind, string Target)[] sheet2,
        (string Id, string Kind, string Target)[] drawing1,
        (string Id, string Kind, string Target)[] drawing2)
    {
        const string Sheet = """<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData/></worksheet>""";
        return
        [
            ("[Content_Types].xml", """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/></Types>"""),
            ("_rels/.rels", ChartRun.Rels(("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", """<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="A" sheetId="1" r:id="rId1"/><sheet name="B" sheetId="2" r:id="rId2"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", ChartRun.Rels(
                ("rId1", "worksheet", "worksheets/sheet1.xml"),
                ("rId2", "worksheet", "worksheets/sheet2.xml"))),
            ("xl/worksheets/sheet1.xml", Sheet),
            ("xl/worksheets/_rels/sheet1.xml.rels", ChartRun.Rels(sheet1)),
            ("xl/worksheets/sheet2.xml", Sheet),
            ("xl/worksheets/_rels/sheet2.xml.rels", ChartRun.Rels(sheet2)),
            ("xl/drawings/drawing1.xml", "<wsDr/>"),
            ("xl/drawings/_rels/drawing1.xml.rels", ChartRun.Rels(drawing1)),
            ("xl/drawings/drawing2.xml", "<wsDr/>"),
            ("xl/drawings/_rels/drawing2.xml.rels", ChartRun.Rels(drawing2)),
            .. Enumerable.Range(1, 4).Select(static number =>
                ($"xl/charts/chart{number}.xml", Plot("<c:pieChart><c:ser/></c:pieChart>"))),
        ];
    }

    /// <summary>A whole chart part whose <c>c:plotArea</c> holds <paramref name="plot"/>.</summary>
    private static string Plot(string plot) => Chart("<c:plotArea><c:layout/>" + plot + "</c:plotArea>");

    /// <summary>A whole chart part whose <c>c:chart</c> holds <paramref name="chart"/>.</summary>
    private static string Chart(string chart) =>
        $"""<c:chartSpace xmlns:c="{ChartParts.ChartNamespace}" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><c:chart>{chart}</c:chart></c:chartSpace>""";

    /// <summary>The feature ids FS-05 §12's detection table publishes, in document order.</summary>
    private static IReadOnlyList<string> TableFeatureIds()
    {
        string document = RepoPaths.Text(RepoPaths.Fs05);
        const string Heading = "## 12. Chart detection at M1";
        const string NextHeading = "\n## ";

        int start = document.IndexOf(Heading, StringComparison.Ordinal);

        // Checked, because an unchecked -1 slices as `document[-1..end]` and the reader gets an
        // ArgumentOutOfRangeException where they needed the name of the heading that moved.
        start.ShouldBeGreaterThanOrEqualTo(0, $"FS-05 has no heading '{Heading}'");
        int end = document.IndexOf(NextHeading, start + 1, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, $"FS-05's '{Heading}' section is unterminated");

        return
        [
            .. from Match match in TableRow.Matches(document[start..end])
               select match.Groups["id"].Value,
        ];
    }

    /// <summary>
    /// A §12 detection row: the evidence cell, then the backticked feature id, of three.
    /// </summary>
    private static readonly Regex TableRow = new(
        @"^\|(?<evidence>[^|]*)\|\s*`(?<id>F-CHT-[a-z-]+)`\s*\|",
        RegexOptions.Multiline);

    private static ReportEnvelope Envelope() => new(
        new EngineInfo("0.0.0", "1970-01-01"),
        new InputInfo(new string('0', 64), 0, "input.xlsx"),
        new System.Text.Json.Nodes.JsonObject { ["deterministic"] = true },
        ReportMode.Convert,
        PageCount: 0,
        new FormulaReport(0, 0, RecalcMode.Off, null),
        Timings.Zero,
        TerminalCondition.None);
}
