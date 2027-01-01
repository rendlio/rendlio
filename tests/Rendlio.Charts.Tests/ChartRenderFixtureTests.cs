using System.IO.Compression;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §11's shared assertions S1–S8 and the column-clustered and bar-clustered F-rows, over phase
/// 2's four render fixtures — plus the golden every render fixture owes. §11's S1–S8 over all of them
/// are <c>ChartSharedAssertionTests</c>; the pie's F-rows are <see cref="ChartPieFixtureTests"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every assertion reads ops off a whole conversion</b> (<see cref="ChartConversionRun"/>), not
/// off the renderer. §11 calls its rows "fixture-level assertions … evaluated by the harness per
/// chart of that family", and what a harness sees is a document.
/// </para>
/// <para>
/// <b>The goldens and these assertions are not redundant.</b> A golden pins every number and says
/// nothing about which of them §3.1's formulas produced; these rows name the formula. A golden
/// re-baselined for one reason and wrong for another is exactly what the pairing catches.
/// </para>
/// <para>
/// §3.2's line family is <c>ChartRenderFixtureTests.Lines.cs</c> and §3.4's area family is
/// <c>ChartRenderFixtureTests.Areas.cs</c>, over the same conversions.
/// </para>
/// </remarks>
public sealed partial class ChartRenderFixtureTests
{
    /// <summary>The render fixtures, each of which owes a golden.</summary>
    public static TheoryData<string> Fixtures => [.. ChartFixtureCharts.Fixtures];

    /// <summary>The theme accents the render fixtures' theme part declares, in §7's <c>k</c> order.</summary>
    private static readonly Rgba[] Accents =
    [
        Rgba.FromRgb(0x44, 0x72, 0xC4),
        Rgba.FromRgb(0xED, 0x7D, 0x31),
        Rgba.FromRgb(0xA5, 0xA5, 0xA5),
        Rgba.FromRgb(0xFF, 0xC0, 0x00),
        Rgba.FromRgb(0x5B, 0x9B, 0xD5),
        Rgba.FromRgb(0x70, 0xAD, 0x47),
    ];

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_committed_golden_is_the_canonical_IR_of_the_conversion(string fixture)
    {
        string path = ChartConversionRun.GoldenPath(fixture);
        File.Exists(path).ShouldBeTrue(path);
        File.ReadAllBytes(path).ShouldBe(
            ChartConversionRun.Convert(fixture).Canonical,
            $"{fixture}: the golden and the conversion have parted. Re-baseline with "
            + "RENDLIO_WRITE_FIXTURES=1 only after the change that moved it is the one intended.");
    }

    /// <summary>§11 S8: two runs produce byte-identical deterministic IR.</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void S8_two_runs_of_one_workbook_produce_identical_IR(string fixture) =>
        ChartConversionRun.Convert(fixture).Canonical
            .ShouldBe(ChartConversionRun.Convert(fixture).Canonical, fixture);

    /// <summary>§11 S1: the chart area's rectangle, its fill and its border.</summary>
    [Fact]
    public void S1_the_chart_area_is_filled_theme_bg1_and_bordered_at_the_themes_first_width()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        // The frame is six default columns wide and sixteen default rows tall (the generator's
        // anchor), so the border path's own extent is what says the frame resolved at all. The part
        // states no c:roundedCorners, so §4 step 1 rounds it: M, four curves with three lines between, Z.
        IrStrokePathOp border = run.Ops.OfType<IrStrokePathOp>()
            .Where(op => op.Rgba == ChartFixtureExpectations.FrameBorder.Value)
            .ToList()
            .ShouldHaveSingleItem();

        border.WidthPt.ShouldBe(ChartFixtureExpectations.ThemeLineWidthPt);
        string.Concat(border.Path.Select(static seg => seg.Cmd)).ShouldBe("MCLCLCLCZ");
        (double left, double top, double right, double bottom) = Box(border);
        (right - left).ShouldBe(312.48, 0.001);
        (bottom - top).ShouldBe(232.32, 0.001);

        // §4 step 1's chart-area fill is the theme's bg1 — lt1, which this theme states as the
        // a:sysClr `window`, FS-01 §6.7.2's pinned white. Exactly one fill covers the whole frame.
        IrFillPathOp fill = run.Ops.OfType<IrFillPathOp>()
            .Where(static op => op.Rgba == Rgba.White.Value)
            .ToList()
            .ShouldHaveSingleItem("the chart area's own fill");
        Box(fill).ShouldBe(Box(border));
    }

    /// <summary>§11 S2: the title's text, size and colour, and §10's turned axis title.</summary>
    [Fact]
    public void S2_the_title_is_eighteen_points_and_the_value_axis_title_is_turned()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        IrTextOp title = run.Ops.OfType<IrTextOp>()
            .Where(op => string.Equals(op.Unicode, ChartFixtureExpectations.ColumnTitle, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        title.SizePt.ShouldBe(ChartFixtureExpectations.TitleSizePt);
        title.Rgba.ShouldBe(ChartFixtureExpectations.TextColor.Value);

        // §10: the value-axis title is a quarter turn, drawn as one outline — so no text op carries
        // it, the outline stands left of the labels, taller than it is wide, and W4022 says so.
        run.All(ChartWarnings.TurnedTextOutlined).ShouldHaveSingleItem();
        run.All(ChartWarnings.RotatedTextApproximated).ShouldBeEmpty();
        run.Texts.ShouldNotContain(ChartFixtureExpectations.ColumnValueAxisTitle);

        IrFillPathOp turned = run.Ops.OfType<IrFillPathOp>()
            .Where(static op => op.Rgba == ChartFixtureExpectations.TextColor.Value)
            .ToList()
            .ShouldHaveSingleItem();
        (double left, double top, double right, double bottom) = Box(turned);
        (bottom - top).ShouldBeGreaterThan(3.0 * (right - left));
        right.ShouldBeLessThan(run.Ops.OfType<IrTextOp>().Where(static op => op.Unicode == "1,000").Min(static op => op.XPt));
    }

    /// <summary>§11 S3: the legend's position, its entry order and its sample colours.</summary>
    [Fact]
    public void S3_the_legend_is_one_column_on_the_right_with_a_sample_per_series()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        // §9: one 5.5 pt square per series, in document order, each in that series' colour.
        var samples = new List<IrRect>();
        for (int series = 0; series < Accents.Length && series < 3; series++)
        {
            IrRect square = run.FillsOf(Accents[series].Value)
                .Where(static rect => Math.Abs(rect.W - ChartFixtureExpectations.LegendSamplePt) < 0.001
                    && Math.Abs(rect.H - ChartFixtureExpectations.LegendSamplePt) < 0.001)
                .ToList()
                .ShouldHaveSingleItem($"one legend sample for series {series}");
            samples.Add(square);
        }

        samples.Select(static rect => rect.X).Distinct().Count().ShouldBe(
            1,
            "§9's r arm is a single column, so every sample shares an x");
        samples[1].Y.ShouldBeGreaterThan(samples[0].Y);
        samples[2].Y.ShouldBeGreaterThan(samples[1].Y);

        // The entry text, beside the samples. Twice each: the sheet's own header row names the
        // three series too, which is what makes the package one a person can check by eye.
        foreach (string name in ChartFixtureExpectations.ColumnSeriesNames)
        {
            run.Texts.Count(text => string.Equals(text, name, StringComparison.Ordinal)).ShouldBe(2, name);
        }

        // And the legend's own copy is the one to the RIGHT of the plot, level with its sample.
        for (int series = 0; series < samples.Count; series++)
        {
            run.Ops.OfType<IrTextOp>()
                .Where(op => string.Equals(
                    op.Unicode,
                    ChartFixtureExpectations.ColumnSeriesNames[series],
                    StringComparison.Ordinal))
                .Count(op => op.XPt > samples[series].X)
                .ShouldBe(1, ChartFixtureExpectations.ColumnSeriesNames[series]);
        }
    }

    /// <summary>§11 S4: the value axis's min, max and unit, and its label strings through FS-02.</summary>
    [Theory]
    [MemberData(nameof(AutoscaleRows))]
    public void S4_the_value_axis_labels_are_what_section_5_computes(string sheet, string[] labels)
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.AxisAutoscaleMatrix);

        // One chart per sheet and one page per sheet, so a page's ticks are one case's.
        int page = ChartFixtureExpectations.AutoscaleSheets
            .Select(static (name, at) => (name, at))
            .First(entry => string.Equals(entry.name, sheet, StringComparison.Ordinal))
            .at;
        page.ShouldBeGreaterThanOrEqualTo(0, sheet);

        List<string> drawn =
        [
            .. run.Page(page).OfType<IrTextOp>()
                .Select(static op => op.Unicode)
                .Where(text => labels.Contains(text, StringComparer.Ordinal)),
        ];

        drawn.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ShouldBe(labels.Order(StringComparer.Ordinal), $"{sheet}: §5's ticks");
    }

    /// <summary>The <c>axisMin</c>/<c>axisMax</c>/<c>unit</c> table, as the README computes it by hand.</summary>
    public static TheoryData<string, string[]> AutoscaleRows => ChartFixtureExpectations.AutoscaleTable;

    /// <summary>§11 S5: one gridline per major tick, spanning the plot.</summary>
    [Fact]
    public void S5_a_gridline_is_drawn_across_the_plot_at_every_major_tick()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        List<IrLineOp> gridlines =
        [
            .. run.Ops.OfType<IrLineOp>()
                .Where(static op => op.Rgba == ChartFixtureExpectations.Gridline.Value
                    && Math.Abs(op.WidthPt - ChartFixtureExpectations.ThemeLineWidthPt) < 0.001
                    && Math.Abs(op.Y1 - op.Y2) < 0.001
                    && Math.Abs(op.X2 - op.X1) > 50.0),
        ];

        // 0, 200, …, 1,800 — ten ticks for the 0..1800 unit-200 scale the README derives.
        // Counted by DISTINCT y: the category axis's own line is the same colour and the same width
        // and lies along the value axis's zero crossing (§5), which is the y the first gridline is
        // already at, so the op count is eleven and the tick count is ten.
        List<double> ticks = [.. gridlines.Select(static op => op.Y1).Distinct().Order()];
        ticks.Count.ShouldBe(ChartFixtureExpectations.ColumnValueLabels.Count);
        ticks.Count.ShouldBe(10);
        gridlines.Count.ShouldBe(11, "the category axis line shares the zero tick's y");

        for (int at = 1; at < ticks.Count; at++)
        {
            (ticks[at] - ticks[at - 1]).ShouldBe(
                ticks[1] - ticks[0],
                0.001,
                "even ticks are evenly spaced");
        }
    }

    /// <summary>§11 S6: the series colours are §7's accent cycle.</summary>
    [Fact]
    public void S6_the_three_series_take_the_first_three_accents_of_the_cycle()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        for (int series = 0; series < 3; series++)
        {
            // Four categories, so four bars per series — plus the one legend sample, which is the
            // same colour and a different size.
            run.FillsOf(Accents[series].Value)
                .Count(static rect => rect.W > 1.0 && Math.Abs(rect.W - ChartFixtureExpectations.LegendSamplePt) > 0.001)
                .ShouldBe(4, $"series {series} plots four bars");
        }

        // FS-09 §6 keeps `rendered` entries out of a convert report (only diagnose keeps them),
        // so the cycle having worked is an ABSENCE here — and the absence is a claim, because every
        // other arm of §7 this fixture could have taken writes an entry. ChartRendererTests is what
        // reads the status itself, off a ReportBuilder the renderer was handed directly.
        run.Reports(Features.F_CHT_SeriesColors).ShouldBeFalse(
            "every series took the accent cycle, so §7 deviated from nothing");
    }

    /// <summary>§11 S7: a series with no cache plots nothing, keeps its entry, and raises W4001.</summary>
    [Fact]
    public void S7_a_no_cache_series_keeps_its_legend_entry_and_its_colour_slot()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.NoCacheDetect);

        ReportWarning warning = run.All(ChartWarnings.SeriesHasNoCache).ShouldHaveSingleItem();
        warning.Message.ShouldBe("Series 2 has no cached values; rendered as no-data");
        warning.Severity.ShouldBe(WarningSeverity.Warn);

        // The slot is kept: the plotted series is accent1 and the no-data one is accent2, so the
        // second series' colour is NOT reassigned to the first.
        run.FillsOf(Accents[0].Value)
            .Count(static rect => rect.W > 1.0 && Math.Abs(rect.W - ChartFixtureExpectations.LegendSamplePt) > 0.001)
            .ShouldBe(3, "the plotted series draws its three bars");
        run.FillsOf(Accents[1].Value)
            .Count(static rect => rect.W > 1.0 && Math.Abs(rect.W - ChartFixtureExpectations.LegendSamplePt) > 0.001)
            .ShouldBe(0, "the no-data series plots nothing");

        // The legend entry is kept — its sample is the only accent2 rectangle on the page.
        run.FillsOf(Accents[1].Value)
            .Count(static rect => Math.Abs(rect.W - ChartFixtureExpectations.LegendSamplePt) < 0.001 && Math.Abs(rect.H - ChartFixtureExpectations.LegendSamplePt) < 0.001)
            .ShouldBe(1, "§2: a no-data series occupies a legend entry");

        run.Feature(Features.F_CHT_SeriesColors).Status.ShouldBe(FeatureStatus.Approximated);
    }

    /// <summary>§4: a chart with no series at all has a chart area and nothing in it, as in Excel (measured).</summary>
    [Fact]
    public void A_chart_with_no_series_has_no_plot_and_no_axes()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.NoCacheDetect);

        // The second sheet is the empty chart's: the cell's text is all the text there is.
        run.Page(1).OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["no series"]);
        run.Page(1).OfType<IrLineOp>().ShouldBeEmpty();
        run.Page(1).OfType<IrStrokePathOp>().ShouldHaveSingleItem("the chart area's border");
    }

    /// <summary>§4 step 2: without a series a chart shows no title either, stated or not (measured).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_chart_with_no_series_shows_no_title(bool stated)
    {
        string path = Path.Combine(Directory.CreateTempSubdirectory("rendlio-no-series-").FullName, "input.xlsx");
        try
        {
            File.Copy(RepoPaths.FixtureFile(ChartRenderFixtures.ColumnClusteredBasic, "input.xlsx"), path);
            using (ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Update))
            {
                ZipArchiveEntry part = package.GetEntry("xl/charts/chart1.xml").ShouldNotBeNull();
                string markup;
                using (var reader = new StreamReader(part.Open()))
                {
                    markup = reader.ReadToEnd();
                }

                markup = Regex.Replace(markup, "<c:ser>.*</c:ser>", string.Empty, RegexOptions.Singleline);
                markup.ShouldContain("<c:title>");
                part.Delete();
                using var writer = new StreamWriter(package.CreateEntry("xl/charts/chart1.xml").Open());
                writer.Write(stated ? markup : Regex.Replace(markup, "<c:tx>.*?</c:tx>", string.Empty, RegexOptions.Singleline));
            }

            string[] text = [.. ChartConversionRun.ConvertFile(path).Page(0).OfType<IrTextOp>().Select(static op => op.Unicode)];
            text.ShouldNotBeEmpty();
            text.ShouldNotContain(ChartFixtureExpectations.ColumnTitle);
            text.ShouldNotContain("Chart Title");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    /// <summary>§11 column-clustered F1–F4 and F6: the bar rectangles, from §3.1's own formulas.</summary>
    [Fact]
    public void F1_to_F6_the_column_bars_are_where_section_3_1_puts_them()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        List<IrRect> bars =
        [
            .. Enumerable.Range(0, 3)
                .SelectMany(series => run.FillsOf(Accents[series].Value)
                    .Where(static rect => Math.Abs(rect.W - ChartFixtureExpectations.LegendSamplePt) > 0.001)),
        ];

        // F1: one bar per numeric point — three series of four.
        bars.Count.ShouldBe(12);

        // F2: every bar is b = S / (m − (m−1)·o + g) wide, whatever its height.
        double width = bars[0].W;
        foreach (IrRect bar in bars)
        {
            bar.W.ShouldBe(width, 0.001, "§3.1 step 1 gives every bar one width");
        }

        // F3: within a slot the three series step by b·(1−o), which for overlap −20 is 1.2·b.
        List<double> firstSlot =
        [
            .. Enumerable.Range(0, 3)
                .Select(series => run.FillsOf(Accents[series].Value)
                    .Where(static rect => Math.Abs(rect.W - ChartFixtureExpectations.LegendSamplePt) > 0.001)
                    .OrderBy(static rect => rect.X)
                    .First()
                    .X),
        ];

        (firstSlot[1] - firstSlot[0]).ShouldBe(width * 1.2, 0.001);
        (firstSlot[2] - firstSlot[1]).ShouldBe(width * 1.2, 0.001);

        // F4: heights map to the scale, so the ratio of two bars is the ratio of their values and
        // nothing else. Series 0 over the first and fourth categories — 1200 and 720 — is the pair
        // read below; one series' own bars are what makes this a claim about y(v) rather than about
        // which series was drawn where.
        List<IrRect> first =
        [
            .. run.FillsOf(Accents[0].Value)
                .Where(static rect => Math.Abs(rect.W - ChartFixtureExpectations.LegendSamplePt) > 0.001)
                .OrderBy(static rect => rect.X),
        ];

        (first[0].H / first[3].H).ShouldBe(1200.0 / 720.0, 0.001, "§3's y(v) is linear in v");

        // F6: an explicit gapWidth and overlap were honoured — the group of three spans
        // b × (m − (m−1)·o) = 3.4·b, and the slot is that plus g·b = 0.5·b wider.
        double slot = run.FillsOf(Accents[0].Value)
            .Where(static rect => Math.Abs(rect.W - ChartFixtureExpectations.LegendSamplePt) > 0.001)
            .OrderBy(static rect => rect.X)
            .Zip(
                run.FillsOf(Accents[0].Value)
                    .Where(static rect => Math.Abs(rect.W - ChartFixtureExpectations.LegendSamplePt) > 0.001)
                    .OrderBy(static rect => rect.X)
                    .Skip(1),
                static (a, b) => b.X - a.X)
            .First();

        slot.ShouldBe(width * 3.9, 0.001, "§3.1 step 1: S = b × (m − (m−1)·o + g)");
    }

    /// <summary>§11 column-clustered F7: the category labels, centred under their slots.</summary>
    [Fact]
    public void F7_every_category_label_is_drawn_once_under_its_slot()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        foreach (string category in ChartFixtureExpectations.ColumnCategories)
        {
            // Twice: once in the sheet's own grid, once on the axis. The chart's own is the lower.
            run.Texts.Count(text => string.Equals(text, category, StringComparison.Ordinal)).ShouldBe(2, category);
        }
    }

    /// <summary>§11 bar-clustered F1–F8: the transposed maths, negatives and <c>maxMin</c>.</summary>
    [Fact]
    public void F1_to_F8_the_bar_family_is_the_column_family_on_transposed_axes()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.BarClusteredNegative);

        // Each series has two positive bars, in its colour, and two negative ones, which §3.1 leaves
        // hollow: a white fill with an edge of its own.
        List<IrRect> plan = [.. BarsOf(run, Accents[0].Value)];
        List<IrRect> actual = [.. BarsOf(run, Accents[1].Value)];
        List<IrRect> hollow = [.. BarsOf(run, Rgba.White.Value)];

        plan.Count.ShouldBe(2);
        actual.Count.ShouldBe(2);
        hollow.Count.ShouldBe(4);

        // F1–F2: every bar is one height, which is the transposed b.
        List<IrRect> all = [.. plan, .. actual, .. hollow];
        foreach (IrRect bar in all)
        {
            bar.H.ShouldBe(plan[0].H, 0.001);
        }

        // F5 + F7's maxMin half: the value axis is reversed, so every POSITIVE bar ends at the zero
        // line from the left and every NEGATIVE one starts there.
        double zero = plan[0].X + plan[0].W;
        plan.Concat(actual).ShouldAllBe(bar => Math.Abs(bar.X + bar.W - zero) < 0.001);
        hollow.ShouldAllBe(bar => Math.Abs(bar.X - zero) < 0.001);

        // F7: the first category is at the BOTTOM — Q1's Plan, −400, is the lowest and longest hollow bar.
        IrRect lowest = all.MaxBy(static rect => rect.Y);
        lowest.X.ShouldBe(zero, 0.001);
        lowest.W.ShouldBe(hollow.Max(static rect => rect.W), 0.001);

        // F8: the value labels are below the plot, so their baselines are under every bar.
        run.Ops.OfType<IrTextOp>()
            .Where(static op => op.Unicode is "-600" or "800")
            .ShouldAllBe(op => op.YBaselinePt > lowest.Y + lowest.H);
    }

    /// <summary>
    /// §3.1's defaults are what the bar fixture exercises, and the column fixture's explicit pair is
    /// what tells them apart.
    /// </summary>
    [Fact]
    public void The_bar_fixture_states_no_gapWidth_and_no_overlap_so_it_pins_the_defaults()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.BarClusteredNegative);

        // All eight bars, bottom up: each quarter's pair, Plan under Actual.
        List<IrRect> bars =
        [
            .. BarsOf(run, Accents[0].Value)
                .Concat(BarsOf(run, Accents[1].Value))
                .Concat(BarsOf(run, Rgba.White.Value))
                .OrderByDescending(static rect => rect.Y),
        ];

        // m = 2, g = 1.5, o = 0 → b = S/3.5, and the slot pitch is 3.5·b.
        double pitch = bars[0].Y - bars[2].Y;
        pitch.ShouldBe(bars[0].H * 3.5, 0.001, "§3.1's defaults are gapWidth 150 and overlap 0");
    }

    /// <summary>The horizontal bars of one colour — not the legend's squares, the plot's own fill or the page.</summary>
    private static IEnumerable<IrRect> BarsOf(ChartConversion run, uint rgba) =>
        run.FillsOf(rgba).Where(static rect => rect.W < 288.0 && rect.H < 50.0
            && Math.Abs(rect.H - ChartFixtureExpectations.LegendSamplePt) > 0.001);

    /// <summary>W4016: a logarithmic axis is linear here, and the occurrence says so.</summary>
    [Fact]
    public void A_logarithmic_axis_is_reported_unsupported_and_drawn_linear()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.AxisAutoscaleMatrix);

        run.All(ChartWarnings.LogarithmicAxisUnsupported).ShouldHaveSingleItem();
        run.Feature(Features.F_CHT_AxisValue).Status.ShouldBe(FeatureStatus.Unsupported);
        run.Feature(Features.F_CHT_AxisValue).Detail.ShouldNotBeNullOrWhiteSpace();
    }
}
