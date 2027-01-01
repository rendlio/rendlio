using System.Globalization;

using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §3.8, §3.9 and §6: <c>#N/A</c> in a radar and beside up and down bars, and a radar without a single number
/// (measured on 1 January 2027 on 97 charts).
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>A radar's line goes on over <c>#N/A</c> where it breaks at an empty cell, and goes over neither once the chart takes the one for the other.</summary>
    [Theory]
    [InlineData(false, new[] { 2, 2 })]
    [InlineData(true, new[] { 2 })]
    public void A_radars_line_goes_on_over_what_is_not_available(bool asBlank, int[] runs)
    {
        ChartSeries series = Missing(Line(0, "only", [40.0, null, 30.0, null, null, 20.0]), 1);

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series), RadarAxes()) with { DispBlanksAs = DisplayBlanks.Gap, NotAvailableAsBlank = asBlank });

        // Over the gap at the fourth and the fifth the line is open either way; the last point is joined to the first.
        int[] corners = [.. Polylines(ops, Accent1).Select(static line => line.Path.Count)];
        corners.ShouldBe(runs);
    }

    /// <summary>Where blanks are zeros a line leaves a last point of <c>#N/A</c> out, and comes back to the first from the centre.</summary>
    [Fact]
    public void A_radars_line_comes_back_from_the_centre_where_its_last_point_is_not_available()
    {
        ChartSeries series = Missing(Line(0, "only", [40.0, 10.0, 30.0, null]), 3);

        IReadOnlyList<IrOp> ops = Paint(Chart(Radar(series), RadarAxes()) with { DispBlanksAs = DisplayBlanks.Zero });

        IrStrokePathOp[] lines = [.. Polylines(ops, Accent1)];
        lines.Select(static line => line.Path.Count).ShouldBe([3, 2]);
        lines[1].Path.Select(static at => (int)Math.Round(Distance(at.Args, [RoundX, RoundY]) / NamedRadius * 40.0)).ShouldBe([0, 40]);
    }

    /// <summary>A filled radar passes <c>#N/A</c> over where blanks are zeros, and goes through its centre there where they are gaps.</summary>
    [Theory]
    [InlineData(DisplayBlanks.Zero, 3)]
    [InlineData(DisplayBlanks.Gap, 4)]
    [InlineData(DisplayBlanks.Span, 3)]
    public void A_filled_radar_passes_over_what_is_not_available_where_blanks_are_zeros(DisplayBlanks blanks, int corners)
    {
        ChartPlot plot = Radar(Missing(Line(0, "only", [40.0, null, 30.0, 20.0]), 1)) with { RadarStyle = RadarStyle.Filled };

        Paint(Chart(plot, RadarAxes()) with { DispBlanksAs = blanks })
            .OfType<IrFillPathOp>().ShouldHaveSingleItem().Path.Count(static at => at.Cmd != 'Z').ShouldBe(corners);
    }

    /// <summary>A radar of no number has the axis of any other chart without one, which ends at 1.2; of zeros it ends at 1.</summary>
    [Theory]
    [InlineData(RadarStyle.Marker, null, "1.2")]
    [InlineData(RadarStyle.Marker, 0.0, "1")]
    [InlineData(RadarStyle.Filled, null, "1")]
    public void A_radar_without_a_number_has_an_axis(RadarStyle style, double? value, string most)
    {
        ChartAxis[] axes = RadarAxes();
        axes[1] = axes[1] with { Scaling = new AxisScaling(null, null, null, false), MajorUnit = null };
        ChartPlot plot = Radar(Line(0, "only", [value, value, value])) with { RadarStyle = style };

        Paint(Chart(plot, axes) with { DispBlanksAs = DisplayBlanks.Gap })
            .OfType<IrTextOp>().Select(static op => op.Unicode).Where(static text => char.IsDigit(text[0]))
            .MaxBy(static text => double.Parse(text, CultureInfo.InvariantCulture)).ShouldBe(most);
    }

    /// <summary>An up or a down bar needs both of its ends: a zero where blanks are zeros, and not <c>#N/A</c>, be it the first series' or the last's.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void An_up_bar_does_not_stand_on_what_is_not_available(int of)
    {
        ChartSeries[] both = [Quote(0, "first", [30.0, null, 20.0]), Quote(1, "last", [40.0, 10.0, null])];
        if (of == 0)
        {
            both[0] = Missing(both[0], 1);
        }
        else
        {
            both[1] = Missing(both[1], 2);
        }

        ChartPlot plot = Stock(UpDown, both) with { UpDownBars = new UpDownBars(null, Solid(0x00FF00), NoEdge, Solid(0x0000FF), NoEdge) };

        IReadOnlyList<IrOp> ops = Paint(Chart(plot, Axes()) with { DispBlanksAs = DisplayBlanks.Zero });

        ops.OfType<IrFillRectOp>().Select(static bar => bar.Rgba).Where(static color => color is 0x00FF00FF or 0x0000FFFF)
            .ShouldBe(of == 0 ? [0x00FF00FFu, 0x0000FFFFu] : [0x00FF00FFu, 0x00FF00FFu]);
    }

    /// <summary>The series with <c>#N/A</c> at one of its points.</summary>
    private static ChartSeries Missing(ChartSeries series, int at) => series with
    {
        Values = series.Values! with { Points = [.. series.Values.Points.Where(point => point.Idx != at), new CachePoint(at, null, null, null) { NotAvailable = true }] },
    };
}
