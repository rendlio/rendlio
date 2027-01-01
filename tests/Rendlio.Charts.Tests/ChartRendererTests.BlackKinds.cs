using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §7.2 for radars, stock charts and rings: what is a line in them counts as one where Excel knows the chart's style
/// again, and the label of a ring is black whichever ring it is (measured on 1 January 2027 on some four hundred charts).
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>A stock chart of a chart style states for every series that it has no line, and has none in black and white either.</summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 3)]
    public void The_lines_of_a_styled_stock_chart_stay_away(bool none, int lines)
    {
        LineStyle line = none ? NoLine : new LineStyle(ThemeAccent1, 2.25, false, false, false);
        ChartPlot plot = Stock(
            [],
            Series(0, "high", [30.0, 32.0, 31.0]) with { Line = line, Marker = NoMarker() },
            Series(1, "low", [10.0, 12.0, 11.0]) with { Line = line, Marker = NoMarker() },
            Series(2, "close", [20.0, 22.0, 21.0]) with { Line = line, Marker = NoMarker() });

        IReadOnlyList<IrOp> ops = PaintBlack(Chart(plot, Axes()) with { HasStylePart = true, StatesEveryLook = true });

        ops.OfType<IrStrokePathOp>().Count(static op => op.WidthPt == 2.25).ShouldBe(lines);
    }

    /// <summary>A radar's line in its series' own colour is the style's, and so black; filled, its fill is the pattern of its series.</summary>
    [Theory]
    [InlineData(true, 0x000000FFu)]
    [InlineData(false, 0x6E6E6EFFu)]
    public void The_lines_of_a_styled_radar_are_black(bool every, uint color)
    {
        ChartSeries one = Series(0, "one", [10.0, 20.0, 30.0]) with { Line = new LineStyle(ThemeAccent1, 2.25, false, false, false), Marker = NoMarker() };

        IReadOnlyList<IrOp> ops = PaintBlack(Chart(Radar(one), RadarAxes()) with { HasStylePart = true, StatesEveryLook = every });

        ops.OfType<IrStrokePathOp>().Where(static op => op.WidthPt == 2.25).Select(static op => op.Rgba).ShouldBe([color]);
    }

    /// <summary>The boxes of the labels are black in the second ring as in the first, and not white as a second series' are.</summary>
    [Fact]
    public void The_labels_of_every_ring_are_black()
    {
        DataLabels labels = Values with { Fill = Nothing, Line = NoLine };
        ChartPlot rings = Doughnut(50, PieSeries(0, "in", [1.0, 1.0]) with { Labels = labels }, PieSeries(1, "out", [1.0, 1.0]) with { Labels = labels });

        IReadOnlyList<IrOp> ops = PaintBlack(Chart(rings) with { HasStylePart = true, StatesEveryLook = true });

        ops.OfType<IrFillRectOp>().TakeLast(4).Select(static box => box.Rgba).ShouldBe([.. Enumerable.Repeat(Rgba.Black.Value, 4)]);
    }
}
