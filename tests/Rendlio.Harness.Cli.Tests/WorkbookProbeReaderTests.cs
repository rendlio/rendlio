using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Rendlio.Ooxml;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §3 step 4's workbook half, over committed workbooks — and the whole source end to end, over
/// a workbook's own anchors and <c>@sqref</c>s mapped through a stated grid and pagination.
/// </summary>
/// <remarks>
/// <para><strong>Real packages, not authored ones, wherever a package can carry the case.</strong>
/// <c>spec/fixtures/CHT/detect-families/input.xlsx</c> holds eight <c>xdr:twoCellAnchor</c> chart
/// frames, <c>spec/fixtures/IMG/raster-transcode/input.xlsx</c> holds three
/// <c>xdr:oneCellAnchor</c> <em>pictures</em> — the discriminator's negative — and
/// <c>spec/fixtures/CF/dup-unique/input.xlsx</c> holds two <c>conditionalFormatting</c> blocks, one
/// of them a two-rectangle list. All three are already in <c>spec/excel-verdicts.json</c> with an
/// observed verdict, so this change commits no new workbook and needs no new ledger row.</para>
/// <para><strong>What an authored package is still for.</strong> No committed workbook has a
/// non-zero <c>xdr:colOff</c>, <c>rowOff</c> or <c>xdr:ext</c> (measured 2026-11-21 over all seven
/// that carry a drawing part), and none has a malformed <c>@sqref</c>. Those two cases are written
/// into a temporary package: bytes under <c>%TEMP%</c> are not committed under <c>spec/</c>, so the
/// verdict ledger does not reach them, and a fixture directory for them would owe an FS-13
/// §Fixtures row — which that table gives to prepared PDF pairs.</para>
/// <para><strong>The expected rectangles here are hand-computed, and that is now a choice rather
/// than the only option.</strong> The grid and the pagination below are stated — a small one whose
/// every number is legible in the assertion — and the arithmetic from them to each rectangle is
/// written out in <c>tests/Rendlio.Harness.Pipeline/README.md</c> §10. Two hand computations
/// agreeing is a weak oracle, so the case that closes it is elsewhere:
/// <c>LayoutProbeGeometryTests</c> runs the same workbooks through FS-03 §13.1's real probe and
/// takes its expectations from the engine's own metrics. What stays here is the reader's own
/// behaviour and the mapping over a grid nobody has to look up.</para>
/// </remarks>
public sealed class WorkbookProbeReaderTests
{
    private const string ChartWorkbook = "spec/fixtures/CHT/detect-families/input.xlsx";
    private const string PictureWorkbook = "spec/fixtures/IMG/raster-transcode/input.xlsx";
    private const string CfWorkbook = "spec/fixtures/CF/dup-unique/input.xlsx";

    /// <summary>
    /// The tree's only hand-authored Markup Compatibility package, over a <em>worksheet</em> part.
    /// </summary>
    /// <remarks>
    /// <c>Rendlio.Ooxml.Tests</c> owns it (<c>ParseFixtures.McAlternateContent</c>) and reads it for
    /// FS-01 §2.3's own three outcomes. It is read here for the one thing it is the only committed
    /// workbook able to say: that the probe resolves what §2.3 resolves and refuses only over what
    /// it drops, in one part that carries both.
    /// </remarks>
    private const string MceWorkbook = "spec/fixtures/PARSE/mc-alternatecontent/input.xlsx";

    /// <summary>The tree's one desktop-Excel save holding <c>chartEx</c> charts.</summary>
    private const string ChartExWorkbook = "spec/fixtures/CHT/chartex/input.xlsx";

    /// <summary>
    /// The <c>a:graphicData/@uri</c> Excel writes on a <c>chartEx</c> frame, which FS-13 §3 step 4
    /// deliberately does not admit (RE-1338).
    /// </summary>
    private const string ChartExGraphicUri = "http://schemas.microsoft.com/office/drawing/2014/chartex";

    /// <summary>
    /// The namespace the <c>mc:Choice Requires="cx1"</c> around such a frame binds — a different
    /// year from <see cref="ChartExGraphicUri"/>, and both load-bearing.
    /// </summary>
    private const string ChartExChoiceNamespace =
        "http://schemas.microsoft.com/office/drawing/2015/9/8/chartex";

    /// <summary>
    /// A grid wide and tall enough for <c>CHT/detect-families</c>'s anchors: 35 columns of 48 pt and
    /// 17 rows of 15 pt.
    /// </summary>
    /// <remarks>
    /// Its last anchor runs to <c>xdr:col</c> 34 and <c>xdr:row</c> 16 — columns 35 and 17 once
    /// 1-based — so anything smaller would refuse a frame the workbook holds and the run would say
    /// so rather than measure it, which is a different (and also asserted) row.
    /// </remarks>
    private static SheetProbeGeometry ChartGeometry => new(
        new SheetProbeGrid([.. Enumerable.Repeat(48.0, 35)], [.. Enumerable.Repeat(15.0, 17)]),
        [new SheetProbePage(1, 1, 17, 1, 35, 36.0, 36.0, 1.0)]);

    /// <summary>
    /// README §10's grid and pagination: eight 48 pt columns, twelve 15 pt rows, two pages split
    /// between rows 6 and 7 and both anchored at (72, 90) at 100 %.
    /// </summary>
    private static SheetProbeGeometry CfGeometry => new(
        new SheetProbeGrid([.. Enumerable.Repeat(48.0, 8)], [.. Enumerable.Repeat(15.0, 12)]),
        [
            new SheetProbePage(1, 1, 6, 1, 8, 72.0, 90.0, 1.0),
            new SheetProbePage(2, 7, 12, 1, 8, 72.0, 90.0, 1.0),
        ]);

    [Fact]
    public void The_two_namespaces_the_reader_matches_are_the_ones_the_committed_drawing_declares()
    {
        // Double entry against the artefact rather than against a second copy of the string: the
        // chart URI is also Rendlio.Charts.ChartParts.ChartNamespace, and that project is
        // deliberately not referenced from tests/Rendlio.Harness.Cli.
        string drawing = Part(Absolute(ChartWorkbook), "xl/drawings/drawing1.xml");

        // No custom message on either: Shouldly's ShouldContain(string, string) binds to the
        // char-predicate overload and does not compile.
        // A failure here is the reader matching a namespace, or a chart discriminator, the committed
        // drawing does not declare.
        drawing.ShouldContain("xmlns:xdr=\"" + WorkbookProbeReader.SpreadsheetDrawingNamespace + "\"");
        drawing.ShouldContain("uri=\"" + WorkbookProbeReader.ChartGraphicUri + "\"");
    }

    [Fact]
    public void Every_two_cell_chart_anchor_of_a_committed_workbook_is_read_with_its_cells_one_based()
    {
        WorkbookProbeOutcome outcome = new WorkbookProbeReader(Absolute(ChartWorkbook)).Read();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

        WorkbookProbeSet set = outcome.Set.ShouldNotBeNull();

        set.CfRanges.ShouldBeEmpty("that workbook states no conditionalFormatting");
        set.ChartFrames.Count.ShouldBe(8, "the drawing part holds eight graphicFrame anchors");
        set.ChartFrames.ShouldAllBe(frame => frame.SheetName == "Sales");
        set.ChartFrames.ShouldAllBe(frame => frame.IsTwoCell);

        // xdr:col/xdr:row count from zero, so the first anchor's `<col>3</col><row>1</row>` is
        // column 4, row 2, and its `<col>6</col><row>16</row>` is column 7, row 17. Every offset in
        // that part is 0.
        set.ChartFrames[0].From.ShouldBe(new AnchorCell(4, 0.0, 2, 0.0));
        set.ChartFrames[0].To.ShouldBe(new AnchorCell(7, 0.0, 17, 0.0));

        // The eight frames step four columns at a time, which is what says the reader kept the
        // anchors apart rather than reading one corner eight times.
        set.ChartFrames.Select(frame => frame.From.Col1).ShouldBe([4, 8, 12, 16, 20, 24, 28, 32]);
        set.ChartFrames.Select(frame => frame.To!.Value.Col1).ShouldBe([7, 11, 15, 19, 23, 27, 31, 35]);
        set.ChartFrames.ShouldAllBe(frame => frame.ExtWidthPt == null && frame.ExtHeightPt == null);
    }

    [Fact]
    public void An_anchored_picture_is_not_a_chart_frame()
    {
        // FS-13 §3 step 4 asks for chart frames and names both anchor elements as their source, so
        // the element is not the discriminator. IMG/raster-transcode's three oneCellAnchors hold
        // xdr:pic, and a probe box over a bitmap would carry §3.1's chart attribution with it.
        WorkbookProbeOutcome outcome = new WorkbookProbeReader(Absolute(PictureWorkbook)).Read();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

        WorkbookProbeSet set = outcome.Set.ShouldNotBeNull();

        set.ChartFrames.ShouldBeEmpty();
        set.CfRanges.ShouldBeEmpty();

        // A control on the negative: the part really does hold three anchors, so the empty list
        // above is a discriminator that ran rather than a walk that found nothing.
        Part(Absolute(PictureWorkbook), "xl/drawings/drawing1.xml")
            .Split("<xdr:oneCellAnchor", StringSplitOptions.None)
            .Length
            .ShouldBe(4);
    }

    [Fact]
    public void A_chartex_frame_the_walk_does_reach_is_not_a_chart_frame()
    {
        // FS-13 §3's RE-1338 decision, at the discriminator. The first of that decision's two
        // independent reasons is the one a committed package cannot state: Excel's own chartEx
        // frames sit behind an `mc:Choice Requires="cx1"` FS-01 §2.3 rejects, so the walk is handed
        // the `mc:Fallback`'s `xdr:sp` and the discriminator is never asked at all. Written
        // unwrapped, it IS asked — which is both how the reason is shown to be independent and the
        // shape Excel's own bytes take once RE-1321 widens `OoxmlNamespaces.Understood`.
        //
        // Two anchors rather than one, for the reason the picture row above gives: the second
        // carries `ChartGraphicUri` and IS a frame, so an empty list could not pass for a walk that
        // had stopped reading anchors.
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: Sheet(),
            drawing: "<xdr:wsDr xmlns:xdr=\"" + WorkbookProbeReader.SpreadsheetDrawingNamespace
                + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">"
                + "<xdr:twoCellAnchor>"
                + "<xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff>"
                + "<xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"
                + "<xdr:to><xdr:col>2</xdr:col><xdr:colOff>0</xdr:colOff>"
                + "<xdr:row>2</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>"
                + "<xdr:graphicFrame><a:graphic><a:graphicData uri=\""
                + ChartExGraphicUri + "\"/></a:graphic></xdr:graphicFrame>"
                + "<xdr:clientData/></xdr:twoCellAnchor>"
                + "<xdr:twoCellAnchor>"
                + "<xdr:from><xdr:col>4</xdr:col><xdr:colOff>0</xdr:colOff>"
                + "<xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"
                + "<xdr:to><xdr:col>6</xdr:col><xdr:colOff>0</xdr:colOff>"
                + "<xdr:row>2</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>"
                + "<xdr:graphicFrame><a:graphic><a:graphicData uri=\""
                + WorkbookProbeReader.ChartGraphicUri + "\"/></a:graphic></xdr:graphicFrame>"
                + "<xdr:clientData/></xdr:twoCellAnchor></xdr:wsDr>");

        WorkbookProbeSet set = new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull(
            "the package carries no wrapper at all, so both anchors reach the walk");

        ChartFrame frame = set.ChartFrames.ShouldHaveSingleItem(
            "step 4's discriminator is the DrawingML chart URI alone, and a chartEx frame carries "
            + "its own. Two frames here means WorkbookProbeReader.ChartGraphicUri has been widened "
            + "to the pair — which is RE-1321's to do, and it owes FS-13 §3's decision and that "
            + "constant's remarks the same edit.");

        // Which one survived, not merely how many: `xdr:col` counts from zero, so the ChartML
        // anchor's `<col>4</col>` is column 5 and the chartEx one's `<col>0</col>` is column 1.
        frame.From.Col1.ShouldBe(
            5,
            "the frame that is read must be the ChartML one, not the chartEx one");
    }

    [Fact]
    public void The_namespace_excels_chartex_choice_requires_is_outside_the_engines_understood_set()
    {
        // FS-13 §3's second independent reason, which is not this project's to hold — and the
        // tripwire for the half of it that arrives here for free. This probe resolves through
        // `Rendlio.Ooxml`'s own filter, so widening `Understood` with `cx1` starts handing the walk
        // Excel's `xdr:graphicFrame` with nothing in the harness changed, while the discriminator
        // stays spelled and pinned in tests/Rendlio.Harness.Cli. Nothing else in this tree reddens
        // on that half alone: Fs05Open13ChartExFixtureTests pins the markup, not this membership.
        //
        // The same shape, and for the same stated reason, as the `x15` membership the drop census
        // below asserts rather than assumes.
        OoxmlNamespaces.Understood.ShouldNotContain(
            ChartExChoiceNamespace,
            "cx1 is now in OoxmlNamespaces.Understood, so Excel's chartEx graphicFrame reaches "
            + "step 4's walk. FS-13 §3 (RE-1338) states that this half arrives here for free and "
            + "the discriminator does not — the half RE-1321 widens is the private "
            + "DrawingReader.Graphic(), which no probe calls. Landing it without widening "
            + "WorkbookProbeReader.ChartGraphicUri to the pair leaves the harness reading a frame "
            + "the engine calls a chart and calling it something else. Widen that constant and "
            + "refresh FS-13 §3's decision, the constant's remarks and "
            + "tests/Rendlio.Harness.Pipeline/README.md §10 in the same change.");
    }

    [Fact]
    public void The_committed_chartex_save_carries_no_uri_step_4_admits()
    {
        // Double entry against the artefact, the way the namespace pin above is: the two chartEx
        // constants this file spells are Excel's own bytes rather than a memory of them, and FS-13
        // §3's decision was measured from this package. What this adds to
        // Rendlio.Charts.Tests.Fs05Open13ChartExFixtureTests — which pins the same two URIs through
        // an XML read — is the negative against step 4's discriminator: no frame in the tree's one
        // chartEx save carries a URI this walk admits, whatever FS-01 §2.3 does with the wrapper.
        string drawing = Part(Absolute(ChartExWorkbook), "xl/drawings/drawing1.xml");

        drawing.ShouldContain(
            "uri=\"" + ChartExGraphicUri + "\"",
            Case.Sensitive,
            "FS-13 §3's decision was measured from this drawing part, and this is the URI it "
            + "records Excel writing on a chartEx frame");
        drawing.ShouldContain(
            "xmlns:cx1=\"" + ChartExChoiceNamespace + "\"",
            Case.Sensitive,
            "the Choice binds the prefix it requires, and that namespace is the one the sibling "
            + "row above holds against OoxmlNamespaces.Understood");
        drawing.ShouldNotContain(
            "uri=\"" + WorkbookProbeReader.ChartGraphicUri + "\"",
            Case.Sensitive,
            "a chartEx save carrying the DrawingML chart URI would make FS-13 §3's first reason "
            + "false, and a probe box would follow from the bytes rather than from the rule");
    }

    [Fact]
    public void A_workbook_with_neither_is_a_read_that_found_nothing_rather_than_a_failure()
    {
        // The seam's own distinction, at the reader: `Available` with an empty set is a measurement
        // about the workbook. RegionSources then records it with no HRN013.
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [
                RegionSources.WorkbookProbes(
                    new WorkbookProbeReader(Absolute(PictureWorkbook)),
                    new StubGeometry(ChartGeometry)),
            ]);

        set.Regions.ShouldBeEmpty();
        set.Diagnostics.ShouldBeEmpty();
        set.Sources.ShouldBe([new RegionSourceRecord(RegionSources.WorkbookProbesName, true, null, 0)]);
    }

    [Fact]
    public void A_workbook_with_neither_records_no_hrn013_though_the_layout_half_is_unavailable()
    {
        // FS-13 §3 step 4, consequence (a): "A workbook holding neither a chart frame nor a CF range
        // records no HRN013 at all: the geometry half is asked once per sheet the probe set names,
        // so it is never asked, and the run records a measured empty set." A half that is never
        // asked cannot become a diagnostic, however unavailable it is — so the layout half here is
        // one that refuses every sheet, which is the only shape that can tell the two apart.
        //
        // The row above is NOT this row. It pairs the same workbook with an AVAILABLE stub, so it
        // passes whether the half was consulted or skipped; only an unavailable half can tell those
        // two apart, and which of them holds is the whole difference between a measured empty
        // region list and an HRN013 an operator has to read.
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [
                RegionSources.WorkbookProbes(
                    new WorkbookProbeReader(Absolute(PictureWorkbook)),
                    new RefusingGeometry()),
            ]);

        set.Regions.ShouldBeEmpty();
        set.Diagnostics.ShouldBeEmpty();
        set.Sources.ShouldBe([new RegionSourceRecord(RegionSources.WorkbookProbesName, true, null, 0)]);

        // The control, same reader and same refusing half over a workbook that DOES hold frames: it
        // records the HRN013. Without it an empty `Diagnostics` above would also be what a broken
        // diagnostic route looks like, and the row would pass over the defect it exists to catch.
        RegionSet chartful = RegionSources.Collect(
            "PUB-0001",
            [
                RegionSources.WorkbookProbes(
                    new WorkbookProbeReader(Absolute(ChartWorkbook)),
                    new RefusingGeometry()),
            ]);

        chartful.Diagnostics.ShouldHaveSingleItem().Line.ShouldContain("HRN013");
    }

    [Fact]
    public void Every_sqref_rectangle_of_a_committed_workbook_is_read_including_the_repeat()
    {
        WorkbookProbeOutcome outcome = new WorkbookProbeReader(Absolute(CfWorkbook)).Read();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

        WorkbookProbeSet set = outcome.Set.ShouldNotBeNull();

        set.ChartFrames.ShouldBeEmpty();

        // Two blocks: `sqref="A1:A8 C1:C4"` then `sqref="A1:A8"`. Three rectangles, in document
        // order, with A1:A8 twice — FS-13 OPEN-25's implemented reading.
        set.CfRanges.ShouldAllBe(range => range.SheetName == "Dups");
        set.CfRanges.Select(range => range.Box).ShouldBe(
        [
            new CellBox(1, 1, 8, 1),
            new CellBox(1, 3, 4, 3),
            new CellBox(1, 1, 8, 1),
        ]);
    }

    [Fact]
    public void A_committed_workbooks_ranges_map_to_hand_computed_per_page_rectangles()
    {
        // End to end over real bytes: CF/dup-unique's own three rectangles through README §10's
        // grid and pagination. A1:A8 is sheet y 0..120 and page 1 shows y 0..90, so it is on both
        // pages; C1:C4 is y 0..60 and is on page 1 alone. 2 + 1 + 2 = five regions.
        RegionSourceOutcome outcome = RegionSources.WorkbookProbes(
            new WorkbookProbeReader(Absolute(CfWorkbook)),
            new StubGeometry(CfGeometry)).Collect();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);
        outcome.Regions.Select(region => (region.Page, region.Kind, region.Bounds)).ShouldBe(
        [
            (1, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 90.0)),
            (2, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 30.0)),
            (1, RegionKind.Cf, new RectPt(168.0, 90.0, 48.0, 60.0)),
            (1, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 90.0)),
            (2, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 30.0)),
        ]);
    }

    [Fact]
    public void A_committed_workbooks_chart_anchors_map_to_hand_computed_per_page_rectangles()
    {
        // The first anchor: column 4 starts at 3 x 48 = 144, row 2 at 15; column 7 at 6 x 48 = 288,
        // row 17 at 16 x 15 = 240. The page is anchored at (36, 36) at 100 %, so the frame is
        // (36 + 144, 36 + 15) 144 x 225. The eight frames then step 4 x 48 = 192 pt apart.
        RegionSourceOutcome outcome = RegionSources.WorkbookProbes(
            new WorkbookProbeReader(Absolute(ChartWorkbook)),
            new StubGeometry(ChartGeometry)).Collect();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);
        outcome.Regions.Count.ShouldBe(8);
        outcome.Regions.ShouldAllBe(region => region.Page == 1 && region.Kind == RegionKind.Chart);
        outcome.Regions[0].Bounds.ShouldBe(new RectPt(180.0, 51.0, 144.0, 225.0));
        outcome.Regions[1].Bounds.ShouldBe(new RectPt(372.0, 51.0, 144.0, 225.0));
        outcome.Regions.Select(region => region.Bounds.LeftPt).ShouldBe(
            [180.0, 372.0, 564.0, 756.0, 948.0, 1140.0, 1332.0, 1524.0]);
        outcome.Regions.ShouldAllBe(region => region.Bounds.HeightPt == 225.0);
    }

    [Fact]
    public void A_frame_the_grid_does_not_reach_is_refused_and_named_rather_than_placed()
    {
        // The same workbook against a grid two columns short of its last anchor. Clamping would put
        // a chart probe box, and §3.1's chart attribution with it, over columns the file never
        // anchored anything to.
        RegionSourceOutcome outcome = RegionSources.WorkbookProbes(
            new WorkbookProbeReader(Absolute(ChartWorkbook)),
            new StubGeometry(new SheetProbeGeometry(
                new SheetProbeGrid([.. Enumerable.Repeat(48.0, 33)], [.. Enumerable.Repeat(15.0, 17)]),
                [new SheetProbePage(1, 1, 17, 1, 33, 36.0, 36.0, 1.0)]))).Collect();

        outcome.Available.ShouldBeFalse();
        outcome.Regions.ShouldBeEmpty();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("chart frame anchored at r2c32");
        outcome.UnavailableReason.ShouldContain("outside the grid metrics");
        outcome.UnavailableReason.ShouldContain(ChartWorkbook);
    }

    [Fact]
    public void The_layout_half_is_unavailable_and_the_hrn013_says_what_the_workbook_half_read()
    {
        // FS-13 §3 step 4's recorded-empty rule. Since RE-1086 the geometry half of a real run
        // answers, so what this row measures is the shape of the diagnostic for the refusals that
        // remain — a package FS-01 §3.1's read will not open, an FS-12 §5 cap in either stage, a
        // locale outside FS-02 §15.4's set. The refusal itself is a stub, because the assertion is
        // about how the SOURCE composes one, not about which of the three produced it.
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [
                RegionSources.WorkbookProbes(
                    new WorkbookProbeReader(Absolute(ChartWorkbook)),
                    new RefusingGeometry()),
            ]);

        set.Regions.ShouldBeEmpty();
        set.Sources.ShouldHaveSingleItem().Available.ShouldBeFalse();
        set.Sources[0].RegionCount.ShouldBe(0);

        string line = set.Diagnostics.ShouldHaveSingleItem().Line;

        line.ShouldStartWith("HRN013: Region source workbook-probes unavailable for PUB-0001: ");
        line.ShouldContain(RefusingGeometry.Reason);
        line.ShouldContain("8 chart frame(s) and 0 CF range(s)");
        set.Diagnostics[0].IsError.ShouldBeFalse("FS-13's Severity column reads 'warn' for HRN013");

        // An empty set that was measured and an empty set that was never read are the two things
        // this row keeps apart: the count above is the only place the difference is legible.
        line.ShouldNotContain("no workbook");
    }

    [Fact]
    public void A_whole_column_sqref_reaches_per_page_rectangles_end_to_end()
    {
        // The whole path over real bytes: `A:A` in a worksheet part, expanded by FS-01 §4.6 to
        // 1 048 576 rows, clipped by OPEN-27 to README §10.1's twelve, and mapped to one rectangle
        // per page. No committed workbook states a band `@sqref` — every one of the CF fixtures
        // spells its ranges out — so this case is authored, and it is the commonest real CF shape.
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: "<worksheet xmlns=\"" + Main + "\"><sheetData/>"
                + "<conditionalFormatting sqref=\"A:A\"/></worksheet>",
            drawing: null);

        WorkbookProbeSet set = new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull();

        set.CfRanges.ShouldHaveSingleItem().Box.ShouldBe(new CellBox(1, 1, 1_048_576, 1));

        RegionSourceOutcome outcome = RegionSources.WorkbookProbes(
            new WorkbookProbeReader(path),
            new StubGeometry(CfGeometry)).Collect();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);
        outcome.Regions.Select(region => (region.Page, region.Kind, region.Bounds)).ShouldBe(
        [
            (1, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 90.0)),
            (2, RegionKind.Cf, new RectPt(72.0, 90.0, 48.0, 90.0)),
        ]);
    }

    [Fact]
    public void A_missing_workbook_is_recorded_by_its_repo_relative_path()
    {
        WorkbookProbeOutcome outcome = new WorkbookProbeReader(
            Absolute("spec/fixtures/CHT/detect-families/not-there.xlsx")).Read();

        outcome.Available.ShouldBeFalse();
        outcome.UnavailableReason.ShouldBe(
            "there is no workbook at spec/fixtures/CHT/detect-families/not-there.xlsx");
    }

    [Fact]
    public void A_file_that_is_not_a_package_is_recorded_rather_than_thrown()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "input.xlsx");
        File.WriteAllText(path, "this is not a package");

        WorkbookProbeOutcome outcome = new WorkbookProbeReader(path).Read();

        outcome.Available.ShouldBeFalse();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("not a readable package");
    }

    [Fact]
    public void A_non_zero_emu_offset_becomes_points_at_the_parse_boundary()
    {
        // No committed workbook has one, so the case is authored: 914 400 EMU is 72 pt exactly and
        // 457 200 is 36 pt. FS-00 §6 puts the conversion here, so nothing downstream sees an EMU.
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: "<worksheet xmlns=\"" + Main + "\"><sheetData/></worksheet>",
            drawing: Anchor(
                "<xdr:from><xdr:col>1</xdr:col><xdr:colOff>914400</xdr:colOff>"
                + "<xdr:row>2</xdr:row><xdr:rowOff>457200</xdr:rowOff></xdr:from>"
                + "<xdr:to><xdr:col>4</xdr:col><xdr:colOff>190500</xdr:colOff>"
                + "<xdr:row>5</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>"));

        WorkbookProbeSet set = new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull();

        set.ChartFrames.ShouldHaveSingleItem().From.ShouldBe(new AnchorCell(2, 72.0, 3, 36.0));
        set.ChartFrames[0].To.ShouldBe(new AnchorCell(5, 15.0, 6, 0.0));
    }

    [Fact]
    public void A_signed_anchor_offset_is_read_the_same_whatever_the_machines_culture_spells_a_sign()
    {
        // The ambient culture is the one input neither the corpus nor the rig chooses, and this is
        // the parse it can reach: `NumberStyles.Integer` includes `AllowLeadingSign`, which reads
        // the sign off `NumberFormatInfo.NegativeSign`, so a parse that lost its invariant provider
        // refuses a negative offset on a machine that spells the sign anything else. `TryNumber`
        // answers false, `Assign` is never called for that leaf, and the corner keeps the zero it
        // was default-constructed with — a frame silently moved to its cell's edge rather than a
        // refusal. ECMA-376's ST_Coordinate is signed and `Corner`'s remarks say an offset is
        // bounded by nothing, so a negative one is well-formed input rather than a hostile shape;
        // this row is also the only one that reads one at all.
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: "<worksheet xmlns=\"" + Main + "\"><sheetData/></worksheet>",
            drawing: Anchor(
                "<xdr:from><xdr:col>1</xdr:col><xdr:colOff>-12700</xdr:colOff>"
                + "<xdr:row>2</xdr:row><xdr:rowOff>914400</xdr:rowOff></xdr:from>"
                + "<xdr:to><xdr:col>4</xdr:col><xdr:colOff>190500</xdr:colOff>"
                + "<xdr:row>5</xdr:row><xdr:rowOff>-457200</xdr:rowOff></xdr:to>"));

        ChartFrame hostile = InHostileCulture(() =>
            new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull().ChartFrames.ShouldHaveSingleItem());

        // -12 700 EMU is -1 pt and -457 200 is -36 pt, both recorded rather than clamped to zero.
        hostile.From.ShouldBe(new AnchorCell(2, -1.0, 3, 72.0));
        hostile.To.ShouldBe(new AnchorCell(5, 15.0, 6, -36.0));

        // The same bytes under the culture the suite itself runs in. Asserting the two are equal is
        // what makes this invariance rather than one culture's answer written down twice.
        new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull().ChartFrames
            .ShouldHaveSingleItem()
            .ShouldBe(hostile);
    }

    [Fact]
    public void A_one_cell_anchor_carries_its_extent_and_no_far_corner()
    {
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: "<worksheet xmlns=\"" + Main + "\"><sheetData/></worksheet>",
            drawing: Anchor(
                "<xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff>"
                + "<xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"
                + "<xdr:ext cx=\"914400\" cy=\"457200\"/>",
                element: "oneCellAnchor"));

        WorkbookProbeSet set = new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull();

        ChartFrame frame = set.ChartFrames.ShouldHaveSingleItem();

        frame.IsTwoCell.ShouldBeFalse();
        frame.From.ShouldBe(new AnchorCell(1, 0.0, 1, 0.0));
        frame.ExtWidthPt.ShouldBe(72.0);
        frame.ExtHeightPt.ShouldBe(36.0);
    }

    [Fact]
    public void The_second_corners_coordinates_do_not_land_on_the_first()
    {
        // The walk's own failure mode, and the reason the leaf values are taken off the Text node
        // rather than with ReadElementContentAsString: that call leaves the reader past the leaf's
        // end tag, so the enclosing `</xdr:from>` is consumed and the `to` corner is written into
        // the `from` one. The two corners here share no coordinate, so that mistake cannot pass.
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: "<worksheet xmlns=\"" + Main + "\"><sheetData/></worksheet>",
            drawing: Anchor(
                "<xdr:from><xdr:col>1</xdr:col><xdr:colOff>12700</xdr:colOff>"
                + "<xdr:row>2</xdr:row><xdr:rowOff>25400</xdr:rowOff></xdr:from>"
                + "<xdr:to><xdr:col>3</xdr:col><xdr:colOff>38100</xdr:colOff>"
                + "<xdr:row>4</xdr:row><xdr:rowOff>50800</xdr:rowOff></xdr:to>"));

        ChartFrame frame = new WorkbookProbeReader(path).Read().Set!.ChartFrames.ShouldHaveSingleItem();

        frame.From.ShouldBe(new AnchorCell(2, 1.0, 3, 2.0));
        frame.To.ShouldBe(new AnchorCell(4, 3.0, 5, 4.0));
    }

    [Theory]
    [InlineData("A1", 1, 1, 1, 1)]
    [InlineData("$B$3", 3, 2, 3, 2)]
    [InlineData("A1:B5", 1, 1, 5, 2)]
    [InlineData("B5:A1", 1, 1, 5, 2)]
    [InlineData("$A$1:$B$5", 1, 1, 5, 2)]
    [InlineData("XFD1048576", 1_048_576, 16_384, 1_048_576, 16_384)]
    [InlineData("A:C", 1, 1, 1_048_576, 3)]
    [InlineData("C:A", 1, 1, 1_048_576, 3)]
    [InlineData("2:4", 2, 1, 4, 16_384)]
    // The markers that ARE legitimate, so the refusals added beside this theory cannot be satisfied
    // by a scanner that refuses every `$`: a band's corners may each be absolute.
    [InlineData("$A:$C", 1, 1, 1_048_576, 3)]
    [InlineData("$2:$4", 2, 1, 4, 16_384)]
    public void One_sqref_token_is_read_the_way_fs01_states_the_grammar(
        string token,
        int row1,
        int col1,
        int row2,
        int col2)
    {
        // FS-04 §1's "A1 ranges" and FS-01 §4.2/§4.6, as ConditionalFormattingReader reads them: a
        // cell, a rectangle, and the two whole-band forms expanded to the extent §4.6 states. The
        // `$` markers are accepted and discarded, because a CF range names a fixed area.
        List<CellBox> boxes = [];

        WorkbookProbeReader.Sqref(token, boxes, out string? refused).ShouldBeTrue(refused);
        boxes.ShouldHaveSingleItem().ShouldBe(new CellBox(row1, col1, row2, col2));
    }

    [Fact]
    public void A_sqref_list_yields_one_rectangle_per_token_and_null_yields_none()
    {
        List<CellBox> boxes = [];

        WorkbookProbeReader.Sqref("A1:A8   C1:C4\tE2", boxes, out _).ShouldBeTrue();
        boxes.ShouldBe([new CellBox(1, 1, 8, 1), new CellBox(1, 3, 4, 3), new CellBox(2, 5, 2, 5)]);

        boxes.Clear();
        WorkbookProbeReader.Sqref(null, boxes, out _).ShouldBeTrue();
        boxes.ShouldBeEmpty();

        boxes.Clear();
        WorkbookProbeReader.Sqref("   ", boxes, out _).ShouldBeTrue();
        boxes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("1A")]
    [InlineData("AAAA1")]
    [InlineData("A1:B2:C3")]
    [InlineData("A0")]
    [InlineData("XFE1")]
    [InlineData("A1048577")]
    [InlineData("A:3")]
    [InlineData("1:C")]
    [InlineData("$")]
    [InlineData("a1")]
    // A `$` introduces the part that follows it, so one with nothing after it is markup no producer
    // writes and no rule interprets — `A1Reference.Scan`'s own words, and its two conditions: a
    // column token may not carry the marker that would have introduced digits, and a bare row may
    // not carry both markers. `A$` and `$$1` were accepted before this round.
    [InlineData("A$")]
    [InlineData("$A$")]
    [InlineData("$$1")]
    [InlineData("A$:C$")]
    [InlineData("$$1:$$3")]
    // The controls for the same rule: these are refused by the trailing-length check instead,
    // because the digit loop stops at the `$` and the token is not consumed to the end. Without
    // them the two conditions above could be satisfied by a scanner that refused every `$`.
    [InlineData("A1$")]
    [InlineData("$A1$")]
    [InlineData("1$")]
    [InlineData("$1$")]
    // And a bare band token with no `:` is not expanded — `ConditionalFormattingReader` states the
    // same, "§4.6's grammar spells both" — so a marker on one is refused for that reason and not
    // for the marker's sake.
    [InlineData("$1")]
    [InlineData("$A")]
    // A row number wider than an `int`. Bounded after the accumulation instead of inside it, each
    // of these wraps modulo 2^32 and lands back inside the grid — `A4294967396` becomes row 100 —
    // so the probe would place a box at a row the file never named. Refusing it is the engine's own
    // shape (`A1Reference.TryRow` guards inside its loop) and the difference is not visible from
    // `A1048577`, which is one past the edge and refuses either way.
    [InlineData("A4294967396")]
    [InlineData("A8589934692")]
    [InlineData("A4294968296")]
    [InlineData("A99999999999999999999")]
    [InlineData("A1:A4294967396")]
    // Column letters overflow the accumulator the same way, but nothing wraps back into range: a
    // length check after the loop refuses this token too, so this row pins the refusal and NOT the
    // in-loop bail beside it — measured, by removing that bail and watching every row still pass.
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAA1")]
    public void A_token_that_names_no_cells_is_reported_rather_than_repaired(string token)
    {
        // The engine answers each of these with W1016 and drops the range; the probe has no W-code,
        // so it refuses instead — a range nobody could place must not pass for a range that is not
        // there. Lower case is refused because FS-01 §4.2 writes the grammar uppercase-only
        // (FS-01 carries the Open row that would widen it; its id is not cited here, because this
        // suite's Open census resolves every one it finds against FS-13's table).
        List<CellBox> boxes = [];

        WorkbookProbeReader.Sqref(token, boxes, out string? refused).ShouldBeFalse();
        refused.ShouldBe(token);
        boxes.ShouldBeEmpty();
    }

    [Fact]
    public void A_malformed_sqref_makes_the_source_unavailable_and_names_the_token_and_the_sheet()
    {
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: "<worksheet xmlns=\"" + Main + "\"><sheetData/>"
                + "<conditionalFormatting sqref=\"A1:A4 1A\"/></worksheet>",
            drawing: null);

        WorkbookProbeOutcome outcome = new WorkbookProbeReader(path).Read();

        outcome.Available.ShouldBeFalse();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("'1A'");
        outcome.UnavailableReason.ShouldContain("Probed");
        outcome.UnavailableReason.ShouldContain("names no cells");
    }

    [Theory]
    [InlineData("xl/workbook.xml")]
    [InlineData("xl/worksheets/sheet1.xml")]
    [InlineData("xl/drawings/drawing1.xml")]
    public void A_wrapper_the_filter_resolves_is_read_and_the_part_measured(string part)
    {
        // The inversion of what this row asserted before RE-1093. FS-01 §2.3 requires
        // `mc:AlternateContent` be resolved before a consumer reads it, and RE-1076 landed the
        // report-free overload of the engine's own resolver — no `ReportBuilder` in the signature,
        // so `HrnTableTests.The_tool_cannot_reach_a_compat_report` still holds. Every part is now
        // read THROUGH it, so a wrapper §2.3 can resolve is no longer a refusal: the regions are
        // the ones the wrapper-free control produces, which is the next row.
        //
        // One row per part the reader opens, and the fourth walk — `Anchor` — is the drawing row:
        // `Package` puts the wrapper inside the anchor, the one position that walk's caller never
        // reaches. That the filter covers it without either walk holding a rule is the whole of
        // what a decorator buys over "a helper is something a reader can forget to call".
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: Sheet(),
            drawing: Drawing(),
            mceIn: part,
            mceDropped: false);

        WorkbookProbeSet set = new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull(
            $"{part}'s mc:AlternateContent has an mc:Fallback, so FS-01 §2.3 resolves it");

        set.CfRanges.Select(range => range.Box).ShouldBe([new CellBox(1, 1, 4, 1)]);
        set.ChartFrames.ShouldHaveSingleItem().From.ShouldBe(new AnchorCell(1, 0.0, 1, 0.0));
    }

    [Fact]
    public void The_same_package_without_the_wrapper_is_read_so_the_refusal_is_the_wrapper_and_not_the_bytes()
    {
        // The control for the rows above and below. Without it, a `Package` helper that had simply
        // stopped producing a readable package would satisfy every one of them.
        using var temp = new TempDirectory();
        string path = Package(temp, sheet: Sheet(), drawing: Drawing());

        WorkbookProbeSet set = new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull();

        set.CfRanges.Select(range => range.Box).ShouldBe([new CellBox(1, 1, 4, 1)]);
        set.ChartFrames.ShouldHaveSingleItem().From.ShouldBe(new AnchorCell(1, 0.0, 1, 0.0));
    }

    [Fact]
    public void The_branch_the_filter_takes_is_read_and_the_branch_it_rejects_is_not()
    {
        // The rows above would pass over a filter that read NEITHER branch, so this one puts the
        // same `conditionalFormatting` in both. `@Requires="un"` is outside
        // `OoxmlNamespaces.Understood`, so §2.3 takes the Fallback —
        // `spec/fixtures/PARSE/mc-alternatecontent/README.md` pins that as "from-fallback, never
        // from-rejected-choice" — and the range appears exactly ONCE beside the sheet's own.
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: Sheet(),
            drawing: null,
            mceIn: "xl/worksheets/sheet1.xml",
            mceDropped: false,
            mceBranch: "<conditionalFormatting xmlns=\"" + Main + "\" sqref=\"C1:C2\"/>");

        WorkbookProbeSet set = new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull();

        set.CfRanges.Select(range => range.Box).ShouldBe(
            [new CellBox(1, 1, 4, 1), new CellBox(1, 3, 2, 3)]);
    }

    [Fact]
    public void A_sheet_in_the_branch_the_filter_takes_is_spliced_to_depth_one_and_read()
    {
        // The workbook walk's own branch-content row, and it is what `TrySheets`' depth comment
        // claims: a `sheets` list's child inside a branch §2.3 takes arrives at the depth it would
        // have had written inline, so `inSheets` is still true of it and the sheet is read. The
        // filter subtracts two per spliced branch, and that arithmetic is the whole reason this
        // walk can keep testing `Depth == 1` after the wrap.
        //
        // The same `sheet` goes in both branches, so a reader that read past the wrapper would
        // report THREE sheets. `rId1` is reused deliberately: it resolves to the one worksheet part
        // the package holds, so the spliced sheet is read like any other and its ranges arrive
        // under its own name — which is how the row tells "read once" from "not read".
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: Sheet(),
            drawing: null,
            mceIn: "xl/workbook.xml",
            mceDropped: false,
            mceBranch: "<sheet name=\"Spliced\" sheetId=\"2\" r:id=\"rId1\"/>");

        WorkbookProbeSet set = new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull();

        set.CfRanges.Select(range => range.SheetName).ShouldBe(["Probed", "Spliced"]);
    }

    [Fact]
    public void A_drop_past_the_sheet_list_is_not_refused_over()
    {
        // `TrySheets` counts drops AFTER its loop, and that loop breaks at `</sheets>` — so a
        // wrapper past that tag is markup the walk never reads and must not refuse over. Held
        // because it is a rule this front wrote (the count moved below the loop) rather than one
        // main already had, and because the sibling rows would all pass without it.
        //
        // The same wrapper before `</sheets>` DOES refuse; that is the theory row above, and the
        // pair is what makes this one a statement about position rather than about the bytes.
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: Sheet(),
            drawing: null,
            mceIn: "xl/workbook.xml",
            mceBefore: "</workbook>");

        WorkbookProbeSet set = new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull(
            "the wrapper sits past `</sheets>`, where the sheet walk has already stopped");

        set.CfRanges.Select(range => range.Box).ShouldBe([new CellBox(1, 1, 4, 1)]);
    }

    [Theory]
    [InlineData("xl/workbook.xml")]
    [InlineData("xl/worksheets/sheet1.xml")]
    [InlineData("xl/drawings/drawing1.xml")]
    public void A_wrapper_the_filter_drops_refuses_the_source_and_names_the_part(string part)
    {
        // The other half, and the one the callback exists for. A wrapper with neither an understood
        // `mc:Choice` nor an `mc:Fallback` is FS-01 §2.3's W1029 case: the filter reads past it and
        // the content inside reaches nobody. The probe cannot tell what that was, and a region set
        // short by a chart frame reads exactly like a workbook that has none — FS-13 OPEN-25's own
        // argument, that the region count reaches `totalFindings`. So the source is refused.
        //
        // One row per walk again, because a walk that passed an empty delegate would swallow
        // precisely this and nothing else would notice.
        using var temp = new TempDirectory();
        string path = Package(temp, sheet: Sheet(), drawing: Drawing(), mceIn: part);

        WorkbookProbeOutcome outcome = new WorkbookProbeReader(path).Read();

        outcome.Available.ShouldBeFalse($"{part}'s mc:AlternateContent resolves to nothing");
        outcome.Set.ShouldBeNull();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain(part);
        outcome.UnavailableReason.ShouldContain("mc:AlternateContent");
        outcome.UnavailableReason.ShouldContain("FS-01 §2.3");
        outcome.UnavailableReason.ShouldContain("OPEN-26");
    }

    [Fact]
    public void A_rejected_choice_holding_the_chart_is_no_frame_rather_than_a_refusal()
    {
        // The position `TryChartFrames`' own loop cannot see, and the shape where reading past the
        // wrapper is worst: `mc:Choice Requires="un"` holds the chart `xdr:graphicFrame` and
        // `mc:Fallback` holds an `xdr:sp`. `un` resolves outside `OoxmlNamespaces.Understood`, so
        // FS-01 §2.3 takes the Fallback, and a Fallback holding a shape carries no
        // `a:graphicData/@uri` — so the engine's answer is NO chart frame. Before RE-1093 the probe
        // refused here; now it gives that answer, which is the whole point of consuming the filter.
        // An unfiltered read would report a frame, and report it as measured.
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: Sheet(),
            drawing: "<xdr:wsDr xmlns:xdr=\"" + WorkbookProbeReader.SpreadsheetDrawingNamespace
                + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\""
                + " xmlns:mc=\"" + OoxmlNamespaces.MarkupCompatibility + "\""
                + " xmlns:un=\"urn:not-understood\">"
                + "<xdr:twoCellAnchor>"
                + "<xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff>"
                + "<xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"
                + "<xdr:to><xdr:col>2</xdr:col><xdr:colOff>0</xdr:colOff>"
                + "<xdr:row>2</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>"
                + "<mc:AlternateContent>"
                + "<mc:Choice Requires=\"un\">"
                + "<xdr:graphicFrame><a:graphic><a:graphicData uri=\""
                + WorkbookProbeReader.ChartGraphicUri + "\"/></a:graphic></xdr:graphicFrame>"
                + "</mc:Choice>"
                + "<mc:Fallback><xdr:sp><xdr:spPr/></xdr:sp></mc:Fallback>"
                + "</mc:AlternateContent>"
                + "<xdr:clientData/></xdr:twoCellAnchor></xdr:wsDr>");

        WorkbookProbeSet set = new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull(
            "the wrapper resolves, so the drawing part is read");

        set.ChartFrames.ShouldBeEmpty("no frame may be reported from a branch the engine rejects");
    }

    [Fact]
    public void A_choice_the_filter_takes_holding_the_chart_is_read_as_a_frame()
    {
        // The other direction of the same anchor, and the control that keeps the row above from
        // passing over a walk that had simply stopped finding frames: the same package with
        // `@Requires="xr"` — a prefix bound to `OoxmlNamespaces.SpreadsheetMlRevision`, which IS in
        // the understood set — so §2.3 takes the Choice and its `xdr:graphicFrame` is the frame.
        // It also pins the splice depth: `Anchor` bounds its walk by `reader.Depth`, and a branch
        // spliced two levels shallower than it was written is what makes that bound hold.
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: Sheet(),
            drawing: "<xdr:wsDr xmlns:xdr=\"" + WorkbookProbeReader.SpreadsheetDrawingNamespace
                + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\""
                + " xmlns:mc=\"" + OoxmlNamespaces.MarkupCompatibility + "\""
                + " xmlns:xr=\"" + OoxmlNamespaces.SpreadsheetMlRevision + "\">"
                + "<xdr:twoCellAnchor>"
                + "<xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff>"
                + "<xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"
                + "<xdr:to><xdr:col>2</xdr:col><xdr:colOff>0</xdr:colOff>"
                + "<xdr:row>2</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>"
                + "<mc:AlternateContent>"
                + "<mc:Choice Requires=\"xr\">"
                + "<xdr:graphicFrame><a:graphic><a:graphicData uri=\""
                + WorkbookProbeReader.ChartGraphicUri + "\"/></a:graphic></xdr:graphicFrame>"
                + "</mc:Choice>"
                + "<mc:Fallback><xdr:sp><xdr:spPr/></xdr:sp></mc:Fallback>"
                + "</mc:AlternateContent>"
                + "<xdr:clientData/></xdr:twoCellAnchor></xdr:wsDr>");

        WorkbookProbeSet set = new WorkbookProbeReader(path).Read().Set.ShouldNotBeNull();

        ChartFrame frame = set.ChartFrames.ShouldHaveSingleItem();

        frame.From.ShouldBe(new AnchorCell(1, 0.0, 1, 0.0));
        frame.To.ShouldBe(new AnchorCell(3, 0.0, 3, 0.0));
    }

    [Fact]
    public void A_wrapper_at_wsDr_level_is_dropped_too()
    {
        // The other position, held separately because the theory rows put the wrapper inside the
        // anchor: one between two anchors is a node `TryChartFrames`' own loop does see. Both
        // positions reach the same filter and the same counter, which is what "wrapped once, at
        // the part" means and what counting walks could never state.
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: Sheet(),
            drawing: Drawing().Replace(
                "</xdr:wsDr>",
                "<mc:AlternateContent xmlns:mc=\"" + OoxmlNamespaces.MarkupCompatibility
                    + "\" xmlns:un=\"urn:not-understood\">"
                    + "<mc:Choice Requires=\"un\"/></mc:AlternateContent></xdr:wsDr>",
                StringComparison.Ordinal));

        WorkbookProbeOutcome outcome = new WorkbookProbeReader(path).Read();

        outcome.Available.ShouldBeFalse();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("xl/drawings/drawing1.xml");
    }

    [Fact]
    public void Two_drops_in_one_part_are_counted_rather_than_reported_as_one()
    {
        // The callback is `Action` and fires once per dropped element, so what the refusal carries
        // is a count and not a flag. Asserted because "1" and "2" are the difference between a
        // reader that recorded every drop and one that latched on the first.
        using var temp = new TempDirectory();
        string one = Package(
            temp,
            sheet: Sheet(),
            drawing: null,
            mceIn: "xl/worksheets/sheet1.xml");

        using var second = new TempDirectory();
        string two = Package(
            second,
            sheet: Sheet().Replace(
                "<sheetData/>",
                "<sheetData/><mc:AlternateContent xmlns:mc=\""
                    + OoxmlNamespaces.MarkupCompatibility + "\" xmlns:un=\"urn:not-understood\">"
                    + "<mc:Choice Requires=\"un\"/></mc:AlternateContent>",
                StringComparison.Ordinal),
            drawing: null,
            mceIn: "xl/worksheets/sheet1.xml");

        new WorkbookProbeReader(one).Read().UnavailableReason.ShouldNotBeNull()
            .ShouldStartWith("1 mc:AlternateContent element of ");
        new WorkbookProbeReader(two).Read().UnavailableReason.ShouldNotBeNull()
            .ShouldStartWith("2 mc:AlternateContent elements of ");
    }

    [Fact]
    public void The_committed_mce_fixture_is_refused_over_its_one_drop_and_not_over_the_two_it_resolves()
    {
        // The only committed workbook that can tell this implementation from the one it replaced.
        // Both refuse `PARSE/mc-alternatecontent` — the old one because the part carries a wrapper
        // at all, this one because ONE of the three resolves to nothing — so "refused" is not the
        // discriminator and the COUNT is: three wrappers in `xl/worksheets/sheet1.xml`, of which
        // §2.3 resolves two (a rejected `mc:Choice` beside an `mc:Fallback`, and an understood
        // Choice) and drops one (a rejected Choice with no Fallback). A reader that still refused on
        // sight would say three here, and every authored-package row above would keep passing.
        //
        // Held over a committed workbook rather than a `%TEMP%` one deliberately: this is the shape
        // a real hand-authored package puts in one part, and the class remarks' rule — a real
        // package wherever one can carry the case — reaches it. It commits no new workbook and owes
        // no new ledger row: `spec/excel-verdicts.json` already carries this path.
        WorkbookProbeOutcome outcome = new WorkbookProbeReader(Absolute(MceWorkbook)).Read();

        outcome.Available.ShouldBeFalse();
        outcome.Set.ShouldBeNull();

        string reason = outcome.UnavailableReason.ShouldNotBeNull();

        reason.ShouldStartWith(
            "1 mc:AlternateContent element of ",
            Case.Sensitive,
            "§2.3 resolves two of this part's three wrappers, so exactly one is dropped");
        reason.ShouldContain("xl/worksheets/sheet1.xml");
        reason.ShouldContain("OPEN-26");
    }

    [Fact]
    public void A_malformed_sqref_beside_a_drop_names_the_token_rather_than_the_drop()
    {
        // `TrySheetRanges` holds the malformed token and compares it against the drop count at one
        // exit, and its comment states the precedence: the token wins, because it names the range
        // the probe could not place where a drop can only say that something was dropped. Nothing
        // asserted that ordering — the malformed-token row above uses a package with no wrapper, so
        // the two never met.
        //
        // The wrapper goes BEFORE the `conditionalFormatting`, because the walk breaks at the
        // malformed token: behind it the drop would never be counted and this row would pass over a
        // reader that had no precedence rule at all. The control below is what proves it was
        // counted — the same part with the token repaired refuses over the drop instead.
        const string wrapper = "<mc:AlternateContent><mc:Choice Requires=\"un\"/></mc:AlternateContent>";
        const string open = "<worksheet xmlns=\"" + Main + "\" xmlns:mc=\""
            + OoxmlNamespaces.MarkupCompatibility + "\" xmlns:un=\"urn:not-understood\"><sheetData/>";

        using var temp = new TempDirectory();
        string both = Package(
            temp,
            sheet: open + wrapper + "<conditionalFormatting sqref=\"A1:A4 1A\"/></worksheet>",
            drawing: null);

        string reason = new WorkbookProbeReader(both).Read().UnavailableReason.ShouldNotBeNull();

        reason.ShouldContain("'1A'");
        reason.ShouldContain("names no cells");
        reason.ShouldNotContain(
            "neither an understood mc:Choice",
            Case.Sensitive,
            "the token names the range that could not be placed; the drop only says something went");

        using var control = new TempDirectory();
        string dropOnly = Package(
            control,
            sheet: open + wrapper + "<conditionalFormatting sqref=\"A1:A4\"/></worksheet>",
            drawing: null);

        new WorkbookProbeReader(dropOnly).Read().UnavailableReason.ShouldNotBeNull()
            .ShouldStartWith(
                "1 mc:AlternateContent element of ",
                Case.Sensitive,
                "the wrapper sits where the walk reads it, so the row above chose between two");
    }

    [Fact]
    public void Every_desktop_excel_save_in_the_tree_carries_the_drop_shape_in_its_workbook_part()
    {
        // FS-13 OPEN-26 asked for this measurement and told the front not to assume the answer, and
        // the answer it gave is what keeps the row open: the refusal is no longer over "any
        // wrapper", and it still reaches every workbook a real producer wrote.
        //
        // A census and not a sample. Three normative sentences rest on these cardinals — FS-13
        // OPEN-26, tests/Rendlio.Harness.Pipeline/README.md §10.1, and WorkbookProbeReader.Dropped's
        // remarks — so a forty-second Excel save, or an Excel build that starts writing an
        // mc:Fallback, has to redden here rather than leave three files quietly false.
        FixtureCensus census = Census.Value;

        // Re-counted 2026-12-30, and the enumeration is now twenty-nine landings deep. Six of them
        // moved the first two totals only: RE-1149's three hand-authored TXT fixtures, RE-1148's one
        // authored package under PARSE/plain-excel-exit-0, RE-1151's four generator-authored
        // sparkline workbooks under CF/, RE-1152's four generator-authored sheet-export workbooks
        // under LAY/, RE-1147's one under LAY/drawing-extent and RE-1150's two under
        // TXT/synthetic-bold and TXT/synthetic-oblique.
        //
        // Two of the next five moved the THIRD cardinal, which before them had not moved since the
        // measurement. RE-1158 — the refresh this assertion was written for — promoted **eight
        // desktop-Excel saves** into spec/fixtures/LAY/mdw-probes/; RE-1153's CF/expression-gantt
        // and CF/defined-name-today are two more, authored by
        // tools/oracle-probe/fs04-expression-fixtures.ps1 because each carries a helper block of
        // Excel's own computed values. Between them the Excel-save count moves by ten and more
        // than doubles.
        //
        // The other three of the next five left the third alone, every one because a generator
        // wrote them rather than Excel. RE-1180's CF/expression-refused is one fixture directory holding TWO
        // workbooks — `input.xlsx` and the `excel-refused.xlsx` that carries the four causes
        // desktop Excel will not load — so the first two totals moved by two and the third stood
        // still; that `excel-refused.xlsx` is also the tree's first committed workbook that desktop
        // Excel refuses *by design* and that is not an `input.xlsx`, so it is worth saying
        // explicitly that it is not an Excel save either — a file Excel declines is the opposite of
        // a file Excel wrote. RE-1157's four drawing-flagging packages — IMG/anchored-picture-png-
        // jpeg and the three LAY/*-flagged — moved the first two by four and left the third alone
        // for the same reason: all four are written by tests/Rendlio.Ooxml.Tests generators and
        // none is a save. RE-1179's three CF workbooks — CF/cellis-computed, CF/cfvo-formula and
        // the CF/open-13-x14-cfvo-twin probe input — moved the first two by three and left the
        // third alone for a reason worth stating precisely, because it is the one case here where
        // the two could be confused: they are authored FROM readings taken in desktop Excel, but
        // written by this tree's own generators through the deterministic stored packer, so no
        // Excel build ever wrote these bytes and none of them is a save.
        //
        // The twelfth is RE-1163's LAY/drawing-frame-pages — one generator-authored workbook, so
        // the first two totals move by one each and the Excel-save count again does not move. It is
        // the first landing to hold TWO drawing parts in a single package, which moves the fourth
        // cardinal by one rather than two: that one counts packages holding a drawing, not drawings.
        //
        // The thirteenth is RE-1228's five FS-19 shape fixtures under LAY/ — shapes-basic,
        // textbox-rich, connectors, group-shapes and shape-rotation — which move the first two
        // by five and leave the third alone for the same reason the seven before RE-1158 did:
        // ShapeFixtures writes them stored, and none is a save.
        //
        // The fourteenth is RE-1163's six chart probes under spec/fixtures/CHT/ —
        // data-labels-defaults, secondary-axis, date-axis, smooth-curves, manual-layout and
        // pie-explosion, the workbooks FS-05's M4 sections were measured from. Every one was
        // authored through Excel's object model and SAVED BY EXCEL, so unlike RE-1180's two,
        // RE-1157's four and RE-1228's five they move all three totals, by six each. That is the
        // third cardinal moving again, and it is the case this assertion exists to catch: the six
        // arrived carrying the same x15ac:absPath wrapper — one mc:Choice Requires="x15", no
        // mc:Fallback — so the OPEN-26 argument survives a further Excel authoring run rather
        // than being assumed to.
        //
        // The fifteenth is RE-1233's two under IMG/dangling-blip and SEC/image-100mp, which move
        // the first two by two and leave the third alone for the same reason RE-1228's five did:
        // ImageFixtures and ImageGuardFixtures write them stored, and neither is a save.
        //
        // The sixteenth is RE-1240's **CHT/chartex**, which moves all three by one: it is a single
        // workbook desktop Excel saved while the FS-13 §2 rig measured the chartEx relationship
        // type (the unpublished oracle-probe record FS-05-open-1-13 §13). It carries the same
        // x15ac:absPath wrapper every other save does — so the loop below covers it unchanged —
        // and it is also the first save in the tree whose DRAWING part is wrapped, which is the
        // sibling test's subject rather than this one's.
        //
        // The seventeenth is RE-1368's LAY/hash-hinting-budget, and it is the one landing here that
        // moves all three totals WITHOUT being an authoring run: it is CHT/date-axis's bytes
        // committed a second time — same SHA-256, one Excel save, two paths — because FS-03 §8.1's
        // hinting budget needs the @bestFit column width Excel itself chose and re-packing the
        // package through this tree's generators would replace it. So the third cardinal moves by
        // one and OPEN-26 gains no chance at a counter-example from it, which is a different kind of
        // move from the six above and is why the comment says so rather than only the number.
        //
        // The eighteenth is RE-1246's seven M6 family probes under spec/fixtures/CHT/ —
        // stacked-groupings, doughnut-ofpie, radar, bubble, stock, surface and view3d, the
        // workbooks FS-05's M6 sections were measured from
        // (the unpublished oracle-probe record FS-05-m6-families). Like RE-1163's six, every one was
        // authored through Excel's object model and SAVED BY EXCEL, so all three totals move by
        // seven each. All seven carry the same x15ac:absPath wrapper — one mc:Choice
        // Requires="x15", no mc:Fallback — so again the OPEN-26 argument survives an Excel
        // authoring run rather than being assumed to. Their forty-four drawing parts are NOT
        // wrapped, which is the sibling test's subject: they are ordinary chart frames, and it is
        // a chartEx frame specifically that Excel wraps.
        //
        // The nineteenth is RE-1185's SEVEN under spec/fixtures/REC/format-eval-certify-* —
        // six family workbooks and one 1904 date variant, all saved by desktop Excel because
        // FS-11 §6 rule 1 certifies the formatting profile against the value Excel COMPUTED AND
        // SAVED. They move all three totals by seven each: the second largest single move the third
        // cardinal has taken, behind RE-1158's eight above. Every one of them arrived carrying the
        // same x15ac:absPath wrapper — one mc:Choice Requires="x15", no mc:Fallback — so OPEN-26's
        // argument survives a sixth authoring run rather than being assumed to. None carries a
        // drawing part, so the fourth cardinal does not move.
        //
        // The twentieth is RE-1244's four FS-05 §3.1 render fixtures under spec/fixtures/CHT/ —
        // column-clustered-basic, bar-clustered-negative, axis-autoscale-matrix and
        // no-cache-detect — which move the first two by four and leave the third alone for the
        // same reason RE-1233's two did: ChartFixtures writes them stored, and none is a save.
        // They move the fourth by four rather than by twelve: axis-autoscale-matrix holds eight
        // drawing parts and no-cache-detect two, and that cardinal counts packages holding a
        // drawing, not drawings.
        //
        // The twenty-first is RE-1248's IMG/anchored-pictures, which moves the first two by one and
        // leaves the third alone for the same reason RE-1233's two did: ImageFixtures writes it
        // stored, and it is not a save. It holds two drawing parts, one per sheet, so it moves the
        // fourth by one.
        //
        // The twenty-second is RE-1163's two FS-05 §3.2 render fixtures under spec/fixtures/CHT/ —
        // line-markers-gaps and series-color-cycle — which move the first two by two and leave the
        // third alone for the twentieth's reason: ChartFixtures writes them stored, and neither is
        // a save. They move the fourth by two: line-markers-gaps holds three drawing parts, one per
        // sheet, and series-color-cycle one.
        //
        // The twenty-third is RE-1342's LAY/show-zeros, which ShowZerosFixtureTests writes stored: the
        // first two move by one.
        //
        // The twenty-fourth is RE-1922's LAY/default-paper, which LayoutFixtures writes stored: the
        // first two move by one again.
        //
        // The twenty-fifth is RE-1921's PARSE/tables, and the first two move by one again. Excel made it,
        // but it is no save any more: who made it and where, and fileVersion with it, are taken out, and
        // the package is written again.
        //
        // The twenty-sixth is RE-1254's IMG/svg-icons and IMG/svg-fallback, which move the first
        // two by two and leave the third alone for the same reason: ImageFixtures writes them
        // stored, and neither is a save. Each holds one drawing part, so they move the fourth by two.
        //
        // The twenty-seventh is RE-1298's IMG/picture-crop, and it moves all three totals by one: it
        // is a single workbook desktop Excel saved, authored through the object model by
        // tools/oracle-probe/fs03-picture-crop.ps1 because its evidence is the crop markup Excel's
        // own writer emits. It is the first save in the tree from a SECOND Excel build —
        // 16.0.20430, rupBuild="30430" — and it carries the same x15ac:absPath wrapper, one
        // mc:Choice Requires="x15" and no mc:Fallback, so OPEN-26's argument now survives two
        // builds rather than seven runs on one. Its one drawing part is unwrapped and moves the
        // fourth cardinal by one.
        //
        // The twenty-eighth is RE-1857's IMG/grouped-pictures, one more desktop save and the first
        // from a THIRD build, 16.0.20625, rupBuild="30625"; it moves all three totals by one, carries
        // the same wrapper, and its one drawing part is unwrapped.
        //
        // The twenty-ninth is RE-1920's SEC/damaged-part, which HostileFileFactory writes stored: the
        // first two move by one again.
        //
        // So the first two totals stand seventy-nine above the 2026-11-22 measurement and the third
        // stands thirty-four above it, at forty-two — of which thirty-three are new saves and one is
        // a copy.
        //
        // Thirty-three more real Excel saves is thirty-three more chances for OPEN-26's
        // counter-example, and not one of them is one: every one carries the same x15ac:absPath
        // wrapper, one mc:Choice Requires="x15" and no mc:Fallback, and drops exactly one element
        // — which is what the per-file assertions below walk. The OPEN-26 argument survives the
        // quintupling rather than assuming it. That is why the three cardinals are asserted
        // separately rather than as one tuple: which of them moved says what kind of change
        // happened.
        census.Workbooks.ShouldBe(269, RefreshTheProse);
        census.Packages.ShouldBe(261, RefreshTheProse);
        census.ExcelSaves.Count.ShouldBe(42, RefreshTheProse);

        // `x15` is what every one of them requires, and it is outside the §2.3 set — so the Choice
        // cannot win, and with no Fallback beside it the element is dropped. Asserted here rather
        // than assumed, because the whole census turns on that one membership.
        OoxmlNamespaces.Understood.ShouldNotContain(
            "http://schemas.microsoft.com/office/spreadsheetml/2010/11/main");

        List<string> laterBuild = [];
        foreach (ExcelSave save in census.ExcelSaves)
        {
            save.WorkbookPart.ShouldContain("<mc:AlternateContent", Case.Sensitive, save.Path);
            save.WorkbookPart.ShouldContain("Requires=\"x15\"", Case.Sensitive, save.Path);
            save.WorkbookPart.ShouldNotContain("<mc:Fallback", Case.Sensitive, save.Path);

            // Three builds, and no fourth. `Dropped`'s remarks say forty of these are seven authoring
            // runs on Excel 16.0.20326 and the other two one run each on 16.0.20430 and 16.0.20625 —
            // so it is held here rather than left as a memory of who authored what.
            // `fileVersion/@rupBuild` is the stamp the saving build writes into this very part.
            if (save.WorkbookPart.Contains("rupBuild=\"30430\"", StringComparison.Ordinal)
                || save.WorkbookPart.Contains("rupBuild=\"30625\"", StringComparison.Ordinal))
            {
                laterBuild.Add(save.Path);
            }
            else
            {
                save.WorkbookPart.ShouldContain(
                    "rupBuild=\"30326\"",
                    Case.Sensitive,
                    $"{save.Path} came from a fourth Excel build. A fourth build is a fourth independent "
                    + "chance at OPEN-26's counter-example, which is a STRONGER claim than the prose in "
                    + "WorkbookProbeReader.Dropped makes — so refresh that paragraph, and the "
                    + "`excelBuild` of this workbook's spec/excel-verdicts.json row with it.");
            }

            // The bytes above are the shape; this is the consequence, taken through the engine's
            // own filter rather than inferred from them. Exactly one element dropped, per file.
            save.Dropped.ShouldBe(1, save.Path);

            // And the consequence one level up: the probe refuses, at the FIRST walk, over a part
            // whose wrapper holds a file path. "Every workbook desktop Excel saves lands on the
            // drop branch" is this loop and not a sentence.
            WorkbookProbeOutcome outcome = new WorkbookProbeReader(Absolute(save.Path)).Read();

            outcome.Available.ShouldBeFalse(save.Path);
            outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("xl/workbook.xml");
            outcome.UnavailableReason.ShouldContain("OPEN-26");
        }

        // The later builds are one save each, by name: a second save of either is a second run on
        // that build, which `Dropped`'s remarks would then undercount.
        laterBuild.ShouldBe(
            ["spec/fixtures/IMG/grouped-pictures/input.xlsx", "spec/fixtures/IMG/picture-crop/input.xlsx"],
            ignoreOrder: true,
            RefreshTheProse);
    }

    [Fact]
    public void Exactly_two_drawing_parts_in_the_tree_carry_the_wrapper()
    {
        // The other half of the same census, and the half that decides whether the refusal is
        // narrow or wide: FS-13 OPEN-26 opened on what the probe does with a wrapped DRAWING, and
        // the tree now holds two to be right or wrong about — one written by a generator, one by
        // Excel itself. The 2026-11-21 measurement this row inherited found none; this is its
        // successor by name rather than by count, and unlike that one it is observed on every run.
        //
        // A substring and not the filter: a wrapper the filter resolves leaves no trace in a drop
        // count, so what this claims is WHICH drawing parts carry one at all. By name, because the
        // two are not the same evidence and the paragraphs below say why.
        FixtureCensus census = Census.Value;

        // Twelve since RE-1157, whose four packages carry a drawing part each; thirteen since
        // RE-1163's LAY/drawing-frame-pages, which carries two drawing parts and still counts once,
        // because this cardinal counts packages holding a drawing rather than drawings; eighteen
        // since RE-1228's five FS-19 fixtures, which carry one each; twenty-four since
        // RE-1163's six chart probes under CHT/, which carry between three and eighteen parts each
        // and still count once apiece — the largest single move this cardinal has taken, and the
        // one that changes what the claim below is worth; twenty-six since RE-1233's
        // IMG/dangling-blip and SEC/image-100mp, one drawing part each and neither of them
        // wrapped, so the claim below is unchanged by them; twenty-seven since RE-1240's
        // CHT/chartex; twenty-eight since RE-1368's LAY/hash-hinting-budget, which is the last
        // of RE-1163's six committed a second time under a LAY README for FS-03 §8.1 — the same
        // bytes, so the same answer, and the only increment this cardinal has taken that adds no
        // evidence either way; thirty-five since RE-1246's seven M6 family probes under CHT/, which
        // carry between three and fourteen drawing parts each and again count once apiece; and
        // thirty-nine since RE-1244's four CHT/ render fixtures, which hold twelve drawing parts
        // between them and none of those wrapped either, so the claim below is unchanged by that
        // landing too; forty since RE-1248's IMG/anchored-pictures, generator-authored, two
        // drawing parts and neither wrapped; forty-two since RE-1163's two line render fixtures,
        // four drawing parts between them and none wrapped; and forty-four since RE-1254's
        // IMG/svg-icons and IMG/svg-fallback, generator-authored, one drawing part each and neither
        // wrapped; and forty-five since RE-1298's IMG/picture-crop, a desktop-Excel save whose one
        // drawing part is not wrapped either, and forty-six since RE-1857's IMG/grouped-pictures,
        // the same again. The first eighteen were generator-authored, so "no drawing part a producer wrote
        // carries the wrapper" was a statement about our own writers. RE-1163's six are
        // desktop-Excel saves, the tree's first drawing parts a real producer wrote, and not one
        // carries an mc:AlternateContent. RE-1240's is a desktop-Excel save too, and it DOES carry
        // one — so the sentence OPEN-26 rests on survives six packages whose drawing parts a
        // producer wrote and stops at the seventh, which is what the allow-list below is for.
        // RE-1246's seven are desktop-Excel saves as well, and not one of their forty-four drawing
        // parts is wrapped — so the counter-example stays the single chartEx package, and what
        // separates it is measured rather than assumed: Excel wraps a chartEx graphic frame and
        // leaves an ordinary chart frame bare.
        census.DrawingParts.ShouldBe(46, RefreshTheProse);

        // **The tree now holds two wrapped drawing parts, and they are not the same evidence.**
        //
        // LAY/shapes-basic writes one anchor twice inside an mc:AlternateContent — an
        // mc:Choice Requires="a14" carrying an a14:compatExt, and an mc:Fallback — because that is
        // the shape FS-03 §14's form-control recognition row records Excel writing a form control in,
        // and FS-19 §1 states that
        // FS-01 §2.3 resolves it before the drawing pass sees the part. Its own suite
        // (Rendlio.Layout.Tests.ShapeFixtureTests) asserts the frame arrives once, from the
        // Fallback, by name. It is generator-authored, so **OPEN-26's sentence is untouched by
        // it**: that row rests on "no drawing part a REAL PRODUCER wrote carries an
        // mc:AlternateContent".
        //
        // CHT/chartex is the one that changes the claim rather than the count. It is a
        // desktop-Excel SAVE — the first drawing part in this tree a real producer wrote that
        // carries an mc:AlternateContent at all — so "not once here" is no longer what the tree
        // says. Excel wraps a chartEx graphic frame in an mc:Choice Requires="cx1"
        // (.../office/drawing/2015/9/8/chartex) with an mc:Fallback holding a placeholder xdr:sp,
        // one per chart; measured in the unpublished oracle-probe record FS-05-open-1-13 §13.
        //
        // That is NOT the counter-example this assertion's own message asks for, and FS-13
        // OPEN-26 rules on it by name; the paragraph below is the whole of the reason.
        // What it does narrow is a different clause: OPEN-26's "a committed fixture carrying
        // the wrapper over a drawing part is deliberately not added" was already narrowed on
        // main by RE-1228's LAY/shapes-basic; this narrows it again and differently, because
        // Excel — not a generator — wrote this one, and spec/excel-verdicts.json carries its
        // observed `opens` row.
        //
        // Note what the wrapper is and is not: it has an mc:Fallback, so §2.3 RESOLVES it rather
        // than dropping it, and OPEN-26 is about the drop. The count moves, the drop census does
        // not, and the two are kept apart deliberately.
        //
        // The allow-list is what keeps the two apart: a file arriving here that is NOT on this
        // list is either a third deliberate one — add it with its reason — or a second
        // producer's save, and OPEN-26 wants that one only if its wrapper holds neither an
        // understood mc:Choice nor an mc:Fallback; one with a Fallback belongs on this list
        // and answers nothing.
        census.WrappedDrawingParts.ShouldBe(
            [
                "spec/fixtures/CHT/chartex/input.xlsx :: xl/drawings/drawing1.xml",
                "spec/fixtures/LAY/shapes-basic/input.xlsx :: xl/drawings/drawing1.xml",
            ],
            RefreshTheProse);
    }

    [Fact]
    public void A_refused_part_reaches_the_run_as_an_hrn013_over_the_whole_source()
    {
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: Sheet(),
            drawing: Drawing(),
            mceIn: "xl/worksheets/sheet1.xml");

        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [RegionSources.WorkbookProbes(new WorkbookProbeReader(path), new StubGeometry(CfGeometry))]);

        set.Regions.ShouldBeEmpty();
        set.Sources.ShouldHaveSingleItem().Available.ShouldBeFalse();

        string line = set.Diagnostics.ShouldHaveSingleItem().Line;

        line.ShouldStartWith("HRN013: Region source workbook-probes unavailable for PUB-0001: ");
        line.ShouldContain("xl/worksheets/sheet1.xml");
        line.ShouldContain("neither an understood mc:Choice nor an mc:Fallback");
        set.Diagnostics[0].IsError.ShouldBeFalse("FS-13's Severity column reads 'warn' for HRN013");
    }

    [Fact]
    public void A_part_that_is_not_well_formed_is_recorded_with_the_part_that_was_being_read()
    {
        using var temp = new TempDirectory();
        string path = Package(
            temp,
            sheet: "<worksheet xmlns=\"" + Main + "\"><sheetData>",
            drawing: null);

        WorkbookProbeOutcome outcome = new WorkbookProbeReader(path).Read();

        outcome.Available.ShouldBeFalse();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("xl/worksheets/sheet1.xml");
        outcome.UnavailableReason.ShouldContain("not well-formed XML");
    }

    [Fact]
    public void A_sheet_whose_part_the_package_does_not_hold_is_recorded_rather_than_skipped()
    {
        using var temp = new TempDirectory();
        string path = Package(temp, sheet: null, drawing: null);

        WorkbookProbeOutcome outcome = new WorkbookProbeReader(path).Read();

        outcome.Available.ShouldBeFalse();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("sheet 'Probed'");
        outcome.UnavailableReason.ShouldContain("resolves to no worksheet part");
    }

    [Fact]
    public void A_refused_layout_half_reports_the_same_reason_for_every_sheet_and_observes_cancellation()
    {
        // LayoutProbeGeometry.Unavailable is what ScoreRun reaches for when it cannot compose the
        // probe's arguments at all — today, a sidecar `locale` outside FS-02 §15.4's snapshot. Every
        // sheet takes the same reason, because nothing about the workbook was read to distinguish
        // them.
        ISheetProbeGeometry geometry = LayoutProbeGeometry.Unavailable(RefusingGeometry.Reason);

        geometry.For("Sales").UnavailableReason.ShouldBe(RefusingGeometry.Reason);
        geometry.For("Dups").Available.ShouldBeFalse();
        geometry.For("Dups").Geometry.ShouldBeNull();

        Should.Throw<ArgumentNullException>(() => geometry.For(null!));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Should.Throw<OperationCanceledException>(() => geometry.For("Sales", cancelled.Token));
        Should.Throw<OperationCanceledException>(
            () => new WorkbookProbeReader(Absolute(CfWorkbook)).Read(cancelled.Token));
    }

    [Fact]
    public void The_reader_refuses_a_null_path()
    {
        Should.Throw<ArgumentNullException>(() => new WorkbookProbeReader(null!));
    }

    /// <summary>The SpreadsheetML main namespace, as the authored packages below declare it.</summary>
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>What a reader of a failed cardinal has to do about it.</summary>
    /// <remarks>
    /// Named rather than repeated, and it names the three sites: a census whose message says only
    /// "expected 8, was 9" leaves the reader to find out for themselves which prose went false.
    /// </remarks>
    private const string RefreshTheProse =
        "FS-13 OPEN-26, tests/Rendlio.Harness.Pipeline/README.md §10.1 and "
        + "WorkbookProbeReader.Dropped's remarks all state this measurement in prose. If the tree "
        + "changed on purpose, re-measure and refresh all three in the same change; if a new "
        + "workbook is a desktop-Excel save whose DRAWING part carries a wrapper FS-01 §2.3 "
        + "DROPS — one holding neither an understood mc:Choice nor an mc:Fallback — OPEN-26's "
        + "remaining question has its first counter-example and the row wants it.";

    /// <summary>
    /// The `spec/fixtures/` census FS-13 <c>OPEN-26</c> rests on, measured once per assembly.
    /// </summary>
    /// <remarks>
    /// <see cref="Lazy{T}"/> rather than a field initialiser so the walk is paid for only by a run
    /// that asserts over it, and once rather than per test — xUnit builds a fresh instance of this
    /// class for each <c>[Fact]</c>, and two tests read it.
    /// </remarks>
    private static readonly Lazy<FixtureCensus> Census = new(MeasureFixtures);

    /// <summary>One committed workbook desktop Excel saved.</summary>
    /// <param name="Path">Its repo-relative path, forward-slashed.</param>
    /// <param name="WorkbookPart">The text of its <c>xl/workbook.xml</c>.</param>
    /// <param name="Dropped">
    /// How many <c>mc:AlternateContent</c> elements FS-01 §2.3 resolves to nothing in that part.
    /// </param>
    private sealed record ExcelSave(string Path, string WorkbookPart, int Dropped);

    /// <summary>The measurement FS-13 <c>OPEN-26</c>'s discovery cell records.</summary>
    /// <param name="Workbooks">Every <c>*.xlsx</c>/<c>*.xlsm</c> under <c>spec/fixtures/</c>.</param>
    /// <param name="Packages">How many of them open as an OPC package.</param>
    /// <param name="ExcelSaves">Those whose workbook part carries <c>fileVersion/@appName="xl"</c>.</param>
    /// <param name="DrawingParts">How many packages hold at least one <c>xl/drawings/*.xml</c>.</param>
    /// <param name="WrappedDrawingParts">
    /// The paths of any whose drawing part mentions <c>AlternateContent</c> — the claim that is
    /// <em>empty</em>, carried as a list so a failure names the file rather than a number.
    /// </param>
    private sealed record FixtureCensus(
        int Workbooks,
        int Packages,
        IReadOnlyList<ExcelSave> ExcelSaves,
        int DrawingParts,
        IReadOnlyList<string> WrappedDrawingParts);

    /// <summary>Walks <c>spec/fixtures/</c> and measures it.</summary>
    /// <returns>The census.</returns>
    /// <remarks>
    /// <para>Ordinally sorted, so a failure names the same file on both platforms and in the same
    /// order every run (FS-00 §3 R4). The extension match is case-insensitive because a Linux
    /// filesystem is, and this walk is one of the two things in this suite that reads the tree
    /// rather than a path it was given.</para>
    /// <para>Only two kinds of part are read — the workbook part and the drawing parts — because
    /// those are the two the prose makes a claim about. A part that will not decompress is
    /// collected rather than skipped: silently counting it as "carries no wrapper" is exactly the
    /// false negative a census exists to prevent, so it lands in
    /// <see cref="FixtureCensus.WrappedDrawingParts"/>'s sibling assertion by throwing.</para>
    /// </remarks>
    private static FixtureCensus MeasureFixtures()
    {
        string root = Absolute("spec/fixtures");
        string[] paths =
        [
            .. Directory
                .EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(path => Path.GetExtension(path) is string extension
                    && (extension.Equals(".xlsx", StringComparison.OrdinalIgnoreCase)
                        || extension.Equals(".xlsm", StringComparison.OrdinalIgnoreCase)))

                // The prose is about the fixtures that hold one question each, not about whole workbooks.
                .Where(path => !path.StartsWith(Path.Combine(root, "REAL"), StringComparison.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        int packages = 0;
        int drawingParts = 0;
        List<ExcelSave> excelSaves = [];
        List<string> wrapped = [];

        foreach (string path in paths)
        {
            try
            {
                Measure(path, excelSaves, wrapped, ref packages, ref drawingParts);
            }
            catch (InvalidDataException)
            {
                // A fixture that is deliberately not a zip — SEC/not-a-zip, the CFB rows — counted
                // by its absence from `packages`, which is one of the asserted cardinals. Only the
                // *open* can reach here: <see cref="Text"/> rethrows a part-level decompression
                // failure as something else, so a part nobody could read can never be counted as a
                // part that carries no wrapper.
            }
        }

        return new FixtureCensus(paths.Length, packages, excelSaves, drawingParts, wrapped);
    }

    /// <summary>Measures one committed workbook into the census being built.</summary>
    /// <param name="path">The workbook's path.</param>
    /// <param name="excelSaves">Appended to when it is a desktop-Excel save.</param>
    /// <param name="wrapped">Appended to for each drawing part mentioning the wrapper.</param>
    /// <param name="packages">Incremented once it has opened.</param>
    /// <param name="drawingParts">Incremented when it holds at least one drawing part.</param>
    /// <exception cref="InvalidDataException">It is not a zip container at all.</exception>
    private static void Measure(
        string path,
        List<ExcelSave> excelSaves,
        List<string> wrapped,
        ref int packages,
        ref int drawingParts)
    {
        using ZipArchive archive = ZipFile.OpenRead(path);

        packages++;

        string relative = HarnessRepoPaths.Relative(path).Replace(Path.DirectorySeparatorChar, '/');

        if (Text(archive, relative, "xl/workbook.xml") is { } workbook
            && workbook.Contains("<fileVersion", StringComparison.Ordinal)
            && workbook.Contains("appName=\"xl\"", StringComparison.Ordinal))
        {
            excelSaves.Add(new ExcelSave(relative, workbook, Drops(workbook)));
        }

        string[] drawings =
        [
            .. archive.Entries
                .Select(entry => entry.FullName)
                .Where(name => name.StartsWith("xl/drawings/", StringComparison.Ordinal)
                    && name.EndsWith(".xml", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        if (drawings.Length == 0)
        {
            return;
        }

        drawingParts++;

        foreach (string drawing in drawings)
        {
            if (Text(archive, relative, drawing)?.Contains(
                "AlternateContent",
                StringComparison.Ordinal) == true)
            {
                wrapped.Add(relative + " :: " + drawing);
            }
        }
    }

    /// <summary>One part of an open package, or null when it holds none by that name.</summary>
    /// <param name="archive">The package.</param>
    /// <param name="workbook">The package's repo-relative path, for a failure that names it.</param>
    /// <param name="name">The part's name.</param>
    /// <returns>Its text, decoded as UTF-8.</returns>
    /// <exception cref="InvalidOperationException">The part is present and will not decompress.</exception>
    /// <remarks>
    /// A part that will not decompress fails the census rather than reading as absent, and it is
    /// re-thrown as something other than <see cref="InvalidDataException"/> deliberately: that is
    /// the type <see cref="MeasureFixtures"/> reads as "not a package at all", and a part nobody
    /// could read is not a part that carries no wrapper. One fixture in the tree does hold a part
    /// under an unsupported compression method, so this is a case rather than a precaution.
    /// </remarks>
    private static string? Text(ZipArchive archive, string workbook, string name)
    {
        ZipArchiveEntry? entry = archive.GetEntry(name);

        if (entry is null)
        {
            return null;
        }

        try
        {
            using Stream content = entry.Open();
            using var text = new StreamReader(content, Encoding.UTF8);

            return text.ReadToEnd();
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidOperationException(
                $"{workbook} :: {name} will not decompress, so the census could not read it. It is "
                    + "neither present-and-clean nor absent, and counting it as either would make "
                    + "one of FS-13 OPEN-26's cardinals a guess.",
                exception);
        }
        catch (NotSupportedException exception)
        {
            throw new InvalidOperationException(
                $"{workbook} :: {name} uses a compression method this runtime does not implement, "
                    + "so the census could not read it. See the sibling clause above.",
                exception);
        }
    }

    /// <summary>How many <c>mc:AlternateContent</c> elements FS-01 §2.3 resolves to nothing.</summary>
    /// <param name="part">The part's text.</param>
    /// <returns>The drop count, through the engine's own filter.</returns>
    private static int Drops(string part)
    {
        int dropped = 0;

        using var text = new StringReader(part);
        using var inner = XmlReader.Create(text);
        using XmlReader reader = AlternateContent.CreateReader(inner, () => dropped++);

        while (reader.Read())
        {
            // Driven to the end for the callbacks alone; nothing here reads a node.
        }

        return dropped;
    }

    /// <summary>The relationship namespace, for the authored packages' <c>.rels</c> parts.</summary>
    private const string Rels = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>An absolute path for a repo-relative one.</summary>
    /// <param name="relativePath">The repo-relative path, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    private static string Absolute(string relativePath) => Path.Combine(
        HarnessRepoPaths.Root,
        relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>One part of a package, as text.</summary>
    /// <param name="workbook">The package's path.</param>
    /// <param name="part">The part's name.</param>
    /// <returns>The part's bytes, decoded as UTF-8.</returns>
    private static string Part(string workbook, string part)
    {
        using ZipArchive archive = ZipFile.OpenRead(workbook);
        using Stream content = archive.GetEntry(part).ShouldNotBeNull(part + " is not in " + workbook)
            .Open();
        using var text = new StreamReader(content, Encoding.UTF8);

        return text.ReadToEnd();
    }

    /// <summary>One <c>xdr</c> anchor holding a chart, for an authored drawing part.</summary>
    /// <param name="corners">The anchor's <c>from</c> and either its <c>to</c> or its <c>ext</c>.</param>
    /// <param name="element">Which anchor element to write.</param>
    /// <returns>The whole drawing part.</returns>
    private static string Anchor(string corners, string element = "twoCellAnchor") =>
        "<xdr:wsDr xmlns:xdr=\"" + WorkbookProbeReader.SpreadsheetDrawingNamespace
        + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">"
        + "<xdr:" + element + ">" + corners
        + "<xdr:graphicFrame><a:graphic><a:graphicData uri=\""
        + WorkbookProbeReader.ChartGraphicUri + "\"/></a:graphic></xdr:graphicFrame>"
        + "</xdr:" + element + "></xdr:wsDr>";

    /// <summary>
    /// A one-sheet package under a temporary directory, for a case no committed workbook carries.
    /// </summary>
    /// <param name="temp">The directory to write it in.</param>
    /// <param name="sheet">The worksheet part's text, or null to declare it and not write it.</param>
    /// <param name="drawing">The drawing part's text, or null for a sheet with no drawing.</param>
    /// <param name="mceIn">
    /// The one part to give an <c>mc:AlternateContent</c> wrapper, or null for a package with none.
    /// </param>
    /// <param name="mceDropped">
    /// Whether that wrapper is the shape FS-01 §2.3 resolves to nothing — see <see cref="Mce"/>.
    /// </param>
    /// <param name="mceBranch">Content written into both of the wrapper's branches.</param>
    /// <param name="mceBefore">
    /// The tag to put the wrapper in front of, or null for each part's default — the place inside
    /// what that part's walk actually reads. Named by a row that wants it somewhere else.
    /// </param>
    /// <returns>The package's path.</returns>
    /// <remarks>
    /// Written here rather than committed under <c>spec/</c>: a committed workbook owes a
    /// <c>spec/excel-verdicts.json</c> row observed against desktop Excel (FS-00 §11), and these
    /// packages exist to be refused, to carry an EMU offset or to state a Markup Compatibility
    /// shape — none of which is a claim about what Excel does with them.
    /// The bytes are the minimum <c>GuardedPackage</c> and the relationship walk need, which is also
    /// what keeps them readable as a statement of the case.
    /// </remarks>
    private static string Package(
        TempDirectory temp,
        string? sheet,
        string? drawing,
        string? mceIn = null,
        bool mceDropped = true,
        string mceBranch = "",
        string? mceBefore = null)
    {
        string path = Path.Combine(temp.Path, "input.xlsx");

        using (ZipArchive archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            Write(
                archive,
                "_rels/.rels",
                "<Relationships xmlns=\"" + Rels + "\"><Relationship Id=\"rId1\" Type=\""
                + "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"
                + "\" Target=\"xl/workbook.xml\"/></Relationships>");

            Write(
                archive,
                "xl/workbook.xml",
                Mce(
                    "xl/workbook.xml",
                    mceIn,
                    "<workbook xmlns=\"" + Main + "\" xmlns:r=\""
                    + "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
                    + "\"><sheets><sheet name=\"Probed\" sheetId=\"1\" r:id=\"rId1\"/></sheets>"
                    + "</workbook>",
                    // Before `</sheets>` by default, not after it: the sheet walk stops at that
                    // tag, so a wrapper past it could not change which sheets the probe reads and
                    // refusing over one would be refusing over markup that cannot move a region.
                    // `A_drop_past_the_sheet_list_is_not_refused_over` names the other side.
                    mceBefore ?? "</sheets>",
                    mceDropped,
                    mceBranch));

            Write(
                archive,
                "xl/_rels/workbook.xml.rels",
                "<Relationships xmlns=\"" + Rels + "\"><Relationship Id=\"rId1\" Type=\""
                + "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"
                + "\" Target=\"worksheets/sheet1.xml\"/></Relationships>");

            if (sheet is not null)
            {
                Write(
                    archive,
                    "xl/worksheets/sheet1.xml",
                    Mce(
                        "xl/worksheets/sheet1.xml",
                        mceIn,
                        sheet,
                        mceBefore ?? "</worksheet>",
                        mceDropped,
                        mceBranch));
            }

            if (drawing is not null)
            {
                Write(
                    archive,
                    "xl/worksheets/_rels/sheet1.xml.rels",
                    "<Relationships xmlns=\"" + Rels + "\"><Relationship Id=\"rId1\" Type=\""
                    + "http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing"
                    + "\" Target=\"../drawings/drawing1.xml\"/></Relationships>");
                Write(
                    archive,
                    "xl/drawings/drawing1.xml",
                    Mce(
                        "xl/drawings/drawing1.xml",
                        mceIn,
                        drawing,
                        // INSIDE the anchor: the position `TryChartFrames`' own loop never reaches,
                        // because `Anchor` consumes the subtree. It is where a walk keeping a rule
                        // of its own was wrong and where the filter — which sits under both loops —
                        // is right without either walk knowing.
                        // `A_wrapper_at_wsDr_level_is_dropped_too` holds the other position.
                        mceBefore ?? "</xdr:twoCellAnchor>",
                        mceDropped,
                        mceBranch));
            }
        }

        return path;
    }

    /// <summary>
    /// One part, with an <c>mc:AlternateContent</c> wrapper appended when it is the part under test.
    /// </summary>
    /// <param name="part">The part being written.</param>
    /// <param name="mceIn">Which part gets the wrapper, or null for none.</param>
    /// <param name="content">The part's text as it stands.</param>
    /// <param name="before">
    /// The tag to insert the wrapper in front of — a place inside what the probe's walk of this part
    /// actually reads.
    /// </param>
    /// <param name="dropped">
    /// Whether to write the wrapper in the shape FS-01 §2.3 resolves to <em>nothing</em> — a
    /// rejected <c>mc:Choice</c> and no <c>mc:Fallback</c>, the W1029 case.
    /// </param>
    /// <param name="branch">Content written into both branches, or empty for two empty ones.</param>
    /// <returns>The part's text, wrapped or unchanged.</returns>
    /// <remarks>
    /// <para><c>@Requires="un"</c> names a prefix bound to a namespace that is not in
    /// <c>OoxmlNamespaces.Understood</c>, so FS-01 §2.3 never takes the <c>mc:Choice</c>. What is
    /// left decides the case, and both shapes are written: with an <c>mc:Fallback</c> the wrapper
    /// resolves and the part is read; without one it resolves to nothing, which is content neither
    /// the engine nor the probe reads, and the probe refuses the source over it.</para>
    /// <para><paramref name="branch"/> goes into <em>both</em> branches on purpose. A reader that
    /// read past the wrapper rather than through it would report the Choice's copy as well as the
    /// Fallback's, so one occurrence in the outcome is the assertion that §2.3 chose.</para>
    /// </remarks>
    private static string Mce(
        string part,
        string? mceIn,
        string content,
        string before,
        bool dropped,
        string branch = "")
    {
        if (!string.Equals(part, mceIn, StringComparison.Ordinal))
        {
            return content;
        }

        int at = content.LastIndexOf(before, StringComparison.Ordinal);

        // Asserted rather than silently appended: a marker this part does not carry would put the
        // wrapper somewhere the walk never reaches, and the row would then be asserting that a
        // refusal happens for a reason the package does not state.
        at.ShouldBeGreaterThan(-1, $"{part} has no '{before}' to place the wrapper in front of");

        return content[..at]
            + "<mc:AlternateContent xmlns:mc=\"" + OoxmlNamespaces.MarkupCompatibility
            + "\" xmlns:un=\"urn:not-understood\">"
            + "<mc:Choice Requires=\"un\">" + branch + "</mc:Choice>"
            + (dropped ? string.Empty : "<mc:Fallback>" + branch + "</mc:Fallback>")
            + "</mc:AlternateContent>"
            + content[at..];
    }

    /// <summary>A one-sheet worksheet part with one <c>conditionalFormatting</c> block.</summary>
    /// <returns>The part's text.</returns>
    private static string Sheet() =>
        "<worksheet xmlns=\"" + Main + "\"><sheetData/>"
        + "<conditionalFormatting sqref=\"A1:A4\"/></worksheet>";

    /// <summary>A drawing part with one chart-bearing <c>twoCellAnchor</c>.</summary>
    /// <returns>The part's text.</returns>
    private static string Drawing() => Anchor(
        "<xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff>"
        + "<xdr:row>0</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"
        + "<xdr:to><xdr:col>2</xdr:col><xdr:colOff>0</xdr:colOff>"
        + "<xdr:row>2</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>");

    /// <summary>One entry of an authored package.</summary>
    /// <param name="archive">The archive being built.</param>
    /// <param name="name">The part's name.</param>
    /// <param name="content">Its text, written UTF-8 with no BOM.</param>
    private static void Write(ZipArchive archive, string name, string content)
    {
        using Stream entry = archive.CreateEntry(name).Open();
        entry.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content));
    }

    /// <summary>
    /// Runs <paramref name="body"/> under a culture that spells a negative sign differently from the
    /// invariant one, then restores the culture.
    /// </summary>
    /// <typeparam name="T">The body's result.</typeparam>
    /// <param name="body">The body.</param>
    /// <returns>The body's result.</returns>
    /// <remarks>
    /// <para>The shape is <see cref="OracleCultureInvarianceTests"/>'s, and a clone rather than a
    /// named locale for its reason: a synthetic culture needs no ICU data, so this row reads
    /// identically here and on the Linux leg, which is
    /// <c>docs/DEVELOPMENT.md</c> §6 checklist row 3. It is hostile by construction rather than
    /// by whichever ICU build the runner carries.</para>
    /// <para><see cref="CultureInfo.CurrentCulture"/> is ambient to the execution context, so a
    /// concurrently running test collection is unaffected.</para>
    /// </remarks>
    private static T InHostileCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = HostileCulture();

            // Self-check, and the second line is the one that matters here: it is the parse
            // `TryNumber` would make if it lost its provider, and it has to REFUSE under this
            // culture. Without it a clone that stopped being hostile — or a test project that lost
            // the ability to set a culture at all — would leave the assertions above passing while
            // measuring nothing.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");
            long.TryParse("-12700", NumberStyles.Integer, CultureInfo.CurrentCulture, out _)
                .ShouldBeFalse("a culture this parse still succeeds under cannot catch a lost provider");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>A clone of the invariant culture whose negative sign is <c>!</c>.</summary>
    /// <returns>The culture.</returns>
    /// <remarks>
    /// No real locale spells a negative sign <c>!</c>, which is the point: a sign that reached a
    /// coordinate could not be mistaken for a plausible rendering of one. The decimal and group
    /// separators are moved with it because <c>ST_Coordinate</c>'s lexical space is integral and a
    /// future reader of a fractional attribute would want them hostile too.
    /// </remarks>
    private static CultureInfo HostileCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        return culture;
    }

    /// <summary>A layout half that answers with the geometry it was given.</summary>
    /// <remarks>
    /// The production one is <see cref="LayoutProbeGeometry"/>, over FS-03 §13.1's probe route;
    /// these rows measure the mapping over a <em>stated</em> grid, so that a rectangle that moves
    /// says the mapping changed and not that the engine did. <c>LayoutProbeGeometryTests</c> is the
    /// other half of that pair and runs the real one.
    /// </remarks>
    private sealed class StubGeometry(SheetProbeGeometry geometry) : ISheetProbeGeometry
    {
        public SheetGeometryOutcome For(string sheetName, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            return SheetGeometryOutcome.Found(geometry);
        }
    }

    /// <summary>A layout half that refuses every sheet, for the rows that need one to.</summary>
    /// <remarks>
    /// A stub rather than a real refusal, because these rows are about what the SOURCE does with an
    /// unavailable half — whether it asks at all, and how it words the HRN013 — and pinning them to
    /// whichever of FS-01 §3.1's, FS-12 §5's or FS-02 §15.4's refusals happens to be reachable would
    /// make them re-fail every time that wording moved. The real refusals are measured in
    /// <c>LayoutProbeGeometryTests</c>, on the type that produces them.
    /// </remarks>
    private sealed class RefusingGeometry : ISheetProbeGeometry
    {
        /// <summary>The reason it gives, in one clause and without a trailing stop.</summary>
        internal const string Reason = "this layout half was composed to refuse";

        public SheetGeometryOutcome For(string sheetName, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            return SheetGeometryOutcome.Unavailable(Reason);
        }
    }
}
