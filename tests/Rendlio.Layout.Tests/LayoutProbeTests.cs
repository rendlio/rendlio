using System.Reflection;
using Rendlio.Ir;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §13.1's probe surface over committed LAY fixtures: that its pages are the document's pages,
/// that its grid is the print area's, and that its origin is the body's and not the block's.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every expectation here is the engine's own arithmetic, not a transcription of it.</b> A probe
/// exists so a measuring apparatus can place a cell range on a page without re-implementing §2, §3
/// and §6 — so a test that hand-computed the rectangles would assert that two hand computations
/// agree, and would pass a probe that had quietly stopped reading the engine at all. The pairs below
/// therefore run the real engine over the same fixture and compare: the page count and page sizes
/// against <see cref="LayoutResult.Ir"/>, and the slices, grids and placement against the
/// <see cref="SheetPages"/> the paginator itself returned.
/// </para>
/// <para>
/// <c>LAY/titles-repeat</c> and <c>LAY/print-area-multi</c> are the two fixtures a naive probe fails.
/// The first repeats §6.1's titles on some of its pages and not on others, which is the whole of the
/// body-versus-block distinction; the second has a comma-separated <c>_xlnm.Print_Area</c> whose two
/// rectangles are listed in non-ascending order, which is the whole of "the grid is the area's".
/// </para>
/// </remarks>
public sealed class LayoutProbeTests
{
    /// <summary>
    /// Every committed CF fixture: FS-04's warnings reach the probe's own accumulator, and a code missing
    /// from its tables throws.
    /// </summary>
    public static TheoryData<string> CfFixtures => [.. CfFixtureNames.All];

    /// <summary>The fixtures probed here, each for a property named in the class remarks.</summary>
    public static TheoryData<string> Fixtures =>
    [
        "LAY/titles-repeat",
        "LAY/print-area-multi",
        "LAY/centering",
        "LAY/page-order",
        "LAY/fit-to-width",
    ];

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void A_probe_run_has_one_page_per_page_of_the_document_it_measures(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);
        IReadOnlyList<ProbePage> probed = Probe(fixture);

        // FS-03 §13.1 property 1. The count first, because every per-page comparison below would
        // pass over a prefix if the probe simply stopped early.
        probed.Count.ShouldBe(run.Result.Ir.Pages.Count);
        probed.Count.ShouldBeGreaterThan(1, fixture);

        // The numbering is 1-based, dense and in order — which is what makes it usable as an index.
        probed.Select(static page => page.PageNumber).ShouldBe(Enumerable.Range(1, probed.Count));

        // And it is the SAME page: the sheet page maps say how many pages each sheet contributed and
        // in which order the sheets came, so the probe's sheet column is checkable against them
        // without re-deriving FS-10's selection here.
        IReadOnlyList<string> expected =
        [
            .. run.Result.PageMaps
                .Where(static map => map.Printed)
                .SelectMany(static map => Enumerable.Repeat(map.SheetName, map.PageCount)),
        ];

        probed.Select(static page => page.SheetName).ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_probed_page_carries_the_slice_grid_and_placement_the_paginator_produced(string fixture)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(fixture);
        IReadOnlyList<ProbePage> probed = Probe(fixture);

        // The paginator's own output for the same fixture, sheet by sheet, in FS-10's order — which
        // for every fixture here is workbook order, since none of them hides a sheet or narrows the
        // selection. This is the oracle: it is the object §12 drew the document from.
        List<(string Sheet, AreaPages Area, PagePlacement Placement)> emitted = [];
        foreach (string sheet in parse.Workbook.Sheets.Select(static candidate => candidate.Name))
        {
            SheetPages paginated = LayoutEngineRun.Paginate(parse, sheet);
            foreach (AreaPages area in paginated.Areas)
            {
                emitted.AddRange(area.Pages.Select(placement => (sheet, area, placement)));
            }
        }

        probed.Count.ShouldBe(emitted.Count);

        for (int index = 0; index < probed.Count; index++)
        {
            ProbePage page = probed[index];
            (string sheet, AreaPages area, PagePlacement placement) = emitted[index];
            string at = $"{fixture} page {page.PageNumber}";

            page.SheetName.ShouldBe(sheet, at);
            page.Slice.ShouldBe(placement.Slice, at);
            page.ScaleFactor.ShouldBe(placement.ScaleFactor, at);

            // Reference equality, not value equality: SheetGrid's collection members compare by
            // reference (its own remarks), so ShouldBe would compare two grids built by two runs as
            // unequal even when every metric in them agrees. What this asserts is the stronger fact
            // anyway — the pages of one area share ONE grid, so a consumer holding two pages of an
            // area holds one set of metrics and not two that could drift.
            page.Grid.Cols.ShouldBe(area.Grid.Cols, at);
            page.Grid.Rows.ShouldBe(area.Grid.Rows, at);
            page.Grid.MdwPx.ShouldBe(area.Grid.MdwPx, at);

            // FS-03 §13.1 property 3: the block origin plus the repeated titles' extent at final
            // scale, and the extent is zero exactly where the page does not repeat them.
            double titleWidthPt = page.Slice.TitleCols ? area.Columns.TitleExtent : 0.0;
            double titleHeightPt = page.Slice.TitleRows ? area.Rows.TitleExtent : 0.0;

            page.BodyOriginXPt.ShouldBe(
                placement.OriginXPt + (titleWidthPt * placement.ScaleFactor),
                LayoutConstants.Eps,
                at);
            page.BodyOriginYPt.ShouldBe(
                placement.OriginYPt + (titleHeightPt * placement.ScaleFactor),
                LayoutConstants.Eps,
                at);
        }
    }

    [Fact]
    public void The_body_origin_moves_by_the_title_band_on_the_pages_that_repeat_it()
    {
        // The one assertion that would still pass if BodyOrigin were the BLOCK origin is "it equals
        // the block origin", so this is the test that would fail: on LAY/titles-repeat the Rows
        // sheet repeats its 59.76 pt of title rows on pages 2 and 3 and not on page 1, so the body
        // origin is 59.76 pt lower on those two than on the first — at scale 100, where the factor is 1.
        IReadOnlyList<ProbePage> rows =
        [
            .. Probe("LAY/titles-repeat").Where(static page => page.SheetName == "Rows"),
        ];

        rows.Count.ShouldBe(3);
        rows.Select(static page => page.Slice.TitleRows).ShouldBe([false, true, true]);

        // Page 1 naturally contains the titles (§6.1: no duplication), so its slice starts at row 1
        // and its body starts at the block origin. Fixed scale, so the factor is 1 and the 59.76 pt
        // below is not scaled — which is what makes the subtraction readable as the band itself.
        rows[0].ScaleFactor.ShouldBe(1.0);
        rows[0].Slice.R1.ShouldBe(1);
        rows[1].Slice.R1.ShouldBe(49);

        double band = rows[1].BodyOriginYPt - rows[0].BodyOriginYPt;
        band.ShouldBe(59.76, LayoutConstants.Eps);
        rows[2].BodyOriginYPt.ShouldBe(rows[1].BodyOriginYPt, LayoutConstants.Eps);

        // The band is rows 1–2 at 29.88 pt each, off the probe's own grid rather than off the README.
        SheetGrid grid = rows[1].Grid;
        grid.Rows.Where(static row => row.Index <= 2).Sum(static row => row.HeightPt)
            .ShouldBe(band, LayoutConstants.Eps);

        // Title COLUMNS do not move the y, and the sibling sheet is the control: it repeats a title
        // column on every strip after the first, so its x moves and its y does not.
        IReadOnlyList<ProbePage> cols =
        [
            .. Probe("LAY/titles-repeat").Where(static page => page.SheetName == "Cols"),
        ];

        cols.Select(static page => page.BodyOriginYPt).Distinct().ShouldHaveSingleItem();
        cols.Where(static page => page.Slice.TitleCols).ShouldNotBeEmpty();
        foreach (ProbePage page in cols.Where(static page => page.Slice.TitleCols))
        {
            page.BodyOriginXPt.ShouldBeGreaterThan(cols[0].BodyOriginXPt);
        }
    }

    [Fact]
    public void A_multi_range_print_area_gives_each_rectangle_its_own_grid()
    {
        // FS-03 §13.1 property 2. LAY/print-area-multi lists H1:M40 first and A1:F40 second, so the
        // grids arrive in that order and neither starts at column 1 for both — which is the fact a
        // probe carrying one grid per SHEET would lose, and would lose silently: every rectangle
        // would still land somewhere.
        IReadOnlyList<ProbePage> probed = Probe("LAY/print-area-multi");

        probed.Select(static page => page.Slice.AreaIndex).Distinct().ShouldBe([0, 1]);

        SheetGrid first = probed.First(static page => page.Slice.AreaIndex == 0).Grid;
        SheetGrid second = probed.First(static page => page.Slice.AreaIndex == 1).Grid;

        // H is column 8, A is column 1 — the listed order, not the ascending one.
        first.Cols[0].Index.ShouldBe(8);
        second.Cols[0].Index.ShouldBe(1);
        first.Cols[^1].Index.ShouldBe(13);
        second.Cols[^1].Index.ShouldBe(6);

        // Both rectangles are the same six columns wide at the same width, so the two grids are
        // distinguishable only by where they START — which is exactly why the indices above are the
        // assertion and a width comparison would not be one.
        first.Cols.Count.ShouldBe(second.Cols.Count);
    }

    [Fact]
    public void A_probe_refuses_a_null_argument_rather_than_returning_an_empty_set()
    {
        // An empty page list is a legitimate answer — a workbook whose every sheet prints nothing —
        // so a probe that swallowed a null argument would answer "no pages" for a caller's bug.
        // Every reference parameter, because this is the surface a consumer outside the repo calls
        // and each of the five is one it could get wrong.
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read("LAY/titles-repeat");
        DateOnly date = CfReferenceDate.DeterministicReferenceDate;
        var sources = new FontResolverOptions();

        Should.Throw<ArgumentNullException>(() => LayoutProbe.Pages(
                null!, LayoutEngineRun.Options, parse.Styles, sources, ResourceLimits.Defaults, date))
            .ParamName.ShouldBe("model");
        Should.Throw<ArgumentNullException>(() => LayoutProbe.Pages(
                parse.Workbook, null!, parse.Styles, sources, ResourceLimits.Defaults, date))
            .ParamName.ShouldBe("options");
        Should.Throw<ArgumentNullException>(() => LayoutProbe.Pages(
                parse.Workbook, LayoutEngineRun.Options, null!, sources, ResourceLimits.Defaults, date))
            .ParamName.ShouldBe("styles");
        Should.Throw<ArgumentNullException>(() => LayoutProbe.Pages(
                parse.Workbook, LayoutEngineRun.Options, parse.Styles, null!, ResourceLimits.Defaults, date))
            .ParamName.ShouldBe("fontOptions");
        Should.Throw<ArgumentNullException>(() => LayoutProbe.Pages(
                parse.Workbook, LayoutEngineRun.Options, parse.Styles, sources, null!, date))
            .ParamName.ShouldBe("limits");
    }

    [Fact]
    public void A_probe_run_leaves_no_font_state_behind_and_two_runs_agree()
    {
        // Two probe runs over the same (model, options) agree — FS-03 §1's purity for this route,
        // and the reason a harness can cache by that key.
        IReadOnlyList<ProbePage> first = Probe("LAY/titles-repeat");
        IReadOnlyList<ProbePage> second = Probe("LAY/titles-repeat");

        first.Count.ShouldBe(second.Count);
        for (int index = 0; index < first.Count; index++)
        {
            first[index].Slice.ShouldBe(second[index].Slice);
            first[index].BodyOriginXPt.ShouldBe(second[index].BodyOriginXPt);
            first[index].BodyOriginYPt.ShouldBe(second[index].BodyOriginYPt);
            first[index].ScaleFactor.ShouldBe(second[index].ScaleFactor);
        }

        // Review round 1's Medium — a probe renumbering a conversion's IrFontIds — is closed
        // STRUCTURALLY, and this is that structure rather than a behavioural echo of it. Round 2
        // caught the echo: interleaving a probe between two LayoutEngineRun.Layout calls and
        // comparing canonical IR cannot fail, because that helper builds a TextStage — and so a
        // FontResolver — per call inside a `using`, so the two conversions share nothing with the
        // probe or with each other whatever Pages does internally. It would have passed with Pages
        // back on a shared resolver.
        //
        // What actually closes it: no PUBLIC way to probe over a caller-supplied LayoutInputs. The
        // engine's own overload takes one — that is the conversion path, and LayoutEngine's public
        // constructor takes one too — but the overload is internal, and the published route builds
        // its inputs itself. So the sweep is over the probe surface, not over LayoutInputs: every
        // public member that returns probe pages, and none of them may accept one. That CAN fail —
        // publishing Probe, or adding a public overload that takes the inputs, is the regression.
        MethodInfo[] published =
        [
            .. typeof(ILayoutEngine).Assembly.GetExportedTypes()
                .SelectMany(static type => type.GetMethods(
                    BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance))
                .Where(static method => method.ReturnType == typeof(IReadOnlyList<ProbePage>)),
        ];

        // Exactly one, and it is the documented route — so the emptiness below is a fact about a
        // surface that exists rather than about a reflection call that found nothing.
        published.ShouldHaveSingleItem().Name.ShouldBe(nameof(LayoutProbe.Pages));

        published.SelectMany(static method => method.GetParameters())
            .Select(static parameter => parameter.ParameterType)
            .ShouldNotContain(
                typeof(LayoutInputs),
                "A public probe taking a LayoutInputs lets a caller give it a conversion's "
                    + "FontResolver, which assigns IrFontIds in first-use order.");

        // And the engine's own overload stays unpublished, which is the other half of the same fact.
        typeof(LayoutEngine)
            .GetMethod(nameof(LayoutEngine.Probe), BindingFlags.Instance | BindingFlags.NonPublic)
            .ShouldNotBeNull("LayoutEngine.Probe is the internal overload this route calls.")
            .IsPublic.ShouldBeFalse();
    }

    [Fact]
    public void A_probe_composes_a_message_table_wide_enough_for_every_code_pagination_can_raise()
    {
        // The failure this guards is not an assertion but an ArgumentException from inside
        // WarningMessageTable.Format, raised by a code the discarded builder has no template for —
        // which would surface as a probe that throws on the workbooks that diagnose something, i.e.
        // on exactly the corpus files a harness cares about. LAY/oversize-column raises FS-03's own
        // W3003 twice over (a column and a row past the page body), so the path is walked and not
        // merely reasoned about.
        Probe("LAY/oversize-column").ShouldNotBeEmpty();

        // THE CENSUS. The first version of this test enumerated "the other three fronts" by hand and
        // passed while the table was one front short: RE-1073 review round 1 measured a probe
        // throwing on a CF dxf whose numFmt claims an unresolvable id, because W2001's template
        // lives in FS-01's ParseWarnings and nothing had asked. A hand-written list cannot hold a
        // universal negative, so the expectation is derived instead — every warning-code constant
        // any assembly in this closure declares, that src/Rendlio.Layout's own sources NAME, has to
        // be a code the stage's table can spell.
        //
        // Keyed on the code being named in this module rather than on call-shape parsing: a `.Warn(`
        // first argument is spread over two lines at eight sites here and is the SECOND argument at
        // the CfWarnings.Warn helper's, so a regex over call sites would have to be right about all
        // of that. A constant that appears as `Type.Member` anywhere in these sources is the honest
        // over-approximation, and it errs in the safe direction for a table.
        var declared = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory
            .EnumerateFiles(AppContext.BaseDirectory, "Rendlio.*.dll")
            .OrderBy(static path => path, StringComparer.Ordinal))
        {
            foreach (Type type in Assembly.LoadFrom(path).GetExportedTypes())
            {
                foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    if (field.IsLiteral
                        && field.FieldType == typeof(string)
                        && field.GetRawConstantValue() is string code
                        && WarningMessageTable.CodePattern().IsMatch(code))
                    {
                        declared[$"{type.Name}.{field.Name}"] = code;
                    }
                }
            }
        }

        string sources = string.Concat(
            Directory
                .EnumerateFiles(RepoPaths.File("src/Rendlio.Layout"), "*.cs", SearchOption.AllDirectories)
                .OrderBy(static path => path, StringComparer.Ordinal)
                .Select(File.ReadAllText));

        (string Token, string Code)[] named =
        [
            .. declared
                .Where(entry => sources.Contains(entry.Key, StringComparison.Ordinal))
                .Select(static entry => (entry.Key, entry.Value)),
        ];

        // Floors, because a sweep that reached nothing would satisfy the census having asserted
        // nothing — and one of the two names the very row that was missing.
        named.Select(static entry => entry.Token).ShouldContain(
            $"{nameof(ParseWarnings)}.{nameof(ParseWarnings.UnknownNumberFormatId)}",
            "CfDxfReport raises FS-01's W2001; a sweep that stopped finding it would stop guarding "
                + "the one row RE-1073 review round 1 found missing.");
        named.Length.ShouldBeGreaterThan(30, "this module names well over thirty codes.");

        string[] unspellable =
        [
            .. named
                .Where(static entry => !LayoutStageMessages.Messages.Contains(entry.Code))
                .Select(static entry => $"{entry.Code} ({entry.Token})"),
        ];

        unspellable.ShouldBeEmpty(
            "every code src/Rendlio.Layout names has to be one the stage's composed table can spell, "
                + "or the first Warn reaching it throws instead of recording: "
                + string.Join(", ", unspellable));
    }

    [Theory]
    [MemberData(nameof(CfFixtures))]
    public void A_probe_over_a_conditional_formatting_workbook_returns_pages_rather_than_throwing(string fixture)
    {
        // The end-to-end half of the census above, over the input FS-13 §3 step 4 actually cares
        // about: its probe set is chart frames and CF RANGES, so a CF workbook is the intended
        // subject and not an edge case. Every one of these goes through CfEvaluator.Create inside
        // pass 1.
        Probe(fixture).ShouldNotBeNull();
    }

    [Fact]
    public void The_probed_page_size_is_the_page_the_document_emitted()
    {
        // The probe publishes no page extent — a page's paper is ResolvedPageSetup's and §13.1 does
        // not repeat it — so this is the join that shows the two runs are describing one document:
        // page for page, the emitted IrPage's size is the setup the probed slice was placed under.
        LayoutEngineRunResult run = LayoutEngineRun.Layout("LAY/paper-orientation");
        IReadOnlyList<ProbePage> probed = Probe("LAY/paper-orientation");

        probed.Count.ShouldBe(run.Result.Ir.Pages.Count);

        // The fixture's point is that its sheets differ in paper and orientation, so a probe whose
        // pages had drifted by one sheet would land on a page of the wrong size.
        run.Result.Ir.Pages.Select(static page => (page.WidthPt, page.HeightPt))
            .Distinct()
            .Count()
            .ShouldBeGreaterThan(1);

        for (int index = 0; index < probed.Count; index++)
        {
            IrPage page = run.Result.Ir.Pages[index];
            SheetPageMap map = run.Result.PageMaps.Single(candidate =>
                string.Equals(candidate.SheetName, probed[index].SheetName, StringComparison.Ordinal));

            map.Printed.ShouldBeTrue(probed[index].SheetName);

            // The body origin sits inside the page it was placed on, on both axes. Weak on its own;
            // load-bearing here, because it is asserted against the page the IR emitted at the same
            // index rather than against the setup the probe was placed under.
            probed[index].BodyOriginXPt.ShouldBeLessThan(page.WidthPt);
            probed[index].BodyOriginYPt.ShouldBeLessThan(page.HeightPt);
            probed[index].BodyOriginXPt.ShouldBeGreaterThan(0.0);
            probed[index].BodyOriginYPt.ShouldBeGreaterThan(0.0);
        }
    }

    [Fact]
    public void The_body_origin_is_the_corner_the_document_drew_its_gridline_grid_from()
    {
        // The join none of the tests above makes. Every one of them compares the probe against the
        // PAGINATOR — against PagePlacement.OriginXPt plus the title band at scale, which is the
        // expression Flatten itself evaluates — so a placement that meant something other than the
        // content block's top-left would satisfy all of them while putting FS-13 §3 step 4's
        // rectangles systematically off the page they claim to describe. §7's printed gridlines are
        // the one thing a page draws on the body region's own boundaries with no padding, no
        // baseline and no alignment of any kind, so the top-left of the grid a page EMITTED is the
        // body origin measured in the document rather than in the engine.
        LayoutEngineRunResult run = LayoutEngineRun.Layout("LAY/gridlines-print");
        IReadOnlyList<ProbePage> probed = Probe("LAY/gridlines-print");

        probed.Count.ShouldBe(run.Result.Ir.Pages.Count);

        int joined = 0;
        for (int index = 0; index < probed.Count; index++)
        {
            IReadOnlyList<IrLineOp> lines =
            [
                .. run.Result.Ir.Pages[index].Ops.OfType<IrLineOp>()
                    .Where(static line => line.WidthPt == LayoutConstants.GridlineWidthPt),
            ];
            if (lines.Count == 0)
            {
                // The fixture's `Off` and `Headings` sheets print no gridlines, so those two pages
                // have nothing to be joined against. Counted rather than skipped silently — see the
                // floor below, without which a change that stopped emitting gridlines altogether
                // would turn this test into a loop that asserts nothing.
                continue;
            }

            string at = $"page {probed[index].PageNumber} ({probed[index].SheetName})";

            lines.Min(static line => Math.Min(line.X1, line.X2))
                .ShouldBe(probed[index].BodyOriginXPt, LayoutConstants.Eps, at);
            lines.Min(static line => Math.Min(line.Y1, line.Y2))
                .ShouldBe(probed[index].BodyOriginYPt, LayoutConstants.Eps, at);
            joined++;
        }

        joined.ShouldBe(4, "LAY/gridlines-print draws gridlines on four of its six sheets.");
    }

    [Fact]
    public void Centering_moves_the_body_origin_inside_the_printable_body_the_document_clipped_to()
    {
        // The gridline join above cannot tell the body origin from the printable body's own corner:
        // LAY/gridlines-print states the Normal margins and centres nothing, so the two are half a point
        // apart. LAY/centering is
        // where they part — §6.5 translates the block on one axis, on the other, on both or on
        // neither, one sheet each — and it is the fixture that makes the origin a number no page
        // geometry hands out for free.
        //
        // Nothing here is transcribed from the fixture's table. The printable body is the clipRect
        // §12 wrapped the page's body layers in, read off the emitted document; the block's extent
        // is the sum of the probed slice's OWN metrics at its own scale. So the two candidate
        // origins per axis are computed from the two objects being joined, and which sheet is which
        // is not asserted at all — only that all four combinations occur, which is §6.5's claim.
        LayoutEngineRunResult run = LayoutEngineRun.Layout("LAY/centering");
        IReadOnlyList<ProbePage> probed = Probe("LAY/centering");

        probed.Count.ShouldBe(run.Result.Ir.Pages.Count);
        probed.Count.ShouldBe(4);

        List<(bool CenteredX, bool CenteredY)> seen = [];
        for (int index = 0; index < probed.Count; index++)
        {
            ProbePage page = probed[index];
            string at = $"page {page.PageNumber} ({page.SheetName})";

            IrRect body = run.Result.Ir.Pages[index].Ops.OfType<IrClipRectOp>().First().Rect;

            // §6.1 repeats no titles anywhere in this fixture, so the block is the body and the
            // slice's own columns and rows are its whole extent.
            page.Slice.TitleRows.ShouldBeFalse(at);
            page.Slice.TitleCols.ShouldBeFalse(at);

            double blockWidthPt = page.ScaleFactor * page.Grid.Cols
                .Where(column => column.Index >= page.Slice.C1 && column.Index <= page.Slice.C2)
                .Sum(static column => column.WidthPt);
            double blockHeightPt = page.ScaleFactor * page.Grid.Rows
                .Where(row => row.Index >= page.Slice.R1 && row.Index <= page.Slice.R2)
                .Sum(static row => row.HeightPt);

            double centeredX = body.X + ((body.W - blockWidthPt) / 2.0) + OnPaper.CentredShiftPt;
            double centeredY = body.Y + ((body.H - blockHeightPt) / 2.0) + OnPaper.CentredShiftPt;

            // Self-check: the block is far enough inside the printable body on both axes that the
            // centred origin and the anchored one cannot be confused for each other, which is what
            // makes the pair below a two-way choice rather than a tolerance.
            (centeredX - body.X).ShouldBeGreaterThan(1.0, at);
            (centeredY - body.Y).ShouldBeGreaterThan(1.0, at);

            bool centredX = Math.Abs(page.BodyOriginXPt - centeredX) <= LayoutConstants.Eps;
            bool centredY = Math.Abs(page.BodyOriginYPt - centeredY) <= LayoutConstants.Eps;

            // §6.5's other arm, stated as an assertion rather than as the `else` of a boolean: a
            // page that is not centred on an axis is anchored at the printable body's edge on it.
            if (!centredX)
            {
                page.BodyOriginXPt.ShouldBe(body.X + OnPaper.InsetPt, LayoutConstants.Eps, at);
            }

            if (!centredY)
            {
                page.BodyOriginYPt.ShouldBe(body.Y + OnPaper.InsetPt, LayoutConstants.Eps, at);
            }

            seen.Add((centredX, centredY));
        }

        // One sheet per combination — so the fixture exercised both arms of both axes, and a probe
        // that had collapsed to "always the printable body's corner" (or to "always centred") could
        // not produce this set.
        seen.Order().ShouldBe([(false, false), (false, true), (true, false), (true, true)]);
    }

    /// <summary>Probes a committed fixture under the options every LAY fixture is stated with.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <returns>The probe's pages.</returns>
    /// <remarks>
    /// <para>
    /// <b>The published route, with nothing composed for it.</b> No report builder, no font resolver,
    /// no shaper and no <c>LayoutInputs</c> — which is the point of the surface, and the reason this
    /// helper is three lines: a caller that had to build any of those would be naming the
    /// <c>Rendlio.Report</c> types the consumer cannot name.
    /// </para>
    /// <para>
    /// <c>FontResolverOptions</c>' defaults are bundled fonts only, which is what every committed LAY
    /// fixture is stated under (<see cref="TextStage"/>'s remarks) — so the metrics here are the ones
    /// the goldens were written from. The container bytes a conversion digests are not read: a probe
    /// emits no IR and so has no <c>meta.sourceSha256</c> to carry.
    /// </para>
    /// </remarks>
    private static IReadOnlyList<ProbePage> Probe(string fixture)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(fixture);

        return LayoutProbe.Pages(
            parse.Workbook,
            LayoutEngineRun.Options,
            parse.Styles,
            new FontResolverOptions(),
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate);
    }
}
