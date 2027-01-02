using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §5.3, names in several levels: what <see cref="CategoryLevelsFixtureTests"/> does not hold, because its charts are
/// ordinary ones and have neither a legend nor data labels.
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>
    /// Where an axis has no rows for them, a category is called by the names of all its levels, and one without a name of its
    /// own by those round it where one of them begins there, and by none elsewhere (measured).
    /// </summary>
    [Theory]
    [InlineData("columns", false)]
    [InlineData("columns", true)]
    [InlineData("pie", false)]
    [InlineData("pie", true)]
    [InlineData("line", false)]
    public void A_legend_and_a_data_label_name_a_category_by_all_its_levels(string kind, bool inLegend)
    {
        ChartSeries series = Series(0, "s", [10.0, 20.0, 30.0, 40.0, 50.0, 60.0]) with
        {
            Categories = Levels(6, [(0, "Jan"), (1, "Feb"), (3, "Apr")], [(0, "Q1"), (3, "Q2"), (4, "Q3")], [(0, "2026"), (5, "2027")]),
            Labels = inLegend ? null : Off with { ShowCategoryName = true },
        };
        ChartPlot plot = kind switch
        {
            "pie" => PiePlot(series),
            "line" => LinePlot(series),
            _ => ColumnPlot() with { Series = [series], VaryColors = true },
        };
        ChartAxis[] axes = [Axes()[0] with { Deleted = true }, Axes()[1] with { Deleted = true }];

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, kind == "pie" ? null : axes) with { Legend = inLegend ? RightLegend() : null });

        string.Join(' ', ops.OfType<IrTextOp>().Select(static text => text.Unicode.Trim())).ShouldBe("2026 Q1 Jan 2026 Q1 Feb 2026 Q2 Apr 2026 Q3 2027");
        Report().Features.ShouldNotContain(static entry => entry.Detail != null && entry.Detail.Contains("levels", StringComparison.Ordinal));
    }

    /// <summary>An axis that does not say how it has the levels has a row for each in Excel 2007's own workbooks, and all in one label in any other (measured, §4.9).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_axis_that_does_not_say_how_it_has_the_levels_goes_by_the_workbook(bool excel2007)
    {
        string Drawn(bool? noLevels)
        {
            using var one = new ChartRendererTests();
            ChartSeries series = Series(0, "s", [1.0, 2.0, 3.0]) with { Categories = Levels(3, [(0, "a"), (1, "b"), (2, "c")], [(0, "North"), (2, "East")]) };
            ChartAxis[] axes = [Axes()[0] with { NoMultiLevelLabels = noLevels }, Axes()[1]];
            return string.Join(';', one.Paint(Chart(ColumnPlot() with { Series = [series] }, axes) with { LastEditedByExcel2007 = excel2007 })
                .Select(static op => op is IrTextOp text ? $"{text.Unicode} {text.XPt} {text.YBaselinePt}" : op.ToString()));
        }

        Drawn(null).ShouldBe(Drawn(!excel2007));
        Drawn(null).ShouldNotBe(Drawn(excel2007));
    }

    /// <summary>A formula that gives an empty text is no name, and the one before it goes on over its category (measured).</summary>
    [Fact]
    public void An_empty_text_among_outer_names_is_no_name()
    {
        IrTextOp[] Names(params (int, string)[] outer)
        {
            using var one = new ChartRendererTests();
            ChartSeries series = Series(0, "s", [1.0, 2.0, 3.0]) with { Categories = Levels(3, [(0, "a"), (1, "b"), (2, "c")], outer) };
            return [.. one.Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0] with { NoMultiLevelLabels = false }, Axes()[1]])).OfType<IrTextOp>()];
        }

        IrTextOp[] drawn = Names((0, "North"), (1, string.Empty), (2, "East"));

        drawn.ShouldContain(static text => text.Unicode == "North");
        drawn.Select(static text => (text.Unicode, text.XPt)).ShouldBe(Names((0, "North"), (2, "East")).Select(static text => (text.Unicode, text.XPt)));
    }

    /// <summary>Excel keeps the first 256 characters of a name, and half a letter at the end of them is none.</summary>
    [Theory]
    [InlineData("i", 300, 256)]
    [InlineData("\U0001F600", 200, 256)]
    [InlineData("\U0001F600iii", 60, 255)]
    public void A_name_is_as_long_as_Excel_keeps_one(string part, int times, int kept)
    {
        string name = string.Concat(Enumerable.Repeat(part, times));

        CategoryLevels.Of(Levels(1, [(0, "a")], [(0, name)]), 1).Names(0).ShouldHaveSingleItem().Text.ShouldBe(name[..kept]);
    }

    /// <summary>With a mark at every fifth category the lines between the names stand four late, and none of them past the last (measured).</summary>
    [Fact]
    public void A_line_between_names_that_would_stand_past_the_last_category_is_not_there()
    {
        ChartSeries series = Series(0, "s", [.. Enumerable.Range(1, 12).Select(static at => (double)at)]) with
        {
            Categories = Levels(12, [.. Enumerable.Range(0, 12).Select(static at => (at, $"{at}"))], [(0, "Q1"), (3, "Q2"), (6, "Q3"), (9, "Q4")]),
        };

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot() with { Series = [series] }, [Axes()[0] with { TickMarkSkip = 5, MajorTickMark = TickMark.None, NoMultiLevelLabels = false }, Axes()[1]]));

        IrRect plot = PlotOf(ops);
        double[] across = [.. ops.OfType<IrLineOp>().Where(line => line.X1 == line.X2 && line.Y2 > plot.Y + plot.H + 1.0).Select(line => (line.X1 - plot.X) * 12.0 / plot.W).Distinct().Order()];
        across.Length.ShouldBe(2);
        across[0].ShouldBe(0.0, 1e-9);
        across[1].ShouldBe(7.0, 1e-9);
    }

    /// <summary>
    /// Excel draws the line round a chart last, so that what of the names reaches under it is not seen: they end at the inner
    /// edge of the line, and at the frame where there is none (measured at 0.75, 3 and 8 pt).
    /// </summary>
    [Theory]
    [InlineData(null, 0.375)]
    [InlineData(8.0, 4.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(1_000.0, 50.0)]
    public void Names_round_others_end_at_the_line_round_the_chart(double? widthPt, double inset)
    {
        ChartSeries series = Series(0, "s", [1.0, 2.0, 3.0]) with { Categories = Levels(3, [(0, "a"), (1, "b"), (2, "c")], [(0, "North"), (2, "East")]) };
        LineStyle? line = widthPt is { } width ? new LineStyle(Rgba.FromRgb(255, 0, 0), width, NoLine: width == 0.0, false, false) : null;

        IReadOnlyList<IrOp> ops = PaintIn(300.0, 100.0, Chart(ColumnPlot() with { Series = [series] }, [Axes()[0] with { NoMultiLevelLabels = false }, Axes()[1]]) with { AreaLine = line });

        IrRect frame = ops.OfType<IrFillRectOp>().First().Rect;
        int north = ops.ToList().FindIndex(static op => op is IrTextOp { Unicode: "North" });
        ops.Take(north).OfType<IrClipRectOp>().Last().Rect.ShouldBe(new IrRect(frame.X + inset, frame.Y + inset, frame.W - (2.0 * inset), frame.H - (2.0 * inset)));
        ops.Skip(north).OfType<IrRestoreOp>().ShouldNotBeEmpty();
    }

    /// <summary>
    /// Names, counts and distances no person would write: every place on the page is a number, and the page has no more on it
    /// than the points of the chart ask for.
    /// </summary>
    [Theory]
    [InlineData(BarDirection.Column, 360.0, 216.0)]
    [InlineData(BarDirection.Bar, 360.0, 216.0)]
    [InlineData(BarDirection.Column, 12.0, 9.0)]
    [InlineData(BarDirection.Bar, 12.0, 9.0)]
    public void Levels_made_to_hurt_end_nothing(BarDirection direction, double width, double height)
    {
        const int count = 200;
        string[] texts =
        [
            "x",
            string.Join(' ', Enumerable.Repeat("word", 400)),
            new('w', 2000),
            new('\n', 300),
            string.Concat(Enumerable.Repeat("\U0001F600", 300)),
            " ",
            "́́",
            "שנת 2026",
        ];
        DataRef[] names =
        [
            Levels(count, Level(1, 0), Level(1, 1), Level(3, 2), Level(50, 3), Level(200, 4)),
            Levels(count, [.. Enumerable.Range(0, 32).Select(level => Level(1 + level, level))]),
            Levels(4, Level(1, 0), Level(2, 0), [(-1, "before"), (int.MaxValue, "after"), (3, "last"), (3, "again")]),
            Levels(int.MaxValue, [(int.MaxValue - 1, "far")], [(0, "near")]),
            Levels(count, [], [], [(70, "alone")]),
        ];
        (int? Skip, int? Offset, bool NoLevels)[] settings =
        [
            (null, null, false), (int.MaxValue, int.MaxValue, false), (int.MinValue, int.MinValue, false), (7, 1000, false), (null, null, true),
        ];

        foreach (DataRef one in names)
        {
            foreach ((int? skip, int? offset, bool noLevels) in settings)
            {
                ChartSeries series = Series(0, "s", [.. Enumerable.Range(0, count).Select(static at => at % 9.0)]) with { Categories = one };
                ChartAxis axis = Axes()[0] with { TickLabelSkip = skip, TickMarkSkip = skip, LabelOffset = offset, NoMultiLevelLabels = noLevels };

                IReadOnlyList<IrOp> ops = PaintIn(width, height, Chart(ColumnPlot() with { BarDir = direction, Series = [series] }, [axis, Axes()[1]]));

                ops.OfType<IrTextOp>().ShouldAllBe(static text => double.IsFinite(text.XPt) && double.IsFinite(text.YBaselinePt));
                ops.OfType<IrLineOp>().ShouldAllBe(static line => double.IsFinite(line.X1 + line.Y1 + line.X2 + line.Y2));
                ops.OfType<IrFillRectOp>().ShouldAllBe(static fill => double.IsFinite(fill.Rect.X + fill.Rect.Y) && fill.Rect.W >= 0.0 && fill.Rect.H >= 0.0);
                ops.Count.ShouldBeLessThan(20 * count);
            }
        }

        (int, string)[] Level(int every, int shift) =>
            [.. Enumerable.Range(0, count).Where(slot => slot % every == 0).Select(slot => (slot, texts[(slot + shift) % texts.Length]))];
    }

    /// <summary>A radar names a hundred categories at the most, and a category counts where a name of any level begins at it.</summary>
    [Fact]
    public void Names_of_every_level_count_among_the_hundred_of_a_radar()
    {
        DataRef names = Levels(
            300,
            [.. Enumerable.Range(0, 150).Select(static at => (2 * at, "N"))],
            [.. Enumerable.Range(0, 150).Select(static at => ((2 * at) + 1, "O"))]);
        ChartSeries series = Series(0, "s", [.. Enumerable.Repeat(10.0, 300)]) with { Categories = names, Marker = NoMarker() };

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series), RadarAxes()));

        Words(ops).Count(static text => text is "N" or "O" or "O N").ShouldBe(100);
    }

    /// <summary>Names in levels, the innermost first, each with the category it begins at.</summary>
    private static DataRef Levels(int count, params (int Slot, string Name)[][] levels)
    {
        IReadOnlyList<CachePoint>[] points = [.. levels.Select(static level => level.Select(static one => new CachePoint(one.Slot, null, one.Name, null)).ToArray())];
        return new DataRef(true, false, MultiLevel: true, count, null, points[0]) { OuterLevels = points[1..] };
    }
}
