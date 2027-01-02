using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// §1 and §5.1 for the families that stand on categories: which plots are drawn on which pair of axes, one pair
/// or two, and §4 steps 4–7 over them.
/// </summary>
/// <remarks>
/// <b>Two pairs share one plot.</b> They have the same category slots and the same rectangle; what each has of
/// its own is its value scale, its zero line and the side its axis stands on. So everything that depends on a
/// value asks its <see cref="AxisGroup"/>, and everything that depends on a category asks the slots.
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The detail a plot on a third pair of axes, or on a second one that fits the first in no way, carries.</summary>
    private const string SecondaryGroupDetail =
        "This plot is bound to a pair of axes of its own that is not drawn: a chart has two pairs at most, and "
        + "the second shares the categories of the first one and their direction. The plots on the other axes are "
        + "drawn.";

    /// <summary>The detail the axes of such a plot carry.</summary>
    private const string SecondaryAxisDetail =
        "This chart has axes of a group that is not drawn; the other axes are.";

    /// <summary>The detail a scatter plot and a category-axis plot on one pair of value axes carry — OPEN-39(h).</summary>
    private const string OtherFamilyDetail =
        "This plot shares two value axes with a plot of the other kind — an XY scatter beside a bar, line or "
        + "area plot, whose points need categories to stand in. The chart draws the kind of its first plot and "
        + "this one is not drawn.";

    /// <summary>The detail a line, area or scatter plot sharing a horizontal bar plot's axes carries — OPEN-35(m), OPEN-37(g).</summary>
    private const string OnBarAxesDetail =
        "This plot shares its axes with horizontal bars, whose categories run up the plot. No rule is known for "
        + "a line, an area or a scatter plot there, so it is not drawn.";

    /// <summary>The detail a stack of very many series and categories carries.</summary>
    private const string StackThinnedDetail =
        "This stacked plot has so many series and categories that a series is drawn past some of those it has no "
        + "point at. Every point it has is drawn.";

    /// <summary>The detail §5.2's fallback carries.</summary>
    private const string DateAxisDetail =
        "This date axis's categories are not dates, so it is drawn as an ordinary category axis.";

    // ------------------------------------------------------------- selection ---

    /// <summary>
    /// §1's combo rule over the part's chart-type children: the plots this renderer draws on their first pair of
    /// axes and on their second, in document order; every other child is reported and omitted. A part with no
    /// such plot is <see cref="BuildPie"/>'s to answer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The second pair is the one whose value axis crosses at the maximum</b> (§5.1), whichever is written
    /// first; where that does not tell, it is the one written second. A pair with categories goes before one of
    /// two value axes, because the slots are what the two share.
    /// </para>
    /// <para>
    /// <b>One bar plot a pair, any number of the others.</b> §3.1 gives one bar plot one set of slots, and two bar
    /// plots on one pair would have to share them, which §3.1 states no rule for — so the first is drawn and a
    /// second is reported like any other omission rather than merged silently.
    /// </para>
    /// </remarks>
    private PlotSelection? SelectPlots()
    {
        // Two passes, and the order is load-bearing: nothing may be reported until it is settled that this chart
        // renders at all. A part whose only plot is a radar draws nothing, keeps §12's whole sentence, and must
        // not also collect a W4002 saying its radar was omitted from a chart that was never drawn.
        List<ChartPlot> leads = [];
        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            if (FamilyOf(plot) is not null && !leads.Any(lead => SameAxisPair(plot, lead)))
            {
                leads.Add(plot);
            }
        }

        if (leads.Count == 0)
        {
            return null;
        }

        if (leads.Count > 1)
        {
            bool one = HasCategories(leads[0]);
            bool two = HasCategories(leads[1]);
            if (one == two ? CrossesAtMaximum(leads[0]) && !CrossesAtMaximum(leads[1]) : two)
            {
                (leads[0], leads[1]) = (leads[1], leads[0]);
            }
        }

        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            if (FamilyOf(plot) is null)
            {
                ReportOmittedPlot(plot);
            }
            else if (leads.FindIndex(lead => SameAxisPair(plot, lead)) > 1)
            {
                LeaveOut(plot, SecondaryGroupDetail);
                _undrawnPair = true;
            }
        }

        PlotGroup first = GroupOn(leads[0], other: null)!;
        PlotGroup? second = leads.Count > 1 ? GroupOn(leads[1], first) : null;
        foreach (PlannedPlot member in first.Members.Concat(second?.Members ?? []))
        {
            Record(FamilyConstruct(member), FeatureStatus.Rendered);
            ReportDecorations(member);
        }

        return new PlotSelection(first, second);
    }

    /// <summary>The plots of one pair of axes, with those left out that do not go with the rest.</summary>
    /// <param name="lead">The pair's first plot.</param>
    /// <param name="other">The first pair's plots, when this is the second.</param>
    private PlotGroup? GroupOn(ChartPlot lead, PlotGroup? other)
    {
        List<ChartPlot> plots = [.. _chart.PlotArea.Plots.Where(plot => FamilyOf(plot) is not null && SameAxisPair(plot, lead))];
        bool scatter = plots.All(static plot => FamilyOf(plot) == PlotFamily.Scatter);
        bool categories = HasCategories(lead);
        bool transposed = plots.FirstOrDefault(static plot => FamilyOf(plot) == PlotFamily.Bar)?.BarDir == BarDirection.Bar;

        // A second pair stands on the first one's categories, in their direction; one the part has no axes for stands
        // nowhere.
        if (other is not null
            && (!AxesOf(lead).Any() || other.Members.All(static member => member.Family == PlotFamily.Scatter) != scatter
                ? !scatter || other.Transposed
                : transposed != other.Transposed))
        {
            plots.ForEach(plot => LeaveOut(plot, SecondaryGroupDetail));
            _undrawnPair = true;
            return null;
        }

        var members = new List<PlannedPlot>();
        foreach (ChartPlot plot in plots)
        {
            PlotFamily family = FamilyOf(plot)!.Value;
            if (!categories && (family == PlotFamily.Scatter) != (FamilyOf(lead) == PlotFamily.Scatter))
            {
                LeaveOut(plot, OtherFamilyDetail);
            }
            else if (transposed && family != PlotFamily.Bar)
            {
                LeaveOut(plot, OnBarAxesDetail);
            }
            else if (family == PlotFamily.Bar && members.Any(static member => member.Family == PlotFamily.Bar))
            {
                ReportOmittedPlot(plot);
            }
            else
            {
                members.Add(new PlannedPlot(plot, family));
            }
        }

        return new PlotGroup(members, transposed);
    }

    /// <summary>One drawable plot the plan leaves out for where it stands, with the constructs inside it.</summary>
    private void LeaveOut(ChartPlot plot, string detail)
    {
        Record(ConstructOf(plot), FeatureStatus.Unsupported, detail);
        ReportOmittedConstructs(plot, detail);
    }

    /// <summary>Whether a plot was left out for its axes, which <see cref="ReportSecondaryGroup"/> then says.</summary>
    private bool _undrawnPair;

    /// <summary>
    /// Whether two plots name the same <c>c:axId</c> pair — the binding §1 makes, in either order.
    /// </summary>
    private static bool SameAxisPair(ChartPlot left, ChartPlot right) =>
        left.AxisIds.Count == right.AxisIds.Count
        && left.AxisIds.All(id => right.AxisIds.Contains(id));

    /// <summary>The axes a plot's <c>c:axId</c> children name, in their order.</summary>
    private IEnumerable<ChartAxis> AxesOf(ChartPlot plot) =>
        plot.AxisIds.SelectMany(id => _chart.PlotArea.Axes.Where(axis => axis.Id == id));

    /// <summary>Whether a plot's pair has a category or date axis; one of a family that needs categories has them without an axis too.</summary>
    private bool HasCategories(ChartPlot plot) =>
        AxesOf(plot).Any(static axis => axis.Kind != AxisKind.Value)
        || (FamilyOf(plot) != PlotFamily.Scatter && AxesOf(plot).Count() < 2);

    private bool CrossesAtMaximum(ChartPlot plot) =>
        AxesOf(plot).LastOrDefault(static axis => axis.Kind == AxisKind.Value) is { CrossesAt: null, Crosses: AxisCrossing.Maximum };

    // ------------------------------------------------------------------ axes ---

    /// <summary>
    /// The axis pair §1 binds the drawn plots to, found through <c>c:axId</c> and never by document
    /// order.
    /// </summary>
    private ChartAxes ResolveAxes(PlotGroup group)
    {
        // Of a scatter's two value axes it is the second that carries its values.
        ChartAxis[] named = [.. AxesOf(group.Primary.Plot)];
        ChartAxis? value = group.Primary.Family == PlotFamily.Scatter
            ? Array.FindLast(named, static axis => axis.Kind == AxisKind.Value)
            : Array.Find(named, static axis => axis.Kind == AxisKind.Value);
        ChartAxis? category = Array.Find(named, static axis => axis.Kind != AxisKind.Value);
        if (value is not null)
        {
            RecordValueAxis(value);
        }

        if (category is not null)
        {
            Record(category.Kind == AxisKind.Date ? ChartConstruct.DateAxis : ChartConstruct.AxisCategory, FeatureStatus.Rendered);
            if (category.NumberFormat is not null)
            {
                Record(ChartConstruct.AxisNumberFormat, FeatureStatus.Rendered);
            }
        }

        return new ChartAxes(value, category);
    }

    /// <summary>
    /// §12's own proxy for a secondary group — more than two axis elements in one <c>c:plotArea</c>, Open 9 — at what
    /// became of it: drawn, or left out, which W4019 says.
    /// </summary>
    /// <param name="drawn">Every axis of the drawn pairs.</param>
    private void ReportSecondaryGroup(IReadOnlyList<ChartAxis?> drawn)
    {
        if (_undrawnPair || _chart.PlotArea.Axes.Any(axis => !drawn.Contains(axis)))
        {
            Warn(ChartWarnings.SecondaryAxisSeriesNotRendered, []);
            Record(ChartConstruct.SecondaryAxis, FeatureStatus.Unsupported, SecondaryAxisDetail);
        }
        else if (_chart.PlotArea.Axes.Count > 2)
        {
            Record(ChartConstruct.SecondaryAxis, FeatureStatus.Rendered);
        }
    }

    // --------------------------------------------------------------- reading ---

    /// <summary>
    /// The drawn pairs with their series read, stacked and — on a date axis — put into the order of their dates.
    /// </summary>
    /// <param name="selection">What §1 draws.</param>
    /// <param name="categories">The labels of the categories they all share.</param>
    /// <param name="dates">The time scale, or <see langword="null"/> for an ordinary category axis.</param>
    private List<AxisGroup> ReadGroups(PlotSelection selection, out CategoryLabels categories, out DateAxis? dates)
    {
        List<(PlotGroup Plots, ChartAxes Axes)> pairs = [.. selection.Groups.Select(group => (group, ResolveAxes(group)))];
        List<ChartAxis?> drawn = [.. pairs.SelectMany(static pair => new[] { pair.Axes.Value, pair.Axes.Category })];

        // A scatter on the categories leaves an axis of its own behind, a deleted one: it is part of the drawing.
        drawn.AddRange(selection.Groups.SelectMany(group => AxesOf(group.Primary.Plot)));
        ReportSecondaryGroup(drawn);
        RecordAxisFurniture(drawn);

        List<ChartSeries> standing = [.. Standing(pairs.Select(static pair => pair.Plots))];
        dates = null;
        if (pairs[0].Axes.Category is { Kind: AxisKind.Date } timed)
        {
            IReadOnlyList<(int Idx, double Serial)>? order = DateOrder.Of(standing);
            dates = order is null ? null : DateAxis.Of(
                timed,
                [.. order.Select(static one => one.Serial)],
                pairs.SelectMany(static pair => pair.Plots.Members)
                    .Where(static member => member.Family == PlotFamily.Scatter)
                    .SelectMany(static member => member.Plot.Series)
                    .Where(static one => PlottedData.IsNumericX(one.XValues))
                    .SelectMany(static one => one.XValues!.Points.Select(static point => point.Number ?? double.NaN)),
                _context.Date1904);
            if (order is null || dates is null)
            {
                Warn(ChartWarnings.DateAxisTreatedAsCategory, []);
                Record(ChartConstruct.DateAxis, FeatureStatus.Approximated, DateAxisDetail);
            }
            else
            {
                var places = new Dictionary<NumberKey, int>(order.Count);
                foreach ((int idx, _) in order)
                {
                    places[idx] = places.Count;
                }

                pairs = [.. pairs.Select(pair => (pair.Plots.InOrder(places), pair.Axes))];
                _dateFormat = standing.Select(static one => one.Categories).FirstOrDefault(static one => one is { HasCache: true }) is { } cells
                    ? FirstFormat(cells)
                    : null;
                standing = [.. Standing(pairs.Select(static pair => pair.Plots))];
            }
        }

        // §2's n over every plot the chart draws, because they share one category axis and so one set of slots.
        (int count, bool clamped) = PlottedData.CategoryCount(standing);
        if (clamped)
        {
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, CategoryCountClampedDetail);
        }

        var groups = new List<AxisGroup>(pairs.Count);
        foreach ((PlotGroup plots, ChartAxes axes) in pairs)
        {
            groups.Add(new AxisGroup(plots, axes, ReadSeries(plots, count))
            {
                // A scatter beside categories may have an x axis of its own, and stands among them where that is deleted.
                OwnX = plots.Primary.Family == PlotFamily.Scatter && AxisNamed(plots.Primary.Plot, 0) is { Deleted: false, Kind: AxisKind.Value } own ? own : null,
            });
        }

        // On an axis of months or years a point is named as its slot is, by the first day of it (measured).
        DateAxis? scale = dates;
        categories = CategoryLabels.Of(standing, count, (value, format) => FormatNumber(scale?.BeginOf(value) ?? value, format));
        bool errors = standing.Any(static one => one.Categories is { } names && names.Points.Any(static point => point.NotAvailable));
        foreach (AxisGroup group in groups)
        {
            // An axis that states a format of its own writes its categories in that (measured on two of a chart).
            string? own = group.Axes.Category is { NumberFormat: { SourceLinked: false, FormatCode: { Length: > 0 } code } } ? code : null;
            if (own is not null || errors)
            {
                group.Names = CategoryLabels.Of(standing, count, (value, format) => FormatNumber(value, own ?? format), onAxis: true);
            }
        }

        if (dates is null)
        {
            // A scatter's own x numbers can reach past the last category: the axis goes on for them, unnamed.
            double reach = groups.Where(static group => group.OwnX is null)
                .SelectMany(static group => group.All)
                .SelectMany(static one => one.Scatter?.Points ?? [])
                .Select(static point => point.X)
                .DefaultIfEmpty(0.0)
                .Max();
            int places = (int)Math.Clamp(Math.Ceiling(reach), 0.0, ChartDefaults.MaxCategorySlots);
            categories = categories.Extended(places);
            groups.ForEach(group => group.Names = group.Names?.Extended(places));
        }

        return groups;

        static IEnumerable<ChartSeries> Standing(IEnumerable<PlotGroup> groups) => groups
            .SelectMany(static group => group.Members)
            .Where(static member => member.Family != PlotFamily.Scatter)
            .SelectMany(static member => member.Plot.Series);
    }

    /// <summary>
    /// §2's extraction and §7's colours, over every planned plot's series in document order.
    /// </summary>
    /// <remarks>
    /// <b>§7's <c>j</c> is the series' own <c>c:idx</c>.</b> Excel numbers a chart's series once, across
    /// every chart-type child, and colours and names them by that number whatever order they are written
    /// in: an area chart whose first <c>c:ser</c> states <c>c:idx val="1"</c> is drawn in the second
    /// accent (measured, FS-05 §7).
    /// </remarks>
    private List<PlotSeries> ReadSeries(PlotGroup group, int categoryCount)
    {
        var plots = new List<PlotSeries>(group.Members.Count);
        foreach (PlannedPlot member in group.Members)
        {
            var series = new List<PlottedSeries>(member.Plot.Series.Count);
            foreach (ChartSeries one in member.Plot.Series)
            {
                int index = SeriesIndex(one);
                PlottedSeries read = member.Family switch
                {
                    PlotFamily.Line => ReadLineSeries(member, one, index, categoryCount),
                    PlotFamily.Area => ReadAreaSeries(
                        member,
                        one,
                        index,
                        categoryCount,
                        (member.Plot.Element is RadarElement, Blanks) switch
                        {
                            (true, DisplayBlanks.Gap) or (false, DisplayBlanks.Span) => DisplayBlanks.Zero,
                            _ => Blanks,
                        }),
                    PlotFamily.Scatter => ReadOneScatterSeries(member, one, index, ordinalAxis: false, onCategories: true),
                    _ => ReadBarSeries(member, one, index, categoryCount),
                };
                series.Add(read with
                {
                    Stated = one,
                    HasZeroBars = member is { Family: PlotFamily.Bar, Stacked: false } && one.Values?.Points.Any(static point => point.NotAvailable) == true,
                });
            }

            if (member.Stacked)
            {
                series = Stacks.Of(series, bars: member.Family == PlotFamily.Bar, member.Percent, categoryCount, out bool thinned);
                if (thinned)
                {
                    Record(ChartConstruct.Stacked, FeatureStatus.Approximated, StackThinnedDetail);
                }
            }

            plots.Add(new PlotSeries(member, series));
        }

        return plots;
    }

    // -------------------------------------------------------------- pipeline ---

    /// <summary>§4 steps 4–7 for the families on a category axis: the scales, the plot rectangle and everything in and beside it.</summary>
    /// <param name="groups">The drawn pairs of axes, the first one first.</param>
    /// <param name="categories">The categories' labels.</param>
    /// <param name="dates">The time scale of a date axis, or <see langword="null"/>.</param>
    /// <param name="body">What the title and the legend left.</param>
    private void PaintPlot(List<AxisGroup> groups, CategoryLabels categories, DateAxis? dates, IrRect body)
    {
        AxisGroup first = groups[0];
        bool transposed = first.Plots.Transposed;

        // Excel stands an area alone on the axes' own ends when the part does not say where, and the first pair
        // says it for both (measured).
        bool onTicks = first.Axes.Value?.CrossBetween is { } stated
            ? stated == CrossBetween.MidCat && first.Plots.Members.All(static member => member.Family != PlotFamily.Bar)
            : groups.SelectMany(static group => group.Plots.Members).All(static member => member.Family == PlotFamily.Area);

        // Names in several levels have slots to stand in, whatever the value axis says of the points (measured).
        onTicks &= dates is not null || !HasLevelRows(first.Axes.Category, categories);
        CategorySlots slots = new(default, transposed, Reversed: false, dates?.Count ?? categories.Count, onTicks)
        {
            Dates = dates,
            Tail = onTicks && groups.Skip(1).Any(static group => group.Axes.Value?.CrossBetween != CrossBetween.MidCat) ? 0.5 : 0.0,
        };

        foreach (AxisGroup group in groups)
        {
            group.Slots = slots with { Reversed = group.Axes.Category?.Scaling.MaxMin == true };
            group.Value = PlanAxis(group.Axes.Value, upright: !transposed);
            group.Category = PlanAxis(group.Axes.Category, upright: transposed);
            group.Across = PlanAxis(group.OwnX, upright: false);
        }

        ScaleAxes(groups, body);
        LayOutOnce(groups);

        foreach (AxisGroup group in groups)
        {
            string? code = ValueFormatCode(group);
            group.Baseline = CrossingValue(group.Axes.Category, group.Scale);
            ValueScale? across = group.AcrossScale;
            group.Value = group.Value?.At(
                across is null ? CategoryCrossing(group.Axes.Value, group.Slots) : across.Position(CrossingValue(group.Axes.Value, across)),
                across?.MaxMin ?? group.Slots.Reversed);
            group.Across = group.Across?.At(group.Scale.Position(CrossingValue(group.OwnX, group.Scale)), group.Scale.MaxMin);
            if (group.Across is { } level)
            {
                string? own = AxisFormatCode(
                    group.OwnX,
                    group.Plots.Members.SelectMany(static member => member.Plot.Series).Select(static series => series.XValues).Where(PlottedData.IsNumericX));
                Number(level, own, across!, group.OwnX);
            }

            if (group.Value is { } plan)
            {
                Number(plan, code, group.Scale, group.Axes.Value);
                plan.Labels = transposed ? plan.Labels : Shown(plan.Labels, code, group.Scale, group.Axes.Value);
            }

            group.Category = group.Category?.At(group.Scale.Position(group.Baseline), group.Scale.MaxMin);
            if (group.Category is { } named)
            {
                named.Names = group.Names;
                if (dates is null)
                {
                    TakeLevels(named, group.Names ?? categories);
                }
            }
        }

        AxisPlan[] values = [.. groups.Select(static group => group.Value).OfType<AxisPlan>()];
        AxisPlan[] others = [.. groups.Select(static group => group.Category ?? group.Across).OfType<AxisPlan>()];
        IrRect plotRect = LayOutAxes(body, transposed ? others : values, transposed ? values : others, first.Slots, categories);
        foreach (AxisGroup group in groups)
        {
            group.Slots = group.Slots with { Plot = plotRect };
            if (transposed && group.Value is { } level)
            {
                string? code = ValueFormatCode(group);
                (group.Scale, string[] labels) = Thinned(group.Scale, level.Labels, group.Axes.Value, plotRect.W);
                level.Labels = Shown(labels, code, group.Scale, group.Axes.Value);
            }
        }

        // §4 steps 1-4's bands can take the whole inner rect — a small frame with wide value labels,
        // a title that wraps to several lines, a legend of many rows. Every paint below then
        // returns early, and the constructs SelectPlots and ResolveAxes recorded `rendered` would
        // claim geometry no op carries. Recorded here, where the rectangle is known and before
        // anything reads it, because Record keeps the worse status and this is the worse one.
        if (plotRect.W <= 0.0 || plotRect.H <= 0.0)
        {
            foreach (PlannedPlot member in groups.SelectMany(static group => group.Plots.Members))
            {
                Record(FamilyConstruct(member), FeatureStatus.Approximated, NoPlotRoomDetail);
            }

            ReportNoPlotRoom();
            return;
        }

        foreach (AxisGroup group in groups)
        {
            // Only labels along the plot are laid out with their band. Dates beside it, and those of an axis that writes
            // none, have their marks all the same.
            if (dates is not null && group.Category is { Fit.Marks.Count: 0 } dated)
            {
                dated.Fit = FitDates(dated.Axis, dated.Text, dates, group.Slots, plotRect);
            }
        }

        // §4 steps 6–8, in §4 step 7's paint order. The chart fill and border are already down.
        PaintPlotFill(plotRect);
        foreach (AxisGroup group in groups)
        {
            PaintGridlines(plotRect, group);
        }

        PaintPlotBorder(plotRect);
        PaintSeriesAndAxes(plotRect, groups, categories);
        PaintLabels(plotRect, groups, categories);
        PaintAxisWords();
    }

    /// <summary>
    /// §5 for the value axes of one pair or two: each over the series on it — and one over the series of both where
    /// the other one is deleted, which is what Excel makes of it (measured, §5.1). Where both are deleted that is so for
    /// pairs with category axes of their own, and not for two pairs over the same one (measured).
    /// </summary>
    private void ScaleAxes(List<AxisGroup> groups, IrRect body)
    {
        foreach (AxisGroup group in groups.Where(static group => group.OwnX is not null))
        {
            group.AcrossScale = BuildScale(
                group.OwnX,
                DivisionsIn(body, group.Across, group.Value, horizontal: true),
                group.All.SelectMany(static one => one.Scatter!.PlottedX),
                scatter: true);
        }

        AxisGroup first = groups[0];
        AxisGroup last = groups[^1];
        if (ReferenceEquals(first, last)
            || (Drawn(first) && Drawn(last))
            || (!Drawn(first) && !Drawn(last) && OnOneAxis(first, last) && !first.Plots.Transposed))
        {
            foreach (AxisGroup group in groups)
            {
                group.Scale = ScaleOf(group, [group]);
            }

            return;
        }

        AxisGroup owner = !Drawn(last) || Drawn(first) ? first : last;
        ValueScale shared = ScaleOf(owner, groups);
        if (ReferenceEquals(owner, last) && first.Axes.Value is { MajorGridlines: true } or { MinorGridlines: true })
        {
            // The gridlines of a deleted axis keep the unit its own numbers would have had, however many lines that is
            // on the other's scale (measured).
            first.Gridlines = ValueScaleFactory.Coarsen(shared with { Unit = ScaleOf(first, [first]).Unit }, DrawableTicks);
        }

        foreach (AxisGroup group in groups)
        {
            group.Scale = shared;
        }

        static bool Drawn(AxisGroup group) => group.Axes.Value is { Deleted: false };

        ValueScale ScaleOf(AxisGroup axis, IReadOnlyList<AxisGroup> plotted) => BuildScale(
            axis.Axes.Value,
            axis.Radar ? DivisionsRound(body, axis.Value) : DivisionsIn(body, axis.Value, axis.Category, axis.Plots.Transposed),
            plotted.SelectMany(static group => group.All).SelectMany((one, at) => axis.Radar ? OnRadarAxis(one.Drawn, at == 0) : OnValueAxis(one)),
            shares: plotted.All(static group => group.Plots.Percent),
            radar: axis.Radar);
    }

    /// <summary>Both pairs can name the same category axis: it is one then, with one line and one row of names (measured).</summary>
    private static void LayOutOnce(List<AxisGroup> groups)
    {
        foreach (AxisGroup group in groups.Skip(1).Where(group => OnOneAxis(groups[0], group)))
        {
            group.Category = null;
        }
    }

    /// <summary>Whether two pairs of axes have their category axis in common.</summary>
    private static bool OnOneAxis(AxisGroup one, AxisGroup other) =>
        one.Axes.Category is { } shared && ReferenceEquals(shared, other.Axes.Category);

    /// <summary>
    /// What one series puts on its value axis: its values, or its places in a stack — and a curve with everything it
    /// passes through, not with its points alone (measured, FS-05 §3.6), and a bar of <c>#N/A</c> as a zero (§6).
    /// </summary>
    private IEnumerable<double> OnValueAxis(PlottedSeries one)
    {
        if (one.Scatter is { } points)
        {
            return points.PlottedY.Concat(one.Line is { Smooth: true, Stroke: not null }
                ? CurveReach(ScatterRuns(points, smooth: true, static x => x, static y => y), static vertex => vertex.Y)
                : []);
        }

        SeriesValues drawn = one.Drawn;
        return one.Line is { Smooth: true, Stroke: not null }
            ? drawn.Plotted.Concat(CurveReach(
                Runs(drawn, drawn.SlotCount, smooth: true, static slot => slot, static value => value),
                static vertex => vertex.Y))
            : one.HasZeroBars ? drawn.Plotted.Append(0.0) : drawn.Plotted;
    }

    /// <summary>
    /// §5's number format of a pair's value axis: the axis's own, or that of the first cell of its values — which for
    /// shares of a whole is a percentage whatever the cells say (measured, §3.1).
    /// </summary>
    private static string? ValueFormatCode(AxisGroup group) =>
        group.Plots.Percent && group.Axes.Value?.NumberFormat is not { SourceLinked: false }
            ? ChartDefaults.PercentFormat
            : AxisFormatCode(group.Axes.Value, Caches(group));

    private static IEnumerable<DataRef?> Caches(AxisGroup group) => group.Plots.Members
        .SelectMany(static member => member.Plot.Series)
        .Select(static series => series.Values ?? series.YValues);

    /// <summary>
    /// §4 step 7 inside the plot: areas, then bars, then the axes' lines, then the lines and scatters with their markers —
    /// those of the first pair before those of the second, whatever order the file has them in. The axes' words come
    /// later, after the series' labels.
    /// </summary>
    /// <remarks>
    /// Measured (FS-05 §4.9): the families have an order of their own, an axis is painted over the bars that stand
    /// on it and under the lines, and a marker over both. Within a family and a pair the plots keep their order,
    /// so a later plot paints over an earlier one exactly as a later series of one plot does.
    /// </remarks>
    private void PaintSeriesAndAxes(IrRect plotRect, List<AxisGroup> groups, CategoryLabels categories)
    {
        var body = new List<IrOp>();
        foreach ((AxisGroup group, PlotSeries plot) in InPaintOrder(groups))
        {
            if (plot.Plot.Family == PlotFamily.Area)
            {
                PaintAreas(plotRect, group, plot, body);
                PaintBetween(plotRect, group, plot, body);
            }
            else if (plot.Plot.Family == PlotFamily.Bar)
            {
                PaintBars(plotRect, group, plot, body);
            }
        }

        Clipped(plotRect, body);
        foreach (AxisGroup group in Enumerable.Reverse(groups))
        {
            if (group.Value is { } value)
            {
                PaintValueAxis(plotRect, group.Plots.Transposed, value, group.Scale);
            }
        }

        foreach (AxisGroup group in groups)
        {
            if (group.Category is { } category)
            {
                PaintCategoryAxis(plotRect, group.Slots, category, categories);
            }

            if (group.Across is { } across)
            {
                PaintValueAxis(plotRect, horizontal: true, across, group.AcrossScale!);
            }
        }

        foreach ((AxisGroup group, PlotSeries plot) in InPaintOrder(groups))
        {
            if (plot.Plot.Family == PlotFamily.Line)
            {
                // A series without a line has its markers over the lines and bars between the series, and one with a line
                // under them, as Excel's own prices need it: the close is a mark on its bar (measured).
                var bare = new List<IrOp>();
                PaintLines(plotRect, group.Slots, plot, group.Scale, bare);
                var between = new List<IrOp>();
                PaintBetween(plotRect, group, plot, between);
                Clipped(plotRect, between);
                _ops.AddRange(bare);
            }
            else if (plot.Plot.Family == PlotFamily.Scatter)
            {
                PaintScatterSeries(
                    plotRect,
                    plot.Series,
                    group.PlaceOfX,
                    group.AcrossScale is { } across ? plotRect.W / (across.Max - across.Min) : group.Slots.Width,
                    value => ValuePosition(plotRect, transposed: false, group.Scale, value));
            }
        }
    }

    /// <summary>The drawn plots with something in them, by family and then by pair of axes.</summary>
    private static IEnumerable<(AxisGroup Group, PlotSeries Plot)> InPaintOrder(IEnumerable<AxisGroup> groups) => groups
        .Where(static group => group.Slots.Count > 0)
        .SelectMany(static group => group.Series.Select(plot => (group, plot)))
        .Where(static one => one.plot.Series.Count > 0)
        .OrderBy(static one => FamilyRank(one.plot.Plot.Family));

    /// <summary>Where a family stands in Excel's own order of them (measured, §4 step 7 and §9).</summary>
    private static int FamilyRank(PlotFamily family) => family switch
    {
        PlotFamily.Area => 0,
        PlotFamily.Bar => 1,
        PlotFamily.Line => 2,
        _ => 3,
    };
}

/// <summary>One chart-type child §1 plans, as its family needs it.</summary>
/// <param name="Plot">The model element.</param>
/// <param name="Family">Which §3 family draws it.</param>
internal sealed record PlannedPlot(ChartPlot Plot, PlotFamily Family)
{
    /// <summary>Whether its series stand on each other (§3.1, §3.2, §3.4).</summary>
    internal bool Stacked => Family != PlotFamily.Scatter && Plot.Grouping is Grouping.Stacked or Grouping.PercentStacked;

    /// <summary>Whether they do so as shares of their category.</summary>
    internal bool Percent => Family != PlotFamily.Scatter && Plot.Grouping is Grouping.PercentStacked;
}

/// <summary>The plots §1 draws on one axis pair.</summary>
/// <param name="Members">Every planned plot, in document order.</param>
/// <param name="Transposed"><c>barDir=bar</c>: §3.1's identical maths on the transposed axes.</param>
internal sealed record PlotGroup(IReadOnlyList<PlannedPlot> Members, bool Transposed)
{
    /// <summary>The first planned plot, whose <c>c:axId</c> pair is the group's (§1).</summary>
    internal PlannedPlot Primary => Members[0];

    /// <summary>Whether everything on the pair is a share of its category, which makes its axis one of percentages.</summary>
    internal bool Percent => Members.All(static member => member.Percent);

    /// <summary>The same plots with the points of those that stand on categories in the order of a date axis.</summary>
    /// <param name="places">Each point's place in that order.</param>
    internal PlotGroup InOrder(IReadOnlyDictionary<NumberKey, int> places) => this with
    {
        Members =
        [
            .. Members.Select(member => member.Family == PlotFamily.Scatter ? member : member with
            {
                Plot = member.Plot with { Series = [.. member.Plot.Series.Select(one => DateOrder.Apply(one, places))] },
            }),
        ],
    };
}

/// <summary>What §1 draws: the plots on one pair of axes, and those on a second.</summary>
/// <param name="First">The first pair's.</param>
/// <param name="Second">The second pair's, or <see langword="null"/>.</param>
internal sealed record PlotSelection(PlotGroup First, PlotGroup? Second)
{
    /// <summary>The one or the two.</summary>
    internal IReadOnlyList<PlotGroup> Groups => Second is null ? [First] : [First, Second];
}

/// <summary>One pair of axes with what is plotted on it, and what §4 and §5 settle about it step by step.</summary>
/// <param name="plots">The plots.</param>
/// <param name="axes">The axes.</param>
/// <param name="series">The plots' series.</param>
internal sealed class AxisGroup(PlotGroup plots, ChartAxes axes, IReadOnlyList<PlotSeries> series)
{
    /// <summary>The plots.</summary>
    internal PlotGroup Plots { get; } = plots;

    /// <summary>The axes, as the file states them.</summary>
    internal ChartAxes Axes { get; } = axes;

    /// <summary>The plots' series, plot by plot.</summary>
    internal IReadOnlyList<PlotSeries> Series { get; } = series;

    /// <summary>Every series on the pair.</summary>
    internal IEnumerable<PlottedSeries> All => Series.SelectMany(static plot => plot.Series);

    /// <summary>The value axis's scale (§5).</summary>
    internal ValueScale Scale { get; set; } = ValueScaleFactory.Empty(maxMin: false);

    /// <summary>The scale its gridlines go by where that is another one, or <see langword="null"/>.</summary>
    internal ValueScale? Gridlines { get; set; }

    /// <summary>Whether the pair is a radar's: its scale leaves no room over the data, and its axis is as long as the radius.</summary>
    internal bool Radar { get; init; }

    /// <summary>On a radar: where its categories stand.</summary>
    internal RadarWheel Wheel { get; set; }

    /// <summary>On a radar: its categories' names, each in its lines; none where the axis writes none.</summary>
    internal List<(int Slot, List<(string Text, double WidthPt)> Lines)> RoundNames { get; set; } = [];

    /// <summary>The value the category axis crosses at, which bars and areas that are not stacked stand on.</summary>
    internal double Baseline { get; set; }

    /// <summary>What its category axis calls the categories in a number format of its own, or <see langword="null"/>.</summary>
    internal CategoryLabels? Names { get; set; }

    /// <summary>The categories, in this pair's direction.</summary>
    internal CategorySlots Slots { get; set; }

    /// <summary>The x axis a scatter has for itself beside the categories, or <see langword="null"/>.</summary>
    internal ChartAxis? OwnX { get; init; }

    /// <summary>Its scale.</summary>
    internal ValueScale? AcrossScale { get; set; }

    /// <summary>The same axis as it is laid out.</summary>
    internal AxisPlan? Across { get; set; }

    /// <summary>Where a scatter's x stands: on its own axis, or among the categories.</summary>
    internal double PlaceOfX(double x) => AcrossScale is { } own
        ? Slots.Plot.X + (own.Position(x) * Slots.Plot.W)
        : Slots.PositionOf(x);

    /// <summary>The value axis as it is laid out, or <see langword="null"/>.</summary>
    internal AxisPlan? Value { get; set; }

    /// <summary>The category axis as it is laid out, or <see langword="null"/>.</summary>
    internal AxisPlan? Category { get; set; }
}
