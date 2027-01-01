using System.Buffers.Binary;
using System.Text;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §5: what stands along the plot, as Excel 16.0.20625 printed it on 31 December 2026: which numbers an axis of
/// bars has, what it keeps free for them at its ends, where names under points on the marks stand, and the line that any
/// of them stands on. The charts were in Calibri of 10 pt, whose widths the bundled face has, or in Aptos Narrow of 9.
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>How wide Excel's <c>0</c> is: at 9 pt in Aptos Narrow, and at 10 pt in Calibri.</summary>
    private const double AptosZero = 4.5615;

    private const double CalibriZero = 5.0684;

    /// <summary>Eight names that a chart of 300 pt sets slantwise.</summary>
    private static readonly string[] Departments =
        ["Northern region", "Research and development", "Rent and heating", "Human resources", "Legal advice", "Marketing and sales", "Office costs", "Training"];

    // ------------------------------------------------- the numbers of bars ---

    /// <summary>
    /// A part of the axis has room for the digits of the greatest value before its point, six at least. The same numbers
    /// below zero ask for none, so that an axis turned over may have twice as many parts.
    /// </summary>
    [Theory]
    [InlineData(-0.4e6, 3.9e6, AptosZero, 364.6, -1e6, 5e6, 1e6)]
    [InlineData(-0.4e6, 3.9e6, AptosZero, 425.4, -1e6, 4.5e6, 5e5)]
    [InlineData(1.2e6, 4.3e6, AptosZero, 364.6, 0.0, 5e6, 1e6)]
    [InlineData(1.2e6, 4.3e6, AptosZero, 425.4, 0.0, 5e6, 5e5)]
    [InlineData(-3.9e6, 0.4e6, AptosZero, 364.6, -4.5e6, 1e6, 5e5)]
    [InlineData(-4.3e6, -1.2e6, AptosZero, 364.6, -5e6, 0.0, 5e5)]
    [InlineData(-2.2e6, 2.4e6, AptosZero, 405.0, -3e6, 3e6, 1e6)]
    [InlineData(-400.0, 3900.0, AptosZero, 372.6, -1000.0, 4500.0, 500.0)]
    [InlineData(-4.0, 39.0, AptosZero, 366.6, -10.0, 45.0, 5.0)]
    [InlineData(-4.0, 39.0, AptosZero, 362.5, -10.0, 50.0, 10.0)]
    [InlineData(-0.4e8, 3.9e8, AptosZero, 516.4, -1e8, 5e8, 1e8)]
    [InlineData(-0.4e9, 3.9e9, AptosZero, 364.6, -1e9, 5e9, 1e9)]
    [InlineData(-0.4e12, 3.9e12, AptosZero, 364.6, -2e12, 6e12, 2e12)]
    [InlineData(-0.4e12, 3.9e12, AptosZero, 486.1, -1e12, 5e12, 1e12)]
    [InlineData(-0.4e20, 3.9e20, AptosZero, 364.6, -5e20, 5e20, 5e20)]
    [InlineData(1.2e-6, 4.3e-6, AptosZero, 364.6, 0.0, 5e-6, 5e-7)]
    [InlineData(4.75e7, 9.5e7, CalibriZero, 263.3, 0.0, 1e8, 5e7)]
    [InlineData(4.75e7, 9.5e7, CalibriZero, 283.6, 0.0, 1e8, 2e7)]
    [InlineData(1234.5, 4321.0, CalibriZero, 202.6, 0.0, 6000.0, 2000.0)]
    [InlineData(1234.5, 4321.0, CalibriZero, 243.1, 0.0, 5000.0, 1000.0)]
    [InlineData(-0.4e6, 3.9e6, CalibriZero, 243.1, -2e6, 6e6, 2e6)]
    [InlineData(-0.4e6, 3.9e6, CalibriZero, 303.8, -1e6, 5e6, 1e6)]
    public void A_level_axis_is_divided_by_its_digits(double low, double high, double zero, double frame, double min, double max, double unit)
    {
        // Where neither a title nor a legend takes anything, 11 pt a side are not the axis's.
        ValueScale scale = ValueScaleFactory.Create(new ValueRange(low, high), null, null, digits: (frame - 22.0) / (1.25 * zero)).Scale;

        double tenth = unit / 10.0;
        scale.Unit.ShouldBe(unit, tenth);
        scale.Min.ShouldBe(min, tenth);
        scale.Max.ShouldBe(max, tenth);
    }

    /// <summary>
    /// Numbers wider than they are apart for their currency, their sign or their places are all there, over each other;
    /// every second is left out only where the digits of the axis's end would be too wide. Nothing is reported of either.
    /// </summary>
    [Theory]
    [InlineData("$#,##0.00", 243.1, 4321.0, 1234.5, "$0.00 $1,000.00 $2,000.00 $3,000.00 $4,000.00 $5,000.00")]
    [InlineData("$#,##0.00", 202.6, 4321.0, 1234.5, "$0.00 $2,000.00 $4,000.00 $6,000.00")]
    [InlineData("#,##0", 303.8, 3.9e6, -4e5, "-1,000,000 0 1,000,000 2,000,000 3,000,000 4,000,000 5,000,000")]
    [InlineData("#,##0", 405.1, -1.2e6, -4.3e6, "-5,000,000 -4,500,000 -4,000,000 -3,500,000 -3,000,000 -2,500,000 -2,000,000 -1,500,000 -1,000,000 -500,000 0")]
    [InlineData("#,##0", 405.1, 4e5, -3.9e6, "-4,500,000 -3,500,000 -2,500,000 -1,500,000 -500,000 500,000")]
    [InlineData("0", 303.8, 9.5e7, 4.75e7, "0 20000000 40000000 60000000 80000000 100000000")]
    [InlineData("0", 280.0, 9.5e7, 4.75e7, "0 40000000 80000000")]
    public void Numbers_under_bars_are_those_Excel_prints(string code, double width, double first, double second, string printed)
    {
        ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar, Series = [Named(["A", "B"], [first, second])] };
        IReadOnlyList<ChartAxis> axes =
            [Axes()[0] with { TickLabelPosition = TickLabelPosition.Low }, Axes()[1] with { NumberFormat = new NumberFormat(code, SourceLinked: false) }];

        IReadOnlyList<IrOp> ops = PaintIn(width, 125.5, Chart(bars, axes));

        string[] numbers = [.. ops.OfType<IrTextOp>().Select(static op => op.Unicode).Where(static text => text is not ("A" or "B"))];
        numbers.ShouldBe(printed.Split(' '));
        IrRect plot = PlotOf(ops);
        ops.OfType<IrLineOp>().Count(op => op.X1 == op.X2 && op.Y2 - op.Y1 > plot.H - 0.01 && op.X1 >= plot.X)
            .ShouldBeGreaterThanOrEqualTo(numbers.Length, "a gridline each");
        Status(Report(), Features.F_CHT_AxisValue).ShouldBe(FeatureStatus.Rendered);
    }

    /// <summary>
    /// An axis in thousands keeps free half of its end as it would be undivided, <c>5,000,000</c>: Excel's plot ends
    /// 31.2 pt from the chart's edge. One whose end is no mark keeps the half of that end too.
    /// </summary>
    [Fact]
    public void An_axis_keeps_half_of_its_undivided_end()
    {
        double Beside(double[] values, ChartAxis axis)
        {
            using var one = new ChartRendererTests();
            ChartPlot bars = ColumnPlot() with { BarDir = BarDirection.Bar, Series = [Named(["A", "B"], values)] };
            IrRect plot = PlotOf(one.PaintIn(303.8, 125.5, Chart(bars, [Axes()[0], axis])));
            return FrameLeft + 303.8 - plot.X - plot.W;
        }

        ChartAxis plain = Axes()[1] with { NumberFormat = new NumberFormat("#,##0", SourceLinked: false) };
        Beside([4.3e6, 1.2e6], plain with { DisplayUnits = new DisplayUnits(1000.0, "Thousands", null) }).ShouldBe(31.2, 0.1);

        ChartAxis worded = Axes()[1] with
        {
            NumberFormat = new NumberFormat("[>=1000]\"One thousand and more\";0", SourceLinked: false),
            Scaling = new AxisScaling(0.0, 1000.0, null, false),
        };
        Beside([200.0, 900.0], worded with { MajorUnit = 300.0 }).ShouldBe(Beside([200.0, 900.0], worded with { MajorUnit = 250.0 }), 0.001);
        Beside([200.0, 900.0], worded with { MajorUnit = 300.0 }).ShouldBeGreaterThan(50.0);
    }

    // ------------------------------------------ names under points on marks ---

    /// <summary>
    /// Six names under an area have a sixth of the axis each, though five parts are between their marks: <c>Marketing</c>
    /// is 41.8 pt wide, and in 284 pt of chart Excel turns them, where a fifth would be 50.
    /// </summary>
    [Theory]
    [InlineData(283.6, false)]
    [InlineData(303.8, true)]
    public void Names_on_marks_share_the_whole_axis(double width, bool level)
    {
        string[] names = ["Research", "Overseas", "Marketing", "Transport", "Personnel", "Insurance"];

        IReadOnlyList<IrOp> ops = PaintIn(width, 188.3, OnMarks(names));

        ops.OfType<IrTextOp>().Count(op => names.Contains(op.Unicode)).ShouldBe(level ? 6 : 0);
    }

    /// <summary>The first and the last name over two lines keep half of the wider line at the plot's ends, as in Excel: 30.8 and 30.7 pt.</summary>
    [Fact]
    public void Wrapped_names_at_the_ends_of_an_area_stay_inside_the_chart()
    {
        string[] names = [.. "ABCDEFGHI".Select(static letter => letter + "ew resources")];

        IReadOnlyList<IrOp> ops = PaintIn(486.1, 188.3, OnMarks(names));

        IrRect plot = PlotOf(ops);
        ops.OfType<IrTextOp>().Count(static op => op.Unicode == "resources").ShouldBe(9);
        (plot.X - FrameLeft).ShouldBe(30.8, 0.2);
        (FrameLeft + 486.1 - plot.X - plot.W).ShouldBe(30.7, 0.2);
    }

    /// <summary>
    /// A bound that is counted back from a stated maximum, and a mark counted up from a stated minimum, are 0 where the
    /// arithmetic of doubles leaves a sixteenth digit over.
    /// </summary>
    [Theory]
    [InlineData(null, 1.2, 0.2)]
    [InlineData(null, 1.2, null)]
    [InlineData(null, 1.4, 0.2)]
    [InlineData(null, 0.3, 0.1)]
    [InlineData(null, 0.9, 0.3)]
    [InlineData(-0.3, 0.7, 0.1)]
    [InlineData(-1.2, 0.6, 0.2)]
    public void Nothing_is_written_as_nothing_on_an_axis(double? least, double greatest, double? unit)
    {
        ChartAxis[] axes = [Axes()[0], Axes()[1] with { Scaling = new AxisScaling(least, greatest, null, false), MajorUnit = unit }];
        double[] values = [0.9 * greatest, 0.5 * greatest, 0.1 * greatest];

        foreach (ChartSpace chart in (ChartSpace[])[Chart(OneSeries(values), axes), Chart(Radar(Series(0, "only", values)), axes)])
        {
            using var one = new ChartRendererTests();
            string[] numbers = ValueLabelsOf(one.Paint(chart));
            numbers.ShouldContain("0");
            numbers.ShouldAllBe(static text => text.Length < 6);
        }
    }

    /// <summary>An area over names, which runs from its first mark to its last.</summary>
    private static ChartSpace OnMarks(string[] names) => Chart(
        AreaPlot(Named(names, [.. names.Select(static (_, at) => 30.0 + (at * 7 % 25))])),
        [Axes()[0], Axes()[1] with { CrossBetween = CrossBetween.MidCat }]);

    // ------------------------------------------------------ beside a title ---

    /// <summary>
    /// Slanted names and dates on end may take half of the height that the axis's title leaves, less 3 pt: in a chart that is
    /// higher by the title's line and those 3 pt they are cut at the same length as without it, and the plot ends higher
    /// by what a title is further from labels than from a plot, 9.05 pt and not 3.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Turned_labels_over_a_title_take_half_of_what_it_leaves(bool dated)
    {
        double Bottom(double height, bool titled)
        {
            ChartSpace chart = dated
                ? Turned(DatedChart(40, "dddd d mmmm yyyy"), -90.0)
                : Chart(
                    ColumnPlot() with { Series = [Named(Departments, [30, 37, 44, 51, 33, 40, 47, 54])] },
                    Axes());
            IReadOnlyList<ChartAxis> axes = [chart.PlotArea.Axes[0] with { Title = titled ? Unbold("Department") : null }, chart.PlotArea.Axes[1]];
            using var one = new ChartRendererTests();
            IrRect plot = PlotOf(one.PaintIn(303.8, height, chart with { PlotArea = chart.PlotArea with { Axes = axes } }));
            return plot.Y + plot.H - FrameTop;
        }

        double bare = Bottom(170.0, titled: false);
        bare.ShouldBeLessThan(120.0, "the labels take their half");
        Bottom(170.0 + Line10 + 3.0, titled: true).ShouldBe(bare - 6.05, 0.001);
    }

    /// <summary>
    /// How far down the plot ends over slanted names in charts of three heights, with a title and without: they are cut
    /// where Excel cuts them, and in the lowest the names, as long as their half, push the plot up all the same.
    /// </summary>
    [Theory]
    [InlineData(156.8, true, 63.8)]
    [InlineData(156.8, false, 77.6)]
    [InlineData(188.3, true, 87.9)]
    [InlineData(188.3, false, 109.1)]
    [InlineData(230.1, true, 109.0)]
    [InlineData(230.1, false, 130.1)]
    public void Slanted_names_leave_the_plot_what_Excel_leaves_it(double height, bool titled, double ends)
    {
        ChartPlot columns = ColumnPlot() with { Series = [Named(Departments, [30, 37, 44, 51, 33, 40, 47, 54])] };

        IrRect plot = PlotOf(PaintIn(303.8, height, Chart(columns, [Axes()[0] with { Title = titled ? StyledTitle("Department") : null }, Axes()[1]])));

        (plot.Y + plot.H - FrameTop).ShouldBe(ends, 0.6);
    }

    /// <summary>
    /// A small value below zero puts the names inside the plot, and with a title and without the plot begins where Excel's
    /// does: how far from the chart's left edge for bars, from its lower one for columns, with zero two ninths or an eighth
    /// up the plot.
    /// </summary>
    [Theory]
    [InlineData(BarDirection.Bar, -10.0, true, 89.0)]
    [InlineData(BarDirection.Bar, -10.0, false, 67.8)]
    [InlineData(BarDirection.Bar, -5.0, true, 125.9)]
    [InlineData(BarDirection.Bar, -5.0, false, 104.7)]
    [InlineData(BarDirection.Column, -10.0, true, 64.7)]
    [InlineData(BarDirection.Column, -10.0, false, 70.1)]
    [InlineData(BarDirection.Column, -5.0, true, 82.5)]
    [InlineData(BarDirection.Column, -5.0, false, 85.0)]
    public void Names_inside_the_plot_stand_off_a_title_as_Excels_do(BarDirection direction, double lowest, bool titled, double begins)
    {
        bool bars = direction == BarDirection.Bar;
        ChartSeries series = bars
            ? Named(["Northern region of the country", "South", "East", "West"], [60, lowest, 30, 45])
            : Named(Departments, [30, 45, lowest, 52, 41, 60, 33, 44]);
        IReadOnlyList<ChartAxis> axes = [Axes()[0] with { Title = titled ? StyledTitle("Department") : null }, Axes()[1]];
        double width = bars ? 405.1 : 303.8;

        IrRect plot = PlotOf(PaintIn(width, 209.1, Chart(ColumnPlot() with { BarDir = direction, Series = [series] }, axes)));

        (bars ? plot.X - FrameLeft : FrameTop + 209.1 - plot.Y - plot.H).ShouldBe(begins, 0.5);
    }

    // ----------------------------------------------------- the line itself ---

    /// <summary>
    /// The labels of an axis stand on the line Windows gives a font, not on the pair its text is drawn with: Calibri itself
    /// states 0.75, 0.25 and 0.22 where the bundled face has 0.95, 0.27 and nothing, and a chart in either is the same.
    /// </summary>
    [Fact]
    public void Labels_stand_on_the_line_that_Windows_gives_their_font()
    {
        ChartPlot columns = ColumnPlot() with { Series = [Named(["Northern region", "South", "East", "West", "Middle region"], [30, 45, 28, 52, 40])] };
        ChartSpace chart = Chart(columns, Axes()) with { TxPr = new TextProps("Carlito", 10.0, null, null, null, null, false, false) };
        IReadOnlyList<IrOp> bundled = PaintIn(260.0, 180.0, chart);

        string folder = Directory.CreateTempSubdirectory("rendlio-line-").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "Carlito-Regular.ttf"), WithHhea("Carlito-Regular.ttf", 0.75, -0.25, 0.22));
            using var own = new ChartRendererTests([folder]);
            IReadOnlyList<IrOp> restated = own.PaintIn(260.0, 180.0, chart);

            PlotOf(restated).ShouldBe(PlotOf(bundled));
            string[] texts = [.. bundled.OfType<IrTextOp>().Select(static op => op.Unicode)];
            texts.ShouldContain("region", "a name over two lines");
            restated.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(texts);
            restated.OfType<IrTextOp>().Select(static op => op.YBaselinePt).ShouldBe(bundled.OfType<IrTextOp>().Select(static op => op.YBaselinePt), 1e-6);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A bundled face with another <c>hhea</c> pair and gap, in ratios of its em.</summary>
    private static byte[] WithHhea(string file, double ascender, double descender, double lineGap)
    {
        byte[] font = File.ReadAllBytes(RepoPaths.File("src/Rendlio.Text/Assets/Fonts/" + file));
        int hhea = 0;
        double unitsPerEm = 0.0;
        for (int at = 12; at < 12 + (16 * U16(font, 4)); at += 16)
        {
            int table = (U16(font, at + 8) << 16) | U16(font, at + 10);
            switch (Encoding.ASCII.GetString(font, at, 4))
            {
                case "hhea":
                    hhea = table;
                    break;
                case "head":
                    unitsPerEm = U16(font, table + 18);
                    break;
            }
        }

        Put(4, ascender);
        Put(6, descender);
        Put(8, lineGap);
        return font;

        static int U16(byte[] font, int at) => (font[at] << 8) | font[at + 1];

        void Put(int field, double ratio) =>
            BinaryPrimitives.WriteInt16BigEndian(font.AsSpan(hhea + field), (short)Math.Round(ratio * unitsPerEm));
    }
}
