using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §3.8 for one chart: the radar, whose categories stand round a centre and whose value axis runs from there to each
/// of them.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it shares and what it does not.</b> The series are §3.2's lines and §3.4's areas, the scale is §5's, the title
/// and the legend §4's. The plot is a square round the centre; what its labels leave of the room decides how large it is,
/// and there is no axis beside or under it.
/// </para>
/// <para>
/// <b>Whose lines these are.</b> The rings are the value axis's gridlines, drawn as polygons. The spokes are the value
/// axis's own line, once for every category — not the category axis's, whose line, marks and crossing nothing draws
/// (measured): what that axis's gridlines decide is only whether the spokes are there where the value axis states no line.
/// </para>
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The chart-type element this file draws.</summary>
    private const string RadarElement = "radarChart";

    /// <summary>The detail a radar with more rings or marks than can be told apart carries.</summary>
    private const string DenseRadarDetail =
        "This radar has so many categories and so many lines round its centre that the corners of its gridlines and the "
        + "marks on its spokes lie closer than a page shows, so every n-th corner and every n-th spoke's marks are drawn.";

    /// <summary>
    /// §3.8's pipeline over the part's radars.
    /// </summary>
    private ChartPlan BuildRadar()
    {
        // Radars on one pair of axes share its scale; those on a second pair have their own, round the same centre.
        List<List<PlannedPlot>> pairs = [];
        foreach (ChartPlot plot in _chart.PlotArea.Plots)
        {
            if (plot.Element is not RadarElement)
            {
                ReportOmittedPlot(plot);
                continue;
            }

            var planned = new PlannedPlot(plot, plot.RadarStyle == RadarStyle.Filled ? PlotFamily.Area : PlotFamily.Line);
            if (pairs.Find(pair => SameAxisPair(plot, pair[0].Plot)) is { } own)
            {
                own.Add(planned);
            }
            else if (pairs.Count < 2)
            {
                pairs.Add([planned]);
            }
            else
            {
                LeaveOut(plot, SecondaryGroupDetail);
                _undrawnPair = true;
                continue;
            }

            Record(ChartConstruct.Radar, FeatureStatus.Rendered);
        }

        ReportLook();
        List<AxisGroup> groups = ReadRadars(pairs, out CategoryLabels categories);
        IrRect inner = PaintFrameAndInner();
        inner = ReserveTitle(inner);
        LegendPlan? legend = PlanLegend(inner, SeriesItems(groups, categories, inner));
        if (groups.Any(static group => group.All.Any()))
        {
            PaintRadars(groups, categories, legend?.Remaining ?? inner);
        }

        PaintTitle(inner);
        PaintLegend(legend);
        PaintButtons();
        return Finished();
    }

    /// <summary>The axes, the series and the categories of each pair; a date axis is one of categories here (measured).</summary>
    private List<AxisGroup> ReadRadars(List<List<PlannedPlot>> pairs, out CategoryLabels categories)
    {
        List<PlotGroup> plots = [.. pairs.Select(static pair => new PlotGroup(pair, Transposed: false))];
        List<ChartAxes> axes = [.. plots.Select(ResolveAxes)];
        List<ChartAxis?> drawn = [.. axes.SelectMany(static pair => new[] { pair.Value, pair.Category })];
        ReportSecondaryGroup(drawn);
        RecordAxisFurniture(drawn);
        ChartSeries[] standing = [.. plots.SelectMany(static group => group.Members).SelectMany(static member => member.Plot.Series)];
        (int count, bool clamped) = PlottedData.CategoryCount(standing);
        if (clamped)
        {
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, CategoryCountClampedDetail);
        }

        var groups = new List<AxisGroup>(plots.Count);
        for (int at = 0; at < plots.Count; at++)
        {
            groups.Add(new AxisGroup(plots[at], axes[at], ReadSeries(plots[at], count))
            {
                Radar = true,
                Value = PlanAxis(axes[at].Value, upright: true, round: true),
                Category = PlanAxis(axes[at].Category, upright: true),
            });
        }

        string? own = axes[0].Category is { NumberFormat: { SourceLinked: false, FormatCode: { Length: > 0 } stated } } ? stated : null;
        CategoryLabels names = categories = CategoryLabels.Of(standing, count, (value, code) => FormatNumber(value, own ?? code)).InFull();
        groups.ForEach(group => group.Category = group.Category is { } plan ? plan with { Nameless = names.AreEmpty } : null);
        return groups;
    }

    /// <summary>§3.8's geometry and §4 step 7's paint order: the plot area, the rings, the fills, the spokes, the lines, the labels.</summary>
    private void PaintRadars(List<AxisGroup> groups, CategoryLabels categories, IrRect body)
    {
        ManualPlot? manual = ReadManualPlot(body);
        IrRect room = manual?.Rect ?? body;
        ScaleAxes(groups, room);
        LayOutOnce(groups);
        foreach (AxisGroup group in groups)
        {
            if (group.Value is { } plan)
            {
                string? code = ValueFormatCode(group);
                Number(plan, code, group.Scale, group.Axes.Value);
                plan.Labels = Shown(plan.Labels, code, group.Scale, group.Axes.Value);
            }
        }

        if (manual is null)
        {
            // The labels of the display units stand at the left, and the plot is centred in what they leave (measured).
            double taken = groups.Sum(group => UnitsRoom(group.Value));
            room = new IrRect(room.X + taken, room.Y, Math.Max(0.0, room.W - taken), room.H);
        }

        double across = Math.Min(room.W, room.H);
        int every = BoundarySkip(Math.PI * across, categories.Count);
        if (every > 1)
        {
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, DenseCategoryAxisDetail);
        }

        // Where there is no room at all, no name is set for it: a million of them would take minutes.
        double radius = across > 0.0 ? RadiusOf(groups, categories, room, manual, every) : 0.0;
        if (!(radius > 0.0))
        {
            Record(ChartConstruct.Radar, FeatureStatus.Approximated, NoPlotRoomDetail);
            ReportNoPlotRoom();
            return;
        }

        var wheel = new RadarWheel(room.X + (room.W / 2.0), room.Y + (room.H / 2.0), radius, categories.Count, every)
        {
            Backwards = groups[0].Axes.Category?.Scaling.MaxMin == true,
        };
        foreach (AxisGroup group in groups)
        {
            // A second pair whose categories are deleted closes one category early, so that its last stands on its first
            // (measured on four, six, eight and twelve).
            group.Wheel = ReferenceEquals(group, groups[0]) ? wheel : wheel with
            {
                Backwards = group.Axes.Category?.Scaling.MaxMin == true,
                Turn = group.Axes.Category is { Deleted: false } ? wheel.Count : Math.Max(1, wheel.Count - 1),
            };
        }

        PaintPlotFill(wheel.Square);
        PaintPlotBorder(wheel.Square);
        groups.ForEach(PaintRings);
        var fills = new List<IrOp>();
        foreach ((AxisGroup group, PlotSeries plot) in OnRadar(groups, PlotFamily.Area))
        {
            FillRadar(group, plot, fills);
        }

        Clipped(wheel.Square, fills);
        groups.ForEach(PaintSpokes);
        var bare = new List<IrOp>();
        foreach ((AxisGroup group, PlotSeries plot) in OnRadar(groups, PlotFamily.Line))
        {
            StrokeRadar(group, plot, bare);
        }

        _ops.AddRange(bare);

        groups.ForEach(group => PaintRadarLabels(group, categories));
        groups.ForEach(PaintRadarNumbers);
        if (groups.Any(static group => group.RoundNames.Count > 0))
        {
            ReportLevels(categories, ChartConstruct.AxisCategory);
        }

        groups.ForEach(PaintRadarNames);
        PaintRadarUnits(groups);

        static IEnumerable<(AxisGroup Group, PlotSeries Plot)> OnRadar(List<AxisGroup> groups, PlotFamily family) =>
            groups.SelectMany(static group => group.Series.Select(plot => (group, plot))).Where(one => one.plot.Plot.Family == family);
    }

    /// <summary>
    /// How many parts a radar's value axis is cut into at most: as many as nine tenths of half the room have lines of its
    /// numbers, whatever the names leave of that room (measured on seven hundred and seventy radars).
    /// </summary>
    private (int Most, double Digits) DivisionsRound(IrRect room, AxisPlan? value)
    {
        double reach = ChartDefaults.RadarPartsShare * ((Math.Min(room.W, room.H) / 2.0) + ChartDefaults.RadarPartsRisePt);
        double fits = Math.Floor(reach / (value?.Text ?? LabelTextOf(null)).LineHeightPt);
        return (double.IsFinite(fits) ? (int)Math.Clamp(fits, 1.0, ChartDefaults.MaxDivisions) : ChartDefaults.MaxDivisions, double.PositiveInfinity);
    }

    /// <summary>
    /// The categories' names in the lines they are drawn in: each as wide as a quarter of the room (measured).
    /// </summary>
    /// <param name="text">How they are set.</param>
    /// <param name="categories">The names.</param>
    /// <param name="most">The most lines of one.</param>
    /// <param name="capPt">The widest a line may be.</param>
    /// <param name="every">Every how many-th is named.</param>
    private List<(int Slot, List<(string Text, double WidthPt)> Lines)> NamesRound(AxisText text, CategoryLabels categories, int most, double capPt, int every)
    {
        var fit = new SideFit(1, most, capPt);
        var names = new List<(int, List<(string, double)>)>();
        for (int slot = 0; slot < categories.Count; slot += every)
        {
            names.Add((slot, SideLines(categories[slot], text, fit)));
        }

        return names;
    }

    /// <summary>
    /// How far the spokes reach: half of the room less what the names take — over and under the plot the lines of the
    /// tallest, beside it the widest (measured on two hundred radars). The names are set on the way, because the radius that
    /// their height leaves decides in how many lines each is drawn: as many as its neighbour leaves it.
    /// </summary>
    private double RadiusOf(List<AxisGroup> groups, CategoryLabels categories, IrRect room, ManualPlot? manual, int every)
    {
        bool inner = manual is { Outer: false };
        double pad = manual is null ? 0.0 : ChartDefaults.RadarOuterPadPt;
        double tall = 0.0;
        foreach (AxisGroup group in groups)
        {
            if (group.Category is not { } plan || (!plan.Labelled && tall == 0.0))
            {
                continue;
            }

            tall += plan.Text.AscentPt / 3.0;
            if (plan.Labelled)
            {
                tall += (LinesKept(plan, categories, room, every) * plan.Text.LineHeightPt)
                    + (ReferenceEquals(group, groups[0]) ? 0.0 : ChartDefaults.RadarSecondNamesPt);
            }
        }

        double half = Math.Min(room.W, room.H) / 2.0;
        double radius = inner ? half
            : tall == 0.0 ? half - ChartDefaults.RadarTrimPt
            : (room.H / 2.0) - tall + ChartDefaults.RadarLabelRisePt - pad;
        double widest = 0.0;
        foreach (AxisGroup group in groups)
        {
            if (group.Category is not { Labelled: true } plan || categories.Count == 0)
            {
                continue;
            }

            double rise = 2.0 * ChartDefaults.RadarNameRise * radius * HalfStep(plan, categories);
            int most = (int)Math.Clamp(Math.Floor(rise / plan.Text.LineHeightPt), 1.0, ChartDefaults.MaxSideLabelLines);
            group.RoundNames = NamesRound(
                plan.Text,
                categories,
                most,
                room.W * ChartDefaults.RadarLabelShare,
                EveryName(plan, categories, every));
            widest = Math.Max(widest, group.RoundNames.Max(static name => name.Lines.Max(static line => line.WidthPt)));
        }

        return inner || widest == 0.0 ? radius : Math.Min(radius, (room.W / 2.0) - widest - ChartDefaults.RadarTrimPt - pad);
    }

    /// <summary>Every how many-th category has its name or its spoke: as often as the axis says, and no nearer than they can be told apart.</summary>
    /// <param name="stated">The axis's <c>c:tickLblSkip</c> or <c>c:tickMarkSkip</c>.</param>
    /// <param name="every">Every how many of them one is drawn at all.</param>
    /// <param name="count">How many categories there are.</param>
    private static int Every(int? stated, int every, int count) => Math.Clamp(stated ?? 1, every, Math.Max(every, count));

    /// <summary>
    /// Every how many-th category is named: as the axis says, and where it says nothing as many as leave a hundred names or
    /// fewer, whatever room there is (measured on seventy-six radars).
    /// </summary>
    private static int EveryName(AxisPlan plan, CategoryLabels categories, int every) => Every(
        plan.Axis.TickLabelSkip ?? (int)Math.Ceiling((double)categories.Named / ChartDefaults.MostRadarNames),
        every,
        categories.Count);

    /// <summary>
    /// Every how many-th category takes part where something is drawn on each of them for a number of values. Lines along
    /// the radius times spokes round the rim are a product of two counts that the file states without paying for them, so it
    /// is the product that is held, before any of it is made.
    /// </summary>
    /// <param name="wheel">The categories.</param>
    /// <param name="every">Every how many-th would be drawn.</param>
    /// <param name="values">For how many values.</param>
    private int EveryFor(RadarWheel wheel, int every, int values)
    {
        int most = Math.Max(ChartDefaults.LeastRadarCorners, ChartDefaults.MostRadarParts / Math.Max(1, values));
        if (wheel.Count / every <= most)
        {
            return every;
        }

        Record(ChartConstruct.AxisValue, FeatureStatus.Approximated, DenseRadarDetail);
        return (int)Math.Ceiling((double)wheel.Count / most);
    }

    /// <summary>
    /// Half of how far two named neighbours are apart on a circle of the radius 1: where the axis names every n-th category,
    /// those (measured).
    /// </summary>
    private static double HalfStep(AxisPlan plan, CategoryLabels categories) =>
        ChartMath.Sin(Math.Min(90.0, ChartMath.FullTurnDegrees / 2.0 * EveryName(plan, categories, 1) / categories.Count));

    /// <summary>
    /// For how many lines of a name room is kept over and under the plot. They are not the lines that are drawn: a name may
    /// be as wide here as two neighbours are apart, and where a word of one or the lines of one are too much for that, several
    /// times as wide, with the words broken that are wider still (measured).
    /// </summary>
    private int LinesKept(AxisPlan plan, CategoryLabels categories, IrRect room, int every)
    {
        AxisText text = plan.Text;
        int step = EveryName(plan, categories, every);
        int most = (int)Math.Clamp(Math.Floor(room.H * ChartDefaults.RadarLabelShare / text.LineHeightPt), 1.0, ChartDefaults.MaxSideLabelLines);
        double apart = 2.0 * ChartDefaults.RadarNameCircle * room.W * HalfStep(plan, categories);
        if (Tallest(apart) is { } whole)
        {
            return whole;
        }

        var fit = new SideFit(1, most, Math.Min(ChartDefaults.RadarNameSlant * room.W, ChartDefaults.RadarNameReach * apart));
        int broken = 1;
        for (int slot = 0; slot < categories.Count && broken < most; slot += step)
        {
            broken = Math.Max(broken, SideLines(categories[slot], text, fit).Count);
        }

        return broken;

        int? Tallest(double width)
        {
            int lines = 1;
            for (int slot = 0; slot < categories.Count; slot += step)
            {
                string name = categories[slot];
                if (name.Length == 0)
                {
                    continue;
                }

                IReadOnlyList<string> own = WordLines(name, text, width, most + 1);
                if (own.Count > most || own.Any(line => _text.Measure(line, text.Font, text.SizePt) > width))
                {
                    return null;
                }

                lines = Math.Max(lines, own.Count);
            }

            return lines;
        }
    }

    /// <summary>The value axis's gridlines: one polygon for every unit, through the spokes.</summary>
    private void PaintRings(AxisGroup group)
    {
        RadarWheel wheel = group.Wheel;
        ValueScale scale = group.Gridlines ?? group.Scale;
        if (group.Axes.Value is not { } axis || wheel.Count == 0)
        {
            return;
        }

        double[] major = [.. Enumerable.Range(0, scale.TickCount).Select(scale.Tick)];
        if (axis is { MinorGridlines: true, MinorGridlineLine: not { NoLine: true } })
        {
            // They stand at the major units too, which shows where those have none of their own (measured).
            Rings([.. MinorValues(axis, scale), .. axis.MajorGridlines ? [] : major], axis.MinorGridlineLine, MinorLineColor);
        }

        if (axis is { MajorGridlines: true, MajorGridlineLine: not { NoLine: true } })
        {
            Rings(major, axis.MajorGridlineLine, LineColor);
        }

        void Rings(double[] values, LineStyle? line, Rgba unstated)
        {
            int every = EveryFor(wheel, wheel.Every, values.Length);
            foreach (double value in values)
            {
                Ring(value, every, line, unstated);
            }
        }

        void Ring(double value, int every, LineStyle? line, Rgba unstated)
        {
            double at = scale.Position(value);
            if (!(at > 0.0))
            {
                return;
            }

            var path = new List<IrPathSeg>();
            for (int slot = 0; slot < wheel.Count; slot += every)
            {
                (double x, double y) = wheel.At(slot, at);
                path.Add(new IrPathSeg(path.Count == 0 ? 'M' : 'L', [x, y]));
            }

            if (path.Count < 2)
            {
                return;
            }

            path.Add(new IrPathSeg('Z', []));
            double width = Width(line?.WidthPt, LineWidthPt);
            _ops.Add(new IrStrokePathOp(path, LineColorOf(line, unstated, ChartConstruct.Gridlines).Value, width, DashOf(line?.Dash, width)));
        }
    }

    /// <summary>The value axis's line on every category, and its marks where no ring shows the same.</summary>
    private void PaintSpokes(AxisGroup group)
    {
        RadarWheel wheel = group.Wheel;
        if (group.Axes.Value is not { Deleted: false, Line: not { NoLine: true } } axis)
        {
            return;
        }

        uint color = LineColorOf(axis.Line, LineColor, ChartConstruct.SeriesColors).Value;
        double width = Width(axis.Line?.WidthPt, LineWidthPt);
        double[]? dash = DashOf(axis.Line?.Dash, width);
        bool spokes = axis.Line is not null || group.Axes.Category?.MajorGridlines == true;
        int every = Every(group.Axes.Category?.TickMarkSkip, wheel.Every, wheel.Count);
        for (int slot = 0; spokes && slot < wheel.Count; slot += every)
        {
            (double x, double y) = wheel.At(slot, 1.0);
            _ops.Add(new IrLineOp(wheel.X, wheel.Y, x, y, color, width, dash));
        }

        // A ring shows the same, and a second pair without its categories has none (measured).
        if (axis.MajorGridlines || wheel.Turn != wheel.Count)
        {
            return;
        }

        Marks(Extents(axis.MajorTickMark, ChartDefaults.TickLengthPt), [.. Enumerable.Range(0, group.Scale.TickCount).Select(group.Scale.Tick)]);
        TickExtents minor = Extents(axis.MinorTickMark, ChartDefaults.MinorTickLengthPt);
        Marks(minor, minor.Drawn ? MinorValues(axis, group.Scale) : []);

        // Outward is the side the numbers stand on, which goes round with the spoke.
        void Marks(TickExtents mark, List<double> values)
        {
            int marked = mark.Drawn ? EveryFor(wheel, every, values.Count) : 1;
            foreach (double at in mark.Drawn ? values.Select(group.Scale.Position).Where(static at => at > 0.0) : [])
            {
                for (int slot = 0; slot < wheel.Count; slot += marked)
                {
                    (double x, double y) = wheel.At(slot, at);
                    (double right, double down) = (-ChartMath.Cos(wheel.Angle(slot)), -ChartMath.Sin(wheel.Angle(slot)));
                    _ops.Add(new IrLineOp(
                        x + (mark.OutwardPt * right),
                        y + (mark.OutwardPt * down),
                        x - (mark.InwardPt * right),
                        y - (mark.InwardPt * down),
                        color,
                        width,
                        dash));
                }
            }
        }
    }

    /// <summary>The value axis's numbers, left of the first spoke.</summary>
    private void PaintRadarNumbers(AxisGroup group)
    {
        RadarWheel wheel = group.Wheel;
        if (group.Value is not { Labelled: true } plan)
        {
            return;
        }

        ReportRotatedLabels(plan.Text, ChartConstruct.AxisValue);
        double divisor = LabelDivisor(group.Scale, plan.Axis);
        double edge = wheel.X - (ChartDefaults.RadarNumberGapDigits * _text.Measure("0", plan.Text.Font, plan.Text.SizePt));
        for (int index = 0; index < group.Scale.TickCount && index < plan.Labels.Length; index++)
        {
            double value = group.Scale.Tick(index);
            _ops.AddRange(_text.Draw(
                plan.Labels[index],
                plan.Text.Font,
                plan.Text.SizePt,
                FormatColor(value / divisor, plan.Code) ?? plan.Text.Color,
                edge - _text.Measure(plan.Labels[index], plan.Text.Font, plan.Text.SizePt),
                wheel.Y - (group.Scale.Position(value) * wheel.Radius) + ((plan.Text.AscentPt - plan.Text.DescentPt) / 2.0)));
        }
    }

    /// <summary>What the label of a value axis's display units takes at the left of a radar.</summary>
    private double UnitsRoom(AxisPlan? plan) => plan?.Units is { Overlay: false } units
        ? _text.Measure(units.Text, units.Font, units.SizePt, units.Kerned) + (4.0 * ChartDefaults.TitleBoxPadPt)
        : 0.0;

    /// <summary>
    /// The labels of the display units: level, at the upper left of the plot, and clear of it by as much as its numbers
    /// would take there — which stand on the first spoke (measured).
    /// </summary>
    private void PaintRadarUnits(List<AxisGroup> groups)
    {
        IrRect square = groups[0].Wheel.Square;
        double right = square.X;
        foreach (AxisGroup group in groups)
        {
            if (group.Value is not { Units: { } units } plan)
            {
                continue;
            }

            double numbers = plan.Labelled
                ? Widest(plan.Labels, plan.Text)
                    + (ChartDefaults.RadarNumberGapDigits * _text.Measure("0", plan.Text.Font, plan.Text.SizePt))
                    + ChartDefaults.RadarUnitsGapPt
                : 0.0;
            double length = _text.Measure(units.Text, units.Font, units.SizePt, units.Kerned);
            double start = right - ChartDefaults.TitleBoxPadPt - numbers - length;
            PaintAxisText(units, start, square.Y + ChartDefaults.TitleBoxRisePt, length, horizontal: true);
            right = start - ChartDefaults.TitleBoxPadPt;
        }
    }

    /// <summary>The names round the plot: over and under it on their spoke, and beside it from there outwards.</summary>
    private void PaintRadarNames(AxisGroup group)
    {
        if (group.Category is not { } plan || group.RoundNames.Count == 0)
        {
            return;
        }

        AxisText text = plan.Text;
        RadarWheel wheel = group.Wheel;
        ReportRotatedLabels(text, ChartConstruct.AxisCategory);
        foreach ((int slot, List<(string Text, double WidthPt)> lines) in group.RoundNames)
        {
            (double x, double y) = wheel.At(slot, ChartDefaults.RadarLabelReach);
            bool top = slot == 0;
            bool foot = 2 * slot == wheel.Turn;
            double widest = lines.Max(static line => line.WidthPt);
            double middle = top || foot ? x : x < wheel.X ? x - (widest / 2.0) : x + (widest / 2.0);
            double rest = (lines.Count - 1) * text.PitchPt;
            double baseline = y + (top ? -text.DescentPt - (text.LeadingPt / 2.0) - rest
                : foot ? text.AscentPt
                : text.DropPt - (rest / 2.0));
            foreach ((string line, double width) in lines)
            {
                _ops.AddRange(_text.Draw(line, text.Font, text.SizePt, text.Color, middle - (width / 2.0), baseline));
                baseline += text.PitchPt;
            }
        }
    }

    /// <summary>
    /// What a series puts on a radar's axis. Under <c>gap</c> a filled one draws its blanks, but they count there as zeros
    /// only where the first series has not one number (measured).
    /// </summary>
    private IEnumerable<double> OnRadarAxis(SeriesValues drawn, bool isFirst) =>
        Blanks == DisplayBlanks.Gap && !(isFirst && drawn.Points.Count == 0) ? drawn.Points.Select(static point => point.Value) : drawn.Plotted;

    /// <summary>
    /// A filled radar's series: the polygon through its points, in which a blank is a zero, or under <c>gap</c> stands where
    /// the axis begins, and under <c>span</c> is skipped.
    /// </summary>
    private void FillRadar(AxisGroup group, PlotSeries plot, List<IrOp> body)
    {
        RadarWheel wheel = group.Wheel;
        foreach (PlottedSeries one in plot.Series.Where(static one => one.HasCache))
        {
            var path = new List<IrPathSeg>();
            foreach ((int slot, double value, bool blank) in RadarPoints(one.Drawn, wheel))
            {
                // Where the axis begins is the centre; on a reversed one it is the rim, and there the first spoke's (measured).
                (double x, double y) = blank && Blanks == DisplayBlanks.Gap
                    ? wheel.At(0, group.Scale.Position(group.Scale.Min))
                    : wheel.At(slot, Held(group.Scale, value));
                path.Add(new IrPathSeg(path.Count == 0 ? 'M' : 'L', [x, y]));
            }

            if (path.Count < 2)
            {
                continue;
            }

            path.Add(new IrPathSeg('Z', []));
            if (!one.NoFill)
            {
                // How Excel lays a gradient, a pattern or a picture here is not measured: one colour, and the report says so.
                body.Add(new IrFillPathOp(path, one.Color.Value, IrFillRule.Nonzero));
                if (one.RichFill is { } rich)
                {
                    Simplified(rich);
                }
            }

            if (one.Outline is { } outline)
            {
                body.Add(Outlined(path, outline, one.Color));
            }
        }
    }

    /// <summary>A radar's lines: from point to point round the centre and back to the first, with their markers.</summary>
    /// <param name="group">Its axes.</param>
    /// <param name="plot">The series.</param>
    /// <param name="bare">Takes the markers of series without a line, which Excel paints after those with one (measured).</param>
    /// <remarks>
    /// Where blanks are gaps the line is broken at each, the way back to the first point included. Where they are spanned
    /// it runs over those between two points and those after the last one, and not over those before the first: a radar
    /// whose first category is blank stays open (measured). <c>#N/A</c> between two points is no blank, and passed over.
    /// </remarks>
    private void StrokeRadar(AxisGroup group, PlotSeries plot, List<IrOp> bare)
    {
        RadarWheel wheel = group.Wheel;
        foreach (PlottedSeries one in plot.Series)
        {
            if (!one.HasCache || one.Line is not { } look)
            {
                continue;
            }

            (int Slot, double Value, bool Zero)[] points = [.. RadarPoints(one.Drawn, wheel)];
            bool span = Blanks == DisplayBlanks.Span;
            List<List<LineVertex>> runs = [];
            foreach ((int slot, double value, _) in points)
            {
                (double x, double y) = wheel.At(slot, Held(group.Scale, value));
                if (runs.Count == 0 || !(span || one.Drawn.BlanksAreZero || one.Drawn.Passed.Fill(runs[^1][^1].Point, slot)))
                {
                    runs.Add([]);
                }

                runs[^1].Add(new LineVertex(slot, x, y));
            }

            if (points.Length > 2 && points[0].Slot == 0 && one.Drawn.BlanksAreZero && one.Drawn.Passed.Has(wheel.Count - 1))
            {
                // The line does not go to a last point of #N/A, and yet comes back from there, as from a zero (measured).
                (double x, double y) = wheel.At(wheel.Count - 1, Held(group.Scale, 0.0));
                runs.Add([new LineVertex(wheel.Count - 1, x, y), runs[0][0]]);
            }
            else if (points.Length > 2 && points[0].Slot == 0 && (span || one.Drawn.BlanksAreZero || points[^1].Slot == wheel.Count - 1))
            {
                runs[^1].Add(runs[0][0]);
            }

            var strokes = new List<IrOp>();
            runs.ForEach(run => StrokeRun(run, look with { Smooth = false }, strokes));
            Clipped(wheel.Square, strokes);
            int from = _ops.Count;
            foreach ((int slot, double value, _) in look.HasMarkers ? points : [])
            {
                (double x, double y) = wheel.At(slot, Held(group.Scale, value));
                PaintMarker(wheel.Square, look.At(slot).Marker, x, y);
            }

            if (look.Stroke is null)
            {
                Keep(bare, from);
            }
        }
    }

    /// <summary>Each point's label: its middle a fifth of the radius farther out than the point.</summary>
    private void PaintRadarLabels(AxisGroup group, CategoryLabels categories)
    {
        RadarWheel wheel = group.Wheel;
        foreach ((PlotSeries plot, PlottedSeries one) in group.Series.SelectMany(static plot => plot.Series.Select(one => (plot, one))))
        {
            if (!one.HasCache || LabelsOf(plot.Plot.Plot, one) is not { } labels)
            {
                continue;
            }

            labels.Unit = LabelDivisor(group.Scale, group.Axes.Value);
            labels.Every = wheel.Every;
            if (labels.Every > 1)
            {
                ReportLabels(DenseLabelsDetail);
            }

            foreach ((int slot, double value, _) in RadarPoints(one.Drawn, wheel))
            {
                double at = Held(group.Scale, value);
                (double x, double y) = wheel.At(slot, at);
                if ((_chart.LabelsOverMax || IsOn(wheel.Square, x, y))
                    && labels.At(slot) is { } spec
                    && BoxOf(spec, labels, slot, categories[slot], value, share: null) is { } box)
                {
                    PlaceOf(spec, "outEnd", ["outEnd"]);
                    IrRect drawn = PaintLabel(spec, box, wheel.At(slot, at + ChartDefaults.RadarLabelStep), _ => (x, y));
                    if (Led(labels, spec))
                    {
                        PaintLeader(labels.Stated.LeaderLine, drawn, (x, y));
                    }
                }
            }
        }
    }

    /// <summary>A series' points round the wheel: the stated ones, and the blanks where they count as zero.</summary>
    private static IEnumerable<(int Slot, double Value, bool Zero)> RadarPoints(SeriesValues drawn, RadarWheel wheel) =>
        MarkerPoints(drawn, drawn.SlotCount, wheel.Every);

    /// <summary>Where a value stands between the centre and the rim, held where no page could show the difference.</summary>
    private double Held(ValueScale scale, double value)
    {
        double at = scale.Position(value);
        double held = double.IsNaN(at) ? 0.0 : Math.Clamp(at, -ChartDefaults.LineVertexReach, ChartDefaults.LineVertexReach);
        if (held != at)
        {
            Record(ChartConstruct.Radar, FeatureStatus.Approximated, VertexClampedDetail);
        }

        return held;
    }
}

/// <summary>Where the categories of a radar stand.</summary>
/// <param name="X">The centre's x.</param>
/// <param name="Y">The centre's y.</param>
/// <param name="Radius">How far the spokes reach.</param>
/// <param name="Count">How many categories there are.</param>
/// <param name="Every">Every how many of them one is drawn where more stand on the rim than it has points of length.</param>
internal readonly record struct RadarWheel(double X, double Y, double Radius, int Count, int Every)
{
    /// <summary>Whether the categories go round against the clock, which an axis in reverse order makes them do.</summary>
    internal bool Backwards { get; init; }

    /// <summary>How many categories' room makes a full turn.</summary>
    internal int Turn { get; init; } = Count;

    /// <summary>The square round the rim, which is the plot area.</summary>
    internal IrRect Square => new(X - Radius, Y - Radius, 2.0 * Radius, 2.0 * Radius);

    /// <summary>The direction of a category, in degrees clockwise from 12 o'clock.</summary>
    internal double Angle(int slot) => (Backwards ? -1.0 : 1.0) * slot * ChartMath.FullTurnDegrees / Turn;

    /// <summary>The place at a fraction of the radius on a category's spoke; a negative one is on the other side of the centre.</summary>
    internal (double X, double Y) At(int slot, double fraction) => PieGeometry.Point(X, Y, fraction * Radius, Angle(slot));
}
