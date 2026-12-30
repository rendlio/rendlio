using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <c>spec/fixtures/CHT/detect-families</c> — FS-05 §12 end to end, over committed bytes desktop
/// Excel has been asked about.
/// </summary>
/// <remarks>
/// <para>The unit rows in <see cref="ChartPartsTests"/> measure §12's table one construct at a time
/// over markup a test wrote. What only a package can show is the rest of it: that the parts are
/// reached by <em>relationship</em> rather than by name, that each one gets its own W4021 sentence
/// naming its own chart-type children, that a feature entry's <c>locations</c> say which chart it
/// came from, that the run lands on <c>unsupported-content</c> and exit 2, and that the whole
/// F-CHT registry is covered by one workbook — which is what makes RUBRIC §8 satisfiable for a
/// chart-tagged corpus file.</para>
/// <para><b>Three workbooks.</b> <c>input.xlsx</c> holds the eight well-formed ChartML parts and
/// Excel opens it; <c>malformed.xlsx</c> and <c>dialect.xlsx</c> hold the two rows Excel is entitled
/// to refuse, and their ledger rows say so. <c>spec/excel-verdicts.json</c> pins all three to their
/// bytes.</para>
/// </remarks>
public sealed class ChartFixtureTests
{
    private const string Fixture = "CHT/detect-families";
    private const string Main = "input.xlsx";
    private const string Malformed = "malformed.xlsx";
    private const string Dialect = "dialect.xlsx";

    private const string Chart1 = "xl/charts/chart1.xml";
    private const string Chart2 = "xl/charts/chart2.xml";
    private const string Chart8 = "xl/charts/chart8.xml";

    /// <summary>The part name of the chart-sourced picture fill, FS-01 §2.1's boundary case.</summary>
    private const string ChartFill = "xl/media/chartfill.bmp";

    /// <summary>
    /// Every id the CHT area of <c>spec/features.yaml</c> declares — read from the generated
    /// registry rather than transcribed, so a row added to the registry arrives here as a failure.
    /// </summary>
    private static IReadOnlyList<string> RegisteredChartIds =>
        [.. Features.All.Where(static id => id.StartsWith("F-CHT-", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)];

    [Fact]
    public void The_eight_chart_parts_are_reached_by_relationship_and_fully_parsed()
    {
        ChartRunResult run = ChartRun.Fixture(Fixture, Main);

        IReadOnlyList<GraphPart> charts = [.. run.Graph.OfRole(PartRole.Chart)];

        charts.Count.ShouldBe(8);
        charts.Select(static part => part.Part?.Name)
            .ShouldBe(Enumerable.Range(1, 8).Select(static n => $"xl/charts/chart{n}.xml"));

        // FS-01 §2.1's row as the registry states it after FS-05 §1–§2: the part is not merely
        // opened for §12's element names, it is read whole into a ChartSpace, so it is fully
        // parsed rather than streamed. Every one of them is reached from the drawing, never by
        // name — §2 says the conventional names are illustrative.
        foreach (GraphPart part in charts)
        {
            part.ReadMode.ShouldBe(PartReadMode.FullyParsed, part.Target);
            part.Source.ShouldBe("xl/drawings/drawing1.xml", part.Target);
        }
    }

    [Fact]
    public void One_W4021_per_part_names_that_part_and_its_own_chart_type_children()
    {
        ChartRunResult run = ChartRun.Fixture(Fixture, Main);

        IReadOnlyList<ReportWarning> warnings = run.All(ChartWarnings.ChartNotRendered);
        warnings.Count.ShouldBe(8);

        // Per-part attribution, spelled out. A stage that reported the union of every part's plots
        // against every part would pass a count assertion and fail here.
        Message(run, Chart1).ShouldBe("Chart 'xl/charts/chart1.xml' (pieChart) not rendered.");
        Message(run, Chart2).ShouldBe("Chart 'xl/charts/chart2.xml' (barChart) not rendered.");
        Message(run, "xl/charts/chart3.xml").ShouldBe("Chart 'xl/charts/chart3.xml' (barChart) not rendered.");
        Message(run, "xl/charts/chart4.xml").ShouldBe("Chart 'xl/charts/chart4.xml' (lineChart) not rendered.");
        Message(run, "xl/charts/chart5.xml").ShouldBe("Chart 'xl/charts/chart5.xml' (lineChart) not rendered.");
        Message(run, "xl/charts/chart6.xml").ShouldBe("Chart 'xl/charts/chart6.xml' (scatterChart) not rendered.");
        Message(run, "xl/charts/chart7.xml")
            .ShouldBe("Chart 'xl/charts/chart7.xml' (areaChart, lineChart) not rendered.");
        Message(run, Chart8).ShouldBe("Chart 'xl/charts/chart8.xml' (doughnutChart) not rendered.");

        // Severity and location are FS-05's table and FS-09 §2's model, not the call site's.
        foreach (ReportWarning warning in warnings)
        {
            warning.Severity.ShouldBe(WarningSeverity.Warn);
            warning.Location?.ObjectId.ShouldNotBeNull();
            warning.Location?.Sheet.ShouldBeNull();
            warning.Location?.Ref.ShouldBeNull();
        }

        // And no renderer code fired: §12 raises W4021 and nothing else, however many groupings and
        // unsupported families the workbook carries.
        foreach (ChartWarning row in ChartWarnings.Rows)
        {
            if (!string.Equals(row.Code, ChartWarnings.ChartNotRendered, StringComparison.Ordinal))
            {
                run.All(row.Code).ShouldBeEmpty(row.Code);
            }
        }
    }

    /// <summary>
    /// §12's own stage, over the whole package: every id the registry declares for this area,
    /// <c>unsupported</c>, because this stage draws nothing.
    /// </summary>
    /// <remarks>
    /// <b>This is the detection pass and not a conversion, and the difference is now visible.</b>
    /// §12's read is unchanged by a family landing — it reports what a part <em>carries</em> — so
    /// every assertion below stands exactly as it did before FS-05 §3.1 was implemented. What did
    /// change is what a <c>convert</c> of the same package produces, and that is the per-part table
    /// of <see cref="Six_charts_render_and_the_scatter_and_the_doughnut_keep_section_12s_sentence"/>.
    /// </remarks>
    [Fact]
    public void One_workbook_covers_the_whole_F_CHT_registry_at_unsupported()
    {
        ChartRunResult run = ChartRun.Fixture(Fixture, Main);

        // The claim that makes RUBRIC §8 satisfiable for a chart-tagged file: every id the registry
        // declares for this area is reachable, and this one package reaches all of them. Read from
        // Features.All rather than transcribed, so a new registry row fails here rather than being
        // quietly uncovered.
        RegisteredChartIds.Count.ShouldBe(22);
        run.ChartFeatureIds.ShouldBe(RegisteredChartIds);

        foreach (string id in RegisteredChartIds)
        {
            FeatureEntry entry = run.Feature(id);
            entry.Status.ShouldBe(FeatureStatus.Unsupported, id);
            entry.Count.ShouldBeGreaterThanOrEqualTo(1, id);
            entry.Locations.ShouldNotBeEmpty(id);
            entry.Detail.ShouldNotBeNullOrWhiteSpace(id);
        }

        // FS-01 §7 maps any `unsupported` occurrence to unsupported-content and exit 2.
        run.Status.ShouldBe(ReportStatus.UnsupportedContent);
        run.ExitCode.ShouldBe(2);
    }

    /// <summary>
    /// The same package through a whole conversion: a per-part table of which charts are drawn and
    /// which keep §12's sentence.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The red this package was built to take, taken twice.</b> Its README has said since it
    /// landed that "landing the first family therefore has to red this package on purpose". RE-1244
    /// landed FS-05 §3.1's two clustered bar families and took <c>chart2</c> (column) and
    /// <c>chart3</c> (bar) off §12's sentence; RE-1163's line family (§3.2) takes two more:
    /// <c>chart4</c>, the line with markers, and <c>chart5</c>, whose percent-stacked line plot is
    /// planned as §3.1's stacked bars are — frame, axes and legend drawn, the series not, and W4003
    /// saying so; and its area family (§3.4) takes <c>chart7</c>, whose area plot is drawn on the
    /// date/value pair its <c>c:axId</c>s name — the first drawable plot in the part, so its pair is
    /// the one drawn — while the line plot beside it, on the second pair, is §5.1's secondary group:
    /// not drawn, and W4019 saying so. Its pie (§3.3) takes <c>chart1</c> — exploded, labelled, titled,
    /// with a legend and a picture-filled chart area. The scatter and the doughnut keep §12's sentence.
    /// </para>
    /// <para>
    /// A per-part table rather than a count, because a count cannot see two parts swapping sides.
    /// </para>
    /// </remarks>
    [Fact]
    public void Six_charts_render_and_the_scatter_and_the_doughnut_keep_section_12s_sentence()
    {
        ChartConversion run = ChartConversionRun.ConvertFile(RepoPaths.FixtureFile(Fixture, Main));

        // The §3.1 to §3.4 draws. None earns W4021 any more: something IS drawn in their frames.
        string[] drawn =
        [
            Chart1,
            "xl/charts/chart2.xml",
            "xl/charts/chart3.xml",
            "xl/charts/chart4.xml",
            "xl/charts/chart5.xml",
            "xl/charts/chart7.xml",
        ];

        // The two still on §12's sentence.
        string[] undrawn = ["xl/charts/chart6.xml", Chart8];

        IReadOnlyList<string> raised =
        [
            .. run.All(ChartWarnings.ChartNotRendered)
                .Select(static warning => warning.Location?.ObjectId ?? string.Empty)
                .Order(StringComparer.Ordinal),
        ];

        raised.ShouldBe(undrawn, "§12's sentence, part by part");
        foreach (string part in drawn)
        {
            raised.ShouldNotContain(part, "a chart that renders does not also report that it did not");
        }

        // The ids nothing but the drawn charts carries are `rendered` — chart4's markers, chart7's
        // area and chart1's pie, title and legend among them — and FS-09 §6 keeps a `rendered` entry
        // out of a convert report, so they are absent rather than present.
        foreach (string id in new[]
        {
            Features.F_CHT_ColumnClustered,
            Features.F_CHT_BarClustered,
            Features.F_CHT_Gridlines,
            Features.F_CHT_AxisNumfmt,
            Features.F_CHT_Markers,
            Features.F_CHT_AxisCategory,
            Features.F_CHT_Area,
            Features.F_CHT_Pie,
            Features.F_CHT_Title,
            Features.F_CHT_Legend,
        })
        {
            run.Reports(id).ShouldBeFalse(id);
        }

        // chart1's two constructs §3.3 does not draw at this milestone, each at `approximated` with
        // its own code: the explosion, drawn unexploded (W4007), and the labels (W4013).
        FeatureEntry explosion = run.Feature(Features.F_CHT_PieExplosion);
        explosion.Status.ShouldBe(FeatureStatus.Approximated);
        explosion.Count.ShouldBe(1);
        run.All(ChartWarnings.PieExplosionIgnored).ShouldHaveSingleItem();

        // The labels are two entries: chart1's `approximated` and chart6's — a scatter, still §12's —
        // `unsupported`. ReportBuilder aggregates by (id, status), so the split is the honest one.
        run.Report.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_DataLabels, StringComparison.Ordinal))
            .Select(static entry => entry.Status)
            .Order()
            .ShouldBe([FeatureStatus.Approximated, FeatureStatus.Unsupported]);
        run.All(ChartWarnings.DataLabelsNotRendered).ShouldHaveSingleItem();

        // chart4's two deviations, each at the code FS-05's table gives it: the smooth flag drawn
        // straight (W4004) and the manual layout replaced by the automatic one (W4005). chart6's
        // smoothMarker scatter is still §12's, so F-CHT-smooth carries both statuses.
        Statuses(run, Features.F_CHT_Smooth)
            .ShouldBe([FeatureStatus.Approximated, FeatureStatus.Unsupported], ignoreOrder: true);
        run.Feature(Features.F_CHT_ManualLayout).Status.ShouldBe(FeatureStatus.Approximated);
        run.All(ChartWarnings.SmoothRenderedStraight).Select(static warning => warning.Location?.ObjectId)
            .ShouldBe(["Line 4"], "the frame chart4 is drawn in");
        run.All(ChartWarnings.ManualLayoutIgnored).ShouldHaveSingleItem();

        // chart5's stacked line plot: its frame drawn, W4003 for the series it does not draw.
        run.All(ChartWarnings.GroupingNotSupported).ShouldHaveSingleItem()
            .Message.ShouldBe("Grouping 'percentStacked' not supported; series not rendered");

        // chart7: the area plot drawn on its own pair, the line plot on the second pair left out as
        // §5.1's secondary group — W4019, and no W4002, because the line family is drawn at this
        // milestone and it is the pair that is not — and the c:dateAx the area is drawn on, laid out
        // as a category axis (W4017).
        run.All(ChartWarnings.ChartTypeNotSupported).ShouldBeEmpty();
        run.All(ChartWarnings.SecondaryAxisSeriesNotRendered).ShouldHaveSingleItem();
        run.All(ChartWarnings.DateAxisTreatedAsCategory).ShouldHaveSingleItem();
        run.Feature(Features.F_CHT_DateAxis).Status.ShouldBe(FeatureStatus.Approximated);

        // And the ids the undrawn two — and chart7's omitted line half — still carry are
        // `unsupported`, which is what keeps the run at exit 2: RUBRIC §8 is unmoved for every tag
        // that is still beyond the release.
        foreach (string id in new[]
        {
            Features.F_CHT_Line,
            Features.F_CHT_Scatter,
            Features.F_CHT_Other,
            Features.F_CHT_Stacked,
            Features.F_CHT_SecondaryAxis,
        })
        {
            run.Feature(id).Status.ShouldBe(FeatureStatus.Unsupported, id);
        }

        run.Report.Result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void One_chart_part_two_graphic_frames_embed_is_one_chart()
    {
        // FS-05 §12: "A part two graphic frames embed is one chart and is reported once." The graph
        // is keyed by RELATIONSHIP — OpcPartGraph.Parts is every relationship the walk followed —
        // so a chart part two frames embed arrives at the stage twice, and the `seen` set in
        // ChartParts.Report is the only thing that collapses it. Without this arm the committed
        // fixture cannot say so: its eight parts are embedded once each, so deleting that guard
        // reddens nothing while every count and every W4021 sentence for a shared part doubles.
        //
        // Two rIds in one drawing's .rels pointing at one chart part is how two frames sharing a
        // chart serialise. The sibling arm is MediaPartsTests.One_media_part_two_drawings_embed_is_
        // one_picture, and it is keyed by target for the same reason: a chart drawn in two frames is
        // one chart missing from the output, and a count of two would overstate the damage.
        ChartRunResult run = ChartRun.Parts(
            (
                "[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/></Types>"""),
            ("_rels/.rels", ChartRun.Rels(("rId1", "officeDocument", "xl/workbook.xml"))),
            (
                "xl/workbook.xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", ChartRun.Rels(("rId1", "worksheet", "worksheets/sheet1.xml"))),
            (
                "xl/worksheets/sheet1.xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData/></worksheet>"""),
            ("xl/worksheets/_rels/sheet1.xml.rels", ChartRun.Rels(("rId1", "drawing", "../drawings/drawing1.xml"))),
            ("xl/drawings/drawing1.xml", "<wsDr/>"),
            (
                "xl/drawings/_rels/drawing1.xml.rels",
                ChartRun.Rels(
                    ("rId1", "chart", "../charts/chart1.xml"),
                    ("rId2", "chart", "../charts/chart1.xml"))),
            (
                "xl/charts/chart1.xml",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><c:chartSpace xmlns:c="{ChartParts.ChartNamespace}"><c:chart><c:plotArea><c:layout/><c:pieChart><c:ser><c:idx val="0"/><c:order val="0"/></c:ser></c:pieChart></c:plotArea></c:chart></c:chartSpace>"""));

        // The graph really does hand the stage the same part twice — otherwise the guard would be
        // dead code and this test would pass for the wrong reason.
        IReadOnlyList<GraphPart> charts = [.. run.Graph.OfRole(PartRole.Chart)];
        charts.Count.ShouldBe(2);
        charts.Select(static part => part.Part?.Name).Distinct(StringComparer.Ordinal)
            .ShouldHaveSingleItem()
            .ShouldBe(Chart1);

        // And the report says "one chart", in all three of the places it could have said two.
        run.All(ChartWarnings.ChartNotRendered).Count.ShouldBe(1);
        run.Warning(ChartWarnings.ChartNotRendered).Message.ShouldContain(Chart1);
        run.Feature(Features.F_CHT_Pie).Count.ShouldBe(1);
        run.Feature(Features.F_CHT_SeriesColors).Count.ShouldBe(1);
    }

    [Fact]
    public void A_feature_entrys_locations_say_which_chart_it_came_from()
    {
        ChartRunResult run = ChartRun.Fixture(Fixture, Main);

        // The constructs that live in exactly one part, so the location list is the whole claim.
        Locations(run, Features.F_CHT_Pie).ShouldBe([Chart1]);
        Locations(run, Features.F_CHT_PieExplosion).ShouldBe([Chart1]);
        Locations(run, Features.F_CHT_Title).ShouldBe([Chart1]);
        Locations(run, Features.F_CHT_Legend).ShouldBe([Chart1]);
        Locations(run, Features.F_CHT_Gridlines).ShouldBe([Chart2]);
        Locations(run, Features.F_CHT_AxisNumfmt).ShouldBe([Chart2]);
        Locations(run, Features.F_CHT_ColumnClustered).ShouldBe([Chart2]);
        Locations(run, Features.F_CHT_BarClustered).ShouldBe(["xl/charts/chart3.xml"]);
        Locations(run, Features.F_CHT_Markers).ShouldBe(["xl/charts/chart4.xml"]);
        Locations(run, Features.F_CHT_ManualLayout).ShouldBe(["xl/charts/chart4.xml"]);
        Locations(run, Features.F_CHT_Stacked).ShouldBe(["xl/charts/chart5.xml"]);
        Locations(run, Features.F_CHT_Scatter).ShouldBe(["xl/charts/chart6.xml"]);
        Locations(run, Features.F_CHT_Area).ShouldBe(["xl/charts/chart7.xml"]);
        Locations(run, Features.F_CHT_DateAxis).ShouldBe(["xl/charts/chart7.xml"]);
        Locations(run, Features.F_CHT_SecondaryAxis).ShouldBe(["xl/charts/chart7.xml"]);
        Locations(run, Features.F_CHT_Other).ShouldBe([Chart8]);

        // And the ones that recur, so an entry that only ever recorded its first occurrence is
        // visible as a short list rather than as a missing id.
        Locations(run, Features.F_CHT_Smooth).ShouldBe(["xl/charts/chart4.xml", "xl/charts/chart6.xml"]);
        Locations(run, Features.F_CHT_Line)
            .ShouldBe(["xl/charts/chart4.xml", "xl/charts/chart7.xml"]);

        // chart1's dLbls is a plain request; chart6's holds a per-point c:delete inside a c:dLbl,
        // which switches off ONE point's label and leaves the enclosing element a live request. Two
        // locations is the negative arm passing, not a leak — chart4's, whose c:delete is a direct
        // child of the c:dLbls, is the one that is absent.
        Locations(run, Features.F_CHT_DataLabels).ShouldBe([Chart1, "xl/charts/chart6.xml"]);

        run.Feature(Features.F_CHT_SeriesColors).Count.ShouldBe(8);
    }

    [Fact]
    public void The_negative_arms_the_package_carries_stay_negative()
    {
        ChartRunResult run = ChartRun.Fixture(Fixture, Main);

        // Each of these is a construct the package really holds in a position §12 excludes, so the
        // absence below is a measurement rather than a coincidence of what was left out:
        //   chart1  c:numFmt inside a c:dLbls, and a c:manualLayout under the title's c:layout
        //   chart4  c:dLbls switched off by its own c:delete
        //   chart5  c:smooth val="0"
        //   chart6  c:symbol val="none", a per-point c:delete, and two c:valAx as a primary pair
        //   chart8  c:explosion val="0"
        // What keeps them honest is that the positive arm of every one of them is in the same
        // workbook, so a rule that fired on everything would satisfy the test above and fail this
        // one only by the COUNT — which is why the counts are checked, not just the ids.
        run.Feature(Features.F_CHT_AxisNumfmt).Count.ShouldBe(1);

        // Two, not three: chart1's dLbls and chart6's are live requests and chart4's — deleted by a
        // direct child — is not. Three would be the delete-guard gone; one would be the per-point
        // c:delete of chart6 wrongly switching off the whole element.
        run.Feature(Features.F_CHT_DataLabels).Count.ShouldBe(2);
        run.Feature(Features.F_CHT_Smooth).Count.ShouldBe(2);
        run.Feature(Features.F_CHT_Markers).Count.ShouldBe(1);
        run.Feature(Features.F_CHT_ManualLayout).Count.ShouldBe(1);
        run.Feature(Features.F_CHT_PieExplosion).Count.ShouldBe(1);
        run.Feature(Features.F_CHT_SecondaryAxis).Count.ShouldBe(1);
    }

    /// <summary>
    /// FS-01 §2.1 hands an <c>image</c> part reached from a chart to FS-05, and FS-05 §12's last
    /// paragraph says what the chart then owes for it.
    /// </summary>
    /// <remarks>
    /// <b>The sentence moved when the pie landed, and the boundary did not.</b> chart1 is a pie
    /// whose chart area is <c>a:blipFill</c>-ed. While no family drew it, its sentence was §12's
    /// W4021 and the fill's was part of it. §3.3 now draws chart1, so §7's picture-fill rule runs:
    /// W4015 on the chart's frame, and <c>F-CHT-series-colors</c> <c>approximated</c> — which, in a
    /// package with no theme, it already is (FS-05 <c>OPEN-32</c>(a)), so the entry's detail is the
    /// first deviation recorded against it rather than the fill's. What has not moved is FS-01
    /// §2.1's half: no <c>F-IMG-*</c> entry and neither media code, in the detection pass or in the
    /// conversion — the fill is the chart's, and the chart speaks for it.
    /// </remarks>
    [Fact]
    public void The_chart_sourced_picture_fill_is_left_to_FS_05_and_FS_05_speaks_for_it()
    {
        ChartRunResult detection = ChartRun.Fixture(Fixture, Main);

        // The non-vacuity leg first: the media part really arrives, really came from the chart, and
        // is declared image/bmp. Since RE-1253 that declaration alone keeps the graph stage silent —
        // a raster is the images module's, which walks drawing frames and never reaches a chart's
        // fill — so the source filter's own half of this boundary is pinned where a code still
        // fires from that stage: MediaPartsTests.A_chart_sourced_image_is_left_to_FS_05, in
        // Rendlio.Ooxml.Tests, drives a metafile. What stays here is the committed package's reading.
        GraphPart image = detection.Graph.OfRole(PartRole.Image).ToList().ShouldHaveSingleItem();
        image.Part?.Name.ShouldBe(ChartFill);
        image.Source.ShouldBe(Chart1);
        detection.Graph.ContentTypes.For(ChartFill).ShouldBe("image/bmp");

        // FS-01 §2.1 at §12's own stage: no F-IMG-* entry and neither media code, because a picture
        // fill reached from a chart is not an anchored picture of the sheet's.
        detection.Features.Where(static entry => entry.Id.StartsWith("F-IMG-", StringComparison.Ordinal))
            .ShouldBeEmpty();
        detection.All(ParseWarnings.MediaNotRendered).ShouldBeEmpty();
        detection.All(ParseWarnings.MetafileNotRendered).ShouldBeEmpty();

        // And through a whole conversion, which is where the chart is drawn: still no F-IMG-* entry
        // and no media code — and the chart's own sentence is §7's, located on chart1's frame.
        ChartConversion run = ChartConversionRun.ConvertFile(RepoPaths.FixtureFile(Fixture, Main));

        run.Report.Features.Where(static entry => entry.Id.StartsWith("F-IMG-", StringComparison.Ordinal))
            .ShouldBeEmpty();
        run.All(ParseWarnings.MediaNotRendered).ShouldBeEmpty();
        run.All(ParseWarnings.MetafileNotRendered).ShouldBeEmpty();

        ReportWarning fill = run.All(ChartWarnings.FillApproximatedAsSolid).ShouldHaveSingleItem(
            "chart1's chart-area a:blipFill is the one non-solid fill in the package");
        fill.Location?.ObjectId.ShouldBe("Pie 1", "the frame that embeds chart1");
        fill.Severity.ShouldBe(WarningSeverity.Info);

        run.Report.Features
            .Where(static entry => string.Equals(entry.Id, Features.F_CHT_SeriesColors, StringComparison.Ordinal))
            .Select(static entry => entry.Status)
            .ShouldContain(FeatureStatus.Approximated);

        // No W4021 for it: the hand-off is to a chart that is drawn, not to §12's sentence.
        run.All(ChartWarnings.ChartNotRendered)
            .Where(static warning => string.Equals(warning.Location?.ObjectId, Chart1, StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    [Fact]
    public void The_malformed_workbook_is_W4020_plus_W4021_and_keeps_what_it_read()
    {
        ChartRunResult run = ChartRun.Fixture(Fixture, Malformed);

        ReportWarning malformed = run.Warning(ChartWarnings.ChartXmlMalformed);
        malformed.Severity.ShouldBe(WarningSeverity.Error);
        malformed.Message.ShouldStartWith("Chart XML malformed (not well-formed XML at line ");
        malformed.Message.ShouldEndWith("); chart skipped");
        malformed.Location?.ObjectId.ShouldBe(Chart1);

        // FS-05's own code, not FS-01 §1.4's optional-part arm: a chart part that will not parse is
        // W4020 and the conversion continues.
        run.All(ParseWarnings.MalformedOptionalPart).ShouldBeEmpty();
        run.All(ParseWarnings.MalformedRequiredPart).ShouldBeEmpty();

        // The part is still reported as a chart nothing drew, and W4021 names both plots — {types}
        // is what the file said.
        run.Warning(ChartWarnings.ChartNotRendered).Message
            .ShouldBe("Chart 'xl/charts/chart1.xml' (pieChart, barChart) not rendered.");

        // §12's two halves of "keeps what it read". The pie plot closed before the break, so its
        // rows stand; the bar plot's did not, and a c:barChart is column-clustered because its
        // c:barDir and c:grouping were ABSENT — a truncation is not absence, so no family id is
        // invented for it.
        run.ChartFeatureIds.ShouldBe([Features.F_CHT_Pie, Features.F_CHT_SeriesColors]);
        run.Feature(Features.F_CHT_Pie).Status.ShouldBe(FeatureStatus.Unsupported);
        Locations(run, Features.F_CHT_Pie).ShouldBe([Chart1]);
        run.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void The_dialect_workbook_is_the_other_families_row()
    {
        ChartRunResult run = ChartRun.Fixture(Fixture, Dialect);

        run.Warning(ChartWarnings.ChartNotRendered).Message
            .ShouldBe("Chart 'xl/charts/chart1.xml' (chartSpace) not rendered.");
        run.All(ChartWarnings.ChartXmlMalformed).ShouldBeEmpty();

        run.ChartFeatureIds.ShouldBe([Features.F_CHT_Other]);
        run.Feature(Features.F_CHT_Other).Status.ShouldBe(FeatureStatus.Unsupported);
        run.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void Two_runs_over_the_same_bytes_produce_the_same_report()
    {
        // FS-00 §3 R4, at the granularity this stage owns: the warnings, their order, the feature
        // ids, their statuses and their location lists.
        foreach (string workbook in new[] { Main, Malformed, Dialect })
        {
            ChartRunResult first = ChartRun.Fixture(Fixture, workbook);
            ChartRunResult second = ChartRun.Fixture(Fixture, workbook);

            first.Warnings.Select(static warning => warning.Code + "|" + warning.Message)
                .ShouldBe(second.Warnings.Select(static warning => warning.Code + "|" + warning.Message), workbook);

            first.Features.Select(static entry => $"{entry.Id}|{entry.Status}|{entry.Count}")
                .ShouldBe(
                    second.Features.Select(static entry => $"{entry.Id}|{entry.Status}|{entry.Count}"),
                    workbook);
        }
    }

    private static string Message(ChartRunResult run, string part) =>
        run.All(ChartWarnings.ChartNotRendered)
            .Where(warning => string.Equals(warning.Location?.ObjectId, part, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem($"no single W4021 for {part}")
            .Message;

    private static IReadOnlyList<string?> Locations(ChartRunResult run, string featureId) =>
        [.. run.Feature(featureId).Locations.Select(static location => location.ObjectId)];

    /// <summary>Every status a conversion reported one id at — one entry per (id, status).</summary>
    private static IReadOnlyList<FeatureStatus> Statuses(ChartConversion run, string featureId) =>
    [
        .. run.Report.Features
            .Where(entry => string.Equals(entry.Id, featureId, StringComparison.Ordinal))
            .Select(static entry => entry.Status),
    ];
}
