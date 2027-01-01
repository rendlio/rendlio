using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>Where a legend's README puts it, against the plot rectangle.</summary>
internal enum LegendSide
{
    /// <summary><c>r</c>: one column, right of the plot.</summary>
    Right,

    /// <summary><c>l</c>: one column, left of the plot.</summary>
    Left,

    /// <summary><c>t</c>: rows above the plot.</summary>
    Top,

    /// <summary><c>b</c>: rows below the plot.</summary>
    Bottom,

    /// <summary><c>tr</c>: §4 step 3's right-hand reserve, anchored to the top of the band.</summary>
    TopRight,

    /// <summary><c>c:overlay val="1"</c> at <c>r</c>: no reserve, the column drawn over the plot.</summary>
    Overlay,
}

/// <summary>One run of a chart title, as the README states it.</summary>
/// <param name="Text">The run's text.</param>
/// <param name="SizePt">The size it is drawn at.</param>
/// <param name="Color">The colour it is drawn in.</param>
internal readonly record struct TitleRun(string Text, double SizePt, Rgba Color);

/// <summary>One legend entry, as the README states it.</summary>
/// <param name="Text">The entry's text — its lines joined by one space when §9 wraps it.</param>
/// <param name="Color">The sample's colour.</param>
internal readonly record struct LegendEntryExpectation(string Text, Rgba Color);

/// <summary>A legend, as the README states it.</summary>
/// <param name="Side">Where §4 step 3 and §9 put it.</param>
/// <param name="Entries">The entries DRAWN, in paint order — not the ones W4012 clipped.</param>
/// <param name="LineSamples">
/// Whether §9's sample is the line/scatter one — a 19.20 pt line at the series' width with its
/// marker centred on it — rather than the bar/area/pie family's square.
/// </param>
/// <param name="Columns">How many columns §9's <c>r</c>/<c>l</c>/<c>tr</c> arm packs the entries into.</param>
/// <param name="MarkerSamples">
/// Whether §9's line/scatter sample is its marker alone, for series drawn without a line (OPEN-35(j)).
/// </param>
internal sealed record LegendExpectation(
    LegendSide Side,
    IReadOnlyList<LegendEntryExpectation> Entries,
    bool LineSamples = false,
    int Columns = 1,
    bool MarkerSamples = false)
{
    /// <summary>The square's side: §9's factor of the entry's own text size.</summary>
    internal double SamplePt { get; init; } = ChartFixtureExpectations.LegendSamplePt;
}

/// <summary>A value axis, as the README computes it from FS-05 §5 steps 1–8.</summary>
/// <param name="Min">§5's <c>axisMin</c>.</param>
/// <param name="Max">§5's <c>axisMax</c>.</param>
/// <param name="Unit">§5's major unit.</param>
/// <param name="Labels">One label per major tick, from <paramref name="Min"/> upwards, through FS-02.</param>
/// <param name="MaxMin">Whether <c>c:orientation val="maxMin"</c> mirrors the axis.</param>
/// <param name="Deleted">Whether <c>c:delete val="1"</c> drops its line, ticks and labels (§4 step 4).</param>
internal sealed record ValueAxisExpectation(
    double Min,
    double Max,
    double Unit,
    IReadOnlyList<string> Labels,
    bool MaxMin = false,
    bool Deleted = false)
{
    /// <summary>§5's ticks, <c>axisMin + i·u</c> up to and including <c>axisMax</c>.</summary>
    internal IReadOnlyList<double> Ticks
    {
        get
        {
            int count = (int)Math.Floor(Math.Round((Max - Min) / Unit, 9)) + 1;
            return [.. Enumerable.Range(0, count).Select(at => Min + (at * Unit))];
        }
    }

    /// <summary>Where <paramref name="value"/> sits along the axis, 0 at its low-coordinate end.</summary>
    internal double Fraction(double value)
    {
        double fraction = (value - Min) / (Max - Min);
        return MaxMin ? 1.0 - fraction : fraction;
    }
}

/// <summary>One series, as the README states it.</summary>
/// <param name="Name">The series' name.</param>
/// <param name="Color">§7's colour for it.</param>
/// <param name="Marks">
/// How many ops it puts inside the plot: one bar per numeric point for the bar family, and for a line one
/// polyline per run plus one marker per point that carries one.
/// </param>
internal readonly record struct SeriesExpectation(string Name, Rgba Color, int Marks);

/// <summary>
/// Everything a <c>CHT/</c> render fixture's README states about one chart, in page points — the
/// inputs of FS-05 §11's shared assertions S1–S7.
/// </summary>
/// <param name="Sheet">The sheet the frame is on — every report entry the chart owes is located there.</param>
/// <param name="FrameName">The frame's <c>xdr:cNvPr/@name</c>, which those entries carry as their object.</param>
/// <param name="Page">The 0-based page the chart is drawn on.</param>
/// <param name="Frame">§4 step 1's <c>rect_chart</c>.</param>
/// <param name="Plot">§4 step 5's <c>rect_plot</c>.</param>
/// <param name="Transposed">Whether the plot is <c>barDir="bar"</c>: §3.1's transposed axes.</param>
internal sealed record ChartExpectation(
    string Sheet,
    string FrameName,
    int Page,
    IrRect Frame,
    IrRect Plot,
    bool Transposed = false)
{
    /// <summary>
    /// Whether a plan draws the chart at all. <see langword="false"/> is FS-05 §12's sentence: no
    /// family in the part is drawn, so the frame is left as the sheet beneath it renders.
    /// </summary>
    internal bool Painted { get; init; } = true;

    /// <summary>§4 step 1's chart-area fill — the theme's bg1 — or <see langword="null"/> for none.</summary>
    internal Rgba? AreaFill { get; init; } = Rgba.White;

    /// <summary>The title's runs, on one line; empty for a chart with no title.</summary>
    internal IReadOnlyList<TitleRun> Title { get; init; } = [];

    /// <summary>The legend, or <see langword="null"/> for a chart with none.</summary>
    internal LegendExpectation? Legend { get; init; }

    /// <summary>The value axis, or <see langword="null"/> for a family that has none.</summary>
    internal ValueAxisExpectation? ValueAxis { get; init; }

    /// <summary>Whether the value axis states <c>c:majorGridlines</c>.</summary>
    internal bool Gridlines { get; init; }

    /// <summary>The plotted series, in document order.</summary>
    internal IReadOnlyList<SeriesExpectation> Series { get; init; } = [];

    /// <summary>How many negative bars are drawn hollow: white, edged in black (§3.1).</summary>
    internal int HollowBars { get; init; }

    /// <summary>The names of §2's no-data series — S7's subject.</summary>
    internal IReadOnlyList<string> NoCacheSeries { get; init; } = [];
}

/// <summary>
/// FS-05 §11's shared assertions S1–S8, over any <c>CHT/</c> render fixture whose README states
/// <see cref="ChartExpectation"/>s — the one helper every family's fixtures are held to.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read off the conversion's own ops.</b> Each chart is found on its page by its frame: §4 step 1
/// strokes the chart area's border as one closed path on the frame's rectangle, and FS-03 §14's
/// drawing layer wraps every frame it paints in its own <c>save</c>/<c>clipRect</c>/<c>restore</c>.
/// The ops inside that block are the chart's, and the nested block inside them is §4 step 7's
/// series clip — so S6 counts marks there and nowhere else, and a legend sample of the same colour
/// is not a bar.
/// </para>
/// <para>
/// <b>Tolerances are §11's</b>: positions ± 0.5 pt, colours exact sRGB. The numbers asserted are
/// the README's, computed by hand from the section that states each rule; the golden beside them is
/// what pins the arithmetic to the last printed digit.
/// </para>
/// <para>
/// <b>What a family adds.</b> Nothing here is family-specific except S6's mark count, which the
/// expectation states — a bar per numeric point, or for a line its polyline runs plus its markers,
/// as the README counts them — and S3's sample, which <see cref="LegendExpectation.LineSamples"/>
/// selects: §9's square for the bar/area/pie families, its 19.20 pt line for line and
/// scatter. A family with a third kind of sample adds its matcher to <see cref="Samples"/>.
/// </para>
/// </remarks>
internal static class ChartFixtureAssertions
{
    /// <summary>§11's positional tolerance, in points.</summary>
    internal const double Tolerance = 0.5;

    /// <summary>§5's distance from a 10 pt value label's right edge to the axis line.</summary>
    private const double LabelBandPt = 9.3;

    /// <summary>§4 step 1: the border of a part that states none — the theme's dk1 at three quarters tint.</summary>
    private static readonly uint BorderColor = Rgba.FromRgb(137, 137, 137).Value;

    /// <summary>§7: the axes and gridlines of a part Excel did not write, which state no colour.</summary>
    private static readonly uint Furniture = Rgba.Black.Value;

    /// <summary>§7: the width of both — the first line style of the render fixtures' theme.</summary>
    private const double LineWidthPt = 0.5;

    /// <summary>S1–S7 over every chart a fixture's README states, and S8 over the fixture.</summary>
    /// <param name="fixture">The fixture id.</param>
    /// <param name="charts">What its README states, chart by chart.</param>
    internal static void AssertAll(string fixture, IReadOnlyList<ChartExpectation> charts)
    {
        ChartConversion run = ChartConversionRun.Convert(fixture);
        foreach (ChartExpectation chart in charts)
        {
            S1(run, chart);
            S2(run, chart);
            S3(run, chart);
            S4(run, chart);
            S5(run, chart);
            S6(run, chart);
            S7(run, chart);
        }

        S8(fixture);
    }

    /// <summary>S1: the chart area's rectangle, its fill and its border.</summary>
    /// <param name="run">The conversion.</param>
    /// <param name="chart">What the README states.</param>
    internal static void S1(ChartConversion run, ChartExpectation chart)
    {
        IReadOnlyList<IrOp> page = run.Page(chart.Page);
        List<IrStrokePathOp> borders = [.. page.OfType<IrStrokePathOp>().Where(op => IsBorder(op, chart.Frame))];

        if (!chart.Painted)
        {
            borders.ShouldBeEmpty($"{Name(chart)}: FS-05 §12 — nothing is drawn in this frame");
            page.OfType<IrFillPathOp>().Where(op => IsFrame(op.Path, chart.Frame))
                .ShouldBeEmpty($"{Name(chart)}: no chart-area fill either — the sheet shows through");
            return;
        }

        IrStrokePathOp border = borders.ShouldHaveSingleItem($"{Name(chart)}: §4 step 1's border");
        border.WidthPt.ShouldBe(LineWidthPt, $"{Name(chart)}: the theme's first line width");

        IReadOnlyList<IrOp> ops = Block(run, chart).Ops;
        List<IrFillPathOp> fills = [.. ops.OfType<IrFillPathOp>().Where(op => IsFrame(op.Path, chart.Frame))];
        if (chart.AreaFill is { } fill)
        {
            fills.ShouldHaveSingleItem($"{Name(chart)}: §4 step 1's chart-area fill")
                .Rgba.ShouldBe(fill.Value, $"{Name(chart)}: the theme's bg1");
        }
        else
        {
            fills.ShouldBeEmpty($"{Name(chart)}: no chart-area fill is stated");
        }
    }

    /// <summary>S2: the title's text, its runs' sizes and colours, and its centring.</summary>
    /// <param name="run">The conversion.</param>
    /// <param name="chart">What the README states.</param>
    internal static void S2(ChartConversion run, ChartExpectation chart)
    {
        if (!chart.Painted)
        {
            return;
        }

        ChartBlock block = Block(run, chart);
        List<IrTextOp> texts = [.. block.Ops.OfType<IrTextOp>()];

        if (chart.Title.Count == 0)
        {
            // Nothing above the plot is a title: the only text there may be a `t` legend's.
            IEnumerable<string> legend = chart.Legend?.Entries.Select(static entry => entry.Text) ?? [];
            texts.Where(op => op.YBaselinePt < chart.Plot.Y && !legend.Any(text => text.Contains(op.Unicode, StringComparison.Ordinal)))
                .ShouldBeEmpty($"{Name(chart)}: no title is stated");
            return;
        }

        string whole = string.Concat(chart.Title.Select(static one => one.Text));
        (int first, int count) = Sequence(texts, whole).ShouldNotBeNull($"{Name(chart)}: the title '{whole}'");
        List<IrTextOp> line = texts.GetRange(first, count);

        // Each op is in the style of the run its text came from.
        int offset = 0;
        foreach (IrTextOp op in line)
        {
            TitleRun owner = RunAt(chart.Title, offset);
            op.SizePt.ShouldBe(owner.SizePt, 1e-9, $"{Name(chart)}: '{op.Unicode}' is §7's title size or the run's own");
            op.Rgba.ShouldBe(owner.Color.Value, $"{Name(chart)}: '{op.Unicode}' is the run's colour");
            op.YBaselinePt.ShouldBe(line[0].YBaselinePt, 1e-9, $"{Name(chart)}: one line, one baseline");
            offset += op.Unicode.Length;
        }

        line[0].YBaselinePt.ShouldBeLessThan(chart.Plot.Y, $"{Name(chart)}: the title band is above the plot");

        // §4 step 2: "title centred horizontally in the band" — the inner rect is the frame inset by
        // the same 11 pt on both sides, so its centre is the frame's.
        double left = line[0].XPt;
        double right = line[^1].XPt + line[^1].Glyphs.Sum(static glyph => glyph.AdvPt);
        ((left + right) / 2.0).ShouldBe(
            chart.Frame.X + (chart.Frame.W / 2.0),
            Tolerance,
            $"{Name(chart)}: §4 step 2 centres the title");
    }

    /// <summary>S3: the legend's position, its entry order and its sample colours.</summary>
    /// <param name="run">The conversion.</param>
    /// <param name="chart">What the README states.</param>
    internal static void S3(ChartConversion run, ChartExpectation chart)
    {
        if (!chart.Painted)
        {
            return;
        }

        ChartBlock block = Block(run, chart);
        bool lineSamples = chart.Legend?.LineSamples ?? false;
        List<LegendSample> samples = chart.Legend is { MarkerSamples: true }
            ? MarkerSamples(block, chart.Plot)
            : Samples(block, lineSamples, chart.Legend?.SamplePt ?? ChartFixtureExpectations.LegendSamplePt);

        if (chart.Legend is not { } legend)
        {
            samples.ShouldBeEmpty($"{Name(chart)}: no legend is stated");
            Samples(block, !lineSamples, ChartFixtureExpectations.LegendSamplePt).ShouldBeEmpty($"{Name(chart)}: no legend is stated");
            return;
        }

        samples.Select(static sample => sample.Rgba)
            .ShouldBe(legend.Entries.Select(static entry => entry.Color.Value), $"{Name(chart)}: §9's samples, in the order §9 lists them");

        // Each entry's text follows its sample in paint order — after the marker a line sample
        // carries — and a wrapped one as several lines.
        for (int at = 0; at < samples.Count; at++)
        {
            int end = at + 1 < samples.Count ? samples[at + 1].At : block.Ops.Count;
            string text = string.Join(
                ' ',
                block.Ops.Skip(samples[at].At + 1).Take(end - samples[at].At - 1).OfType<IrTextOp>().Select(static op => op.Unicode));
            text.ShouldBe(legend.Entries[at].Text, $"{Name(chart)}: entry {at}");
        }

        List<IrRect> boxes = [.. samples.Select(static sample => sample.Box)];
        IrRect plot = chart.Plot;
        switch (legend.Side)
        {
            case LegendSide.Right or LegendSide.TopRight:
                boxes.ShouldAllBe(box => box.X >= plot.X + plot.W, $"{Name(chart)}: §4 step 3 reserves the right");
                Column(chart, boxes, legend.Columns);
                break;

            case LegendSide.Overlay:
                boxes.ShouldAllBe(box => box.X > plot.X && box.X + box.W < plot.X + plot.W, $"{Name(chart)}: overlay=1 reserves nothing");
                Column(chart, boxes, legend.Columns);
                break;

            case LegendSide.Left:
                boxes.ShouldAllBe(box => box.X + box.W <= plot.X, $"{Name(chart)}: §4 step 3 reserves the left");
                Column(chart, boxes, legend.Columns);
                break;

            case LegendSide.Top:
                boxes.ShouldAllBe(box => box.Y + box.H <= plot.Y, $"{Name(chart)}: §4 step 3 reserves the top");
                Row(chart, boxes);
                break;

            case LegendSide.Bottom:
                boxes.ShouldAllBe(box => box.Y >= plot.Y + plot.H, $"{Name(chart)}: §4 step 3 reserves the bottom");
                Row(chart, boxes);
                break;
        }

        // `tr` is anchored to the top of the band and `r` is not, which is the one way they differ.
        if (legend.Side == LegendSide.TopRight)
        {
            boxes[0].Y.ShouldBeLessThan(plot.Y + (plot.H / 4.0), $"{Name(chart)}: `tr` is anchored to the top");
        }
    }

    /// <summary>S4: the value axis's labels — §5's ticks, through FS-02, in tick order.</summary>
    /// <param name="run">The conversion.</param>
    /// <param name="chart">What the README states.</param>
    internal static void S4(ChartConversion run, ChartExpectation chart)
    {
        if (!chart.Painted || chart.ValueAxis is not { } axis)
        {
            return;
        }

        axis.Ticks.Count.ShouldBe(axis.Labels.Count, $"{Name(chart)}: the README's labels are one per §5 tick");

        List<IrTextOp> labels = [.. ValueLabels(Block(run, chart), chart)];
        if (axis.Deleted)
        {
            labels.ShouldBeEmpty($"{Name(chart)}: §4 step 4 — a deleted axis draws no labels");
            return;
        }

        labels.Select(static op => op.Unicode)
            .ShouldBe(axis.Labels, $"{Name(chart)}: §5's ticks from axisMin, formatted through FS-02");
    }

    /// <summary>S5: one gridline at every major tick, and no line anywhere else but the zero crossing.</summary>
    /// <param name="run">The conversion.</param>
    /// <param name="chart">What the README states.</param>
    internal static void S5(ChartConversion run, ChartExpectation chart)
    {
        if (!chart.Painted || chart.ValueAxis is not { } axis)
        {
            return;
        }

        IrRect plot = chart.Plot;
        List<double> drawn = [.. Block(run, chart).Ops.OfType<IrLineOp>().Where(op => Spans(op, chart)).Select(op => Across(op, chart))];
        List<double> ticks = [.. axis.Ticks.Select(tick => Position(chart, axis, tick))];

        // §5: the category axis "along the plot edge at the value-axis zero crossing" — the same
        // colour and width as a gridline, so it is the one other line a plot spans.
        double zero = Position(chart, axis, Math.Clamp(0.0, Math.Min(axis.Min, axis.Max), Math.Max(axis.Min, axis.Max)));

        foreach (double line in drawn)
        {
            (ticks.Any(tick => Math.Abs(tick - line) <= Tolerance && chart.Gridlines) || Math.Abs(zero - line) <= Tolerance)
                .ShouldBeTrue($"{Name(chart)}: a line at {line} is neither a gridline at a tick nor the zero crossing");
        }

        if (chart.Gridlines)
        {
            foreach (double tick in ticks)
            {
                drawn.Any(line => Math.Abs(line - tick) <= Tolerance)
                    .ShouldBeTrue($"{Name(chart)}: no gridline at the tick at {tick} (plot {plot})");
            }
        }
    }

    /// <summary>S6: each series' marks, in §7's colour for it and nowhere else in the plot.</summary>
    /// <param name="run">The conversion.</param>
    /// <param name="chart">What the README states.</param>
    internal static void S6(ChartConversion run, ChartExpectation chart)
    {
        if (!chart.Painted)
        {
            return;
        }

        ChartBlock block = Block(run, chart);
        if (block.PlotClip is { } clip)
        {
            // Slices end at the chart's edge: one that is pulled out passes the plot's (§3.3).
            IrRect stated = chart.ValueAxis is null ? chart.Frame : chart.Plot;
            Near(clip, stated).ShouldBeTrue($"{Name(chart)}: §4 step 7 clips to rect_plot — drawn {clip}, stated {stated}");
        }

        List<uint> marks = [.. block.SeriesOps.Select(Colour).OfType<uint>()];
        foreach (SeriesExpectation series in chart.Series)
        {
            marks.Count(colour => colour == series.Color.Value)
                .ShouldBe(series.Marks, $"{Name(chart)}: series '{series.Name}' in §7's colour");
        }

        marks.Count(static colour => colour == Rgba.White.Value).ShouldBe(chart.HollowBars, $"{Name(chart)}: hollow negative bars");
        marks.Count(static colour => colour == Rgba.Black.Value).ShouldBe(chart.HollowBars, $"{Name(chart)}: their edges");
        marks.RemoveAll(static colour => colour == Rgba.White.Value || colour == Rgba.Black.Value);
        marks.ShouldAllBe(
            colour => chart.Series.Any(series => series.Color.Value == colour),
            $"{Name(chart)}: every mark in the plot is a stated series' colour");
    }

    /// <summary>S7: a no-cache series keeps its entry and slot, and W4001 names it.</summary>
    /// <param name="run">The conversion.</param>
    /// <param name="chart">What the README states.</param>
    internal static void S7(ChartConversion run, ChartExpectation chart)
    {
        List<ReportWarning> raised =
        [
            .. run.All(ChartWarnings.SeriesHasNoCache).Where(warning =>
                warning.Location is { } at
                && string.Equals(at.Sheet, chart.Sheet, StringComparison.Ordinal)
                && string.Equals(at.ObjectId, chart.FrameName, StringComparison.Ordinal)),
        ];

        raised.Count.ShouldBe(chart.NoCacheSeries.Count, $"{Name(chart)}: one W4001 per no-data series");
        foreach (string name in chart.NoCacheSeries)
        {
            // By its place in the chart: its name is the text of a cell, and no report quotes one (FS-09 §5).
            string start = $"Series {chart.Series.TakeWhile(series => series.Name != name).Count() + 1} ";
            raised.ShouldContain(warning => warning.Message.StartsWith(start, StringComparison.Ordinal), $"{Name(chart)}: W4001 names '{name}'");
        }

        if (chart.NoCacheSeries.Count > 0)
        {
            run.Report.Features.ShouldContain(
                entry => string.Equals(entry.Id, Rendlio.Report.Features.F_CHT_SeriesColors, StringComparison.Ordinal)
                    && entry.Status == FeatureStatus.Approximated
                    && entry.Locations.Any(at => string.Equals(at.ObjectId, chart.FrameName, StringComparison.Ordinal)),
                $"{Name(chart)}: §2's no-data series is reported approximated");
        }
    }

    /// <summary>S8: two runs of one workbook produce byte-identical canonical IR (FS-08 §6).</summary>
    /// <param name="fixture">The fixture id.</param>
    internal static void S8(string fixture) =>
        ChartConversionRun.Convert(fixture).Canonical
            .ShouldBe(ChartConversionRun.Convert(fixture).Canonical, $"{fixture}: §11 S8");

    /// <summary>The ops of one chart's frame block, and those of its series: the clipped ones, and the markers after them.</summary>
    /// <param name="run">The conversion.</param>
    /// <param name="chart">The chart.</param>
    /// <returns>The block.</returns>
    internal static ChartBlock Block(ChartConversion run, ChartExpectation chart)
    {
        IReadOnlyList<IrOp> page = run.Page(chart.Page);
        var open = new Stack<int>();
        int[] enclosing = new int[page.Count];
        var close = new Dictionary<int, int>();

        for (int at = 0; at < page.Count; at++)
        {
            switch (page[at])
            {
                case IrSaveOp:
                    open.Push(at);
                    break;
                case IrRestoreOp:
                    close[open.Pop()] = at;
                    break;
                default:
                    enclosing[at] = open.Count > 0 ? open.Peek() : -1;
                    break;
            }
        }

        int border = Enumerable.Range(0, page.Count)
            .Single(at => page[at] is IrStrokePathOp stroke && IsBorder(stroke, chart.Frame));
        int start = enclosing[border];
        start.ShouldBeGreaterThanOrEqualTo(0, $"{Name(chart)}: the frame is painted inside FS-03 §14's clip block");

        // The frame block opens `save`, `clipRect`; the chart's own ops follow.
        List<IrOp> ops = [.. page.Skip(start + 2).Take(close[start] - start - 2)];

        IrRect? plotClip = null;
        List<IrOp> series = [];
        int depth = 0;
        for (int at = 0; at < ops.Count; at++)
        {
            switch (ops[at])
            {
                case IrSaveOp:
                    depth++;
                    if (depth == 1 && at + 1 < ops.Count && ops[at + 1] is IrClipRectOp clip)
                    {
                        plotClip ??= clip.Rect;
                    }

                    break;
                case IrRestoreOp:
                    depth--;
                    break;
                case IrClipRectOp:
                    break;
                default:
                    if (depth > 0 || IsMarkerIn(ops[at], chart.Plot))
                    {
                        series.Add(ops[at]);
                    }

                    break;
            }
        }

        return new ChartBlock(ops, series, plotClip);
    }

    /// <summary>Whether an op is a marker of a point in the plot: a small path, its middle inside the plot or on its edge.</summary>
    private static bool IsMarkerIn(IrOp op, IrRect plot)
    {
        IReadOnlyList<IrPathSeg>? path = op switch
        {
            IrFillPathOp fill => fill.Path,
            IrStrokePathOp stroke => stroke.Path,
            _ => null,
        };
        if (path is null)
        {
            return false;
        }

        List<double[]> ends = [.. path.Where(static segment => segment.Args.Length > 0).Select(static segment => segment.Args[^2..])];
        double left = ends.Min(static end => end[0]);
        double right = ends.Max(static end => end[0]);
        double top = ends.Min(static end => end[1]);
        double bottom = ends.Max(static end => end[1]);
        double x = (left + right) / 2.0;
        double y = (top + bottom) / 2.0;
        return right - left < 20.0 && bottom - top < 20.0
            && x >= plot.X - Tolerance && x <= plot.X + plot.W + Tolerance
            && y >= plot.Y - Tolerance && y <= plot.Y + plot.H + Tolerance;
    }

    /// <summary>
    /// §9's samples outside the series clip, in paint order: the bar/area/pie family's
    /// squares, or the line/scatter family's 19.20 pt lines — a horizontal two-segment stroke at the
    /// series' width, whose box is its length along the line's y.
    /// </summary>
    private static List<LegendSample> Samples(ChartBlock block, bool lineSamples, double samplePt)
    {
        List<LegendSample> samples = [];
        int depth = 0;
        for (int at = 0; at < block.Ops.Count; at++)
        {
            switch (block.Ops[at])
            {
                case IrSaveOp:
                    depth++;
                    break;
                case IrRestoreOp:
                    depth--;
                    break;
                case IrFillRectOp fill when depth == 0
                    && !lineSamples
                    && Math.Abs(fill.Rect.W - samplePt) < 1e-6
                    && Math.Abs(fill.Rect.H - samplePt) < 1e-6:
                    samples.Add(new LegendSample(at, fill.Rect, fill.Rgba));
                    break;
                case IrStrokePathOp stroke when depth == 0
                    && lineSamples
                    && stroke.Path.Count == 2
                    && stroke.Path[0].Cmd == 'M'
                    && stroke.Path[1].Cmd == 'L'
                    && Math.Abs(stroke.Path[0].Args[1] - stroke.Path[1].Args[1]) < 1e-9
                    && Math.Abs(stroke.Path[1].Args[0] - stroke.Path[0].Args[0] - ChartFixtureExpectations.LegendLineSamplePt) < 1e-6
                    && Math.Abs(stroke.WidthPt - ChartFixtureExpectations.SeriesLineWidthPt) < 1e-9:
                    samples.Add(new LegendSample(
                        at,
                        new IrRect(stroke.Path[0].Args[0], stroke.Path[0].Args[1], ChartFixtureExpectations.LegendLineSamplePt, 0.0),
                        stroke.Rgba));
                    break;
            }
        }

        return samples;
    }

    /// <summary>
    /// §9's line/scatter samples of series drawn without a line: the marker alone, a filled path outside
    /// the plot, its box read as the square it stands in the place of.
    /// </summary>
    private static List<LegendSample> MarkerSamples(ChartBlock block, IrRect plot)
    {
        List<LegendSample> samples = [];
        int depth = 0;
        for (int at = 0; at < block.Ops.Count; at++)
        {
            depth += block.Ops[at] switch { IrSaveOp => 1, IrRestoreOp => -1, _ => 0 };
            if (depth != 0 || block.Ops[at] is not IrFillPathOp marker || IsMarkerIn(marker, plot))
            {
                continue;
            }

            List<double[]> ends = [.. marker.Path.Where(static segment => segment.Args.Length > 0).Select(static segment => segment.Args[^2..])];
            double width = ends.Max(static end => end[0]) - ends.Min(static end => end[0]);
            if (width > ChartFixtureExpectations.LegendLineSamplePt)
            {
                continue; // §4 step 1's chart area, a path since its corners are rounded.
            }

            double centreX = ends.Min(static end => end[0]) + (width / 2.0);
            double centreY = (ends.Min(static end => end[1]) + ends.Max(static end => end[1])) / 2.0;
            samples.Add(new LegendSample(
                at,
                new IrRect(
                    centreX - (ChartFixtureExpectations.LegendSamplePt / 2.0),
                    centreY,
                    ChartFixtureExpectations.LegendSamplePt,
                    0.0),
                marker.Rgba));
        }

        return samples;
    }

    /// <summary>
    /// The value axis's labels in paint order: right-aligned §4 step 4's tick-and-gap from the plot's
    /// left edge on a vertical axis, centred on a tick below the plot on a horizontal one.
    /// </summary>
    private static IEnumerable<IrTextOp> ValueLabels(ChartBlock block, ChartExpectation chart)
    {
        IrRect plot = chart.Plot;
        foreach (IrTextOp op in block.Ops.OfType<IrTextOp>())
        {
            double advance = op.Glyphs.Sum(static glyph => glyph.AdvPt);
            if (!chart.Transposed)
            {
                if (Math.Abs(op.XPt + advance - (plot.X - LabelBandPt)) <= Tolerance)
                {
                    yield return op;
                }
            }
            else if (op.YBaselinePt > plot.Y + plot.H
                && chart.ValueAxis is { } axis
                && axis.Ticks.Any(tick => Math.Abs(op.XPt + (advance / 2.0) - Position(chart, axis, tick)) <= Tolerance))
            {
                yield return op;
            }
        }
    }

    /// <summary>Whether a line spans the plot the way a value-axis gridline does.</summary>
    private static bool Spans(IrLineOp op, ChartExpectation chart)
    {
        if (op.Rgba != Furniture || Math.Abs(op.WidthPt - LineWidthPt) > 1e-9)
        {
            return false;
        }

        IrRect plot = chart.Plot;
        return chart.Transposed
            ? Math.Abs(op.X1 - op.X2) < 1e-9 && Math.Abs(Math.Min(op.Y1, op.Y2) - plot.Y) <= Tolerance && Math.Abs(Math.Max(op.Y1, op.Y2) - (plot.Y + plot.H)) <= Tolerance
            : Math.Abs(op.Y1 - op.Y2) < 1e-9 && Math.Abs(Math.Min(op.X1, op.X2) - plot.X) <= Tolerance && Math.Abs(Math.Max(op.X1, op.X2) - (plot.X + plot.W)) <= Tolerance;
    }

    /// <summary>A spanning line's coordinate across the value axis.</summary>
    private static double Across(IrLineOp op, ChartExpectation chart) => chart.Transposed ? op.X1 : op.Y1;

    /// <summary>§3's <c>y(v)</c>, or its transposed twin.</summary>
    private static double Position(ChartExpectation chart, ValueAxisExpectation axis, double value)
    {
        IrRect plot = chart.Plot;
        double fraction = axis.Fraction(value);
        return chart.Transposed ? plot.X + (fraction * plot.W) : plot.Y + plot.H - (fraction * plot.H);
    }

    /// <summary>
    /// §9's <c>r</c>/<c>l</c>/<c>tr</c> arm: <paramref name="columns"/> columns left to right, each a
    /// shared x with its entries top to bottom, filled in document order.
    /// </summary>
    private static void Column(ChartExpectation chart, List<IrRect> boxes, int columns)
    {
        List<double> xs = [.. boxes.Select(static box => box.X).Distinct()];
        xs.Count.ShouldBe(columns, $"{Name(chart)}: §9 packs {columns} column(s), each sharing an x");
        for (int at = 1; at < xs.Count; at++)
        {
            xs[at].ShouldBeGreaterThan(xs[at - 1], $"{Name(chart)}: further columns run to the right");
        }

        for (int at = 1; at < boxes.Count; at++)
        {
            if (boxes[at].X == boxes[at - 1].X)
            {
                boxes[at].Y.ShouldBeGreaterThan(boxes[at - 1].Y, $"{Name(chart)}: entries run top-down in document order");
            }
        }
    }

    /// <summary>One legend row: a shared y, entries left to right in order.</summary>
    private static void Row(ChartExpectation chart, List<IrRect> boxes)
    {
        boxes.Select(static box => box.Y).Distinct().Count().ShouldBe(1, $"{Name(chart)}: §9's row shares a y");
        for (int at = 1; at < boxes.Count; at++)
        {
            boxes[at].X.ShouldBeGreaterThan(boxes[at - 1].X, $"{Name(chart)}: entries run left to right in document order");
        }
    }

    /// <summary>Where in <paramref name="texts"/> a run of consecutive ops spells exactly <paramref name="whole"/>.</summary>
    private static (int First, int Count)? Sequence(List<IrTextOp> texts, string whole)
    {
        for (int first = 0; first < texts.Count; first++)
        {
            string spelled = string.Empty;
            for (int at = first; at < texts.Count && spelled.Length < whole.Length; at++)
            {
                spelled += texts[at].Unicode;
                if (string.Equals(spelled, whole, StringComparison.Ordinal))
                {
                    return (first, at - first + 1);
                }
            }
        }

        return null;
    }

    /// <summary>The run covering character <paramref name="offset"/> of a title's text.</summary>
    private static TitleRun RunAt(IReadOnlyList<TitleRun> runs, int offset)
    {
        int start = 0;
        foreach (TitleRun run in runs)
        {
            if (offset < start + run.Text.Length)
            {
                return run;
            }

            start += run.Text.Length;
        }

        return runs[^1];
    }

    /// <summary>The colour an op paints in, or <see langword="null"/> for one that paints nothing.</summary>
    private static uint? Colour(IrOp op) => op switch
    {
        IrFillRectOp fill => fill.Rgba,
        IrFillPathOp path => path.Rgba,
        IrStrokePathOp stroke => stroke.Rgba,
        IrLineOp line => line.Rgba,
        IrTextOp text => text.Rgba,
        _ => null,
    };

    /// <summary>Whether a stroke is §4 step 1's border on <paramref name="frame"/>.</summary>
    private static bool IsBorder(IrStrokePathOp op, IrRect frame) => op.Rgba == BorderColor && IsFrame(op.Path, frame);

    /// <summary>Whether a path is <paramref name="frame"/> with §4 step 1's four rounded corners.</summary>
    private static bool IsFrame(IReadOnlyList<IrPathSeg> path, IrRect frame)
    {
        if (path.Count != 9 || path.Count(static segment => segment.Cmd == 'C') != 4)
        {
            return false;
        }

        double[] xs = [.. path.SelectMany(static segment => segment.Args.Where(static (_, at) => at % 2 == 0))];
        double[] ys = [.. path.SelectMany(static segment => segment.Args.Where(static (_, at) => at % 2 == 1))];
        return Near(new IrRect(xs.Min(), ys.Min(), xs.Max() - xs.Min(), ys.Max() - ys.Min()), frame);
    }

    /// <summary>Whether two rectangles agree to §11's tolerance on every edge.</summary>
    private static bool Near(IrRect a, IrRect b) =>
        Math.Abs(a.X - b.X) <= Tolerance
        && Math.Abs(a.Y - b.Y) <= Tolerance
        && Math.Abs(a.X + a.W - b.X - b.W) <= Tolerance
        && Math.Abs(a.Y + a.H - b.Y - b.H) <= Tolerance;

    private static string Name(ChartExpectation chart) => $"{chart.Sheet}!{chart.FrameName}";
}

/// <summary>One of §9's samples, where it sits in paint order and what it paints.</summary>
/// <param name="At">Its index in the frame block.</param>
/// <param name="Box">The square, or for a line sample its length along the line's y.</param>
/// <param name="Rgba">Its colour.</param>
internal readonly record struct LegendSample(int At, IrRect Box, uint Rgba);

/// <summary>One chart's ops, as its frame block holds them.</summary>
/// <param name="Ops">Every op inside the frame block, in paint order.</param>
/// <param name="SeriesOps">The ops inside §4 step 7's series clip.</param>
/// <param name="PlotClip">That clip's rectangle — <c>rect_plot</c> — or <see langword="null"/> when no series drew.</param>
internal sealed record ChartBlock(IReadOnlyList<IrOp> Ops, IReadOnlyList<IrOp> SeriesOps, IrRect? PlotClip);
