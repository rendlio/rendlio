using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// §4 step 4 and §5 for one chart: where each axis stands on the other, what its labels and its titles
/// take beside the plot, and the line, the marks, the labels and the title once the plot is known.
/// </summary>
/// <remarks>
/// <b>Decided once, drawn from what was decided.</b> <see cref="LayOutAxes"/> settles for each axis which
/// side of the plot its labels and its title are on (<see cref="AxisPlace"/>) and how the labels are set;
/// the painters read that and decide nothing. A reserve made on one side and labels drawn on the other is
/// the mistake this split rules out.
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The detail an axis title of several looks carries.</summary>
    private const string AxisTitleRunsDetail =
        "An axis title's runs state different text properties; the whole title is drawn in the first run's.";

    /// <summary>The detail an axis whose stated minor unit is too fine to draw carries.</summary>
    private const string MinorUnitTooFineDetail =
        "This axis states a c:minorUnit that puts more minor marks on it than it has points of length; they are "
        + "not drawn.";

    /// <summary>How the category labels beside the plot of a <c>barDir="bar"</c> chart are set.</summary>
    private SideFit _sideFit = new(1, 1, 0.0);

    // ------------------------------------------------------------- §4 step 4 ---

    /// <summary>One axis as it is laid out, or <see langword="null"/> for no axis at all.</summary>
    /// <remarks>A deleted one (<c>c:delete</c>) has no line, no marks and no labels, but keeps its title (measured, FS-05 §4).</remarks>
    /// <param name="axis">The axis, or <see langword="null"/>.</param>
    /// <param name="upright">Whether it runs up the plot.</param>
    /// <param name="round">Whether it is a radar's, whose display units are level whatever turn the file states (measured).</param>
    /// <returns>The axis, which has its place on the other one only after <see cref="AxisPlan.At"/>.</returns>
    private AxisPlan? PlanAxis(ChartAxis? axis, bool upright, bool round = false)
    {
        if (axis is null)
        {
            return null;
        }

        if (LabelsShown(axis))
        {
            ReportDecorated(OverChart(axis.TxPr), axis.Kind == AxisKind.Value ? ChartConstruct.AxisValue : ChartConstruct.AxisCategory);
        }

        double turn = upright ? -90.0 : 0.0;
        return new AxisPlan(
            axis,
            default,
            LabelTextOf(axis),
            axis.Title is { } title ? TitleOf(title, ChartDefaults.UntitledAxis, turn) : null,
            axis is { Deleted: false, DisplayUnits: { Label: { } label } units } ? TitleOf(label, units.Text, round ? null : turn) : null);
    }

    /// <summary>
    /// Where along the categories the value axis crosses them: at an end, or — with a <c>c:crossesAt</c> —
    /// before the category it numbers from one, or before the date it is.
    /// </summary>
    private static double CategoryCrossing(ChartAxis? value, CategorySlots slots)
    {
        double at = value switch
        {
            { CrossesAt: { } number } when double.IsFinite(number) && slots.Boundaries > 1 =>
                Math.Clamp(((slots.Dates?.SlotOf(number) + 1.0 ?? Math.Round(number)) - 1.0) / (slots.Boundaries - 1), 0.0, 1.0),
            { CrossesAt: null, Crosses: AxisCrossing.Maximum } => 1.0,
            _ => 0.0,
        };
        return slots.Reversed ? 1.0 - at : at;
    }

    /// <summary>
    /// §4 step 4's bands and step 5's <c>rect_plot</c>.
    /// </summary>
    /// <param name="body">What the chart's title and the legend left.</param>
    /// <param name="uprights">The axes that run up the plot: the first pair's, and then the second's.</param>
    /// <param name="levels">The axes that run along it, in the same order.</param>
    /// <param name="slots">The category axis, before it has a rectangle; no slots for a scatter.</param>
    /// <param name="categories">The categories' labels.</param>
    /// <remarks>
    /// Every number is FS-05 §4.9's. A side of the plot with nothing beside it keeps
    /// <see cref="ChartDefaults.InnerInsetPt"/> to the chart's edge — which <paramref name="body"/> already
    /// has — so a band below is what labels and titles take beyond that. Two axes on one side stand one outside
    /// the other, the second one's line beyond the first one's labels (measured, FS-05 §5.1).
    /// </remarks>
    private IrRect LayOutAxes(
        IrRect body,
        IReadOnlyList<AxisPlan> uprights,
        IReadOnlyList<AxisPlan> levels,
        CategorySlots slots,
        CategoryLabels categories)
    {
        ManualPlot? manual = ReadManualPlot(body);
        double left = 0.0;
        double right = 0.0;
        double bottom = 0.0;
        double top = 0.0;
        foreach (AxisPlan plan in uprights)
        {
            (double near, double far) = TitleBands(plan);
            (left, right) = (left + near, right + far);
        }

        foreach (AxisPlan plan in levels)
        {
            (double near, double far) = TitleBands(plan);
            (bottom, top) = (bottom + near, top + far);
        }

        // Those bands, and what they leave between them.
        (double leftTitles, double rightTitles, double underTitles, double overTitles) = (left, right, bottom, top);
        double besideTitles = body.W - left - right;
        double betweenTitles = body.H - bottom - top;

        // The labels may take half of the height that the titles' own lines leave, whatever the gaps are (measured).
        double shared = body.H - levels.Sum(static plan => plan.TitleLinesPt > 0.0 ? plan.TitleLinesPt + ChartDefaults.BareAxisTitleGapPt : 0.0);

        // What the labels alone take outside the plot, which an outer layout's rectangle includes.
        double leftLabels = 0.0;
        double rightLabels = 0.0;
        double overLabels = 0.0;
        double underLabels = 0.0;

        // What those beside an axis inside the plot need beside the plot.
        double leftInside = 0.0;
        double rightInside = 0.0;
        double overInside = 0.0;
        double underInside = 0.0;

        // 1. The labels of a value axis along the plot: their height, and half of the outermost ones, which
        // stand past the plot's two ends. An end that has a band already has the room.
        double leftHalf = 0.0;
        double rightHalf = 0.0;
        foreach (AxisPlan along in levels.Where(static plan => plan.Labelled))
        {
            AxisText text = along.Text;
            if (along.Labels.Length == 0)
            {
                if (!slots.Transposed && slots.Count == 0)
                {
                    // An axis of no categories keeps the line its labels would stand on (measured).
                    StandAlong(along, text.LineHeightPt);
                }

                continue;
            }

            double turn = LabelTurn(text);
            StandAlong(along, TurnedHeight(text.LineHeightPt, turn, Widest(along.Labels, text)));
            if (turn == 0.0)
            {
                double low = _text.Measure(along.Ends.Low, text.Font, text.SizePt) / 2.0;
                double high = _text.Measure(along.Ends.High, text.Font, text.SizePt) / 2.0;
                (double atLeft, double atRight) = along.Axis.Scaling.MaxMin ? (high, low) : (low, high);
                (leftHalf, rightHalf) = (Math.Max(leftHalf, atLeft), Math.Max(rightHalf, atRight));
            }
        }

        bottom += Math.Max(underInside, Band(underLabels, ChartDefaults.BottomLabelPadPt));
        top += Math.Max(overInside, Band(overLabels, ChartDefaults.BottomLabelPadPt));

        // 2. The labels of the axes that run up the plot. A barDir="bar" chart's categories wrap, over as
        // many lines as a slot takes, so the plot's height comes before their width.
        foreach (AxisPlan up in uprights.Where(static plan => plan.Labelled))
        {
            double widest;
            CategorySlots beside = slots;
            if (slots.Transposed)
            {
                double height = manual is { } stated
                    ? stated.Rect.H - (stated.Outer ? overLabels + underLabels : 0.0)
                    : body.H - top - bottom;
                beside = slots with { Plot = new IrRect(0.0, 0.0, 0.0, Math.Max(0.0, height)) };
                double slot = beside.Width;
                (int all, int there) = (up.Names ?? categories).Counted(Math.Max(1, up.Axis.TickLabelSkip ?? 1));
                _sideFit = FitSideLabels(up, there < all ? slot * all / there : slot, (body.W - up.TitleLinesPt - rightHalf - ChartDefaults.SideLabelPadPt) / 2.0);

                // Of these too only those that are drawn keep room (measured).
                widest = (up.Names ?? categories).Drawn(_sideFit.Skip).Widest(label => SideLines(label, up.Text, _sideFit).Max(static line => line.WidthPt));

                if (slots.Dates is null && slots.Count > 0)
                {
                    // The plot gives way for what the first and the last name have beyond their slots, and Excel takes those
                    // from the width of what the plot stands in, not from its height (measured at two widths and two heights).
                    double wide = (body.W + (2.0 * (ChartDefaults.InnerInsetPt - ChartDefaults.EndLabelPadPt))) / slots.Count;
                    CategoryLabels names = up.Names ?? categories;
                    (string lowest, string highest) = slots.Reversed ? (names[names.Count - 1], names[0]) : (names[0], names[names.Count - 1]);
                    (top, bottom) = (Math.Max(top, Beyond(highest)), Math.Max(bottom, Beyond(lowest)));

                    double Beyond(string name) =>
                        (up.Text.LineHeightPt + ((SideLines(name, up.Text, _sideFit).Count - 1) * up.Text.PitchPt) - wide) / 2.0;
                }
            }
            else
            {
                widest = Widest(up.Labels, up.Text);
            }

            double taken = up.Levels.Count > 0 ? LayOutLevels(up, widest, beside, _sideFit.CapPt) : widest + up.Text.SideGapPt;
            if (up.Place is { LabelsFar: true, Outside: false })
            {
                rightInside = Math.Max(rightInside, Inside(up, Band(taken, ChartDefaults.OuterLabelPadPt), besideTitles, rightTitles));
            }
            else if (up.Place.LabelsFar)
            {
                rightLabels = Stand(up, rightLabels, taken);
            }
            else if (!up.Place.Outside)
            {
                leftInside = Math.Max(leftInside, Inside(up, Band(taken, ChartDefaults.OuterLabelPadPt), besideTitles, leftTitles));
            }
            else
            {
                leftLabels = Stand(up, leftLabels, taken);
            }
        }

        left = Math.Max(left + Math.Max(leftInside, Band(leftLabels, ChartDefaults.OuterLabelPadPt)), leftHalf);
        right = Math.Max(right + Math.Max(rightInside, Band(rightLabels, ChartDefaults.OuterLabelPadPt)), rightHalf);

        // 3. The categories along the plot, whose setting depends on its width: each axis's in its own look and format.
        AxisPlan[] named = [.. levels.Where(static plan => plan is { Labelled: true, Labels.Length: 0 })];
        if (!slots.Transposed && slots.Count > 0 && named.Length > 0)
        {
            double width = Math.Max(ChartDefaults.MinPlotPt, manual is { } stated
                ? stated.Rect.W - (stated.Outer ? leftLabels + rightLabels : 0.0)
                : body.W - left - right);
            CategorySlots laid = slots with { Plot = new IrRect(0.0, 0.0, width, 0.0) };
            double slot = laid.Width;
            double half = slots.OnTicks ? 0.0 : manual is null ? (body.W + ChartDefaults.NamesReachPt) / (2.0 * slots.Count) : slot / 2.0;

            // Names under points that stand on the marks have the axis among them all, and not the distance of two marks (measured).
            double each = slots.OnTicks ? width / slots.Count : slot;
            foreach (AxisPlan plan in named)
            {
                AxisText text = plan.Text;
                CategoryLabels names = plan.Names ?? categories;
                LabelFit fit = slots.Dates is { } dates
                    ? FitDates(plan.Axis, text, dates, laid, body with { H = shared })
                    : FitLabels(plan.Axis, text, names, each, width, body with { H = shared });
                fit = plan.Levels.Count > 0 ? OnEnd(plan, fit, names, each, width, body with { H = shared }) : fit;
                plan.Fit = fit;
                StandAlong(plan, plan.Levels.Count > 0
                    ? LayOutLevels(plan, fit.HeightPt, laid, ChartDefaults.CategoryLabelShare * shared) - text.UnderGapPt
                    : fit.HeightPt);

                // The first and the last label are kept inside the chart area: where one reaches past the plot
                // by more than the plot's own distance from the edge, the plot gives way. The last is the last that is drawn
                // (measured).
                bool level = fit.TurnDeg == 0.0;
                (int opening, int final) = fit.From > 0 ? (fit.From, fit.From) : names.Ends(fit.Skip);
                string first = slots.Dates is null ? names[slots.Reversed ? final : opening] : fit.Marks[0].Label ?? string.Empty;
                string last = slots.Dates is null ? names[slots.Reversed ? opening : final] : first;
                double toLeft = 0.0;
                double toRight = 0.0;
                if (!level && Math.Abs(fit.TurnDeg) < 90.0)
                {
                    // A slanted label reaches past its tick by its length on one side and by its line on the other. One
                    // on end reaches nowhere (measured, dates and names alike). Over the plot it is the other way round.
                    // Turned anticlockwise they lean to the left and the first counts, clockwise to the right and the last.
                    double length = SideLines(fit.TurnDeg < 0.0 ? first : last, text, new SideFit(1, 1, fit.RoomPt))[0].WidthPt;
                    double along = (length * ChartMath.Cos(fit.TurnDeg)) - half;
                    double across = (text.LineHeightPt * Math.Abs(ChartMath.Sin(fit.TurnDeg))) - half;
                    (toLeft, toRight) = fit.TurnDeg < 0.0 ? (along, across) : (across, along);
                }
                else if (level && slots.Dates is not null)
                {
                    // A level date is cut by the chart's edge instead, but where the points stand on the marks the last one
                    // keeps its half (measured).
                    string outmost = fit.Marks.LastOrDefault(static mark => mark.Label is { Length: > 0 }).Label ?? string.Empty;
                    toRight = slots.OnTicks ? LinesOf(outmost, text, fit).Max(static line => line.WidthPt) / 2.0 : 0.0;
                }
                else if (level)
                {
                    toLeft = (Widest(first) / 2.0) - half;
                    toRight = (Widest(last) / 2.0) - (slots.OnTicks ? slots.Tail * slot : half);

                    double Widest(string name) => LinesOf(name, text, fit).Max(static line => line.WidthPt);
                }

                (left, right) = (Math.Max(left, toLeft), Math.Max(right, toRight));
            }

            bottom += Math.Max(underInside, Band(underLabels, ChartDefaults.BottomLabelPadPt));
            top += Math.Max(overInside, Band(overLabels, ChartDefaults.BottomLabelPadPt));
        }

        // The topmost and the lowest label of an upright value axis stay 5 pt inside what the plot stands in: beside
        // text of more than 10 pt the plot gives way for them (measured at four sizes).
        double rise = slots.Transposed
            ? 0.0
            : uprights.Where(static plan => plan.Labelled).Select(static plan => plan.Text.LineHeightPt / 2.0).DefaultIfEmpty(0.0).Max();
        double past = rise + ChartDefaults.EndLabelPadPt - ChartDefaults.InnerInsetPt;
        (top, bottom) = (Math.Max(top, past), Math.Max(bottom, past));

        PlaceTitles(body, uprights, levels);
        if (manual is not { } layout)
        {
            if (body.W <= 0.0 || body.H <= 0.0)
            {
                return new IrRect(body.X, body.Y, 0.0, 0.0);
            }

            // A low chart keeps for the plot what is left beside labels of half its height, and the labels slide out under
            // it; one with no room at all keeps a line of a plot, beside whatever its labels take (measured, FS-05 §4).
            double least = levels.Any(static plan => plan.Levels.Count > 0)
                ? ChartDefaults.MinPlotOverLevelsPt
                : Math.Max(ChartDefaults.MinPlotPt, betweenTitles - ((shared + ChartDefaults.LabelShareTrimPt) / 2.0));
            double high = Math.Max(body.H - top - bottom, least);
            top = levels.Any(static plan => plan is { Labelled: true, Place.LabelsFar: true }) ? Math.Min(top, body.H - bottom - high) : top;
            double wide = Math.Max(body.W - left - right, ChartDefaults.MinPlotPt);
            return new IrRect(
                slots.Transposed ? body.X + body.W - right - wide : body.X + left,
                body.Y + Math.Max(0.0, top),
                wide,
                high);
        }

        if (!layout.Outer)
        {
            return layout.Rect;
        }

        // An outer rectangle reaches to the labels' own outer edges, and the topmost label of an upright
        // value axis stands half its height above the plot (FS-05 §4.5).
        double insideLeft = Math.Max(leftLabels, leftHalf);
        double insideRight = Math.Max(rightLabels, rightHalf);
        double insideTop = Math.Max(overLabels, rise);
        return new IrRect(
            layout.Rect.X + insideLeft,
            layout.Rect.Y + insideTop,
            Math.Max(0.0, layout.Rect.W - insideLeft - insideRight),
            Math.Max(0.0, layout.Rect.H - insideTop - underLabels));

        void StandAlong(AxisPlan plan, double height)
        {
            double taken = height + plan.Text.UnderGapPt;
            if (plan.Place is { LabelsFar: true, Outside: false })
            {
                overInside = Math.Max(overInside, Inside(plan, Band(taken, ChartDefaults.BottomLabelPadPt), betweenTitles, overTitles));
            }
            else if (plan.Place.LabelsFar)
            {
                overLabels = Stand(plan, overLabels, taken);
            }
            else if (!plan.Place.Outside)
            {
                underInside = Math.Max(underInside, Inside(plan, Band(taken, ChartDefaults.BottomLabelPadPt), betweenTitles, underTitles));
            }
            else
            {
                underLabels = Stand(plan, underLabels, taken);
            }
        }

        // Labels beside an axis inside the plot have the plot as far as that axis, and it gives way for what they need
        // beyond it, so that band = needed - share * (between - band). A title on that side is counted into both, and stands
        // as far from them as from labels beside the plot (measured).
        static double Inside(AxisPlan plan, double needed, double between, double titles)
        {
            double share = plan.Place.LabelsFar ? 1.0 - plan.Place.At : plan.Place.At;
            (double more, double reach) = titles > 0.0
                ? (needed > 0.0 ? ChartDefaults.AxisTitleGapPt - ChartDefaults.BareAxisTitleGapPt : 0.0, titles + ChartDefaults.InnerInsetPt)
                : (0.0, ChartDefaults.InnerAxisReachPt);
            return share < 1.0 ? (needed + more - (share * (between + reach))) / (1.0 - share) : 0.0;
        }

        // One axis's labels outside what already stands on that side, which is then this much.
        static double Stand(AxisPlan plan, double already, double taken)
        {
            plan.OffsetPt = already > 0.0 ? already + ChartDefaults.SecondAxisGapPt : 0.0;
            return plan.OffsetPt + taken;
        }

        static double Band(double labels, double pad) => labels > 0.0 ? labels + pad - ChartDefaults.InnerInsetPt : 0.0;
    }

    /// <summary>
    /// §5 step 7's last word on a value axis along the plot: where the digits of its greatest number are wider than its
    /// labels are apart, only every n-th of them is there, with its mark and its gridline; the ends and the minor marks
    /// stay (measured). A unit the file states is drawn as stated.
    /// </summary>
    /// <param name="scale">The axis's scale.</param>
    /// <param name="labels">One label a tick.</param>
    /// <param name="axis">The axis.</param>
    /// <param name="length">How long it is.</param>
    private (ValueScale Scale, string[] Labels) Thinned(ValueScale scale, string[] labels, ChartAxis? axis, double length)
    {
        double apart = length / ((scale.Max - scale.Min) / scale.Unit);
        AxisText text = LabelTextOf(axis);
        if (!LabelsShown(axis) || axis?.MajorUnit is not null || LabelTurn(text) != 0.0 || labels.Length < 2 || !(apart > 0.0))
        {
            return (scale, labels);
        }

        // Whatever else the labels say — a currency, a sign, two places — is not asked: they are printed over each other
        // then, as they are in Excel (measured).
        double needed = ChartMath.DigitsBeforePoint(scale.Max) * _text.Measure("0", text.Font, text.SizePt);
        int step = (int)Math.Clamp(Math.Ceiling((needed - LabelSlack) / apart), 1.0, labels.Length);
        if (step == 1)
        {
            return (scale, labels);
        }

        double unit = Math.Min(step * scale.Unit, double.MaxValue);
        return (scale with { Unit = unit, UnitBeforeThinning = scale.Unit }, [.. labels.Where((_, index) => index % step == 0)]);
    }

    /// <summary>The widest of a value axis's labels.</summary>
    private double Widest(string[] labels, AxisText text) =>
        labels.Select(label => _text.Measure(label, text.Font, text.SizePt)).DefaultIfEmpty(0.0).Max();

    /// <summary>
    /// What an axis's title and the label of its display units take on the side of the plot they are on:
    /// the near one, left of the plot or under it, or the far one.
    /// </summary>
    /// <remarks>
    /// Each takes its line and a gap — a wider one where labels, or the other of the two, stand between it
    /// and the plot. A title laid over the plot (<c>c:overlay</c>) takes none.
    /// </remarks>
    private static (double Near, double Far) TitleBands(AxisPlan plan)
    {
        bool behind = plan.Labelled && plan.Place.Outside && plan.Place.LabelsFar == plan.Place.Far;
        double band = 0.0;
        foreach (AxisTitle? one in new[] { plan.Units, plan.Title })
        {
            if (one is { Overlay: false } title)
            {
                band += title.LineHeightPt + (behind ? ChartDefaults.AxisTitleGapPt : ChartDefaults.BareAxisTitleGapPt);
                behind = true;
            }
        }

        return plan.Place.Far ? (0.0, band) : (band, 0.0);
    }

    /// <summary>
    /// Where the titles' line boxes stand: from the outer edge inwards, the title and then the units — those of
    /// a second axis on the same side outside the first one's.
    /// </summary>
    private static void PlaceTitles(IrRect body, IReadOnlyList<AxisPlan> uprights, IReadOnlyList<AxisPlan> levels)
    {
        const double pad = ChartDefaults.AxisTitleOuterPadPt - ChartDefaults.InnerInsetPt;
        Side(uprights.Where(static plan => !plan.Place.Far), body.X + pad, 1.0);
        Side(uprights.Where(static plan => plan.Place.Far), body.X + body.W - pad, -1.0);
        Side(levels.Where(static plan => plan.Place.Far), body.Y + pad, 1.0);
        Side(levels.Where(static plan => !plan.Place.Far), body.Y + body.H - pad, -1.0);

        static void Side(IEnumerable<AxisPlan> plans, double edge, double way)
        {
            foreach (AxisPlan plan in plans.Reverse())
            {
                double title = plan.Title?.LineHeightPt ?? 0.0;
                double units = plan.Units?.LineHeightPt ?? 0.0;
                double next = edge + (way * (plan.Title is null ? 0.0 : title + ChartDefaults.AxisTitleGapPt));
                (plan.TitlePt, plan.UnitsPt) = way > 0.0 ? (edge, next) : (edge - title, next - units);
                edge = next + (way * (plan.Units is null ? 0.0 : units + ChartDefaults.AxisTitleGapPt));
            }
        }
    }

    /// <summary>
    /// §4.5: the plot rectangle a <c>c:manualLayout</c> states, or <see langword="null"/> when the file
    /// states none, or one without a size.
    /// </summary>
    /// <param name="body">What the chart's title and the legend left.</param>
    /// <remarks>
    /// A position whose mode is <c>edge</c> is a fraction of the chart from its left or its top. Any other
    /// moves the plot from where it would stand by itself, and by itself a plot of a stated size stands in
    /// the middle of what the title and the legend leave (measured). A size whose mode is <c>edge</c> is
    /// where the plot's right or lower edge is.
    /// </remarks>
    private ManualPlot? ReadManualPlot(IrRect body)
    {
        if (_chart.PlotArea.Layout is not { } layout)
        {
            return null;
        }

        double w = Extent(layout.W, layout.WMode, layout.X);
        double h = Extent(layout.H, layout.HMode, layout.Y);
        if (w <= 0.0 || h <= 0.0)
        {
            Warn(ChartWarnings.ManualLayoutIgnored, []);
            Record(ChartConstruct.ManualLayout, FeatureStatus.Approximated, ManualLayoutDetail);
            return null;
        }

        w *= _frame.W;
        h *= _frame.H;
        (double x, double y) = OwnCorner(
            layout,
            (body.X + ((body.W - w) / 2.0), body.Y + ((body.H - h) / 2.0))).GetValueOrDefault();
        Record(ChartConstruct.ManualLayout, FeatureStatus.Rendered);
        return new ManualPlot(new IrRect(x, y, w, h), layout.Target != LayoutTarget.Inner);
    }

    /// <summary>A layout's width or height as a fraction of the chart — of mode <c>edge</c>, from its own start to the edge it states — or 0 for none.</summary>
    private static double Extent(double? stated, LayoutMode? mode, double? from) =>
        Fraction(stated) is { } size ? size - (mode == LayoutMode.Edge ? Fraction(from) ?? 0.0 : 0.0) : 0.0;

    /// <summary>A layout's number when it can be a place on or about a chart, and <see langword="null"/> for any other.</summary>
    private static double? Fraction(double? stated) =>
        stated is { } value && Math.Abs(value) <= ChartDefaults.LayoutReach ? value : null;

    /// <summary>
    /// The text and look of an axis's title, or of the label of its display units; <see langword="null"/>
    /// for one whose runs are all empty.
    /// </summary>
    /// <param name="stated">The element.</param>
    /// <param name="automatic">What Excel writes when it states no text.</param>
    /// <param name="drawnDeg">The turn it is drawn at, or <see langword="null"/> where Excel takes none from the file.</param>
    /// <remarks>
    /// §7's order: the runs' own properties, the element's <c>c:txPr</c>, the chart's, and then 10 pt bold
    /// in the theme's minor face. A title of several differently styled runs is drawn in its first run's
    /// look throughout, and said.
    /// </remarks>
    private AxisTitle? TitleOf(ChartTitle stated, string automatic, double? drawnDeg)
    {
        IReadOnlyList<ChartTextRun> runs = stated.Runs is { Count: > 0 } own
            ? own
            : [new ChartTextRun(automatic, null) { HasParagraphDefaults = true }];

        string text = string.Concat(runs.Select(static run => run.Text)).Replace('\n', ' ');
        if (text.Length == 0)
        {
            return null;
        }

        TextSegment look = TitleRunLook(runs[0], OverChart(stated.TxPr), ChartDefaults.TextSizePt);
        if (runs.Skip(1).Any(run => run.Props != runs[0].Props && run.Text.Trim().Length > 0))
        {
            Record(ChartConstruct.Title, FeatureStatus.Approximated, AxisTitleRunsDetail);
        }

        if (drawnDeg is { } turn)
        {
            ReportTurn(stated, turn);
        }

        return new AxisTitle(text, look.Font, look.SizePt, look.Color, _text.LineHeight(look.Font, look.SizePt), stated, look.Kerned);
    }

    // ---------------------------------------------------------- §5's labels ---

    /// <summary>
    /// §7: an element's own <c>c:txPr</c> over the chart's, attribute by attribute — an axis that states a
    /// size alone keeps the chart's face and colour (measured, FS-05 §7).
    /// </summary>
    private TextProps? OverChart(TextProps? own)
    {
        if (own is null || _chart.TxPr is not { } chart)
        {
            return own ?? _chart.TxPr;
        }

        return own with
        {
            Family = own.Family ?? chart.Family,
            SizePt = own.SizePt ?? chart.SizePt,
            Bold = own.Bold ?? chart.Bold,
            Italic = own.Italic ?? chart.Italic,
            Color = own.Color ?? chart.Color,
            Decorated = own.Decorated ?? chart.Decorated,
        };
    }

    /// <summary>
    /// The text one axis's labels are drawn in: its own <c>c:txPr</c>, the chart's, and §7's defaults.
    /// </summary>
    private AxisText LabelTextOf(ChartAxis? axis)
    {
        TextProps? props = OverChart(axis?.TxPr);
        FontKey font = _text.Key(props);
        double sizePt = ChartText.Size(props, ChartDefaults.TextSizePt);
        ChartLineMetrics line = _text.LabelLine(font);
        return new AxisText(
            font,
            sizePt,
            _text.Color(props),
            props?.RotationDeg,
            line.Ascent * sizePt,
            line.Descent * sizePt,
            line.Leading * sizePt)
        {
            FurtherPt = Math.Max(ChartDefaults.LeastLabelOffsetPt, (line.Ascent + line.Descent) * sizePt / 4.0)
                * ((Math.Clamp(axis?.LabelOffset ?? 100, 0, ChartDefaults.MaxLabelOffset) / 100.0) - 1.0),
        };
    }

    /// <summary>Whether an axis draws labels: it is there, not deleted, and its <c>c:tickLblPos</c> is not <c>none</c>.</summary>
    private static bool LabelsShown(ChartAxis? axis) =>
        axis is { Deleted: false } && axis.TickLabelPosition != TickLabelPosition.None;

    /// <summary>
    /// The turn a horizontal axis's labels are drawn at, in degrees clockwise: what their
    /// <c>a:bodyPr/@rot</c> states between −90 and 90, and level for anything else.
    /// </summary>
    /// <remarks>
    /// A value outside a quarter turn is "let the chart decide": Excel writes <c>-60000000</c> (−1000°) on
    /// every axis of a styled chart and draws it exactly as an axis that states nothing (measured, FS-05
    /// §10).
    /// </remarks>
    private static double LabelTurn(AxisText text) =>
        text.RotationDeg is { } rotation && Math.Abs(rotation) <= 90.0 ? rotation : 0.0;

    /// <summary>
    /// §5's answer to category labels that do not fit their slots, as Excel gives it.
    /// </summary>
    /// <param name="axis">The category axis.</param>
    /// <param name="text">Its labels' look.</param>
    /// <param name="categories">The labels.</param>
    /// <param name="slot">The room one category has along the axis.</param>
    /// <param name="width">How long the axis is.</param>
    /// <param name="body">What the chart has for the plot and its labels together.</param>
    /// <returns>Which labels are drawn, at what turn and over how many lines.</returns>
    /// <remarks>
    /// Measured over some sixty charts of 4 to 365 labels (FS-05 §5). Every n-th label is drawn, n the least for
    /// which n slots are enough for one of four ways, asked in this order: level on one line; level over as
    /// many lines as its words need, while those fit half of the chart's height; at 45°, when a line set
    /// slantwise fits; upright, when one set on end does. So years are thinned before they are set on end only
    /// where two slots hold one of them and one slot does not hold a line. A turned label longer than half of
    /// the chart's height leaves room for is cut with an ellipsis. A level label has the axis divided by how many
    /// are drawn, which is less than n slots where the last one drawn has fewer than n. A <c>c:tickLblSkip</c> is the
    /// file's and is kept: the same four are then asked once, of the labels that are drawn. So is a stated turn. A
    /// category that has no name takes no part: the axis is divided by the names there are, and one that is longer than
    /// its own slots goes on over those beside it.
    /// </remarks>
    private LabelFit FitLabels(ChartAxis axis, AxisText text, CategoryLabels categories, double slot, double width, IrRect body)
    {
        double line = text.LineHeightPt;
        double height = body.H;

        int? stated = axis.TickLabelSkip is { } skips ? Math.Max(1, skips) : null;
        if (slot <= 0.0)
        {
            return new LabelFit(stated ?? 1, 0.0, line, 1, 0.0);
        }

        categories = categories.Drawn(stated ?? 1);
        if (categories.AreEmpty)
        {
            return Bare(stated ?? 1);
        }

        // Names that are not there take no room: the axis is shared by those that are (measured).
        (int all, int there) = categories.Counted(stated ?? 1);
        bool gaps = there < all;
        double share = gaps ? slot * categories.Count / there : slot;

        // No label is asked for more than the chart could show of it. One with a line break is as wide as its widest line.
        bool broken = !categories.All(static label => !label.Contains('\n', StringComparison.Ordinal));
        double widest = WidestLine(categories);

        // A turn of nothing is a turn too: such names are never set aslant, and have lines and thin out instead (measured).
        bool flat = text.RotationDeg is { } turned && Math.Abs(turned) < 0.5;
        if (!flat && text.RotationDeg is { } rotation && Math.Abs(rotation) <= 90.0)
        {
            double needed = Math.Min(widest + ChartDefaults.CategoryLabelPadPt, line / Math.Abs(ChartMath.Sin(rotation)));
            return Turned(stated ?? (Math.Abs(rotation) < 90.0 ? AslantFor(needed) : SkipFor(needed)), rotation);
        }

        double word = categories.Widest(WidestWord);
        int most = Math.Max(1, (int)Math.Floor(ChartDefaults.CategoryLabelShare * height / line));
        double pieces = gaps ? categories.Widest(label => WidestWord(label.Replace("-", "- ", StringComparison.Ordinal))) : word;
        if (stated is { } skip)
        {
            // Names that fit neither on a line nor over several stay level all the same, whole and one over the other, as
            // long as no more than the slots behind the last one make up for it. With a turn of nothing they have five times
            // their step's room instead, and a word that is longer still is broken (measured).
            double spared = slot * categories.Count / Math.Clamp((categories.Count + 1L) / skip, 1, categories.Count);
            return widest - LabelSlack <= Room(skip) ? Level(skip)
                : word - LabelSlack <= Room(skip) && (flat || Holds(skip)) ? Wrapped(skip, Place(skip))
                : flat ? Wrapped(skip, ChartDefaults.LabelReachSlots * Room(skip), cut: true)
                : widest - LabelSlack <= spared ? Wrapped(skip, body.W + body.H)
                : Turned(skip, (gaps ? share : slot * skip) >= line * ChartDefaults.SlantedLineFactor ? -45.0 : -90.0);
        }

        int level = SkipFor(widest - LabelSlack);
        int words = SkipFor(word - LabelSlack);
        int onEnd = flat ? level : SkipFor(line);
        int least = Math.Min(level, onEnd);
        if (!flat && level > 1 && words == 1 && !Holds(1))
        {
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, LabelsTurnedDetail);
        }
        else if (words < level && words <= least)
        {
            // More room is fewer lines, never more: the least that brings them down to what the chart holds. An axis
            // of more labels than a page has points is asked once, not for every step on the way.
            int end = categories.Count > ChartDefaults.MaxLabelsSearched ? words + 1 : least + 1;
            int low = words;
            int high = end;
            while (low < high)
            {
                int middle = low + ((high - low) / 2);
                (low, high) = Holds(middle) ? (low, middle) : (middle + 1, high);
            }

            if (low < end && low < level)
            {
                return Wrapped(low, Place(low));
            }
        }

        if (level <= least)
        {
            // An axis with no room for two of them has the first that is there alone, cut to what the chart has; the only
            // one of an axis has the slots beside it all the same (measured).
            return level <= 1 || 2.0 * widest <= width ? Level(level)
                : gaps && there == 1 ? Level(1)
                : Alone();
        }

        return Turned(least, AslantFor(line * ChartDefaults.SlantedLineFactor) <= least ? -45.0 : -90.0);

        // The one that is left keeps the lines of its cell (measured).
        LabelFit Alone()
        {
            int first = categories.Ends(1).First;
            int lines = broken ? LinesOver(categories[first], body.W) : 1;
            return new LabelFit(Math.Max(1, categories.Count), 0.0, line + ((lines - 1) * text.PitchPt), lines, body.W) { From = first, Cut = gaps };
        }

        // The same of labels aslant, of which every second has its two slots where its share of the axis is less (measured).
        int AslantFor(double needs) => share < needs && 2.0 * share >= needs ? 2 : SkipFor(needs);

        // The least n of which no more are drawn than have that room beside each other; where not even one has it, more than there are.
        int SkipFor(double needs)
        {
            double beside = Math.Floor(slot * categories.Count / needs);
            return needs <= 0.0 || beside >= there ? 1
                : (int)Math.Min(beside >= 1.0 ? Math.Ceiling(there / beside) : Math.Ceiling(needs / slot), int.MaxValue - 2.0);
        }

        // What a level label has along the axis when every n-th is drawn.
        double Room(int every) => slot * categories.Count / (stated is null ? Math.Ceiling((double)there / every) : there);

        // What one is set in where some are missing: its own slots if every piece of it has room in them, a hyphen ending one,
        // else five times those (measured).
        double Place(int every)
        {
            double own = slot * categories.Count / Math.Ceiling((double)categories.Count / every);
            return !gaps ? Room(every) : pieces - LabelSlack <= own ? own : ChartDefaults.LabelReachSlots * own;
        }

        // Whether no label has more lines than the chart's height holds, with the room that every n-th has.
        bool Holds(int every) => categories.All(label => WordLines(label, text, Room(every) + LabelSlack, most + 1).Count <= most);

        int LinesOver(string label, double room, bool cut = false) => gaps || cut
            ? SideLines(label, text, new SideFit(1, cut ? ChartDefaults.MaxSideLabelLines : most, room + LabelSlack)).Count
            : WordLines(label, text, room + LabelSlack, most + 1).Count;

        LabelFit Level(int every) => broken || gaps ? Wrapped(every, Place(every)) : new(every, 0.0, line, 1, Room(every));

        LabelFit Wrapped(int every, double room, bool cut = false)
        {
            CategoryLabels drawn = categories.Drawn(every);
            int lines = (int)drawn.Widest(label => LinesOver(label, room, cut));
            return drawn.AreEmpty ? Bare(every) : new LabelFit(every, 0.0, line + ((lines - 1) * text.PitchPt), lines, room) { Cut = gaps || cut };
        }

        // Of names that are all empty, or that are passed by one and all, the gap under the axis is left, and no line (measured).
        LabelFit Bare(int every) => new(every, 0.0, 0.0, 1, slot);

        double WidestLine(CategoryLabels of) =>
            of.Widest(label => Paragraphs(label).Max(part => _text.MeasureUpTo(part, text.Font, text.SizePt, body.W + body.H)));

        double WidestWord(string label) => label
            .Split([' ', '\n'], ChartDefaults.MaxLabelWords + 1)
            .Take(ChartDefaults.MaxLabelWords)
            .Max(word => _text.MeasureUpTo(word, text.Font, text.SizePt, body.W));

        // Lines beside each other have room only on end, as many as one slot is wide, whatever the step: aslant a label with a
        // line break is cut at the first (measured). One that is cut is as long as what is left of it.
        LabelFit Turned(int every, double turn)
        {
            CategoryLabels drawn = categories.Drawn(every);
            if (drawn.AreEmpty)
            {
                return Bare(every);
            }

            int lines = broken && Math.Abs(turn) >= 90.0 ? (int)Math.Clamp(Math.Floor(slot / line), 1.0, ChartDefaults.MaxSideLabelLines) : 1;
            return TurnedFit(every, turn, lines, text, height, width, broken ? double.PositiveInfinity : WidestLine(drawn), drawn.Widest);
        }
    }

    /// <summary>A label's own lines: a line break in its cell begins a new one, whatever room there is (measured).</summary>
    private static IEnumerable<string> Paragraphs(string label) =>
        label.Split('\n', ChartDefaults.MaxLabelWords + 1).Take(ChartDefaults.MaxLabelWords);

    /// <summary>
    /// A label's lines where it has a width: at least one, which one of blanks alone leaves empty, and one more for a break at
    /// its very end, which leaves an empty line too (measured).
    /// </summary>
    /// <param name="label">The label.</param>
    /// <param name="text">Its look.</param>
    /// <param name="widthPt">How wide a line may be.</param>
    /// <param name="most">How many lines are asked for. What stands behind as many breaks is not read.</param>
    private IReadOnlyList<string> WordLines(string label, AxisText text, double widthPt, int most)
    {
        int end = -1;
        for (int left = most; left > 0; left--)
        {
            end = label.IndexOf('\n', end + 1);
            if (end < 0)
            {
                break;
            }
        }

        IReadOnlyList<string> lines = _text.Wrap(end < 0 ? label : label[..end], text.Font, text.SizePt, widthPt, most);
        return lines.Count == 0 ? [string.Empty]
            : label.EndsWith('\n') && lines.Count < most ? [.. lines, string.Empty]
            : lines;
    }

    /// <summary>
    /// Labels at a turn: how high they stand, and how long one may be before it is cut: to half of the chart's height, and so that
    /// its box, aslant, is no wider than the axis is long (measured).
    /// </summary>
    /// <param name="every">Which labels are drawn.</param>
    /// <param name="turn">Their turn.</param>
    /// <param name="lines">How many lines one with a line break has room for beside each other.</param>
    /// <param name="text">Their look.</param>
    /// <param name="height">What the chart has for the plot and its labels together.</param>
    /// <param name="length">How long the axis is.</param>
    /// <param name="widest">The widest of them.</param>
    /// <param name="widestOf">The widest of them by another measure.</param>
    private LabelFit TurnedFit(int every, double turn, int lines, AxisText text, double height, double length, double widest, Func<Func<string, double>, double> widestOf)
    {
        double line = text.LineHeightPt;
        double longest = turn == 0.0
            ? double.PositiveInfinity
            : ((ChartDefaults.CategoryLabelShare * height) - (line * ChartMath.Cos(turn))) / Math.Abs(ChartMath.Sin(turn));
        if (turn != 0.0 && Math.Abs(turn) < 90.0)
        {
            longest = Math.Min(longest, (length - (line * Math.Abs(ChartMath.Sin(turn)))) / ChartMath.Cos(turn));
        }

        var fit = new LabelFit(every, turn, line, lines, Math.Max(0.0, longest));
        double drawn = widest <= longest ? widest : widestOf(label => LinesOf(label, text, fit).Max(static line => line.WidthPt));
        return fit with { HeightPt = TurnedHeight(line, turn, drawn) };
    }

    /// <summary>
    /// §5.2 for a date axis: which dates it writes, and how. Both follow from how many labels have room beside each other:
    /// the step is the least that leaves no more than that, and then the labels are level where so many of the first one's
    /// words fit, over as many lines as that takes, else slanted or on end (measured on some thirteen hundred axes).
    /// </summary>
    /// <param name="axis">The axis.</param>
    /// <param name="text">Its labels' look.</param>
    /// <param name="dates">Its scale.</param>
    /// <param name="slots">Its slots, laid out at the plot's width.</param>
    /// <param name="body">What the chart has for the plot and its labels together.</param>
    private LabelFit FitDates(ChartAxis axis, AxisText text, DateAxis dates, CategorySlots slots, IrRect body)
    {
        double line = text.LineHeightPt;
        double pitch = slots.Width;
        double length = pitch * (slots.Boundaries - 1);
        string? code = axis.NumberFormat is { SourceLinked: false, FormatCode: { Length: > 0 } own } ? own : _dateFormat;
        double? turned = text.RotationDeg is { } rotation && Math.Abs(rotation) <= 90.0 ? rotation : null;
        string first = FormatNumber(dates.FirstDay, code);

        DateStep step;
        double? stated = axis.MajorUnit is { } unit && double.IsFinite(unit) && unit > 0.0 ? unit : null;
        if (stated is { } units)
        {
            step = dates.StepOf(units, axis.MajorTimeUnit);
        }
        else
        {
            // Days, months or years go by one date's label for every axis, and how many of them a label stands for by the first
            // one's (measured). On end and beside the plot a label counts a line a word for the first; for the second it
            // counts one, or on end as many as one day, month or year alone has room for.
            string sample = FormatNumber(dates.Sample, code);
            double onEnd = line * Words(sample).Length;
            TimeUnit kind = dates.UnitFor(Fit(slots.Transposed ? onEnd : turned switch
            {
                null or 0.0 => Word(sample),
                -90.0 or 90.0 => onEnd,
                { } turn => Across(turn, Measure(sample)),
            }));
            int count = dates.CountOf(kind);
            double needs = slots.Transposed ? line : turned switch
            {
                null => Math.Min(line, Measure(first)),
                0.0 => Word(first),
                -90.0 or 90.0 => Math.Clamp(line * Math.Floor(length / count / line), line, onEnd),
                { } turn => Across(turn, Measure(Words(first)[0])),
            };
            step = dates.StepFor(kind, Fit(ChartDefaults.DateLabelRoom * needs));
            if (!slots.Transposed && turned is { } slant && Math.Abs(slant) is > 0.0 and < 90.0)
            {
                // A slanted label needs no more than its line does, whatever its length.
                step = dates.Finer(step).Where(finer => HasLines(finer, count, slant)).Append(step).First();
            }
        }

        double wide = dates.Slots(step) * pitch;
        if (wide < 1.0)
        {
            // Two marks nearer than a point are one.
            step = step with { Count = (int)Math.Min(1_000_000.0, Math.Ceiling(step.Count / wide)) };
        }

        (int Slot, string? Label)[] marks =
        [
            .. dates.Marks(step, slots.Boundaries - 1)
                .Select(mark => (mark.Slot, mark.Slot < dates.Count ? FormatNumber(mark.Serial, code) : null)),
        ];
        string[] labels = [.. marks.Select(static mark => mark.Label).OfType<string>()];
        bool level = turned == 0.0 || (turned is null && labels.Length <= Fit(ChartDefaults.DateLabelRoom * Word(first)));
        LabelFit fit = (level ? Level() : null) ?? TurnedFit(
            1,
            turned ?? (Slanted() ? -45.0 : -90.0),
            1,
            text,
            body.H,
            double.PositiveInfinity,
            Widest(labels, text),
            measure => labels.Select(measure).DefaultIfEmpty(0.0).Max());
        return fit with { Marks = marks };

        // How many of that length there is room for, side by side.
        int Fit(double each) => (int)Math.Clamp(Math.Floor(length / Math.Max(each, LabelSlack)), 1.0, 1_000_000.0);

        // What a label takes of the axis at a turn, its box standing upright.
        double Across(double degrees, double width) => (width * ChartMath.Cos(degrees)) + (line * Math.Abs(ChartMath.Sin(degrees)));

        // Whether slanted labels at that step stand clear of each other's lines. Excel asks it in the step's own unit: one day
        // less than it has to have the room, or one month or year, or the step itself where the last one is whole but for one.
        bool HasLines(DateStep each, int units, double degrees)
        {
            int last = units - ((units - 1) / each.Count * each.Count);
            double needs = ChartDefaults.DateLabelRoom * line / Math.Abs(ChartMath.Sin(degrees));
            return needs * units <= (last >= each.Count - 1 ? each.Count : each.Count - 1.0) * length;
        }

        static string[] Words(string label) => label.Split(' ');

        double Word(string label) => Words(label).Max(Measure);

        double Measure(string label) => _text.Measure(label, text.Font, text.SizePt);

        // Every label over lines of its own, each as long as the axis divided by the number of labels: less than a step where
        // the last one stands for fewer days than the others. Where there is no room for so many of the widest word, Excel
        // sets none of them over lines, and prints them over each other.
        LabelFit? Level()
        {
            double room = length / Math.Max(1, labels.Length);
            int lines = slots.Transposed ? 1 : labels.Select(label => Over(label).Count).DefaultIfEmpty(1).Max();
            if (turned is null && lines * line > ChartDefaults.CategoryLabelShare * body.H && lines > 1)
            {
                return null;
            }

            if (lines > 1 && labels.Length > Fit(labels.Max(Word)))
            {
                Record(ChartConstruct.DateAxis, FeatureStatus.Approximated, DatesWrappedDetail);
            }

            return lines == 1 ? new LabelFit(1, 0.0, line, 1, body.W) : new LabelFit(1, 0.0, line + ((lines - 1) * text.PitchPt), lines, room);

            IReadOnlyList<string> Over(string label) => _text.Wrap(label, text.Font, text.SizePt, room + LabelSlack);
        }

        // At 45° the labels have their first word's box each, or their lines. A step the file states is asked for the lines by
        // how many labels it makes.
        bool Slanted() =>
            labels.Length <= Fit(ChartDefaults.DateLabelRoom * Across(45.0, Measure(Words(first)[0])))
            || (stated is null
                ? HasLines(step, dates.CountOf(step.Unit), 45.0)
                : labels.Length <= Fit(ChartDefaults.DateLabelRoom * ChartDefaults.SlantedLineFactor * line));
    }

    /// <summary>
    /// One label's lines, each with its width: as many as its axis's labels are set over and the chart is high, or one that is
    /// cut to its room.
    /// </summary>
    private List<(string Text, double WidthPt)> LinesOf(string label, AxisText text, LabelFit fit) => fit is { Lines: > 1, TurnDeg: 0.0, Cut: false }
        ? [.. WordLines(label, text, fit.RoomPt + LabelSlack, (int)Math.Clamp(Math.Ceiling(_frame.H / text.PitchPt), 1.0, ChartDefaults.MaxLabelWords)).Select(line => (line, _text.Measure(line, text.Font, text.SizePt)))]
        : SideLines(label, text, new SideFit(1, fit.Cut || label.Contains('\n', StringComparison.Ordinal) ? fit.Lines : 1, fit.RoomPt + LabelSlack));

    /// <summary>The number format of a date axis's own cells, or <see langword="null"/> for General.</summary>
    private string? _dateFormat;

    /// <summary>The detail dates carry that are set over lines where Excel prints them over each other.</summary>
    private const string DatesWrappedDetail =
        "In the face it is drawn in, a word of this axis's dates is longer than the dates are apart. Excel "
        + "prints such dates over each other, each on one line; they are set over several lines instead, so that "
        + "they can be read.";

    /// <summary>The detail labels that are turned where Excel does not turn them carry.</summary>
    private const string LabelsTurnedDetail =
        "This axis's categories need more lines than half of the chart's height holds. Excel then prints them "
        + "over each other; they are turned and cut instead, so that they can be read.";

    /// <summary>How much wider than its slot a level label may be before it counts as not fitting, in points.</summary>
    private const double LabelSlack = 0.05;

    /// <summary>The height a line of that length takes at a turn.</summary>
    private static double TurnedHeight(double lineHeight, double turn, double width) => turn == 0.0
        ? lineHeight
        : (width * Math.Abs(ChartMath.Sin(turn))) + (lineHeight * ChartMath.Cos(turn));

    /// <summary>
    /// How the categories of a <c>barDir="bar"</c> chart are set beside it: which are drawn, how wide a
    /// line may be and how many lines one has room for (§5, measured).
    /// </summary>
    /// <param name="plan">The category axis.</param>
    /// <param name="slot">The room one category has up the plot.</param>
    /// <param name="cap">The widest a line may be: half of what the chart's title, legend and axis title leave.</param>
    private static SideFit FitSideLabels(AxisPlan plan, double slot, double cap)
    {
        double line = plan.Text.LineHeightPt;
        int skip = Math.Max(
            1,
            plan.Axis.TickLabelSkip ?? (slot > 0.0 ? (int)Math.Min(int.MaxValue, Math.Ceiling(line / slot)) : 1));
        int lines = (int)Math.Clamp(Math.Floor(slot * skip / line), 1.0, ChartDefaults.MaxSideLabelLines);
        return new SideFit(skip, lines, Math.Max(0.0, cap));
    }

    /// <summary>
    /// One category beside a <c>barDir="bar"</c> chart as its lines: begun anew at every line break of its cell, wrapped at
    /// its words — inside one that is wider than a line — and cut with an ellipsis where it has more lines than its slot
    /// takes.
    /// </summary>
    /// <returns>
    /// The lines and how wide each counts. The ellipsis is not counted: Excel lets it stand in the gap
    /// between the label and the axis.
    /// </returns>
    private List<(string Text, double WidthPt)> SideLines(string label, AxisText text, SideFit fit)
    {
        // One line more than are drawn, which tells that the label is cut.
        List<string> lines = [];
        bool blankFits = Measured(" ") <= fit.CapPt;
        foreach (string part in Paragraphs(label))
        {
            if (lines.Count > fit.Lines)
            {
                break;
            }

            if (part.Length == 0 || Measured(part) <= fit.CapPt)
            {
                lines.Add(part);
                continue;
            }

            WrapInto(part);
        }

        if (lines.Count <= fit.Lines)
        {
            return [.. lines.Select(line => (line, Measured(line)))];
        }

        List<(string Text, double WidthPt)> drawn = [.. lines.Take(fit.Lines - 1).Select(line => (line, Measured(line)))];
        string last = lines[fit.Lines - 1];
        if (last.Length == 0)
        {
            // A blank is what is cut: Excel draws nothing for it, and no ellipsis either (measured).
            drawn.Add((last, 0.0));
            return drawn;
        }

        if (Measured(last + ChartDefaults.Ellipsis) > fit.CapPt)
        {
            // Back to the word before, and inside a word only when there is no word before.
            int kept = Longest(last, ChartDefaults.Ellipsis);
            int space = last.LastIndexOf(' ', Math.Min(kept, last.Length - 1));
            last = last[..(space > 0 ? space : kept)].TrimEnd();
        }

        drawn.Add((last + ChartDefaults.Ellipsis, Measured(last)));
        return drawn;

        void WrapInto(string part)
        {
            if (blankFits)
            {
                lines.AddRange(_text.Wrap(part, text.Font, text.SizePt, fit.CapPt, fit.Lines + 1, word => Longest(word, string.Empty)));
                return;
            }

            // Where not even a blank fits a line, every letter has its own, and so has the blank between two words (measured).
            int at = 0;
            int before = lines.Count;
            foreach (string line in _text.Wrap(part, text.Font, text.SizePt, fit.CapPt, fit.Lines + 1))
            {
                at = part.IndexOf(line, at, StringComparison.Ordinal) + line.Length;
                for (string rest = line; rest.Length > 0 && lines.Count <= fit.Lines;)
                {
                    int taken = Longest(rest, string.Empty);
                    lines.Add(rest[..taken]);
                    rest = rest[taken..];
                }

                if (lines.Count > fit.Lines)
                {
                    break;
                }

                if (at < part.Length && part[at] == ' ')
                {
                    lines.Add(string.Empty);
                }
            }

            // Blanks alone are a line without a letter, as they are where they fit.
            if (lines.Count == before)
            {
                lines.Add(string.Empty);
            }
        }

        double Measured(string part) => _text.MeasureUpTo(part, text.Font, text.SizePt, fit.CapPt);

        // The most characters that fit the cap with what follows them, and never none: doubled until they do not
        // fit, then halved, so that a label of thousands of letters is asked for the few that are drawn.
        int Longest(string part, string tail)
        {
            int low = Math.Min(1, part.Length);
            int high = 2;
            while (high < part.Length && Measured(part[..high] + tail) <= fit.CapPt)
            {
                low = high;
                high *= 2;
            }

            high = Math.Min(high, part.Length);
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (Measured(part[..middle] + tail) <= fit.CapPt)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return low < part.Length && char.IsLowSurrogate(part[low]) ? low + 1 : low;
        }
    }

    /// <summary>
    /// A vertical axis's label whose text states a turn: it is drawn level, and W4010 says so.
    /// </summary>
    private void ReportRotatedLabels(AxisText text, ChartConstruct construct)
    {
        if (LabelTurn(text) != 0.0)
        {
            Warn(ChartWarnings.RotatedTextApproximated, []);
            Record(construct, FeatureStatus.Approximated, RotatedTextDetail);
        }
    }

    /// <summary>
    /// One label under (or over) a horizontal axis at its turn, its near end on the tick and its box
    /// clear of the axis by §5's gap.
    /// </summary>
    /// <param name="label">The label.</param>
    /// <param name="text">Its look.</param>
    /// <param name="advance">Its width.</param>
    /// <param name="centre">Where along the axis it belongs.</param>
    /// <param name="edge">The axis, or the plot's edge, it stands beside.</param>
    /// <param name="above">Whether it stands over the axis rather than under it.</param>
    /// <param name="turn">The turn it is drawn at, in degrees clockwise.</param>
    /// <param name="construct">The axis's row, which owes the entry when the face has no outlines to turn.</param>
    private void DrawBesideLabel(
        string label,
        AxisText text,
        double advance,
        double centre,
        double edge,
        bool above,
        double turn,
        ChartConstruct construct)
    {
        double gap = above ? text.OverGapPt : text.UnderGapPt;
        if (turn != 0.0)
        {
            // A label turned to read upwards ends at its tick and one turned to read downwards starts
            // there; over the axis it is the other end that is near.
            double middle = (text.LineHeightPt / 2.0) - text.AscentPt;
            double half = text.LineHeightPt * ChartMath.Cos(turn) / 2.0;
            double near = turn < 0.0 != above ? advance : 0.0;
            double y = above ? edge - gap - half : edge + gap + half;
            if (_text.DrawTurned(label, text.Font, text.SizePt, text.Color, turn, (near, middle), (centre, y)) is { } ops)
            {
                _ops.AddRange(ops);
                ReportTurnedText();
                return;
            }

            Warn(ChartWarnings.RotatedTextApproximated, []);
            Record(construct, FeatureStatus.Approximated, RotatedTextDetail);
        }

        double top = above ? edge - gap - text.LineHeightPt : edge + gap;
        _ops.AddRange(_text.Draw(
            label,
            text.Font,
            text.SizePt,
            text.Color,
            centre - (advance / 2.0),
            top + text.AscentPt));
    }

    private bool _turnedTextReported;

    /// <summary>W4022, once per chart: the turned text is on the page and is not text any more.</summary>
    private void ReportTurnedText()
    {
        if (!_turnedTextReported)
        {
            _turnedTextReported = true;
            Warn(ChartWarnings.TurnedTextOutlined, []);
        }
    }

    // --------------------------------------------------------- §5's furniture ---

    /// <summary>The axes' numbers and names, which Excel paints over everything in the plot (measured, §4 step 7).</summary>
    private readonly List<IrOp> _axisLabels = [];

    /// <summary>The axes' titles and display units, which come after those.</summary>
    private readonly List<IrOp> _axisTitles = [];

    /// <summary>Takes what was painted since <paramref name="from"/> off the page, to be painted later.</summary>
    private void Keep(List<IrOp> later, int from)
    {
        later.AddRange(_ops.Skip(from));
        _ops.RemoveRange(from, _ops.Count - from);
    }

    /// <summary>Paints what the axes have kept until the series and their labels are down.</summary>
    private void PaintAxisWords()
    {
        foreach (List<IrOp> kept in new[] { _axisLabels, _axisTitles })
        {
            _ops.AddRange(kept);
            kept.Clear();
        }
    }

    /// <summary>§5's value axis: its line and its marks on the line, and for <see cref="PaintAxisWords"/> its labels and its titles.</summary>
    /// <param name="plotRect">§4 step 5's <c>rect_plot</c>.</param>
    /// <param name="horizontal">
    /// Whether the axis runs along the plot — a <c>barDir="bar"</c> chart's value axis, or a scatter's x
    /// axis — rather than up it.
    /// </param>
    /// <param name="plan">The axis, with one label per major tick.</param>
    /// <param name="scale">Its scale.</param>
    private void PaintValueAxis(IrRect plotRect, bool horizontal, AxisPlan plan, ValueScale scale)
    {
        ChartAxis axis = plan.Axis;
        string[] labels = plan.Labels;
        AxisText text = plan.Text;
        if (!horizontal && plan.Labelled)
        {
            ReportRotatedLabels(text, ChartConstruct.AxisValue);
        }

        double lineAt = LineAt(plotRect, horizontal, plan);
        if (!axis.Deleted && PaintAxisLine(plotRect, horizontal, axis, lineAt) is { } pen)
        {
            TickExtents major = Extents(axis.MajorTickMark, ChartDefaults.TickLengthPt);
            for (int index = 0; major.Drawn && index < scale.TickCount; index++)
            {
                AddMark(horizontal, ValuePosition(plotRect, horizontal, scale, scale.Tick(index)), lineAt, major, plan.Place.Far, pen);
            }

            TickExtents minor = Extents(axis.MinorTickMark, ChartDefaults.MinorTickLengthPt);
            foreach (double value in minor.Drawn ? MinorValues(axis, scale) : [])
            {
                AddMark(horizontal, ValuePosition(plotRect, horizontal, scale, value), lineAt, minor, plan.Place.Far, pen);
            }
        }

        double edge = LabelEdge(plotRect, horizontal, plan, lineAt);
        bool far = plan.Place.LabelsFar;
        double divisor = LabelDivisor(scale, axis);
        int from = _ops.Count;
        for (int index = 0; plan.Labelled && index < scale.TickCount && index < labels.Length; index++)
        {
            // A format's own colour is the label's, a red negative above all (measured).
            text = plan.Text with { Color = FormatColor(scale.Tick(index) / divisor, plan.Code) ?? plan.Text.Color };
            double at = ValuePosition(plotRect, horizontal, scale, scale.Tick(index));
            double advance = _text.Measure(labels[index], text.Font, text.SizePt);
            if (horizontal)
            {
                DrawBesideLabel(labels[index], text, advance, at, edge, far, LabelTurn(text), ChartConstruct.AxisValue);
            }
            else
            {
                // Right-aligned left of the axis and left-aligned right of it, clear by the labels' own size.
                _ops.AddRange(_text.Draw(
                    labels[index],
                    text.Font,
                    text.SizePt,
                    text.Color,
                    far ? edge + text.SideGapPt : edge - text.SideGapPt - advance,
                    at + text.DropPt));
            }
        }

        Keep(_axisLabels, from);
        PaintAxisTitle(plotRect, plan, horizontal);
        PaintUnits(plotRect, plan, horizontal);
        Keep(_axisTitles, from);
    }

    /// <summary>§5's category axis: its line at the place it crosses the value axis, its marks, and for later its labels and title.</summary>
    /// <remarks>
    /// Every position along the axis is <see cref="CategorySlots"/>'s, so a <c>c:orientation</c> of
    /// <c>maxMin</c> — §3's preamble: it "reverses that axis" — moves the marks and the labels with
    /// the slots the series are drawn in, and the first category's label stays under the first
    /// category's geometry.
    /// </remarks>
    private void PaintCategoryAxis(IrRect plotRect, CategorySlots slots, AxisPlan plan, CategoryLabels categories)
    {
        ChartAxis axis = plan.Axis;
        categories = plan.Names ?? categories;
        bool horizontal = !slots.Transposed;
        double lineAt = LineAt(plotRect, horizontal, plan);
        AxisPen? line = axis.Deleted ? null : PaintAxisLine(plotRect, horizontal, axis, lineAt);
        if (slots.Dates is not null)
        {
            PaintDates(plotRect, slots, plan, lineAt, line);
            int dated = _ops.Count;
            PaintAxisTitle(plotRect, plan, horizontal);
            Keep(_axisTitles, dated);
            return;
        }

        // The floor under both skips. §5's own formula already thins the labels of a dense axis, but
        // an explicit c:tickLblSkip or c:tickMarkSkip of 1 overrides it, and n is a count the file
        // DECLARES — so "one tick per slot boundary" over a declared two hundred million is two
        // hundred million line ops on a 288 pt axis. Two boundaries closer than a point are one
        // boundary, so the floor loses no visible mark; FS-05 OPEN-32(p) carries the silence.
        int floorSkip = BoundarySkip(slots);
        if (floorSkip > 1 && !axis.Deleted)
        {
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, DenseCategoryAxisDetail);
        }

        if (line is { } pen && categories.Count > 0)
        {
            // §5: "tick marks at slot boundaries (crossBetween=between)", which is n + 1 of them, and the
            // minor ones half-way between two.
            int markSkip = Math.Max(floorSkip, Math.Max(1, axis.TickMarkSkip ?? 1));
            TickExtents major = Extents(axis.MajorTickMark, ChartDefaults.TickLengthPt);
            for (long index = 0; major.Drawn && index < slots.Boundaries; index += markSkip)
            {
                AddMark(horizontal, slots.Boundary((int)index), lineAt, major, plan.Place.Far, pen);
            }

            TickExtents minor = Extents(axis.MinorTickMark, ChartDefaults.MinorTickLengthPt);
            for (long index = 0; minor.Drawn && index + markSkip < slots.Boundaries; index += markSkip)
            {
                AddMark(horizontal, slots.At((index + (markSkip / 2.0)) * slots.Width), lineAt, minor, plan.Place.Far, pen);
            }
        }

        int from = _ops.Count;
        if (plan.Labelled && categories.Count > 0)
        {
            ReportLevels(categories, ChartConstruct.AxisCategory);
            double edge = LabelEdge(plotRect, horizontal, plan, lineAt);
            if (horizontal)
            {
                PaintLabelsAlong(slots, plan, categories, edge, floorSkip);
            }
            else
            {
                PaintLabelsBeside(slots, plan, categories, edge, floorSkip);
            }

            PaintLevels(slots, plan, edge, line, floorSkip);
        }

        Keep(_axisLabels, from);
        PaintAxisTitle(plotRect, plan, horizontal);
        Keep(_axisTitles, from);
    }

    /// <summary>§5.2's marks and labels: a mark before every major date, and the date in the middle of its slot.</summary>
    /// <remarks>Beside horizontal bars a date is written on one line, whatever its axis states of a turn.</remarks>
    private void PaintDates(IrRect plotRect, CategorySlots slots, AxisPlan plan, double lineAt, AxisPen? line)
    {
        bool horizontal = !slots.Transposed;
        AxisText text = plan.Text;
        TickExtents major = Extents(plan.Axis.MajorTickMark, ChartDefaults.TickLengthPt);
        foreach ((int slot, _) in line is not null && major.Drawn ? plan.Fit.Marks : [])
        {
            AddMark(horizontal, slots.Boundary(slot), lineAt, major, plan.Place.Far, line!.Value);
        }

        double edge = LabelEdge(plotRect, horizontal, plan, lineAt);
        bool far = plan.Place.LabelsFar;
        int from = _ops.Count;
        foreach ((int slot, string? label) in plan.Labelled ? plan.Fit.Marks : [])
        {
            if (label is not { Length: > 0 })
            {
                continue;
            }

            double at = slots.At((slot + (slots.OnTicks ? 0.0 : 0.5)) * slots.Width);
            if (horizontal)
            {
                DrawLines(LinesOf(label, text, plan.Fit), text, at, edge, far, plan.Fit.TurnDeg, ChartConstruct.DateAxis);
            }
            else
            {
                (string shown, double width) = SideLines(label, text, new SideFit(1, 1, plotRect.W))[0];
                double left = far ? edge + text.SideGapPt : edge - text.SideGapPt - width;
                _ops.AddRange(_text.Draw(shown, text.Font, text.SizePt, text.Color, left, at + text.DropPt));
            }
        }

        Keep(_axisLabels, from);
    }

    /// <summary>The categories under the plot, or over it.</summary>
    private void PaintLabelsAlong(CategorySlots slots, AxisPlan plan, CategoryLabels categories, double edge, int floorSkip)
    {
        AxisText text = plan.Text;
        LabelFit fit = plan.Fit;
        bool far = plan.Place.LabelsFar;
        for (long index = fit.From; index < categories.Count; index += Math.Max(floorSkip, fit.Skip))
        {
            DrawLines(LinesOf(categories[(int)index], text, fit), text, slots.Centre((int)index), edge, far, fit.TurnDeg, ChartConstruct.AxisCategory);
        }
    }

    /// <summary>One label's lines under the plot, or over it — and beside each other, each in the middle of the widest, where they stand on end (measured).</summary>
    private void DrawLines(List<(string Text, double WidthPt)> lines, AxisText text, double x, double edge, bool far, double turn, ChartConstruct construct)
    {
        double widest = lines.Select(static line => line.WidthPt).DefaultIfEmpty(0.0).Max();
        for (int at = 0; at < lines.Count; at++)
        {
            if (lines[at].Text.Length == 0)
            {
                continue;
            }

            if (turn != 0.0)
            {
                double across = (at - ((lines.Count - 1) / 2.0)) * text.PitchPt;
                double along = (widest - lines[at].WidthPt) / 2.0;
                DrawBesideLabel(
                    lines[at].Text,
                    text,
                    lines[at].WidthPt,
                    turn < 0.0 ? x + across : x - across,
                    far ? edge - along : edge + along,
                    far,
                    turn,
                    construct);
                continue;
            }

            // Lines run downwards from the axis; over the axis the last of them is the near one.
            double shift = (far ? at - lines.Count + 1 : at) * text.PitchPt;
            DrawBesideLabel(lines[at].Text, text, lines[at].WidthPt, x, edge + shift, far, turn, construct);
        }
    }

    /// <summary>The categories beside a <c>barDir="bar"</c> plot: each a block of centred lines, the block at the axis.</summary>
    private void PaintLabelsBeside(CategorySlots slots, AxisPlan plan, CategoryLabels categories, double edge, int floorSkip)
    {
        AxisText text = plan.Text;
        ReportRotatedLabels(text, ChartConstruct.AxisCategory);
        for (long index = 0; index < categories.Count; index += Math.Max(floorSkip, _sideFit.Skip))
        {
            List<(string Text, double WidthPt)> lines = SideLines(categories[(int)index], text, _sideFit);
            double block = lines.Max(static line => line.WidthPt);
            double left = plan.Place.LabelsFar ? edge + text.SideGapPt : edge - text.SideGapPt - block;
            double first = slots.Centre((int)index) - ((lines.Count - 1) * text.PitchPt / 2.0);
            for (int at = 0; at < lines.Count; at++)
            {
                _ops.AddRange(_text.Draw(
                    lines[at].Text,
                    text.Font,
                    text.SizePt,
                    text.Color,
                    left + ((block - lines[at].WidthPt) / 2.0),
                    first + (at * text.PitchPt) + text.DropPt));
            }
        }
    }

    /// <summary>Where an axis's line is on the page: across the plot, or beside it beyond another axis's labels.</summary>
    private static double LineAt(IrRect plotRect, bool horizontal, AxisPlan plan)
    {
        AxisPlace place = plan.Place;
        double beyond = place.Outside && place.Far == place.LabelsFar && (place.Far ? place.At >= 1.0 : place.At <= 0.0) ? plan.OffsetPt : 0.0;
        return horizontal
            ? plotRect.Y + plotRect.H - (place.At * plotRect.H) + (place.Far ? -beyond : beyond)
            : plotRect.X + (place.At * plotRect.W) + (place.Far ? beyond : -beyond);
    }

    /// <summary>What an axis's labels stand beside: the plot's edge — or what already stands there — or the line inside it.</summary>
    private static double LabelEdge(IrRect plotRect, bool horizontal, AxisPlan plan, double lineAt) => !plan.Place.Outside
        ? lineAt
        : horizontal
            ? (plan.Place.LabelsFar ? plotRect.Y - plan.OffsetPt : plotRect.Y + plotRect.H + plan.OffsetPt)
            : (plan.Place.LabelsFar ? plotRect.X + plotRect.W + plan.OffsetPt : plotRect.X - plan.OffsetPt);

    /// <summary>An axis's line, and the pen its marks take from it — <see langword="null"/> for no line, and then no marks either.</summary>
    private AxisPen? PaintAxisLine(IrRect plotRect, bool horizontal, ChartAxis axis, double lineAt)
    {
        if (axis.Line is { NoLine: true })
        {
            return null;
        }

        uint color = LineColorOf(axis.Line, LineColor, ChartConstruct.SeriesColors).Value;
        double width = Width(axis.Line?.WidthPt, LineWidthPt);
        var pen = new AxisPen(color, width, DashOf(axis.Line?.Dash, width));
        _ops.Add(horizontal
            ? new IrLineOp(plotRect.X, lineAt, plotRect.X + plotRect.W, lineAt, pen.Color, pen.WidthPt, pen.Dash)
            : new IrLineOp(lineAt, plotRect.Y, lineAt, plotRect.Y + plotRect.H, pen.Color, pen.WidthPt, pen.Dash));
        return pen;
    }

    /// <summary>One mark across an axis line: outward is towards the side the axis's title is on.</summary>
    private void AddMark(bool horizontal, double at, double lineAt, TickExtents mark, bool far, AxisPen pen)
    {
        // Down is outward under a horizontal axis, left beside a vertical one; at the far end it is the
        // other way.
        double outward = horizontal != far ? mark.OutwardPt : -mark.OutwardPt;
        double inward = horizontal != far ? -mark.InwardPt : mark.InwardPt;
        double low = lineAt + Math.Min(outward, inward);
        double high = lineAt + Math.Max(outward, inward);
        _ops.Add(horizontal
            ? new IrLineOp(at, low, at, high, pen.Color, pen.WidthPt, pen.Dash)
            : new IrLineOp(low, at, high, at, pen.Color, pen.WidthPt, pen.Dash));
    }

    /// <summary>§5's tick-mark tokens, as lengths outward from and inward past the axis line.</summary>
    /// <remarks>
    /// <c>cross</c> is the same length on both sides. A token outside §5's vocabulary reads as it too, the
    /// way <see cref="PlanLegend"/> reads an unknown <c>c:legendPos</c> (FS-05 Open 16(b)); an absent element
    /// has been answered by <see cref="ChartUnstated"/>.
    /// </remarks>
    private static TickExtents Extents(TickMark? mark, double length) => mark switch
    {
        TickMark.None => default,
        TickMark.Inside => new TickExtents(0.0, length),
        TickMark.Outside => new TickExtents(length, 0.0),
        _ => new TickExtents(length, length),
    };

    private bool _minorTooFine;

    /// <summary>
    /// The values a value axis's minor marks and gridlines stand at: every <c>c:minorUnit</c>, or every fifth
    /// of the major unit, except where a major one is.
    /// </summary>
    private List<double> MinorValues(ChartAxis axis, ValueScale scale)
    {
        double unit = axis.MinorUnit is { } stated && double.IsFinite(stated) && stated > 0.0
            ? stated
            : (scale.UnitBeforeThinning ?? scale.Unit) / ChartDefaults.MinorPerMajor;
        double count = Math.Floor(((scale.Max - scale.Min) / unit) + 1e-9);
        if (!double.IsFinite(count) || count > DrawableTicks)
        {
            if (!_minorTooFine)
            {
                _minorTooFine = true;
                Warn(ChartWarnings.MinorGridlinesNotRendered, []);
                Record(ChartConstruct.AxisValue, FeatureStatus.Approximated, MinorUnitTooFineDetail);
            }

            return [];
        }

        var values = new List<double>();
        for (int index = 1; index <= count; index++)
        {
            double value = scale.Min + (index * unit);
            double majors = (value - scale.Min) / scale.Unit;
            if (Math.Abs(majors - Math.Round(majors)) > 1e-6)
            {
                values.Add(value);
            }
        }

        return values;
    }

    // --------------------------------------------------------------- titles ---

    /// <summary>§4 step 4's axis title: centred along the plot, level under or over it or turned to read upwards beside it.</summary>
    private void PaintAxisTitle(IrRect plotRect, AxisPlan plan, bool horizontal)
    {
        if (plan.Title is { } title)
        {
            double length = _text.Measure(title.Text, title.Font, title.SizePt, title.Kerned);
            double start = horizontal
                ? plotRect.X + ((plotRect.W - length) / 2.0)
                : plotRect.Y + ((plotRect.H - length) / 2.0);
            PaintAxisText(title, start, plan.TitlePt, length, horizontal);
        }
    }

    /// <summary>
    /// The label of an axis's display units: beside the axis's upper end, or under its right one.
    /// </summary>
    private void PaintUnits(IrRect plotRect, AxisPlan plan, bool horizontal)
    {
        if (plan.Units is { } units)
        {
            double length = _text.Measure(units.Text, units.Font, units.SizePt, units.Kerned);
            double start = horizontal
                ? plotRect.X + plotRect.W - ChartDefaults.TitleBoxPadPt - length
                : plotRect.Y + ChartDefaults.TitleBoxPadPt;
            PaintAxisText(units, start, plan.UnitsPt, length, horizontal);
        }
    }

    /// <summary>One axis title in its box: where the layout puts it, or where its own does.</summary>
    /// <param name="title">The title.</param>
    /// <param name="start">Where its line starts along the axis: its left, or its upper end once turned.</param>
    /// <param name="across">The top of its line box, or its left once turned.</param>
    /// <param name="length">How long the line is.</param>
    /// <param name="horizontal">Whether its axis runs along the plot.</param>
    private void PaintAxisText(AxisTitle title, double start, double across, double length, bool horizontal)
    {
        (double w, double h) = horizontal ? (length, title.LineHeightPt) : (title.LineHeightPt, length);
        (double padX, double padY) = horizontal
            ? (ChartDefaults.TitleBoxPadPt, ChartDefaults.TitleBoxRisePt)
            : (ChartDefaults.TitleBoxRisePt, ChartDefaults.TitleBoxPadPt);
        IrRect text = PaintTitleBox(title.Stated, horizontal ? new IrRect(start, across, w, h) : new IrRect(across, start, w, h), padX, padY);
        if (horizontal)
        {
            _ops.AddRange(_text.Draw(
                title.Text,
                title.Font,
                title.SizePt,
                title.Color,
                text.X,
                _text.BaselineFromTop(title.Font, title.SizePt, text.Y),
                title.Kerned));
        }
        else
        {
            PaintTurnedTitle(title, text.X, text.Y + (length / 2.0), length);
        }
    }

    /// <summary>
    /// A title's box (§4.5): moved where its own layout puts it, with the fill and the border it states.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="text">Where the automatic layout has its text.</param>
    /// <param name="padX">What the box adds to the text at each side.</param>
    /// <param name="padY">The same over and under it.</param>
    /// <returns>Where the text goes.</returns>
    private IrRect PaintTitleBox(ChartTitle title, IrRect text, double padX, double padY)
    {
        if (OwnCorner(title.Layout, (text.X - padX, text.Y - padY)) is { } corner)
        {
            text = text with { X = corner.X + padX, Y = corner.Y + padY };
        }

        PaintBox(new IrRect(text.X - padX, text.Y - padY, text.W + (2.0 * padX), text.H + (2.0 * padY)), title.Fill, title.Line);
        return text;
    }

    /// <summary>
    /// §4.5: the corner a title's or a legend's own <c>c:manualLayout</c> puts it at, in sheet points, or
    /// <see langword="null"/> when it has none: a fraction of the chart from its left or its top, or — where
    /// the mode is not <c>edge</c> — from where the automatic layout has it (measured).
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="automatic">Where the automatic layout has the corner.</param>
    private (double X, double Y)? OwnCorner(ManualLayout? layout, (double X, double Y) automatic)
    {
        if (layout is null)
        {
            return null;
        }

        return (
            At(layout.X, layout.XMode, _frame.X, _frame.W, automatic.X),
            At(layout.Y, layout.YMode, _frame.Y, _frame.H, automatic.Y));

        static double At(double? stated, LayoutMode? mode, double edge, double extent, double automatic) =>
            Fraction(stated) is { } fraction
                ? (mode == LayoutMode.Edge ? edge : automatic) + (fraction * extent)
                : automatic;
    }

    /// <summary>A title turned a quarter anticlockwise, so that it reads upwards, about its own middle.</summary>
    private void PaintTurnedTitle(AxisTitle title, double left, double middle, double length)
    {
        double rise = _text.Rise(title.Font, title.SizePt);
        IReadOnlyList<IrOp>? turned = _text.DrawTurned(
            title.Text,
            title.Font,
            title.SizePt,
            title.Color,
            -90.0,
            (length / 2.0, 0.0),
            (left + rise, middle),
            title.Kerned);
        if (turned is not null)
        {
            _ops.AddRange(turned);
            ReportTurnedText();
            return;
        }

        // A face with no outlines to turn: §10's upright glyph stack, which is a deviation and says so.
        Warn(ChartWarnings.RotatedTextApproximated, []);
        Record(ChartConstruct.Title, FeatureStatus.Approximated, RotatedTextDetail);

        (IReadOnlyList<IrOp> ops, _) = _text.DrawVertical(
            title.Text,
            title.Font,
            title.SizePt,
            title.Color,
            left + (title.LineHeightPt / 2.0),
            middle - (StackHeight(title.Text, title.SizePt) / 2.0));

        _ops.AddRange(ops);
    }

    /// <summary>The height §10's stack will take, for centring it before it is shaped.</summary>
    /// <remarks>
    /// One pitch per code point rather than per grapheme cluster, which over-estimates a string
    /// carrying combining marks and is used only to centre the stack in a band it already fits. The
    /// drawn baselines are the shaper's own clusters.
    /// </remarks>
    private static double StackHeight(string text, double sizePt)
    {
        int clusters = 0;
        for (int index = 0; index < text.Length; index++)
        {
            if (!char.IsLowSurrogate(text[index]))
            {
                clusters++;
            }
        }

        return clusters * ChartDefaults.VerticalStackPitchFactor * sizePt;
    }
}

/// <summary>Where one axis stands on the axis it crosses, and which side of the plot its own things are on (FS-05 §5).</summary>
/// <param name="At">Where its line is, from the plot's left or bottom (0) to its right or top (1).</param>
/// <param name="Far">Whether the axis's own side, where its title stands, is right of the plot or over it.</param>
/// <param name="LabelsFar">The same for its labels, which <c>c:tickLblPos</c> can send to the other side.</param>
/// <param name="Outside">Whether the labels stand beside the plot; otherwise beside a line inside it, and take no room.</param>
internal readonly record struct AxisPlace(double At, bool Far, bool LabelsFar, bool Outside);

/// <summary>One axis with everything the layout decided about it.</summary>
/// <param name="Axis">The axis.</param>
/// <param name="Place">Where it and its labels stand.</param>
/// <param name="Text">Its labels' look.</param>
/// <param name="Title">Its title, or <see langword="null"/>.</param>
/// <param name="Units">The label of its display units, or <see langword="null"/>.</param>
internal sealed record AxisPlan(ChartAxis Axis, AxisPlace Place, AxisText Text, AxisTitle? Title, AxisTitle? Units)
{
    /// <summary>Whether the axis draws labels.</summary>
    internal bool Labelled => !Nameless && Axis is { Deleted: false, TickLabelPosition: not TickLabelPosition.None };

    /// <summary>Whether it is a radar's axis of categories of which the file names none: it keeps no room for names (measured).</summary>
    internal bool Nameless { get; init; }

    /// <summary>What the lines of its title and of its units take, without the gaps about them.</summary>
    internal double TitleLinesPt =>
        (Title is { Overlay: false } title ? title.LineHeightPt : 0.0) + (Units is { Overlay: false } units ? units.LineHeightPt : 0.0);

    /// <summary>
    /// The same axis where it stands on the one it crosses, with the side of the plot its own things are on (§5).
    /// </summary>
    /// <param name="at">Where it crosses the other, from the plot's left or bottom (0) to its right or top (1).</param>
    /// <param name="reversed">Whether the axis it crosses runs backwards.</param>
    internal AxisPlan At(double at, bool reversed)
    {
        bool far = reversed != (Axis is { CrossesAt: null, Crosses: AxisCrossing.Maximum });
        return this with
        {
            Place = Axis.TickLabelPosition switch
            {
                TickLabelPosition.Low => new AxisPlace(at, far, LabelsFar: reversed, Outside: true),
                TickLabelPosition.High => new AxisPlace(at, far, LabelsFar: !reversed, Outside: true),
                _ => new AxisPlace(at, far, LabelsFar: far, Outside: far ? at >= 1.0 : at <= 0.0),
            },
        };
    }

    /// <summary>A value axis's labels, one a major tick; none on an axis of categories, whose labels are the chart's.</summary>
    internal string[] Labels { get; set; } = [];

    /// <summary>The numbers at a value axis's two ends in the axis's own format, whatever its display unit makes of them.</summary>
    internal (string Low, string High) Ends { get; set; } = (string.Empty, string.Empty);

    /// <summary>The number format they are written in, or <see langword="null"/> for General.</summary>
    internal string? Code { get; set; }

    /// <summary>What an axis of categories calls them in a number format of its own, or <see langword="null"/> for what the chart does.</summary>
    internal CategoryLabels? Names { get; set; }

    /// <summary>How an axis of categories along the plot sets their labels — decided with their band.</summary>
    internal LabelFit Fit { get; set; } = new(1, 0.0, 0.0, 1, 0.0);

    /// <summary>The names round the categories' that the axis writes in rows of their own (§5.3).</summary>
    internal CategoryLevels Levels { get; set; } = CategoryLevels.None;

    /// <summary>Those rows as they are laid out, the categories' own first; none where there is one level.</summary>
    internal IReadOnlyList<LevelRow> Rows { get; set; } = [];

    /// <summary>How far from the plot's edge the axis stands where another one is beside it already, in points.</summary>
    internal double OffsetPt { get; set; }

    /// <summary>The top of the title's line box, or its left when the axis runs up the plot.</summary>
    internal double TitlePt { get; set; }

    /// <summary>The same for the label of the display units.</summary>
    internal double UnitsPt { get; set; }
}

/// <summary>How far one tick mark reaches from its axis's line, in points.</summary>
/// <param name="OutwardPt">Away from the plot.</param>
/// <param name="InwardPt">Into it.</param>
internal readonly record struct TickExtents(double OutwardPt, double InwardPt)
{
    /// <summary>Whether there is a mark at all.</summary>
    internal bool Drawn => OutwardPt > 0.0 || InwardPt > 0.0;
}

/// <summary>What an axis's line and its marks are drawn with.</summary>
/// <param name="Color">The colour.</param>
/// <param name="WidthPt">The width, in points.</param>
/// <param name="Dash">The dash pattern, in points, or <see langword="null"/>.</param>
internal readonly record struct AxisPen(uint Color, double WidthPt, IReadOnlyList<double>? Dash);

/// <summary>The plot rectangle a <c>c:manualLayout</c> states (§4.5).</summary>
/// <param name="Rect">The rectangle, in sheet points.</param>
/// <param name="Outer">Whether the axis labels are inside it.</param>
internal readonly record struct ManualPlot(IrRect Rect, bool Outer);

/// <summary>One axis title's text and the look §7 gives it.</summary>
/// <param name="Text">The title's text.</param>
/// <param name="Font">The font.</param>
/// <param name="SizePt">Its size, in points.</param>
/// <param name="Color">Its colour.</param>
/// <param name="LineHeightPt">The font's line height at that size.</param>
/// <param name="Stated">The element: its own layout, its box's fill and border.</param>
/// <param name="Kerned">What <see cref="ChartText.Kerned"/> says of it.</param>
internal readonly record struct AxisTitle(
    string Text,
    FontKey Font,
    double SizePt,
    Rgba Color,
    double LineHeightPt,
    ChartTitle Stated,
    bool? Kerned)
{
    /// <summary>Whether it is laid over the plot and keeps no room.</summary>
    internal bool Overlay => Stated.Overlay;
}

/// <summary>How a horizontal category axis's labels are drawn when they do not all fit level.</summary>
/// <param name="Skip">Every how many-th label is drawn.</param>
/// <param name="TurnDeg">Their turn, in degrees clockwise; 0 for level.</param>
/// <param name="HeightPt">The height the tallest takes under the axis.</param>
/// <param name="Lines">The most lines one wraps to.</param>
/// <param name="RoomPt">What a line of a label may be long: the room it has along the axis when level, and what the chart's height leaves it when turned.</param>
internal sealed record LabelFit(int Skip, double TurnDeg, double HeightPt, int Lines, double RoomPt)
{
    /// <summary>A date axis's major marks: the slot each stands before, and what is written there — nothing past the last slot.</summary>
    internal IReadOnlyList<(int Slot, string? Label)> Marks { get; init; } = [];

    /// <summary>The slot of the first label that is drawn: another than the first where that has no name and one is drawn alone.</summary>
    internal int From { get; init; }

    /// <summary>Whether a label of more lines than that is cut with an ellipsis, and a word longer than a line broken.</summary>
    internal bool Cut { get; init; }
}

/// <summary>How the categories beside a <c>barDir="bar"</c> plot are set.</summary>
/// <param name="Skip">Every how many-th label is drawn.</param>
/// <param name="Lines">How many lines one may take.</param>
/// <param name="CapPt">How wide a line may be.</param>
internal readonly record struct SideFit(int Skip, int Lines, double CapPt);

/// <summary>The text one axis draws its labels in.</summary>
/// <param name="Font">The face.</param>
/// <param name="SizePt">The size, in points.</param>
/// <param name="Color">The colour.</param>
/// <param name="RotationDeg">The <c>a:bodyPr/@rot</c> the properties state, in degrees, or <see langword="null"/>.</param>
/// <param name="AscentPt">The font's ascent at that size.</param>
/// <param name="DescentPt">Its descent.</param>
/// <param name="GapPt">Its line gap, which stands between two lines of one label and nowhere else.</param>
/// <remarks>
/// The distances are measured at three sizes in Calibri, Arial, Times New Roman and Verdana; what they have in common is
/// a third of the ascent.
/// </remarks>
internal readonly record struct AxisText(FontKey Font, double SizePt, Rgba Color, double? RotationDeg, double AscentPt, double DescentPt, double GapPt)
{
    /// <summary>How much further from the axis than usual the labels stand, by its <c>c:lblOffset</c>; less than 0 is nearer.</summary>
    internal double FurtherPt { get; init; }

    /// <summary>One line: the ascent and the descent.</summary>
    internal double LineHeightPt => AscentPt + DescentPt;

    /// <summary>From one line of a label to its next.</summary>
    internal double PitchPt => LineHeightPt + GapPt;

    /// <summary>§5's gap between a vertical axis and its labels.</summary>
    internal double SideGapPt => (LineHeightPt / 2.0) + (AscentPt / 3.0) + FurtherPt;

    /// <summary>§5's gap between a horizontal axis and the line box of the labels under it.</summary>
    internal double UnderGapPt => (2.0 * AscentPt / 3.0) + FurtherPt;

    /// <summary>The same over the axis, where the labels stand a little further off.</summary>
    internal double OverGapPt => UnderGapPt + (LeadingPt / 2.0);

    /// <summary>From the middle of a label beside its tick down to its baseline: a little less than half a line would give.</summary>
    internal double DropPt => ((AscentPt - DescentPt) / 2.0) - (ChartDefaults.LabelRiseShare * LeadingPt);

    /// <summary>What a line is higher than the text's size.</summary>
    internal double LeadingPt => Math.Max(0.0, LineHeightPt - SizePt);
}
