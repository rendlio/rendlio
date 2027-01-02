using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// What holds of every chart of the drawn families, whatever its part states: it is planned, every number on the
/// page is one, what is saved is restored, and the same chart is the same page.
/// </summary>
/// <remarks>
/// <b>Charts nobody would write.</b> The other files ask one question of one chart. A part another program wrote, or
/// a damaged one, puts several oddities together: an index stated twice, one below zero, a count nothing in the
/// part pays for, a number at the end of the double range, on a backwards axis in a frame of no size. The charts
/// come from a counter and a fixed arithmetic, so a failing row names a chart that can be drawn again.
/// </remarks>
public sealed partial class ChartRendererTests
{
    /// <summary>How many charts one row draws, twice each.</summary>
    private const int ChartsPerRow = 30;

    /// <summary>No number on the page is further out than this, in points. A held vertex is a million plots away.</summary>
    private const double FarthestPt = 1e13;

    /// <summary>Numbers a cache can state: ordinary ones, and those at the ends of what a cell or a double can hold.</summary>
    private static readonly double[] OddValues =
        [0.0, 1.0, -1.0, 12.5, -7.25, 1e-9, 99.99, 1000.0, 43_831.0, -1e9, 1e15, 1e-300, double.Epsilon, 1.7e308, -1.7e308, double.NaN];

    private static readonly string[] OddNames =
    [
        "A",
        string.Empty,
        " ",
        "\n",
        "a\tb",
        "Q1 2024",
        "Payments received from customers",
        "Donaudampfschifffahrtsgesellschaft",
        "日本語",
        "é́",
        "١٢٣",
        "\U0001F642\U0001F642",
    ];

    /// <summary>A chart of any contents is planned, with finite numbers and balanced clips, and twice alike.</summary>
    /// <param name="family">The family of the chart's plot.</param>
    [Theory]
    [InlineData("pie")]
    [InlineData("pie3D")]
    [InlineData("area")]
    [InlineData("scatter")]
    [InlineData("bar")]
    [InlineData("column")]
    [InlineData("line")]
    [InlineData("combo")]
    [InlineData("doughnut")]
    [InlineData("gauge")]
    [InlineData("radar")]
    [InlineData("filled radar")]
    [InlineData("stock")]
    public void A_chart_of_any_contents_is_drawn_and_drawn_the_same_again(string family)
    {
        for (int number = 0; number < ChartsPerRow; number++)
        {
            string which = string.Create(CultureInfo.InvariantCulture, $"{family} {number}");
            (ChartSpace chart, IrRect frame) = Oddity(family, number);

            IReadOnlyList<IrOp> ops = OddOps(chart, frame, which);
            Unbalanced(ops).ShouldBe(0, which);
            foreach (IrOp op in ops)
            {
                NumbersOf(op).ShouldAllBe(static value => Math.Abs(value) < FarthestPt, $"{which}: {op.GetType().Name}");
            }

            OddOps(chart, frame, which).Select(Written).ShouldBe(ops.Select(Written), which);
        }
    }

    /// <summary>
    /// Labels of any cells on the same charts: texts of blanks, of line ends, without a place to break and far too long, in
    /// every way they can stand in their box and in frames of no size.
    /// </summary>
    /// <param name="family">The family of the chart's plot.</param>
    [Theory]
    [InlineData("pie")]
    [InlineData("area")]
    [InlineData("scatter")]
    [InlineData("bar")]
    [InlineData("combo")]
    public void Labels_of_any_cells_are_drawn_and_drawn_the_same_again(string family)
    {
        string[] texts =
        [
            string.Empty, " ", "\n\n\n", "  two blanks\n first", "a\r\nb", new string('W', 60), string.Concat(Enumerable.Repeat("\U0001F642", 20)),
            string.Concat(Enumerable.Repeat("日本語", 10)), string.Join(' ', Enumerable.Repeat("word", 50)), string.Join('\n', Enumerable.Repeat(" x ", 30)), "١٢٣ ٤٥٦",
        ];
        string?[] overflows = [null, "ellipsis", "clip", "overflow", "unheard-of"];
        double?[] turns = [null, -90.0, 0.0, 45.0, 90.0, -33.0, 12.0];
        ManualLayout?[] sizes = [null, null, new(null, null, null, 0.3, 0.1, null, null, null, null), new(null, null, null, 1e300, 1e-9, null, null, null, null)];

        int cut = 0;
        for (int number = 0; number < 2 * ChartsPerRow; number++)
        {
            string which = string.Create(CultureInfo.InvariantCulture, $"{family} {number}");
            (ChartSpace chart, IrRect frame) = Oddity(family, number);
            DataRef cells = Texts([.. Enumerable.Range(number, 4).Select(at => texts[at % texts.Length])]);
            ChartTextRun field = new("[CELLREF]", new TextProps(null, number % 3 == 0 ? 20.0 : null, null, null, null, null, false, false)) { Field = "CELLREF", Cells = cells };
            DataLabels labels = Off with
            {
                ShowRange = number % 4 == 3,
                Link = number % 4 == 0 ? cells : number % 4 == 1 ? cells with { HasCache = false } : null,
                Runs = number % 4 == 2 ? [field, new ChartTextRun("\n", null), field with { Field = "CELLRANGE" }, field] : null,
                Body = new TextBody(turns[number % turns.Length], null, NoWrap: number % 9 == 8, overflows[number % overflows.Length]),
                Size = sizes[number / 3 % sizes.Length],
                Fill = Solid(Rgba.FromRgb(1, 2, 3)),
            };
            chart = chart with
            {
                PlotArea = chart.PlotArea with
                {
                    Plots = [.. chart.PlotArea.Plots.Select(plot => plot with { Series = [.. plot.Series.Select(one => one with { Labels = labels, LabelRange = cells })] })],
                },
            };

            IReadOnlyList<IrOp> ops = OddOps(chart, frame, which);
            Unbalanced(ops).ShouldBe(0, which);
            ops.SelectMany(NumbersOf).Where(static value => !(Math.Abs(value) < FarthestPt)).ShouldBeEmpty(which);

            OddOps(chart, frame, which).Select(Written).SequenceEqual(ops.Select(Written)).ShouldBeTrue(which);
            cut += ops.OfType<IrTextOp>().Any(static op => op.Unicode.EndsWith('…')) ? 1 : 0;
        }

        cut.ShouldBeGreaterThan(0, "some of them have to be cut");
    }

    /// <summary>One chart through a renderer of its own, so that nothing the chart before left behind can help.</summary>
    private static IReadOnlyList<IrOp> OddOps(ChartSpace chart, IrRect frame, string which)
    {
        using var one = new ChartRendererTests();
        return ChartRenderer.Plan(chart, frame, one.Context(), ReportLocation.ForObject("Sheet1", which))
            .ShouldNotBeNull(which)
            .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0, 0, 1000, 1000));
    }

    /// <summary>How many saves are never restored, and how many restores had nothing to restore.</summary>
    private static int Unbalanced(IReadOnlyList<IrOp> ops)
    {
        int open = 0;
        int below = 0;
        foreach (IrOp op in ops)
        {
            open += op is IrSaveOp ? 1 : op is IrRestoreOp ? -1 : 0;
            below = Math.Min(below, open);
        }

        return open - below - below;
    }

    /// <summary>Every number an op puts on the page.</summary>
    private static IEnumerable<double> NumbersOf(IrOp op) => op switch
    {
        IrFillRectOp fill => [fill.Rect.X, fill.Rect.Y, fill.Rect.W, fill.Rect.H],
        IrClipRectOp clip => [clip.Rect.X, clip.Rect.Y, clip.Rect.W, clip.Rect.H],
        IrLineOp line => [line.X1, line.Y1, line.X2, line.Y2, line.WidthPt, .. line.Dash ?? []],
        IrFillPathOp path => path.Path.SelectMany(static segment => segment.Args),
        IrStrokePathOp stroke => [stroke.WidthPt, .. stroke.Dash ?? [], .. stroke.Path.SelectMany(static segment => segment.Args)],
        IrTextOp text => [text.XPt, text.YBaselinePt, text.SizePt, .. text.Glyphs.Select(static glyph => glyph.AdvPt)],
        _ => [],
    };

    /// <summary>One op as text: its kind, its words, and its numbers to the last bit.</summary>
    private static string Written(IrOp op) =>
        op.GetType().Name
        + (op is IrTextOp text ? text.Unicode : string.Empty)
        + string.Join(' ', NumbersOf(op).Select(static value => value.ToString("R", CultureInfo.InvariantCulture)));

    /// <summary>One chart of a family, whose every part follows from its number.</summary>
    private static (ChartSpace Chart, IrRect Frame) Oddity(string family, int number)
    {
        uint state = unchecked(((uint)number * 2_654_435_761u) + (uint)family.Sum(static letter => letter * 131));

        // Numerical Recipes' generator; its high bits are the good ones.
        int Pick(int below)
        {
            state = unchecked((state * 1_664_525u) + 1_013_904_223u);
            return (int)((state >> 8) % (uint)below);
        }

        T Of<T>(params T[] all) => all[Pick(all.Length)];

        bool Rarely() => Pick(5) == 0;

        CachePoint Point(int at, int count, bool numeric)
        {
            // Now and then the index of another point, one below zero, or none.
            int? index = Pick(9) switch
            {
                0 => Pick(count),
                1 => -1 - at,
                2 => null,
                _ => at,
            };
            if (!numeric)
            {
                return new CachePoint(index, null, Of(OddNames), null);
            }

            double? value = Rarely() ? null : Rarely() ? Of(OddValues) : Pick(200) - 50.0;
            return new CachePoint(index, value, null, null);
        }

        // Days, months or years apart, and now and then on no day there is.
        CachePoint Day(int at, int apart) => new(at, Pick(40) == 0 ? Of(OddValues) : 45_292.0 + (at * apart), null, Rarely() ? "mmm yy" : null);

        DataRef Cache(bool numeric, bool dated = false)
        {
            int count = Of(0, 1, 2, 3, 7, 40);
            int apart = Of(0, 1, 7, 31, 500, -3, 70_000);
            CachePoint[] points = [.. Enumerable.Range(0, count).Select(at => dated ? Day(at, apart) : Point(at, count, numeric))];
            int? declared = Pick(8) switch
            {
                0 => null,
                1 => 0,
                2 => 2_000_000_000,
                3 => count + 5,
                _ => count,
            };
            return new DataRef(!Rarely(), numeric, false, declared, null, points);
        }

        LineStyle Pen() => new(Rarely() ? null : Rgba.FromRgb(200, 0, 0), Of<double?>(null, 0.0, 0.1, 2.0, 40.0), Rarely(), false, false)
        {
            Dash = Of<IReadOnlyList<double>?>(null, [4.0, 3.0], [1.0, 1.0], [0.0, 3.0]),
            FlatCap = Rarely(),
        };

        DataLabels Label() => new(
            Rarely(),
            Pick(2) == 0,
            Pick(3) == 0,
            Pick(3) == 0,
            Pick(3) == 0,
            Rarely(),
            Rarely(),
            Of<string?>(null, "outEnd", "inEnd", "inBase", "ctr", "bestFit", "t", "unheard-of"),
            Of<string?>(null, "\n", " "),
            Rarely() ? new NumberFormat(Of("0.0%", "[Red]0", string.Empty, "\""), Rarely()) : null,
            Rarely() ? new TextProps(null, Of(0.0, 10.0, 90.0), null, null, null, Of<double?>(null, -90.0, 33.0, 400.0), false, false) : null)
        {
            Shape = Of<string?>(null, null, "wedgeRectCallout", "wedgeRoundRectCallout", "wedgeEllipseCallout", "ellipse", "roundRect", "star5"),
            Size = Rarely() ? new ManualLayout(null, null, null, Of(0.0, 0.3, -1.0, 1e300), Of(0.0, 0.2, 5.0), null, null, null, null) : null,
            Layout = Rarely() ? new ManualLayout(null, Of(0.0, 0.2, -9.0), Of(0.0, -0.3, 1e300), null, null, null, null, null, null) : null,
            Body = Rarely() ? new TextBody(Of<double?>(null, 45.0, -90.0), Of<string?>(null, "vert", "vert270", "eaVert", "wordArtVert"), Rarely()) : null,
            ShowLeaderLines = Rarely(),
            Fill = Rarely() ? Solid(Rgba.FromRgb(1, 2, 3)) : null,
            Line = Rarely() ? Pen() : null,
        };

        ChartSeries Any(int index)
        {
            bool scatter = family == "scatter";
            return Series(index, Of(OddNames), [1.0]) with
            {
                Categories = scatter || Rarely() ? null : Pick(3) == 0 ? Cache(true, dated: true) : Cache(Rarely()),
                Values = scatter || Rarely() ? null : Cache(true),
                XValues = scatter && !Rarely() ? Cache(!Rarely()) : null,
                YValues = scatter && !Rarely() ? Cache(true) : null,
                Line = Rarely() ? Pen() : null,
                Smooth = Pick(3) == 0,
                Marker = Rarely() ? new Marker(Of("circle", "none", "x", "unheard-of", "auto"), Of<int?>(null, 2, 72, 900), null, null) : null,
                Points = Rarely() ? [new DataPoint(Pick(5) - 1, null, Pen(), null, Of<int?>(null, 0, 30, 400))] : [],
                Explosion = Of<int?>(null, null, 25, 5000),
                Labels = Pick(2) == 0 ? Label() with { Points = Rarely() ? [new PointLabel(Pick(4), Label())] : [] } : null,
            };
        }

        ChartPlot Plot(string kind, int first)
        {
            ChartSeries[] series = [.. Enumerable.Range(first, Of(0, 1, 1, 2, 5)).Select(Any)];
            ChartPlot plot = kind switch
            {
                "pie" => PiePlot(series) with { FirstSliceAng = Of<int?>(null, 0, 90, 359, -45) },
                "pie3D" => PiePlot(series) with { Element = "pie3DChart" },
                "doughnut" => Doughnut(Of<int?>(null, 0, 10, 50, 90, int.MaxValue, -3), series) with { FirstSliceAng = Of<int?>(null, 0, 359, int.MinValue) },
                "radar" => Radar(series) with { RadarStyle = Of<RadarStyle?>(null, RadarStyle.Marker, RadarStyle.Standard, RadarStyle.Unknown) },
                "filled radar" => Radar(series) with { RadarStyle = RadarStyle.Filled },
                "stock" => Stock(Of<string[]>([], ["hiLowLines"], ["dropLines", "upDownBars"], ["dropLines", "hiLowLines", "upDownBars"]), series) with
                {
                    UpDownBars = new UpDownBars(Of<int?>(null, 0, 500, int.MaxValue, int.MinValue), null, Rarely() ? Pen() : null, Rarely() ? Solid(Red) : null, null),
                    DropLine = Rarely() ? Pen() : null,
                    HighLowLine = Rarely() ? Pen() : null,
                },
                "area" => AreaPlot(series),
                "scatter" => ScatterPlotOf(Of<ScatterStyle?>(null, ScatterStyle.Marker, ScatterStyle.Smooth), series),
                "line" => LinePlot(series),
                _ => ColumnPlot() with
                {
                    BarDir = kind == "bar" ? BarDirection.Bar : BarDirection.Column,
                    Series = series,
                    GapWidth = Of<int?>(null, 0, 500),
                    Overlap = Of<int?>(null, -100, 100),
                },
            };
            return plot with { VaryColors = Pick(2) == 0 };
        }

        ChartAxis Bent(ChartAxis axis) => axis with
        {
            Deleted = Rarely(),
            Scaling = new AxisScaling(Rarely() ? Of(OddValues) : null, Rarely() ? Of(OddValues) : null, null, Rarely()),
            MajorUnit = Rarely() ? Of(1e-9, 0.5, 1e12) : null,
            MinorTickMark = Of(TickMark.None, TickMark.Cross),
            MinorGridlines = Rarely(),
            Crosses = Of<AxisCrossing?>(null, null, AxisCrossing.Maximum, AxisCrossing.Minimum),
            CrossesAt = Rarely() ? Of(OddValues) : null,
            TickLabelPosition = Of(TickLabelPosition.NextTo, TickLabelPosition.Low, TickLabelPosition.High, TickLabelPosition.None),
            TickLabelSkip = Rarely() ? Of(1, 3, 1_000_000) : null,
            CrossBetween = Of(CrossBetween.Between, CrossBetween.MidCat),
            Title = Rarely() ? StyledTitle(Of(OddNames)) : null,
            DisplayUnits = Rarely() ? new DisplayUnits(Of(1000.0, 1e-300, 1e300), "Units", null) : null,
            TxPr = Rarely() ? new TextProps(null, Of(1.0, 10.0, 60.0), null, null, null, Of<double?>(null, -90.0, 33.0, 400.0), false, false) : null,
        };

        // Over words such an axis is drawn as one of names, and says so.
        ChartAxis Dated(ChartAxis axis) => Pick(2) == 0 ? axis : axis with
        {
            Kind = AxisKind.Date,
            BaseTimeUnit = Of<TimeUnit?>(null, TimeUnit.Days, TimeUnit.Months, TimeUnit.Years),
            MajorTimeUnit = Of<TimeUnit?>(null, TimeUnit.Days, TimeUnit.Months, TimeUnit.Years),
            NumberFormat = Rarely() ? new NumberFormat(Of("d mmm yyyy", "yyyy", "[$-F800]", "\""), false) : null,
        };

        // A third of the radars have a second pair of axes, and a third of the stock charts a volume.
        bool pair = family is "radar" or "filled radar" or "stock" && Pick(3) == 0;
        ChartPlot[] plots = family switch
        {
            "combo" => [Plot("column", 0), Plot("line", 5), Plot("area", 10)],
            "gauge" => [Plot("doughnut", 0), Plot("pie", 5)],
            _ => pair ? [Plot(family == "stock" ? "column" : family, 0), Plot(family, 5) with { AxisIds = [3, 4] }] : [Plot(family, 0)],
        };
        ChartAxis[] axes = family switch
        {
            "pie" or "pie3D" or "doughnut" or "gauge" => [],
            "scatter" => [Bent(ValueAxisOf(ScatterX, ScatterY)), Bent(ValueAxisOf(ScatterY, ScatterX))],
            _ when pair => [Bent(Axes()[0]), Bent(Axes()[1]), Bent(SecondAxes()[0]), Bent(SecondAxes()[1])],
            _ => [Dated(Bent(Axes()[0])), Bent(Axes()[1])],
        };

        ChartSpace chart = Combo(axes, plots) with
        {
            Title = Pick(3) == 0 ? StyledTitle(Of(OddNames)) : null,
            Legend = Pick(2) == 0 ? LegendAt(Of(LegendPosition.Right, LegendPosition.Left, LegendPosition.Top, LegendPosition.Bottom)) : null,
            DispBlanksAs = Of<DisplayBlanks?>(null, DisplayBlanks.Gap, DisplayBlanks.Span, DisplayBlanks.Zero),
            RoundedCorners = Rarely(),
            LabelsOverMax = Pick(2) == 0,
            RotationY = Of<double?>(null, 20.0),
        };
        if (Rarely())
        {
            chart = WithPlotLayout(chart, new ManualLayout(
                Of<LayoutTarget?>(null, LayoutTarget.Inner),
                Of(0.0, 0.1, -3.0),
                0.2,
                Of(0.5, 0.0, 9.0),
                0.4,
                LayoutMode.Edge,
                LayoutMode.Edge,
                null,
                null));
        }

        return (chart, new IrRect(10.0, 20.0, Of(360.0, 360.0, 90.0, 3.0, 700.0), Of(240.0, 240.0, 60.0, 3.0, 500.0)));
    }
}
