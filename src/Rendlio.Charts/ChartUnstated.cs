namespace Rendlio.Charts;

/// <summary>
/// FS-05 §4.9: what Excel does with an element a chart part leaves out, written into the model once so
/// that nothing after this asks again.
/// </summary>
/// <remarks>
/// The schema's own defaults are not what is drawn. Excel goes by the workbook: a chart in one that
/// Excel 2007 saved last (<c>fileVersion/@lastEdited="4"</c>) is drawn as Excel 2007 meant it, and a chart
/// in any other by the values below — measured one element at a time on hand-written parts.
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
            AutoTitleDeleted = chart.AutoTitleUnstated ? !excel2007 : chart.AutoTitleDeleted,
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
        VaryColors = plot.VaryColors ?? (IsPie(plot) ? null : !excel2007),
        Labels = Complete(plot.Labels, excel2007, IsPie(plot)),
        Series =
        [
            .. plot.Series.Select(one => one with
            {
                InvertIfNegative = one.InvertIfNegative ?? !excel2007,
                Smooth = plot.Element is "lineChart" or "scatterChart" ? IsCurve(one.Smooth, plot.Smooth, excel2007) : one.Smooth,
                Labels = Complete(one.Labels, excel2007, IsPie(plot)),
            }),
        ],
    };

    private static bool IsPie(ChartPlot plot) => plot.Element is "pieChart" or "pie3DChart";

    /// <summary>§3.6: whether a line or a scatter series is a curve.</summary>
    /// <param name="series">What the series states, or <see langword="null"/>.</param>
    /// <param name="plot">What its plot states, or <see langword="null"/>.</param>
    /// <param name="excel2007">Whether Excel 2007 saved the workbook last.</param>
    /// <returns><see langword="true"/> for a curve.</returns>
    internal static bool IsCurve(bool? series, bool? plot, bool excel2007) => series ?? plot ?? !excel2007;

    /// <summary>
    /// The labels with every flag stated, those of single points too. A <c>c:dLbl</c> that states neither a flag nor a text
    /// of its own is not there for Excel 2007: its point has the label of the others.
    /// </summary>
    internal static DataLabels? Complete(DataLabels? labels, bool excel2007, bool pie) => labels is null or { Deleted: true } ? labels : labels with
    {
        ShowLegendKey = labels.ShowLegendKey ?? !excel2007,
        ShowValue = labels.ShowValue ?? !excel2007,
        ShowCategoryName = labels.ShowCategoryName ?? !excel2007,
        ShowSeriesName = labels.ShowSeriesName ?? !excel2007,
        ShowPercent = labels.ShowPercent ?? !excel2007,
        ShowBubbleSize = labels.ShowBubbleSize ?? !excel2007,

        // Another family's are asked for in an extension, whose element says what it says.
        ShowLeaderLines = pie ? labels.ShowLeaderLines ?? !excel2007 : labels.ShowLeaderLines,
        Points =
        [
            .. labels.Points
                .Where(point => !excel2007 || Speaks(point.Labels))
                .Select(point => point with { Labels = Complete(point.Labels, excel2007, pie)! }),
        ],
    };

    private static bool Speaks(DataLabels own) => own.Deleted
        || own.ShowRange
        || own.Runs is not null
        || (own.ShowLegendKey ?? own.ShowValue ?? own.ShowCategoryName ?? own.ShowSeriesName ?? own.ShowPercent ?? own.ShowBubbleSize) is not null;
}
