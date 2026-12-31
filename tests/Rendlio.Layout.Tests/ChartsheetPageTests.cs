using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §4.3's chartsheet page over models built by hand: the rule desktop Excel was measured to follow,
/// what OPEN-64 decides for the packages Excel does not open, and the selection, numbering, probe and
/// budget the page joins.
/// </summary>
/// <remarks>
/// <c>LAY/chartsheet-page</c> is the fixture that asserts the same rule over bytes; this class is where
/// each case turns on one fact, which a single workbook cannot carry for all of them — a chartsheet
/// Excel refuses is by definition not a fixture Excel opens. The observable is
/// <see cref="FillClipChartPainter"/>: it fills the frame's own rectangle through the page transform and
/// records every plan and paint, so the rectangle §4.3 hands the seam and the one it lands on the page
/// are read rather than inferred from a chart.
/// </remarks>
public sealed class ChartsheetPageTests
{
    /// <summary>Letter landscape with §5.4's Normal preset: the body is (50.4, 54) to (741.6, 558).</summary>
    private static readonly IrRect LandscapeBody = new(50.4, 54.0, 792.0 - 100.8, 612.0 - 108.0);

    [Fact]
    public void A_chart_frame_is_drawn_at_its_anchor_size_at_the_body_corner_plus_its_position()
    {
        // The measured rule (§4.3): no fit and no fill. A 300 × 200 pt frame at
        // xdr:pos (72, 36) on a chartsheet stating no pageSetup — which prints landscape (§3.6) —
        // lands at (50.4 + 72, 54 + 36), 300 × 200, unscaled.
        var painter = new FillClipChartPainter();
        LayoutResult result = Layout(Model(Chartsheet("Chart", 0, Frame(72, 36, 300, 200))), painter);

        IrPage page = result.Ir.Pages.ShouldHaveSingleItem();
        page.WidthPt.ShouldBe(792.0);
        page.HeightPt.ShouldBe(612.0);

        ChartFramePlanRequest request = painter.Requests.ShouldHaveSingleItem();
        request.SheetRect.ShouldBe(new IrRect(72.0, 36.0, 300.0, 200.0));

        (_, FrameTransform transform, IrRect clip) = painter.Paints.ShouldHaveSingleItem();
        transform.ShouldBe(new FrameTransform(50.4, 54.0, 1.0));
        Close(clip, LandscapeBody);

        IrFillRectOp fill = page.Ops.OfType<IrFillRectOp>().Single(static op => op.Rgba == FillClipChartPainter.Rgba);
        Close(fill.Rect, new IrRect(122.4, 90.0, 300.0, 200.0));
    }

    [Fact]
    public void A_frame_larger_than_the_body_is_cut_at_the_body_and_not_scaled_or_continued()
    {
        // Record §3.3: Excel's 1000 × 800 pt arm is cut at the body edge on both axes, keeps its size
        // and prints on one page. The fill here is the frame at full size; the clip around it is the
        // body, which is what cuts it.
        var painter = new FillClipChartPainter();
        LayoutResult result = Layout(Model(Chartsheet("Chart", 0, Frame(0, 0, 1000, 800))), painter);

        IrPage page = result.Ir.Pages.ShouldHaveSingleItem();
        Close(page.Ops.OfType<IrFillRectOp>().Single(static op => op.Rgba == FillClipChartPainter.Rgba).Rect, new IrRect(50.4, 54.0, 1000.0, 800.0));

        // The frame's own save/clipRect/restore sits inside §12's body clip, and both are the body.
        IrClipRectOp[] clips = [.. page.Ops.OfType<IrClipRectOp>()];
        clips.Length.ShouldBe(2);
        Close(clips[0].Rect, LandscapeBody);
        Close(clips[1].Rect, LandscapeBody);
    }

    [Fact]
    public void The_page_draws_its_header_its_footer_and_then_the_chart_and_nothing_of_the_layers_a_grid_feeds()
    {
        // §12 for a chartsheet, measured: the white background, on it the header and then the footer, and
        // over both §12's body clip around layer 7's one frame wrapper. Layers 2–6 have no input on a sheet
        // with no cells, so the body clip holds nothing but the frame.
        Sheet chart = Chartsheet("Chart", 0, Frame(0, 0, 300, 200)) with
        {
            Print = new PrintSettings(null, null, null, null, HeaderFooter("&CTop", "&CBottom"), [], []),
        };

        LayoutResult result = Layout(Model(chart), new FillClipChartPainter());
        IReadOnlyList<IrOp> ops = result.Ir.Pages.ShouldHaveSingleItem().Ops;

        ops.Select(static op => op.Op).ShouldBe(
            ["fillRect", "text", "text", "save", "clipRect", "save", "clipRect", "fillRect", "restore", "restore"]);
        ops[0].ShouldBeOfType<IrFillRectOp>().Rect.ShouldBe(new IrRect(0.0, 0.0, 792.0, 612.0));
        ops.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["Top", "Bottom"]);
        ops[7].ShouldBeOfType<IrFillRectOp>().Rgba.ShouldBe(FillClipChartPainter.Rgba);
    }

    [Fact]
    public void The_pictures_of_a_chartsheets_header_and_footer_are_drawn_under_its_chart()
    {
        const string Logo = "xl/media/image1.png";
        Sheet chart = Chartsheet("Chart", 0, Frame(0, 0, 300, 200)) with
        {
            Print = new PrintSettings(null, null, null, null, HeaderFooter("&C&G", "&C&G"), [], []),
            HeaderPictures =
                [.. ((string[])["CH", "CF"]).Select(static place => new HeaderFooterPicture(place, 60.0, 30.0, PictureSource.Embedded, Logo))],
        };

        LayoutResult result = Layout(
            Model(chart) with { Media = PictureFramePainterTests.Media(Logo) },
            new FillClipChartPainter());

        IrPage page = result.Ir.Pages.ShouldHaveSingleItem();
        page.UnderTheBody().Select(static op => op.Op).ShouldBe(["image", "image"]);
        page.OverTheBody().ShouldBeEmpty();
    }

    [Fact]
    public void A_run_with_no_painter_still_prints_the_page_with_its_header_and_footer()
    {
        // The state every LAY golden is in: the frame is decided, nothing composed draws it, and the
        // page is still the chartsheet's — background, its header and footer, an empty body clip.
        Sheet chart = Chartsheet("Chart", 0, Frame(0, 0, 300, 200)) with
        {
            Print = new PrintSettings(null, null, null, null, HeaderFooter("&CTop", string.Empty), [], []),
        };

        LayoutResult result = Layout(Model(chart), painter: null);
        IReadOnlyList<IrOp> ops = result.Ir.Pages.ShouldHaveSingleItem().Ops;

        ops.Select(static op => op.Op).ShouldBe(["fillRect", "text", "save", "clipRect", "restore"]);
        ops[1].ShouldBeOfType<IrTextOp>().Unicode.ShouldBe("Top");
        result.PageMaps.ShouldBe([new SheetPageMap(0, "Chart", Printed: true, PageCount: 1)]);
    }

    [Fact]
    public void The_page_is_reported_rendered_once_and_no_scale_is_recorded()
    {
        // F-LAY-chartsheet `rendered` at the sheet for the page; §5.3 has no input on a chartsheet,
        // so F-LAY-scale is not recorded — and F-LAY-paper and F-LAY-margins are, as for any sheet
        // whose setup resolves.
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        _ = Layout(Model(Chartsheet("Chart", 0, Frame(0, 0, 300, 200))), new FillClipChartPainter(), builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Rendered).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForSheet("Chart")]);
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Skipped).ShouldBeNull();
        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Scale);
        report.Feature(Features.F_LAY_Paper, FeatureStatus.Rendered).ShouldNotBeNull();
        report.Feature(Features.F_LAY_Margins, FeatureStatus.Rendered).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("hidden")]
    [InlineData("not-printed")]
    [InlineData("one-cell")]
    [InlineData("two-cell")]
    public void A_chart_frame_Excel_draws_as_nothing_prints_the_page_and_is_skipped(string arm)
    {
        // §4.3: a chart frame that is hidden, set not to print or anchored to cells opens in Excel and
        // prints its page with nothing in the body. So the page prints, the painter is never asked, and
        // the frame is one F-LAY-chartsheet `skipped` occurrence beside the page's `rendered` one.
        DrawingFrame frame = arm switch
        {
            "hidden" => Frame(0, 0, 300, 200) with { Hidden = true },
            "not-printed" => Frame(0, 0, 300, 200) with { PrintsWithSheet = false },
            "one-cell" => Frame(0, 0, 300, 200) with
            {
                Anchor = new DrawingAnchor(DrawingAnchorKind.OneCell, new DrawingAnchorCell(1, 0, 1, 0), null, null, new EmuVector(3_810_000, 2_540_000)),
            },
            _ => Frame(0, 0, 300, 200) with
            {
                Anchor = new DrawingAnchor(DrawingAnchorKind.TwoCell, new DrawingAnchorCell(1, 0, 1, 0), new DrawingAnchorCell(11, 0, 21, 0), null, null),
            },
        };

        var painter = new FillClipChartPainter();
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        LayoutResult result = Layout(Model(Chartsheet("Chart", 0, frame)), painter, builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        result.Ir.Pages.ShouldHaveSingleItem();
        painter.Requests.ShouldBeEmpty();
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Rendered).ShouldNotBeNull();
        FeatureEntry skipped = report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Skipped).ShouldNotBeNull();
        skipped.Locations.ShouldBe([new ReportLocation("Chart", arm is "one-cell" or "two-cell" ? "A1" : null, "Chart 1")]);
        skipped.Detail.ShouldBe(Chartsheets.SkippedDetail);
    }

    [Theory]
    [InlineData("no-extent")]
    [InlineData("no-area")]
    public void An_absolute_anchor_with_no_rectangle_prints_the_page_and_draws_nothing(string arm)
    {
        // An anchor stating xdr:pos alone is outside the schema; one stating a zero extent prints its
        // page with nothing on it in Excel. Either way the page prints and the frame is named once.
        DrawingFrame chart = Frame(36, 18, 300, 200);
        DrawingFrame frame = arm == "no-extent"
            ? chart with { Anchor = chart.Anchor with { Extent = null } }
            : chart with { Anchor = chart.Anchor with { Extent = new EmuVector(0, Emu(200)) } };

        var painter = new FillClipChartPainter();
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        LayoutResult result = Layout(Model(Chartsheet("Chart", 0, frame)), painter, builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        result.Ir.Pages.ShouldHaveSingleItem().WidthPt.ShouldBe(792.0);
        result.PageMaps.ShouldBe([new SheetPageMap(0, "Chart", Printed: true, PageCount: 1)]);
        painter.Requests.ShouldBeEmpty();
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Rendered).ShouldNotBeNull();
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Skipped).ShouldNotBeNull()
            .Locations.ShouldBe([new ReportLocation("Chart", null, "Chart 1")]);
    }

    [Fact]
    public void Of_two_charts_the_first_is_drawn_and_the_other_is_reported_unsupported()
    {
        // OPEN-64, a package Excel does not open: the page draws the first chart in document order, and
        // the other one is a loss that the report names.
        var painter = new FillClipChartPainter();
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        DrawingFrame second = Frame(400, 300, 200, 150) with { Name = "Chart 2", ChartPartName = "xl/charts/chart2.xml" };

        LayoutResult result = Layout(Model(Chartsheet("Chart", 0, Frame(0, 0, 300, 200), second)), painter, builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        result.Ir.Pages.ShouldHaveSingleItem();
        painter.Requests.ShouldHaveSingleItem().Frame.Name.ShouldBe("Chart 1");
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported).ShouldNotBeNull()
            .Locations.ShouldBe([new ReportLocation("Chart", null, "Chart 2")]);
    }

    [Fact]
    public void A_shape_beside_the_chart_is_reported_unsupported_and_a_hidden_one_is_no_loss()
    {
        // §4.3: Excel draws a shape of a chartsheet's drawing, before or after the chart as the drawing
        // has it. The page draws the chart only, so a visible shape is a loss and a hidden one is none.
        DrawingFrame shape = Frame(400, 300, 200, 150) with
        {
            Kind = DrawingFrameKind.Shape,
            Graphic = GraphicFrameContent.None,
            ChartPartName = null,
            Name = "Shape 1",
        };
        var painter = new FillClipChartPainter();
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        Layout(
            Model(Chartsheet("Chart", 0, shape, Frame(0, 0, 300, 200), shape with { Name = "Shape 2", Hidden = true })),
            painter,
            builder).Ir.Pages.ShouldHaveSingleItem();
        CompatibilityReport report = LayoutReport.Seal(builder);

        painter.Requests.ShouldHaveSingleItem().Frame.Name.ShouldBe("Chart 1");
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported).ShouldNotBeNull()
            .Locations.ShouldBe([new ReportLocation("Chart", null, "Shape 1")]);
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Skipped).ShouldNotBeNull()
            .Locations.ShouldBe([new ReportLocation("Chart", null, "Shape 2")]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_chartsheet_with_no_chart_frame_prints_no_page_and_says_so_once(bool picture)
    {
        // OPEN-64: no drawing at all, or one whose only frame is not a chart, both of which Excel does
        // not open, print no page, with one `unsupported` occurrence at the sheet.
        DrawingFrame[] frames = picture
            ? [Frame(0, 0, 300, 200) with { Kind = DrawingFrameKind.Picture, Graphic = GraphicFrameContent.None, ChartPartName = null }]
            : [];

        var painter = new FillClipChartPainter();
        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        LayoutResult result = Layout(Model(Chartsheet("Chart", 0, frames)), painter, builder);
        CompatibilityReport report = LayoutReport.Seal(builder);

        result.Ir.Pages.ShouldBeEmpty();
        result.PageMaps.ShouldBe([new SheetPageMap(0, "Chart", Printed: false, PageCount: 0)]);
        painter.Requests.ShouldBeEmpty();
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Unsupported).ShouldNotBeNull()
            .Locations.ShouldBe([ReportLocation.ForSheet("Chart")]);
        report.Feature(Features.F_LAY_Chartsheet, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_chartsheet_takes_its_place_in_workbook_order_and_the_page_numbers_count_it()
    {
        // §6.4 and FS-10: pages in workbook order, the chartsheet's between the sheets around it; and
        // §11.3's &P/&N run across the whole job — so its footer reads 2 of 3.
        Sheet chart = Chartsheet("Chart", 1, Frame(0, 0, 300, 200)) with
        {
            Print = new PrintSettings(null, null, null, null, HeaderFooter(string.Empty, "&CPage &P of &N"), [], []),
        };

        LayoutResult result = Layout(
            Model(
                Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "First", index: 0),
                chart,
                Of([PlainRow(1, TestSheets.Text("A1", "y"))], name: "Last", index: 2)),
            new FillClipChartPainter());

        result.PageMaps.Select(static map => (map.SheetName, map.PageCount)).ShouldBe([("First", 1), ("Chart", 1), ("Last", 1)]);
        result.Ir.Pages.Select(static page => page.WidthPt).ShouldBe([612.0, 792.0, 612.0]);
        string.Concat(result.Ir.Pages[1].Ops.OfType<IrTextOp>().Select(static op => op.Unicode)).ShouldBe("Page 2 of 3");
    }

    [Fact]
    public void A_first_page_number_on_a_chartsheet_counts_on_through_the_sheet_behind_it()
    {
        // Measured (§4.3): a chartsheet that comes first and states 7 reads "Page 7 of 2", and the worksheet
        // behind it "Page 8 of 2".
        HeaderFooter footer = HeaderFooter(string.Empty, "&CPage &P of &N");
        Sheet chart = Chartsheet("Chart", 0, Frame(0, 0, 300, 200)) with
        {
            Print = new PrintSettings(
                null,
                PageSetupRun.EmptyPageSetup with { FirstPageNumber = 7, UseFirstPageNumber = true },
                null,
                null,
                footer,
                [],
                []),
        };
        Sheet data = Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Data", index: 1) with
        {
            Print = new PrintSettings(null, null, null, null, footer, [], []),
        };

        LayoutResult result = Layout(Model(chart, data), new FillClipChartPainter());

        result.Ir.Pages.Select(static page => string.Concat(
                page.Ops.OfType<IrTextOp>().Select(static op => op.Unicode).Where(static text => text != "x")))
            .ShouldBe(["Page 7 of 2", "Page 8 of 2"]);
    }

    [Theory]
    [InlineData(0, "Odd")]
    [InlineData(1, "Even")]
    public void The_even_header_of_a_chartsheet_stands_on_an_even_page_of_the_document(int index, string header)
    {
        // Measured (§4.3): under differentOddEven a chartsheet that is page 2 prints its even header.
        Sheet chart = Chartsheet("Chart", index, Frame(0, 0, 300, 200)) with
        {
            Print = new PrintSettings(
                null,
                null,
                null,
                null,
                new HeaderFooter(null, true, null, null, "&COdd", null, "&CEven", null, null, null),
                [],
                []),
        };
        Sheet data = Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "Data", index: 1 - index);

        LayoutResult result = Layout(
            index == 0 ? Model(chart, data) : Model(data, chart),
            new FillClipChartPainter());

        result.Ir.Pages[index].Ops.OfType<IrTextOp>().ShouldHaveSingleItem().Unicode.ShouldBe(header);
    }

    [Fact]
    public void The_print_titles_of_a_sheet_behind_a_chartsheet_repeat_on_that_sheet()
    {
        // The name's localSheetId counts every sheet of the workbook, the chartsheet too. Excel 16.0.20625
        // printed such a workbook with the heading on each page of the data sheet.
        var titles = new DefinedName(
            DefinedName.PrintTitles,
            LocalSheetId: 1,
            "Data!$1:$1",
            [
                new NameArea(
                    "Data",
                    NameAreaKind.RowRange,
                    new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn))),
            ]);
        Sheet data = Of(
            [
                .. Enumerable.Range(1, 60).Select(static row => PlainRow(
                    row,
                    TestSheets.Text("A" + row.ToString(CultureInfo.InvariantCulture), row == 1 ? "HEAD" : "x"))),
            ],
            name: "Data",
            index: 1);

        LayoutResult result = Layout(
            Model(Chartsheet("Chart", 0, Frame(0, 0, 300, 200)), data) with { DefinedNames = [titles] },
            new FillClipChartPainter());

        result.Ir.Pages.Select(static page => page.Ops.OfType<IrTextOp>().Count(static op => op.Unicode == "HEAD"))
            .ShouldBe([0, 1, 1]);
    }

    [Fact]
    public void A_chartsheet_that_names_no_paper_prints_on_the_default_paper_of_the_run()
    {
        // §5.1: no pageSetup and a pageSetup without @paperSize are one case, as on a worksheet. §5.2,
        // measured: they are two for the orientation. Without a pageSetup the page is landscape; with one
        // that states no orientation it is portrait.
        var a4 = new RenderOptions(
            LayoutEngineRun.Options.Deterministic,
            LayoutEngineRun.Options.ReferenceDateTime,
            LayoutEngineRun.Options.Culture,
            LayoutEngineRun.Options.InputFileName,
            defaultPaper: DefaultPaper.A4);
        Sheet chart = Chartsheet("Chart", 0, Frame(0, 0, 300, 200));

        IrPage page = Layout(Model(chart), new FillClipChartPainter(), options: a4).Ir.Pages.ShouldHaveSingleItem();
        page.WidthPt.ShouldBe(841.89, tolerance: 0.01);
        page.HeightPt.ShouldBe(595.28, tolerance: 0.01);

        Sheet turned = chart with
        {
            Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Orientation = "landscape" }),
        };
        page = Layout(Model(turned), new FillClipChartPainter(), options: a4).Ir.Pages.ShouldHaveSingleItem();
        page.WidthPt.ShouldBe(841.89, tolerance: 0.01);
        page.HeightPt.ShouldBe(595.28, tolerance: 0.01);

        Sheet upright = chart with { Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup) };
        page = Layout(Model(upright), new FillClipChartPainter(), options: a4).Ir.Pages.ShouldHaveSingleItem();
        page.WidthPt.ShouldBe(595.28, tolerance: 0.01);
        page.HeightPt.ShouldBe(841.89, tolerance: 0.01);
    }

    [Fact]
    public void Naming_or_pointing_at_a_chartsheet_prints_its_page_and_hiding_it_drops_it_from_the_default()
    {
        // FS-10 §2: --sheets and --active-sheet select a chartsheet as they select any sheet, and the
        // word "visible" qualifies only the default selection.
        Sheet chart = Chartsheet("Chart", 1, Frame(0, 0, 300, 200));
        WorkbookModel model = Model(Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "First", index: 0), chart);

        Layout(model, new FillClipChartPainter(), options: Selecting("Chart")).PageMaps
            .ShouldBe([new SheetPageMap(1, "Chart", Printed: true, PageCount: 1)]);
        Layout(model, new FillClipChartPainter(), options: ActiveSheet(1)).Ir.Pages.ShouldHaveSingleItem().WidthPt.ShouldBe(792.0);

        WorkbookModel hidden = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "First", index: 0),
            chart with { Visibility = SheetVisibility.Hidden });
        Layout(hidden, new FillClipChartPainter()).PageMaps.Select(static map => map.SheetName).ShouldBe(["First"]);
        Layout(hidden, new FillClipChartPainter(), options: Selecting("Chart")).Ir.Pages.ShouldHaveSingleItem();
    }

    [Fact]
    public void The_probe_numbers_the_chartsheet_page_where_the_document_carries_it()
    {
        // FS-03 §13.1 property 1 with a chartsheet in the middle: a probe that skipped the page would
        // put every later sheet one page early against the document it measures. The chartsheet's
        // record shows no cell — an empty grid and an empty slice — at scale 1 with the body's corner.
        WorkbookModel model = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "First", index: 0),
            Chartsheet("Chart", 1, Frame(0, 0, 300, 200)),
            Of([PlainRow(1, TestSheets.Text("A1", "y"))], name: "Last", index: 2));

        IReadOnlyList<ProbePage> pages = LayoutProbe.Pages(
            model,
            LayoutEngineRun.Options,
            Styles([Xf()]),
            new FontResolverOptions(),
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate);

        pages.Select(static page => (page.PageNumber, page.SheetName)).ShouldBe([(1, "First"), (2, "Chart"), (3, "Last")]);

        ProbePage chart = pages[1];
        chart.Grid.Cols.ShouldBeEmpty();
        chart.Grid.Rows.ShouldBeEmpty();
        chart.Slice.ShouldBe(new PageSlice(0, 0, 0, 1, 0, 1, 0, false, false));
        chart.ScaleFactor.ShouldBe(1.0);
        chart.BodyOriginXPt.ShouldBe(50.4);
        chart.BodyOriginYPt.ShouldBe(54.0);
    }

    [Fact]
    public void The_chartsheet_page_is_charged_to_the_page_cap()
    {
        // FS-12 §5's RENDLIO_MAX_PAGES is a total of the document's pages, and a chartsheet's is one of
        // them: a cap of 1 refuses a worksheet page followed by a chartsheet page.
        WorkbookModel model = Model(
            Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "First", index: 0),
            Chartsheet("Chart", 1, Frame(0, 0, 300, 200)));

        var builder = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        ResourceLimitException refused = Should.Throw<ResourceLimitException>(() =>
            new LayoutEngine(Inputs(text, ResourceLimits.Defaults with { MaxPages = 1 }))
                .Layout(model, LayoutEngineRun.Options, builder));

        refused.Kind.ShouldBe(LimitKind.Pages);
    }

    private static DrawingFrame Frame(double xPt, double yPt, double wPt, double hPt) => new(
        DrawingFrameKind.GraphicFrame,
        GraphicFrameContent.Chart,
        new DrawingAnchor(
            DrawingAnchorKind.Absolute,
            From: null,
            To: null,
            new EmuVector(Emu(xPt), Emu(yPt)),
            new EmuVector(Emu(wPt), Emu(hPt))),
        Name: "Chart 1",
        Hidden: false,
        ChartPartName: "xl/charts/chart1.xml",
        ImagePartName: null,
        PictureSource.None,
        Content: null,
        PrintsWithSheet: true);

    private static long Emu(double pt) => (long)Math.Round(pt * 12_700.0);

    private static Sheet Chartsheet(string name, int index, params DrawingFrame[] frames) =>
        Of(kind: SheetKind.Chartsheet, name: name, index: index) with { Drawings = frames };

    private static HeaderFooter HeaderFooter(string header, string footer) =>
        new(null, null, null, null, header, footer, null, null, null, null);

    private static void Close(IrRect actual, IrRect expected)
    {
        actual.X.ShouldBe(expected.X, tolerance: LayoutConstants.Eps);
        actual.Y.ShouldBe(expected.Y, tolerance: LayoutConstants.Eps);
        actual.W.ShouldBe(expected.W, tolerance: LayoutConstants.Eps);
        actual.H.ShouldBe(expected.H, tolerance: LayoutConstants.Eps);
    }

    private static LayoutInputs Inputs(TextStage text, ResourceLimits? limits = null, IChartFramePainter? painter = null) => new(
        Styles([Xf()]),
        LayoutEngineRun.NormalFace,
        11.0,
        text.Fonts,
        text.Shaper,
        limits ?? ResourceLimits.Defaults,
        CfReferenceDate.DeterministicReferenceDate,
        "0.0.0",
        new string('0', 64),
        ChartPainter: painter);

    private static LayoutResult Layout(
        WorkbookModel model,
        IChartFramePainter? painter,
        ReportBuilder? builder = null,
        RenderOptions? options = null)
    {
        builder ??= new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(builder);
        return new LayoutEngine(Inputs(text, painter: painter)).Layout(model, options ?? LayoutEngineRun.Options, builder);
    }

    private static RenderOptions Selecting(params string[] sheets) => new(
        LayoutEngineRun.Options.Deterministic,
        LayoutEngineRun.Options.ReferenceDateTime,
        LayoutEngineRun.Options.Culture,
        LayoutEngineRun.Options.InputFileName,
        sheets);

    private static RenderOptions ActiveSheet(int index) => new(
        LayoutEngineRun.Options.Deterministic,
        LayoutEngineRun.Options.ReferenceDateTime,
        LayoutEngineRun.Options.Culture,
        LayoutEngineRun.Options.InputFileName,
        activeSheetIndex: index);

    private static WorkbookModel Model(params Sheet[] sheets) => new(
        DateSystem.Date1900,
        sheets,
        DefinedNames: [],
        DocProps: null,
        WorkbookDetections.None);
}
