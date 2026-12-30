namespace Rendlio.Charts;

/// <summary>
/// FS-05 §4.9: what Excel does with an element a chart part leaves out, written into the model once so
/// that nothing after this asks again.
/// </summary>
/// <remarks>
/// The schema's own defaults are not what is drawn. Excel goes by the workbook: a chart in one that
/// Excel 2007 saved last (<c>fileVersion/@lastEdited="4"</c>) is drawn as Excel 2007 meant it, and a chart
/// in any other by the values below — measured one element at a time on eighteen hand-written parts.
/// </remarks>
internal static class ChartUnstated
{
    /// <summary>The chart with every element of §4.9's table stated.</summary>
    /// <param name="chart">The chart as its part states it.</param>
    /// <returns>The same chart, complete.</returns>
    internal static ChartSpace Complete(ChartSpace chart)
    {
        bool excel2007 = chart.LastEditedByExcel2007;
        PlotArea area = chart.PlotArea;
        return chart with
        {
            RoundedCorners = chart.RoundedCornersUnstated ? !excel2007 : chart.RoundedCorners,
            Title = Complete(chart.Title, excel2007),
            Legend = chart.Legend is { OverlayUnstated: true } legend ? legend with { Overlay = !excel2007 } : chart.Legend,
            PlotArea = area with
            {
                Axes = [.. area.Axes.Select(axis => Complete(axis, excel2007))],
                Plots = [.. area.Plots.Select(plot => Complete(plot, excel2007))],
            },
        };
    }

    private static ChartTitle? Complete(ChartTitle? title, bool excel2007) =>
        title is { OverlayUnstated: true } ? title with { Overlay = !excel2007 } : title;

    private static ChartAxis Complete(ChartAxis axis, bool excel2007) => axis with
    {
        Deleted = axis.DeletedUnstated ? !excel2007 : axis.Deleted,
        MajorTickMark = axis.MajorTickMark ?? (excel2007 ? TickMark.Outside : TickMark.Cross),
        MinorTickMark = axis.MinorTickMark ?? (excel2007 ? TickMark.None : TickMark.Cross),
        Title = Complete(axis.Title, excel2007),
    };

    private static ChartPlot Complete(ChartPlot plot, bool excel2007) => plot with
    {
        // A pie varies whoever wrote it, and an area never does (§7): neither asks.
        VaryColors = plot.VaryColors ?? (plot.Element is "pieChart" or "pie3DChart" ? null : !excel2007),
        Series =
        [
            .. plot.Series.Select(one => one with
            {
                InvertIfNegative = one.InvertIfNegative ?? !excel2007,
                Smooth = plot.Element is "lineChart" or "scatterChart" ? one.Smooth ?? plot.Smooth ?? !excel2007 : one.Smooth,
            }),
        ],
    };
}
