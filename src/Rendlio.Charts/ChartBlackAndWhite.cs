using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>
/// A chart on a sheet that asks for black and white (<c>pageSetup/@blackAndWhite</c>, FS-05 §7.2): grey where its colours
/// are stated, and black patterns and black lines where Excel chooses them.
/// </summary>
/// <remarks>
/// Two steps make it. What is Excel's own choice is resolved in black, white and grey from the start
/// (<see cref="Unstyled(ChartSpace, ResolvedTheme)"/>, <see cref="Paint"/>); every other colour turns grey once the chart
/// is planned (<see cref="Printed(IReadOnlyList{IrOp}, IReadOnlyDictionary{IrOp, FillDrawing}, bool)"/>), which leaves those of the first step as they are.
/// </remarks>
internal static class ChartBlackAndWhite
{
    /// <summary>The dots of one tile of a pattern, eight by eight.</summary>
    private const int Dots = 64;

    /// <summary>
    /// How many of those are black in the pattern of each series, the first one's all and the second one's none. The
    /// twentieth series begins again (all measured).
    /// </summary>
    private static readonly int[] BlackDots = [64, 0, 32, 56, 16, 4, 32, 32, 32, 32, 32, 48, 16, 16, 16, 16, 28, 16, 2];

    /// <summary>The fill of a series, a point or a slice that states none: the grey that its pattern comes to.</summary>
    /// <param name="index">The series, or the point where they are coloured one by one.</param>
    /// <returns>The grey: black for the first, white for the second.</returns>
    internal static Rgba Paint(int index) => Covered(BlackDots[index % BlackDots.Length]);

    /// <summary>Whether that fill is a pattern, and not simply black or white.</summary>
    /// <param name="index">The series, or the point.</param>
    /// <returns><see langword="true"/> for the third and every later one of a round.</returns>
    internal static bool IsPattern(int index) => BlackDots[index % BlackDots.Length] is not (0 or Dots);

    /// <summary>
    /// The fill of a negative bar that changes places with its background: white where the series is black or white, else
    /// its pattern with black and white exchanged (measured for each of the nineteen).
    /// </summary>
    /// <param name="index">The series.</param>
    /// <returns>The grey.</returns>
    internal static Rgba Inverted(int index) => IsPattern(index) ? Covered(Dots - BlackDots[index % BlackDots.Length]) : Rgba.White;

    /// <summary>The plan of everything painted, in grey.</summary>
    /// <param name="ops">The ops.</param>
    /// <param name="fills">What stands on the page in the place of some of them: a gradient, a pattern or a picture.</param>
    /// <param name="isClear">Whether the chart's area states <c>a:noFill</c>.</param>
    /// <returns>The plan.</returns>
    internal static ChartPlan Printed(IReadOnlyList<IrOp> ops, IReadOnlyDictionary<IrOp, FillDrawing> fills, bool isClear)
    {
        var printed = new List<IrOp>(ops.Count);
        var greys = new Dictionary<IrOp, FillDrawing>(ReferenceEqualityComparer.Instance);
        foreach (IrOp op in ops)
        {
            IrOp grey = Printed(op, isClear);
            printed.Add(grey);
            if (fills.TryGetValue(op, out FillDrawing? fill))
            {
                greys.Add(grey, fill.InGrey());
            }
        }

        return new ChartPlan(printed, greys);
    }

    /// <summary>
    /// One op of the chart in the grey of its colour. A text is black where the chart states that its area has no fill,
    /// whatever lies behind it (measured).
    /// </summary>
    /// <param name="op">The op.</param>
    /// <param name="isClear">Whether the chart's area states <c>a:noFill</c>.</param>
    /// <returns>The op in grey, or the op itself when it has no colour.</returns>
    private static IrOp Printed(IrOp op, bool isClear) => op switch
    {
        IrFillRectOp rect => rect with { Rgba = Grey(rect.Rgba) },
        IrFillPathOp path => path with { Rgba = Grey(path.Rgba) },
        IrStrokePathOp stroke => stroke with { Rgba = Grey(stroke.Rgba) },
        IrLineOp line => line with { Rgba = Grey(line.Rgba) },
        IrTextOp text => text with { Rgba = isClear ? text.Rgba & 0xFF : Grey(text.Rgba) },
        _ => op,
    };

    /// <summary>
    /// The chart without what its style gave its series. An Excel since 2013 writes the look of the style it applied into
    /// every element, and still knows in black and white which look that is: a fill in the series' own colour of the cycle
    /// counts as none, and so do the style's lines (measured). A chart in which one element is left without a look of its
    /// own is taken as it stands.
    /// </summary>
    /// <param name="chart">The chart.</param>
    /// <param name="theme">Its theme.</param>
    /// <returns>The chart, each such fill and line unstated.</returns>
    internal static ChartSpace Unstyled(ChartSpace chart, ResolvedTheme theme) => !IsStyled(chart)
        ? chart
        : chart with
        {
            PlotArea = chart.PlotArea with
            {
                Plots = [.. chart.PlotArea.Plots.Select(plot => plot with { Series = [.. plot.Series.Select(one => Unstyled(plot, one, theme))] })],
            },
        };

    /// <summary>Whether Excel tells the colours of the chart's style from others.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns><see langword="true"/> for a chart with a style part in which every element states its look.</returns>
    internal static bool IsStyled(ChartSpace chart) => chart.HasStylePart && chart.StatesEveryLook;

    /// <summary>
    /// A series' labels with the boxes that Excel chooses: filled with the pattern of the series, whatever the series
    /// itself is filled with, in a black edge. What a label's shape leaves unsaid has them in any chart, and so has a
    /// point's own label that states its text and no shape. In a chart whose style Excel knows again
    /// (<see cref="IsStyled"/>) every label has a box, also one that states none (measured).
    /// </summary>
    /// <param name="labels">The labels, as the file states them.</param>
    /// <param name="index">The series; for a pie and a ring always the first one, whose pattern is black.</param>
    /// <param name="isStyled">Whether Excel knows the chart's style again.</param>
    /// <returns>The labels with their boxes.</returns>
    internal static DataLabels Boxed(DataLabels labels, int index, bool isStyled) => Boxed(labels, index, isStyled, isBare: !isStyled) with
    {
        // A point's own label that says nothing of its look has that of the others.
        Points = [.. labels.Points.Select(point => point with { Labels = Boxed(point.Labels, index, isStyled, isBare: point.Labels.TxPr is null) })],
    };

    /// <summary>One label's box.</summary>
    /// <param name="label">The label.</param>
    /// <param name="index">The number of its pattern.</param>
    /// <param name="isStyled">Whether a box counts that the label states to be empty.</param>
    /// <param name="isBare">Whether it has none where it states nothing of one.</param>
    private static DataLabels Boxed(DataLabels label, int index, bool isStyled, bool isBare) => isBare && label is { HasShape: false, Fill: null, Line: null }
        ? label
        : label with
        {
            Fill = label.Fill is { Kind: not FillKind.None } || (label.Fill is not null && !isStyled)
                ? label.Fill
                : new FillStyle(FillKind.Solid, Paint(index), null, UnappliedTransforms: false, SubstitutedSystemColor: false),
            Line = label.Line is { NoLine: false, FillUnstated: false } || (label.Line is { NoLine: true } && !isStyled)
                ? label.Line
                : new LineStyle(Rgba.Black, label.Line?.WidthPt, NoLine: false, UnappliedTransforms: false, SubstitutedSystemColor: false),
        };

    private static ChartSeries Unstyled(ChartPlot plot, ChartSeries one, ResolvedTheme theme)
    {
        bool lines = plot.Element is "lineChart" or "scatterChart" or "stockChart" || plot is { Element: "radarChart", RadarStyle: not RadarStyle.Filled };
        Rgba own = SeriesPalette.Color(Math.Max(0, one.Idx), theme);
        return one with
        {
            Fill = Unstyled(one.Fill, own),
            Line = lines ? Unstyled(one.Line, own) : UnstyledEdge(one.Line, theme),
            Marker = Unstyled(one.Marker, own),
            Points =
            [
                .. one.Points.Select(point =>
                {
                    // Where the points are coloured one by one the style's colour is the point's.
                    Rgba theirs = plot.VaryColors == false ? own : SeriesPalette.Color(Math.Max(0, point.Idx ?? 0), theme);
                    return point with
                    {
                        Fill = Unstyled(point.Fill, theirs),
                        Line = lines ? Unstyled(point.Line, theirs) : UnstyledEdge(point.Line, theme),
                        Marker = Unstyled(point.Marker, theirs),
                    };
                }),
            ],
        };
    }

    private static Marker? Unstyled(Marker? marker, Rgba own) => marker is null
        ? null
        : marker with { Fill = Unstyled(marker.Fill, own), Line = Unstyled(marker.Line, own) };

    private static FillStyle? Unstyled(FillStyle? fill, Rgba own) =>
        fill is { Kind: FillKind.Solid, Solid: { } solid } && solid == own ? null : fill;

    private static LineStyle? Unstyled(LineStyle? line, Rgba own) =>
        line is { NoLine: false, Color: { } color } && color == own ? line with { Color = null, FillUnstated = true } : line;

    /// <summary>The edge of a bar, an area or a slice: the style gives the slices of a pie a white one, and no other any.</summary>
    private static LineStyle? UnstyledEdge(LineStyle? line, ResolvedTheme theme) => line switch
    {
        { NoLine: true } => null,
        { Color: { } color } when color == theme.Color(ThemeColorSlot.Light1) => line with { Color = null, FillUnstated = true },
        _ => line,
    };

    private static uint Grey(uint rgba) => new Rgba(rgba).ToGrey().Value;

    private static Rgba Covered(int black)
    {
        byte grey = (byte)((Dots - black) * 0xFF / Dots);
        return Rgba.FromRgb(grey, grey, grey);
    }
}
