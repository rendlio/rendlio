using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// §4.8's data labels: what each says, how its box is set, and where that stands beside its bar, its point, its
/// area or its slice.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every number is Excel's own</b>, read off the boxes it drew round the labels of some hundred and fifty charts whose
/// labels have a fill and an edge (FS-05 §4.8): so a label is placed as a box — its text and a margin — and the text
/// follows from the box, and not the other way about.
/// </para>
/// <para>
/// <b>Labels are painted last</b>, over the axes, the lines and the markers, series by series; and one that would
/// leave the chart is moved back inside. Two that meet are drawn over each other (measured).
/// </para>
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    private readonly Dictionary<DataRef, string> _linkedTexts = new(ReferenceEqualityComparer.Instance);

    /// <summary>The detail a best-fit label outside its slice carries — Open 17.</summary>
    private const string BestFitOutsideDetail =
        "A pie's label does not fit into its slice, so it stands outside at the slice's middle. Excel then also "
        + "moves such labels apart, by no rule found; here they may stand on each other.";

    /// <summary>The detail a best-fit label inside its slice carries — Open 17.</summary>
    private const string BestFitDetail =
        "A pie's label that is placed by best fit stands on its slice's middle line. Excel moves a wide one off "
        + "it by some points, by no rule found.";

    /// <summary>The detail a stated place that this family has not carries.</summary>
    private const string LabelPlaceDetail =
        "A data label states a place that has no meaning for this family of chart; it stands where the family's "
        + "labels stand by themselves.";

    /// <summary>The detail a label of a shape that is not drawn carries.</summary>
    private const string LabelShapeDetail =
        "A data label's box has a shape that is not drawn; it is drawn as a rectangle.";

    /// <summary>The detail a label whose letters stand upright under each other carries.</summary>
    private const string LabelDirectionDetail =
        "A data label sets its letters upright under each other, or turns further than a quarter; it is drawn "
        + "without that.";

    /// <summary>The detail labels carry that show cells of which the file holds no copy.</summary>
    private const string NoCopyDetail =
        "A data label takes its text from cells, and the chart holds no copy of what they show; the label is drawn "
        + "without it.";

    /// <summary>The detail a label of several lines carries that is turned by less than a quarter.</summary>
    private const string SlantedLinesDetail =
        "A data label that is turned by less than a quarter has more than one line; Excel breaks such a text sooner and "
        + "cuts it off sooner, by no rule found.";

    /// <summary>The detail the labels of points that stand closer than a point of length carry.</summary>
    private const string DenseLabelsDetail =
        "This chart has more points or slices than points of length to set them on, and only one of those closer "
        + "to each other than that has its data label: two such labels are one.";

    // ---------------------------------------------------------- what they say ---

    /// <summary>The labels one series asks for, or <see langword="null"/> when it asks for none.</summary>
    private SeriesLabels? LabelsOf(ChartPlot plot, PlottedSeries one)
    {
        DataLabels? stated = one.Stated?.Labels ?? plot.Labels;
        if (stated is not { Requested: true })
        {
            return null;
        }

        Record(ChartConstruct.DataLabels, FeatureStatus.Rendered);
        if (_isBlackAndWhite)
        {
            int index = IsRound(plot) || plot.Element is FlatPieElement ? 0 : one.Index;
            DataLabels boxed = ChartBlackAndWhite.Boxed(stated, index, ChartBlackAndWhite.IsStyled(_chart));
            if (ChartBlackAndWhite.IsPattern(index)
                && (boxed.Fill != stated.Fill
                    || boxed.Points.Zip(stated.Points).Any(static pair => pair.First.Labels.Fill != pair.Second.Labels.Fill)))
            {
                Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, BlackPatternDetail);
            }

            stated = boxed;
        }

        var labels = new SeriesLabels(stated, one);
        if (labels.LacksCopy)
        {
            ReportLabels(NoCopyDetail);
        }

        return labels;
    }

    /// <summary>
    /// How a label's text is turned: by its <c>@rot</c>, and a quarter further where it runs down or up the page —
    /// letters of our alphabet do so in Excel's East Asian directions too (measured).
    /// </summary>
    private double LabelTurn(LabelSpec spec, TextProps? props, List<TextSegment> segments)
    {
        double turn = spec.Body?.TurnDeg ?? props?.RotationDeg ?? 0.0;
        turn = Math.Abs(turn) <= 90.0 ? turn : 0.0;
        string? way = spec.Body?.Vertical;
        double all = turn + way switch
        {
            "vert" or "eaVert" or "mongolianVert" => 90.0,
            "vert270" => -90.0,
            _ => 0.0,
        };
        bool upright = way is "wordArtVert" or "wordArtVertRtl"
            || (way is "eaVert" or "mongolianVert" && segments.Any(static segment => segment.Text.Any(static letter => letter >= '\u1100')));
        if (!upright && Math.Abs(all) <= 90.0)
        {
            return all;
        }

        ReportLabels(LabelDirectionDetail);
        return Math.Abs(all) <= 90.0 ? all : turn;
    }

    /// <summary>What one label is set as: its text in the look §7 gives it, on as many lines as it takes.</summary>
    /// <param name="spec">The label.</param>
    /// <param name="labels">Its series' labels.</param>
    /// <param name="idx">Its point.</param>
    /// <param name="category">What the point is called.</param>
    /// <param name="value">Its value.</param>
    /// <param name="share">Its share of the whole, on a pie.</param>
    /// <param name="narrow">Which part of the width a label may have this one gets.</param>
    /// <returns>The box, or <see langword="null"/> for a label with nothing in it.</returns>
    private LabelBox? BoxOf(LabelSpec spec, SeriesLabels labels, int idx, string category, double value, double? share, double narrow = 1.0)
    {
        PlottedSeries one = labels.Series;
        TextProps? props = OverChart(spec.TxPr);
        ReportDecorated(props, ChartConstruct.DataLabels);

        // Beside a share the label's own format is the share's alone, and the value keeps its cell's (measured).
        string? code = (spec.Percent ? null : spec.Format) ?? labels.FormatOf(idx);
        value = InUnit(value, labels.Unit);
        Rgba? colour = spec.Value ? FormatColor(value, code) : null;
        string Value() => FormatNumber(value, code);
        string Share() => share is { } part ? FormatNumber(part, spec.Format ?? ChartDefaults.PercentFormat) : string.Empty;
        string Range() => labels.CellText(idx);

        // What a label of more characters would show stands under the chart's edge.
        int left = ChartDefaults.MaxLabelCharacters;
        List<TextSegment> segments = [];
        if (spec.Runs is { } runs)
        {
            foreach (ChartTextRun run in runs)
            {
                Add(run.Field switch
                {
                    "VALUE" or "YVALUE" => Value(),
                    "CATEGORYNAME" or "XVALUE" => category,
                    "SERIESNAME" => one.Name,
                    "PERCENTAGE" => Share(),
                    "CELLRANGE" => Range(),
                    "CELLREF" when run.Cells is { } cells => TextOf(cells),
                    _ => run.Text,
                }, run.Props);
                if (left == 0)
                {
                    break;
                }
            }
        }
        else
        {
            // Measured: cells, series, category, value, share, in this order; a comma between them, and a new line
            // where a pie's label is a category and its share and nothing else.
            string[] parts =
            [
                .. new (bool Shown, Func<string> Text)[]
                {
                    (spec.Range, Range),
                    (spec.Series, () => one.Name),
                    (spec.Category, () => category),
                    (spec.Value, Value),
                    (spec.Percent && share is not null, Share),
                }.Where(static part => part.Shown).Select(static part => part.Text()),
            ];
            string between = spec.Separator
                ?? (share is not null && spec is { Category: true, Percent: true, Value: false, Series: false, Range: false } ? "\n" : ", ");
            Add(string.Join(between, parts), null);
        }

        if (segments.All(static segment => string.IsNullOrWhiteSpace(segment.Text)))
        {
            return null;
        }

        // A box of a stated size keeps it, whatever is in it; and a text that does not wrap makes one as wide as it is.
        // Any other is a fifth of the chart wide and half of it high at most, its text turned or not (measured).
        double turn = LabelTurn(spec, props, segments);
        bool onItsSide = Math.Abs(turn) == 90.0;
        (double W, double H)? size = spec.Size is { W: { } wide, H: { } high } && Fraction(wide) is > 0.0 and var across && Fraction(high) is > 0.0 and var down
            ? (across * _frame.W, down * _frame.H)
            : null;
        (double roomW, double roomH) = size ?? (ChartDefaults.LabelWidthCap * _frame.W * narrow, ChartDefaults.LabelHeightCap * _frame.H);
        (double room, double depth) = onItsSide ? (roomH, roomW) : (roomW, roomH);
        double most = spec.Body is { NoWrap: true } ? double.MaxValue : Math.Max(1.0, room - (2.0 * ChartDefaults.LabelBoxPadPt));
        string whole = string.Concat(segments.Select(static segment => segment.Text));
        var lines = new List<LabelLine>();
        foreach ((int start, int end) in _text.WrapSegments(segments, most))
        {
            bool goesOn = end < whole.Length && whole[end] == ' ';
            TextSegment lead = Tallest(segments, start, Math.Max(end, start + 1));
            IReadOnlyList<StyledRun> line = ChartText.Slice(segments, start, end);
            double set = _text.MeasureRuns(line);
            if (set <= most || line.Count != 1)
            {
                lines.Add(new LabelLine(line, lead, set) { GoesOn = goesOn });
                continue;
            }

            // A word wider than a label may be is broken where it has to be (measured).
            string rest = line[0].Text;
            while (rest.Length > 0)
            {
                int taken = LongestPrefix(rest, part => _text.Measure(part, lead.Font, lead.SizePt, lead.Kerned) <= most);
                lines.Add(new LabelLine([line[0] with { Text = rest[..taken] }], lead, _text.Measure(rest[..taken], lead.Font, lead.SizePt, lead.Kerned)));
                rest = rest[taken..];
            }
        }

        CutLines(lines, depth, most, spec.Body?.Overflow);
        if (lines.Count > 1 && !onItsSide && turn != 0.0)
        {
            ReportLabels(SlantedLinesDetail);
        }

        (double w, double h) = ShapedBox(
            spec.Shape,
            lines.Max(static line => line.WidthPt) + (2.0 * ChartDefaults.LabelBoxPadPt),
            lines.Sum(line => _text.LineHeight(line.Lead.Font, line.Lead.SizePt)) + (2.0 * ChartDefaults.TitleBoxRisePt));
        if (size is { } own && Math.Abs(turn) is 0.0 or 90.0)
        {
            (w, h) = turn == 0.0 ? own : (own.H, own.W);
        }

        return new LabelBox(
            lines,
            w,
            h,
            turn,
            spec.Key ? LegendItemOf(one, idx) : null,
            SampleOf([LegendItemOf(one, idx)], ChartText.Size(props, ChartDefaults.TextSizePt)));

            text = text.Length > left ? text[..left] : text;
            left -= text.Length;
            if (text.Length == 0)
            {
                return;
            }

        void Add(string text, TextProps? own)
        {
            double sizePt = ChartText.Size(own, ChartText.Size(props, ChartDefaults.TextSizePt));
            segments.Add(new TextSegment(
                text,
                new FontKey(
                    _text.FamilyOf(own?.Family) ?? _text.Key(props).Family,
                    own?.Bold ?? props?.Bold ?? false,
                    own?.Italic ?? props?.Italic ?? false),
                sizePt,
                colour ?? own?.Color ?? _text.Color(props),
                ChartText.Kerned(own?.KerningPt ?? props?.KerningPt ?? ChartDefaults.LabelKerningPt, sizePt) ?? false));
        }
    /// <summary>
    /// What a label shows that is linked to cells. Joined once for all the labels and fields of one copy, which may be many
    /// over one long one.
    /// </summary>
    private string TextOf(DataRef cells)
    {
        if (!_linkedTexts.TryGetValue(cells, out string? text))
        {
            _linkedTexts.Add(cells, text = cells.Joined(ChartDefaults.MaxLabelCharacters));
        }

        return text;
    }

    }

    /// <summary>
    /// Takes the lines away that a label has no room for, and ends the last one it keeps with an ellipsis, in the place of
    /// the words that leave no room for it (measured). A text that may leave its box is drawn whole; one that is clipped
    /// has no ellipsis.
    /// </summary>
    private void CutLines(List<LabelLine> lines, double depth, double most, string? overflow)
    {
        double left = depth - (2.0 * ChartDefaults.TitleBoxRisePt);
        int kept = lines.TakeWhile(line => (left -= _text.LineHeight(line.Lead.Font, line.Lead.SizePt)) >= 0.0).Count();
        kept = Math.Max(1, kept);
        if (kept == lines.Count || overflow is "overflow")
        {
            return;
        }

        lines.RemoveRange(kept, lines.Count - kept);
        if (overflow is "clip")
        {
            return;
        }

        LabelLine last = lines[^1];
        if (last.Runs.Count == 0)
        {
            last = last with { Runs = ChartText.Slice([last.Lead with { Text = "…" }], 0, 1) };
            lines[^1] = last with { WidthPt = _text.MeasureRuns(last.Runs) };
            return;
        }

        string text = string.Concat(last.Runs.Select(static run => run.Text)) + (last.GoesOn ? " " : string.Empty);
        int taken = LongestPrefix(text, part => _text.MeasureRuns(Ended(part.Length)) <= most);
        if (taken < text.Length && text.LastIndexOf(' ', taken - 1) is > 0 and var blank)
        {
            taken = blank + 1;
        }

        IReadOnlyList<StyledRun> ended = Ended(taken);
        lines[^1] = last with { Runs = ended, WidthPt = _text.MeasureRuns(ended) };

        // The first letters of the line and the ellipsis, which looks like the letter before it.
        IReadOnlyList<StyledRun> Ended(int length)
        {
            List<StyledRun> runs = [];
            foreach (StyledRun run in last.Runs)
            {
                if (length > 0)
                {
                    runs.Add(run with { Text = run.Text[..Math.Min(length, run.Text.Length)] });
                }

                length -= run.Text.Length;
            }

            runs[^1] = runs[^1] with { Text = runs[^1].Text + (length > 0 ? " …" : "…") };
            return runs;
        }
    }

    /// <summary>How large a shape is round a text's rectangle: a rounded one and an oval keep it inside their corners (measured).</summary>
    private static (double W, double H) ShapedBox(string? shape, double w, double h)
    {
        switch (shape)
        {
            case "ellipse" or "wedgeEllipseCallout":
                return (w * ChartDefaults.SlantedLineFactor, h * ChartDefaults.SlantedLineFactor);
            case "roundRect" or "wedgeRoundRectCallout":
                double more = Math.Min(w, h) / ((1.0 / (2.0 * ChartDefaults.CornerInset * ChartDefaults.RoundedBoxCorner)) - 1.0);
                return (w + more, h + more);
            default:
                return (w, h);
        }
    }

    /// <summary>The most characters of a text something holds for, and never none: doubled until it does not, then halved.</summary>
    private static int LongestPrefix(string text, Func<string, bool> fits)
    {
        int low = 1;
        int high = 2;
        while (high < text.Length && fits(text[..high]))
        {
            low = high;
            high *= 2;
        }

        high = Math.Min(high, text.Length);
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            (low, high) = fits(text[..middle]) ? (middle, high) : (low, middle - 1);
        }

        return low < text.Length && char.IsLowSurrogate(text[low]) ? low + 1 : low;
    }

    /// <summary>What a legend would show for one point: the key a label may have beside it.</summary>
    private static LegendItem LegendItemOf(PlottedSeries one, int idx) =>
        one.Varied?.Invoke(idx) ?? new LegendItem(one.Name, one.NoFill ? null : one.Color, one.Line) { Outline = one.Outline };

    // -------------------------------------------------------- where they stand ---

    /// <summary>§4.8's labels of every drawn plot on categories.</summary>
    private void PaintLabels(IrRect plotRect, List<AxisGroup> groups, CategoryLabels categories)
    {
        foreach ((AxisGroup group, PlotSeries plot) in InPaintOrder(groups))
        {
            for (int j = 0; j < plot.Series.Count; j++)
            {
                PlottedSeries one = plot.Series[j];
                if (!one.HasCache || LabelsOf(plot.Plot.Plot, one) is not { } labels)
                {
                    continue;
                }

                labels.Unit = LabelDivisor(group.Scale, group.Axes.Value);
                labels.UnitX = group.AcrossScale is { } across ? LabelDivisor(across, group.OwnX) : 1.0;

                // Points and not slots: a year of days has more of them than points of length, and may have twelve labels.
                labels.Every = BoundarySkip(group.Slots.Length, categories.Count);
                if (labels.Every > 1)
                {
                    ReportLabels(DenseLabelsDetail);
                }

                switch (plot.Plot.Family)
                {
                    case PlotFamily.Bar:
                        PaintBarLabels(plotRect, group, plot, j, labels, categories);
                        break;
                    case PlotFamily.Area:
                        PaintAreaLabels(plotRect, group, plot, one, labels, categories);
                        break;
                    case PlotFamily.Line:
                        SeriesValues drawn = one.Drawn;
                        var own = one.Values.Points.ToDictionary(static point => point.Slot, static point => point.Value);
                        foreach ((int slot, double value, _) in MarkerPoints(drawn, drawn.SlotCount, BoundarySkip(group.Slots.Length, drawn.SlotCount)))
                        {
                            (double x, double y) = (group.Slots.Centre(slot), LabelPosition(plotRect, transposed: false, group.Scale, value));
                            PaintPointLabel(plotRect, labels, slot, categories[slot], own.GetValueOrDefault(slot), x, y);
                        }

                        break;
                    default:
                        PaintScatterLabels(
                            plotRect,
                            labels,
                            group.PlaceOfX,
                            value => LabelPosition(plotRect, transposed: false, group.Scale, value));
                        break;
                }
            }
        }
    }

    /// <summary>Where a value stands, on the axis or past its ends, and never so far out that no number says it.</summary>
    private static double LabelPosition(IrRect plotRect, bool transposed, ValueScale scale, double value)
    {
        double at = ValuePosition(plotRect, transposed, scale, value);
        return Math.Clamp(double.IsNaN(at) ? 0.0 : at, -ChartDefaults.LineVertexReach, ChartDefaults.LineVertexReach);
    }

    /// <summary>
    /// The labels of the bars of one series: beyond their end, inside it, in their middle or at their foot, 3 pt off
    /// (measured).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A bar goes by the side of the value the category axis crosses at, whatever its sign; one without a height stands
    /// above it, or right of it. Its foot is where the plot begins, its end where its value is — on the axis or not.
    /// </para>
    /// <para>
    /// A chart that says so, and every one Excel saves does, has no label whose own place — the end, the foot or the middle
    /// between them — is outside the axis: in the middle of a bar that is cut at the top it still has one (measured on
    /// some forty charts).
    /// </para>
    /// </remarks>
    private void PaintBarLabels(IrRect plotRect, AxisGroup group, PlotSeries plot, int j, SeriesLabels labels, CategoryLabels categories)
    {
        PlottedSeries one = labels.Series;
        bool stacked = plot.Plot.Stacked;
        if (BarSet.Of(plot, group.Slots) is not { } bars)
        {
            return;
        }

        var values = one.Values.Points.ToDictionary(static point => point.Slot, static point => point.Value);
        ValueScale scale = group.Scale;
        (double least, double most) = (Math.Min(scale.Min, scale.Max), Math.Max(scale.Min, scale.Max));
        double slack = (most - least) * 1e-9;
        foreach ((int slot, double from, double to) in BarSpans(one, StatedCrossing(group.Axes.Category, scale)))
        {
            if (labels.At(slot) is not { } spec || BoxOf(spec, labels, slot, categories[slot], values[slot], share: null) is not { } box)
            {
                continue;
            }

            string place = PlaceOf(spec, stacked ? "ctr" : "outEnd", stacked ? ["ctr", "inEnd", "inBase"] : ["outEnd", "ctr", "inEnd", "inBase"]);
            IrRect bar = BarAt(plotRect, group, bars, j, slot, from, to);
            bool transposed = group.Plots.Transposed;
            (double middle, double first, double last) = transposed
                ? (bar.Y + (bar.H / 2.0), plotRect.Y, plotRect.Y + plotRect.H)
                : (bar.X + (bar.W / 2.0), plotRect.X, plotRect.X + plotRect.W);

            bool over = to >= from;
            double start = over ? Math.Max(from, least) : Math.Min(from, most);
            double anchor = place switch
            {
                "outEnd" or "inEnd" => to,
                "inBase" => start,
                _ => (start / 2.0) + (to / 2.0),
            };
            if (!_chart.LabelsOverMax
                && (anchor < least - slack || anchor > most + slack || (over ? to < least - slack : to > most + slack)
                    || middle < first - EdgeSlack || middle > last + EdgeSlack))
            {
                continue;
            }

            // Which way the bar grows on the page: right or up, and the other way below the crossing or on an axis that
            // runs backwards.
            bool grows = to == from || over != scale.MaxMin;
            double outward = transposed == grows ? 1.0 : -1.0;
            (double foot, double end) = (LabelPosition(plotRect, transposed, scale, start), LabelPosition(plotRect, transposed, scale, to));
            double off = outward * (ChartDefaults.LabelGapPt + ((transposed ? box.TurnedWidthPt : box.TurnedHeightPt) / 2.0));
            double centre = place switch
            {
                "outEnd" => end + off,
                "inEnd" => end - off,
                "inBase" => foot + off,
                _ => to == from && !stacked ? foot + off : (foot + end) / 2.0,
            };

            if (place is "inEnd" && !stacked)
            {
                // One too long for its bar stands on the bar's foot rather than past it (measured).
                centre = outward > 0.0 ? Math.Max(centre, foot + off) : Math.Min(centre, foot + off);
            }

            double inner = Math.Abs(end - foot) >= ChartDefaults.CalloutReachPt ? end - (outward * ChartDefaults.CalloutReachPt) : end;
            (double X, double Y) On(double along) => transposed ? (along, middle) : (middle, along);
            IrRect drawn = PaintLabel(spec, box, On(centre), label => stacked ? Side(bar, label, transposed) : On(inner));
            if (Led(labels, spec) && !Meet(drawn, bar))
            {
                PaintLeader(labels.Stated.LeaderLine, drawn, stacked ? Side(bar, drawn, transposed) : On(end));
            }
        }

        // Between the parts of a stack a line, and the pointer of a callout, starts at the side of its own (measured).
        static (double X, double Y) Side(IrRect bar, IrRect label, bool transposed) => transposed
            ? (bar.X + (bar.W / 2.0), label.Y + (label.H / 2.0) <= bar.Y + (bar.H / 2.0) + EdgeSlack ? bar.Y : bar.Y + bar.H)
            : (label.X + (label.W / 2.0) <= bar.X + (bar.W / 2.0) + EdgeSlack ? bar.X : bar.X + bar.W, bar.Y + (bar.H / 2.0));

        static bool Meet(IrRect one, IrRect two) =>
            one.X < two.X + two.W && two.X < one.X + one.W && one.Y < two.Y + two.H && two.Y < one.Y + one.H;
    }

    /// <summary>
    /// The labels of an area: half-way between its curve and what it stands on, over each point — or one alone in the
    /// middle of the plot, when all it says is the series' name (measured).
    /// </summary>
    private void PaintAreaLabels(IrRect plotRect, AxisGroup group, PlotSeries plot, PlottedSeries one, SeriesLabels labels, CategoryLabels categories)
    {
        var values = one.Values.Points.ToDictionary(static point => point.Slot, static point => point.Value);
        List<(int Slot, double From, double To)> spans =
        [
            .. one.Stack?.Segments.Select(static segment => (segment.Slot, segment.From, segment.To))
                ?? one.Values.Points.Select(point => (point.Slot, From: group.Baseline, To: point.Value)),
        ];
        List<(int Slot, double X, double Y)> middles =
            [.. spans.Select(point => (point.Slot, group.Slots.Centre(point.Slot), (Y(point.From) + Y(point.To)) / 2.0))];

        if (labels.Stated is { ShowSeriesName: true, ShowValue: not true, ShowCategoryName: not true, ShowRange: false } && middles.Count > 0)
        {
            double centre = plotRect.X + (plotRect.W / 2.0);
            (int slot, double x, double y) = middles.MinBy(point => Math.Abs(point.X - centre));
            foreach ((int Slot, double X, double Y) next in middles)
            {
                // Between two points the middle of the area is between theirs.
                if ((next.X > centre) != (x > centre) && Math.Abs(next.Slot - slot) == 1)
                {
                    y += (next.Y - y) * (centre - x) / (next.X - x);
                }
            }

            if (labels.At(slot) is { } spec && BoxOf(spec, labels, slot, string.Empty, 0.0, share: null) is { } box)
            {
                PaintLabel(spec, box, (centre, y));
            }

            return;
        }

        foreach ((int slot, double from, double to) in spans)
        {
            // What lies on the axis ends with it; a part of a stack that begins under the plot keeps its own middle, and
            // so does what ends over it (measured).
            double x = group.Slots.Centre(slot);
            double foot = from == 0.0 ? Y(from) : Uncut(from);
            if ((_chart.LabelsOverMax || (IsOn(plotRect, x, Uncut(to))))
                && labels.At(slot) is { } spec
                && BoxOf(spec, labels, slot, categories[slot], values.GetValueOrDefault(slot), share: null) is { } box)
            {
                PlaceOf(spec, "ctr", ["ctr"]);

                // A callout points at the curve; one on a part of a stack at itself, which shows no pointer (measured).
                IrRect drawn = PaintLabel(spec, box, (x, (foot + Uncut(to)) / 2.0), one.Stack is null ? _ => (x, Uncut(to)) : null);
                if (Led(labels, spec))
                {
                    PaintLeader(labels.Stated.LeaderLine, drawn, (x, Y(to)));
                }
            }
        }

        double Y(double value) => ValuePosition(plotRect, transposed: false, group.Scale, Clamp(value, group.Scale));

        double Uncut(double value) => LabelPosition(plotRect, transposed: false, group.Scale, value);
    }

    /// <summary>Whether a point is on the plot, its edges included.</summary>
    private static bool IsOn(IrRect plotRect, double x, double y) =>
        x >= plotRect.X - EdgeSlack && x <= plotRect.X + plotRect.W + EdgeSlack
        && y >= plotRect.Y - EdgeSlack && y <= plotRect.Y + plotRect.H + EdgeSlack;

    /// <summary>The labels of a scatter on two value axes.</summary>
    private void PaintScatterLabels(IrRect plotRect, ScatterGroup group)
    {
        foreach (ScatterPlot plot in group.Plots)
        {
            foreach (PlottedSeries one in plot.Series.Where(static one => one.HasCache))
            {
                if (LabelsOf(plot.Plot, one) is { } labels)
                {
                    labels.Unit = LabelDivisor(group.YScale, group.Axes.Y);
                    labels.UnitX = LabelDivisor(group.XScale, group.Axes.X);
                    PaintScatterLabels(
                        plotRect,
                        labels,
                        x => LabelPosition(plotRect, transposed: true, group.XScale, x),
                        y => LabelPosition(plotRect, transposed: false, group.YScale, y));
                }
            }
        }
    }

    private void PaintScatterLabels(IrRect plotRect, SeriesLabels labels, Func<double, double> across, Func<double, double> up)
    {
        PlottedSeries one = labels.Series;
        if (one.Scatter is not { } values)
        {
            return;
        }

        // What a scatter's label calls a category is the point's x (measured).
        DataRef? names = one.Stated?.XValues;
        Dictionary<int, string> texts = names is { HasCache: true, IsNumeric: false }
            ? names.Points.Where(static point => point is { Idx: not null, Text: not null })
                .DistinctBy(static point => point.Idx)
                .ToDictionary(static point => point.Idx!.Value, static point => point.Text!)
            : [];
        // As many labels as the plot has room for can stand on each other; past that, one in one place is what is seen.
        bool dense = values.Points.Count > plotRect.W + plotRect.H;
        var taken = new HashSet<(double, double)>();
        foreach ((int idx, double x, double y) in values.Points)
        {
            if (dense && labels.At(idx) is not null && !taken.Add((Math.Round(across(x)), Math.Round(up(y)))))
            {
                ReportLabels(DenseLabelsDetail);
                continue;
            }

            string name = texts.TryGetValue(idx, out string? text) ? text : FormatNumber(InUnit(x, labels.UnitX), values.Ordinal ? null : names?.FormatCode);
            PaintPointLabel(plotRect, labels, idx, name, y, across(x), up(y));
        }
    }

    /// <summary>
    /// The label of a point: right of it by itself, 3 pt from where a marker of its series ends — whether one is
    /// drawn there or not (measured). A point outside the plot has one in a chart that leaves out
    /// <c>c:showDLblsOverMax</c>, as Excel never does.
    /// </summary>
    private void PaintPointLabel(IrRect plotRect, SeriesLabels labels, int idx, string category, double value, double x, double y)
    {
        if (!(_chart.LabelsOverMax || IsOn(plotRect, x, y))
            || labels.At(idx) is not { } spec
            || BoxOf(spec, labels, idx, category, value, share: null) is not { } box)
        {
            return;
        }

        double gap = ChartDefaults.LabelGapPt + (MarkerSizeAt(labels, idx) / 2.0);
        double w = gap + (box.TurnedWidthPt / 2.0);
        double h = gap + (box.TurnedHeightPt / 2.0);
        IrRect drawn = PaintLabel(spec, box, PlaceOf(spec, "r", ["r", "l", "t", "b", "ctr"]) switch
        {
            "l" => (x - w, y),
            "t" => (x, y - h),
            "b" => (x, y + h),
            "ctr" => (x, y),
            _ => (x + w, y),
        },
            _ => (x, y));
        if (Led(labels, spec))
        {
            PaintLeader(labels.Stated.LeaderLine, drawn, (x, y));
        }
    }

    /// <summary>Whether a label beside anything but a pie has a leader line: where the series asks for them, and the file moves it.</summary>
    private static bool Led(SeriesLabels labels, LabelSpec spec) => labels.Stated.ShowLeaderLines == true && spec.Layout is not null;

    /// <summary>§8's size of a point's marker, drawn or not: a symbol of <c>none</c> keeps the room of its size.</summary>
    private double MarkerSizeAt(SeriesLabels labels, int idx)
    {
        Marker? series = labels.Series.Stated?.Marker;
        Marker? own = labels.MarkerOf(idx);
        return Size(own?.SizePt) ?? Size(series?.SizePt)
            ?? (own is null && series is null ? AutomaticMarkerPt(labels.Series.Stated?.Line) : ChartDefaults.MarkerSizePt);
    }

    /// <summary>The place a label states, or the family's own for one that states none or none it has.</summary>
    private string PlaceOf(LabelSpec spec, string automatic, ReadOnlySpan<string> known)
    {
        if (spec.Position is not { } stated)
        {
            return automatic;
        }

        if (known.Contains(stated))
        {
            return stated;
        }

        ReportLabels(LabelPlaceDetail);
        return automatic;
    }

    private bool _labelsReported;

    /// <summary>W4013, once a chart, and what about its labels is not Excel's.</summary>
    private void ReportLabels(string detail)
    {
        if (!_labelsReported)
        {
            _labelsReported = true;
            Warn(ChartWarnings.DataLabelsApproximated, []);
        }

        Record(ChartConstruct.DataLabels, FeatureStatus.Approximated, detail);
    }

    // ------------------------------------------------------------------ pies ---

    /// <summary>
    /// Whether a pie keeps room for labels round it: as soon as one of them may stand outside its slice — one of a
    /// series that is not drawn too (measured).
    /// </summary>
    private static bool KeepsLabelRoom(ChartPlot plot, int points)
    {
        return plot.Series.Select(one => one.Labels ?? plot.Labels).Any(Asks);

        bool Asks(DataLabels? stated) => stated is { Requested: true }
            && ((stated.Shows && MayStandOutside(stated.Position))
                || stated.Points.Any(point => point.Idx < points && point.Labels.Requested && MayStandOutside(point.Labels.Position ?? stated.Position)));

        static bool MayStandOutside(string? place) => place is null or "bestFit" or "outEnd";
    }

    /// <summary>The labels of a pie's slices, each at its slice's middle angle.</summary>
    /// <param name="labels">The labels.</param>
    /// <param name="slices">The slices as they are drawn.</param>
    /// <param name="radius">The pie's radius, or the outer one of a doughnut's ring.</param>
    /// <param name="ring">How far from the centre the middle of a doughnut's ring is, where its labels stand (§3.7); <see langword="null"/> for a pie.</param>
    /// <param name="categories">What the slices are called.</param>
    private void PaintPieLabels(SeriesLabels labels, List<DrawnSlice> slices, double radius, double? ring, CategoryLabels categories)
    {
        double[] whole = WholeShares([.. slices.Select(static slice => slice.Share)]);
        const double radians = Math.PI / 180.0;
        bool dense = slices.Count > 360.0 * radians * radius;
        double last = double.NegativeInfinity;
        for (int at = 0; at < slices.Count; at++)
        {
            DrawnSlice slice = slices[at];
            double share = whole[at];
            if (labels.At(slice.Slot) is not { } spec)
            {
                continue;
            }

            double along = (slice.From + slice.To) / 2.0 * radians * radius;
            if (dense && along - last < 1.0)
            {
                ReportLabels(DenseLabelsDetail);
                continue;
            }

            last = along;

            LabelBox? Boxed(double narrow) =>
                BoxOf(
                    spec,
                    labels,
                    slice.Slot,
                    categories[slice.Slot],
                    slice.Value,
                    spec.Format is null or ChartDefaults.PercentFormat ? share : slice.Share,
                    narrow);

            if (Boxed(narrow: 1.0) is not { } box)
            {
                continue;
            }

            double middle = (slice.From + slice.To) / 2.0;
            (double right, double up) = (ChartMath.Sin(middle), ChartMath.Cos(middle));
            string place = ring is null ? PlaceOf(spec, "bestFit", ["bestFit", "outEnd", "inEnd", "ctr"]) : PlaceOf(spec, "ctr", ["ctr"]);
            double from = 0.0;
            if (place is "bestFit")
            {
                // Inside, as far out as its farthest corner is 4 pt inside the circle, where the slice is wide enough for
                // that — set narrower if it has to be — and outside otherwise (measured on some hundred slices).
                double? fits = Inside(box, right, up, radius, slice);
                if (fits is null && Boxed(narrow: 0.5) is { } narrower && Inside(narrower, right, up, radius, slice) is { } inside)
                {
                    (box, fits) = (narrower, inside);
                }

                if (fits is { } reach)
                {
                    from = reach;
                    ReportLabels(BestFitDetail);
                }
                else
                {
                    place = "outEnd";
                    ReportLabels(BestFitOutsideDetail);
                }
            }

            (double w, double h) = (box.TurnedWidthPt, box.TurnedHeightPt);
            (double x, double y) stand = place switch
            {
                "outEnd" => Outside(w, h, right, up, radius),
                "inEnd" => Along(right, up, (ChartDefaults.PieInnerLabelReach * radius) - Math.Min(Half(w, right), Half(h, up))),
                "ctr" => Along(right, up, ring ?? (radius / 2.0)),
                _ => Along(right, up, from),
            };

            IrRect drawn = PaintLabel(
                spec,
                box,
                (slice.CentreX + stand.x, slice.CentreY + stand.y),
                _ => (slice.CentreX + (radius * right), slice.CentreY - (radius * up)));

            // One over the pie has none. A doughnut's starts in the middle of its slice, and its ring is the pie (measured, §3.7).
            double toX = Math.Max(Math.Max(drawn.X - slice.CentreX, slice.CentreX - drawn.X - drawn.W), 0.0);
            double toY = Math.Max(Math.Max(drawn.Y - slice.CentreY, slice.CentreY - drawn.Y - drawn.H), 0.0);
            if (labels.Stated.ShowLeaderLines == true && Math.Sqrt((toX * toX) + (toY * toY)) >= radius)
            {
                double start = ring ?? radius;
                PaintLeader(labels.Stated.LeaderLine, drawn, (slice.CentreX + (start * right), slice.CentreY - (start * up)));
            }
        }

        static (double X, double Y) Along(double right, double up, double far) => (far * right, -far * up);

        static double Half(double extent, double along) => along == 0.0 ? double.PositiveInfinity : extent / 2.0 / Math.Abs(along);
    }

    /// <summary>
    /// The shares of a pie in whole percents that make a hundred: each rounded, and where that makes 99 or 101 the one
    /// nearest to the other way round goes there, the first of equals. Excel writes them so in the format <c>0%</c>, and
    /// in no other (measured on some forty pies).
    /// </summary>
    private static double[] WholeShares(double[] shares)
    {
        double[] percents = [.. shares.Select(static share => Math.Floor((100.0 * share) + 0.5))];
        double[] left = [.. shares.Select((share, at) => (100.0 * share) - percents[at])];
        for (double over = percents.Sum() - 100.0; Math.Abs(over) >= 1.0 && Math.Abs(over) <= shares.Length; over -= Math.Sign(over))
        {
            int next = Array.IndexOf(left, over > 0.0 ? left.Min() : left.Max());
            percents[next] -= Math.Sign(over);
            left[next] = 0.0;
        }

        return [.. percents.Select(static percent => percent / 100.0)];
    }

    /// <summary>
    /// How far from the pie's centre a label's may be when it is to stand inside its slice, or <see langword="null"/>
    /// when it does not fit there: its corners 4 pt inside the circle and between the slice's edges.
    /// </summary>
    private static double? Inside(LabelBox box, double right, double up, double radius, DrawnSlice slice)
    {
        (double w, double h) = (box.TurnedWidthPt, box.TurnedHeightPt);
        double reach = radius - ChartDefaults.PieBestFitEdgePt;
        double b = (Math.Abs(right) * w) + (Math.Abs(up) * h);
        double c = (((w * w) + (h * h)) / 4.0) - (reach * reach);
        if (reach <= 0.0 || c >= 0.0)
        {
            return null;
        }

        double far = (Math.Sqrt((b * b) - (4.0 * c)) - b) / 2.0;
        double sweep = slice.To - slice.From;
        if (sweep >= 180.0)
        {
            return far;
        }

        // A corner is in a slice of less than half a turn when it is on the inner side of both of its edges.
        (double startX, double startY) = (ChartMath.Sin(slice.From), -ChartMath.Cos(slice.From));
        (double endX, double endY) = (ChartMath.Sin(slice.To), -ChartMath.Cos(slice.To));
        foreach (double dx in new[] { -w / 2.0, w / 2.0 })
        {
            foreach (double dy in new[] { -h / 2.0, h / 2.0 })
            {
                (double x, double y) = ((far * right) + dx, (-far * up) + dy);
                if ((startX * y) - (startY * x) < 0.0 || (x * endY) - (y * endX) < 0.0)
                {
                    return null;
                }
            }
        }

        return far;
    }

    /// <summary>
    /// Where a label outside its slice stands, from the pie's centre. Beside the pie the edge that faces it is on a
    /// circle a twentieth wider; over and under it on one a twenty-fifth wider. Along that edge the label slides, from
    /// its middle at the very side, top or bottom to its corner at 45° — and over and under the pie three times as
    /// soon (measured on 24 angles and five sizes of label).
    /// </summary>
    private static (double X, double Y) Outside(double w, double h, double right, double up, double radius)
    {
        double x = ((ChartDefaults.PieSideLabelReach * radius) + ChartDefaults.PieSideLabelPadPt) * right;
        double y = -ChartDefaults.PieTopLabelReach * radius * up;
        if (Math.Abs(right) >= Math.Abs(up))
        {
            double slid = (1.0 - Math.Abs(up / right)) / 2.0;
            return (x + (Math.Sign(right) * w / 2.0), y - (Way(up) * h * (0.5 - slid)));
        }

        double over = Math.Max(0.0, 0.5 - (ChartDefaults.PieTopLabelSlide * Math.Abs(right / up)));
        return (x + (Way(right) * w * (0.5 - over)), y - (Math.Sign(up) * h / 2.0));

        static double Way(double of) => of < 0.0 ? -1.0 : 1.0;
    }

    /// <summary>
    /// The line from what a label belongs to — the middle of a slice's arc, the end of a bar, a point — to a label that
    /// was moved away from it: to beside the label, and the last stretch level; or, to one that stands over or under
    /// it, straight to the middle of the nearer edge (measured). One nearer than that has none.
    /// </summary>
    private void PaintLeader(LineStyle? line, IrRect label, (double X, double Y) from)
    {
        double beside = Math.Max(Math.Max(label.X - from.X, from.X - label.X - label.W), 0.0);
        double above = Math.Max(Math.Max(label.Y - from.Y, from.Y - label.Y - label.H), 0.0);
        if (line is { NoLine: true } || Math.Sqrt((beside * beside) + (above * above)) < ChartDefaults.LeaderLeastPt)
        {
            return;
        }

        bool onLeft = label.X + (label.W / 2.0) < from.X;
        double end = onLeft ? label.X + label.W : label.X;
        double at = label.Y + (label.H / 2.0);
        var path = new List<IrPathSeg>(3) { new('M', [from.X, from.Y]) };
        if (beside >= ChartDefaults.LeaderKneePt)
        {
            path.Add(new IrPathSeg('L', [end + (onLeft ? ChartDefaults.LeaderKneePt : -ChartDefaults.LeaderKneePt), at]));
            path.Add(new IrPathSeg('L', [end, at]));
        }
        else
        {
            path.Add(new IrPathSeg('L', [label.X + (label.W / 2.0), at < from.Y ? label.Y + label.H : label.Y]));
        }

        double width = Width(line?.WidthPt, LineWidthPt);
        _ops.Add(new IrStrokePathOp(path, LineColorOf(line, _style.Dark, ChartConstruct.DataLabels).Value, width, DashOf(line?.Dash, width)));
    }

    // -------------------------------------------------------------- painting ---

    /// <summary>One label with its middle at a place, moved as its own layout says and kept inside the chart.</summary>
    /// <param name="spec">The label.</param>
    /// <param name="box">What it is set as.</param>
    /// <param name="middle">Where the middle of its box goes, key and all.</param>
    /// <param name="tip">What the pointer of a callout ends at, once the box has its place; <see langword="null"/> for none.</param>
    /// <returns>The box's place, without the key.</returns>
    private IrRect PaintLabel(LabelSpec spec, LabelBox box, (double X, double Y) middle, Func<IrRect, (double X, double Y)>? tip = null)
    {
        (double w, double h) = (box.TurnedWidthPt, box.TurnedHeightPt);

        // §4.5's modes: a place counted from the chart's edge is the box's corner, any other a move.
        double x = (spec.Layout?.XMode == LayoutMode.Edge ? _frame.X : middle.X - (w / 2.0)) + ((Fraction(spec.Layout?.X) ?? 0.0) * _frame.W);
        double y = (spec.Layout?.YMode == LayoutMode.Edge ? _frame.Y : middle.Y - (h / 2.0)) + ((Fraction(spec.Layout?.Y) ?? 0.0) * _frame.H);
        x = Math.Max(_frame.X, Math.Min(x, _frame.X + _frame.W - w));
        y = Math.Max(_frame.Y, Math.Min(y, _frame.Y + _frame.H - h));
        if (box.Key is { } key)
        {
            double size = box.Sample.LeadPt;
            PaintSample(
                key,
                x + box.KeyPt - size + ChartDefaults.LabelKeyShiftPt,
                y + (h / 2.0),
                new LegendLook(box.Lines[0].Lead.Font, box.Lines[0].Lead.SizePt, box.Lines[0].Lead.Color, 0.0, box.Sample));
        }

        var place = new IrRect(x + box.KeyPt, y, w - box.KeyPt, h);
        if (box.TurnDeg != 0.0 && Math.Abs(box.TurnDeg) != 90.0)
        {
            PaintTurnedBox(place, box, spec);
        }
        else if (spec.Shape is null or "rect")
        {
            PaintBox(place, spec.Fill, spec.Line);
        }
        else if (LabelShape.Of(spec.Shape, place, tip?.Invoke(place)) is { } outline)
        {
            PaintLabelShape(outline, spec);
        }
        else
        {
            ReportLabels(LabelShapeDetail);
            PaintBox(place, spec.Fill, spec.Line);
        }

        double top = -box.Lines.Sum(line => _text.LineHeight(line.Lead.Font, line.Lead.SizePt)) / 2.0;
        foreach (LabelLine line in box.Lines)
        {
            TextSegment lead = line.Lead;
            double baseline = _text.BaselineFromTop(lead.Font, lead.SizePt, top) - (ChartDefaults.LabelRiseFactor * lead.SizePt);
            (double centreX, double centreY) = (place.X + (place.W / 2.0), place.Y + (place.H / 2.0));
            if (box.TurnDeg == 0.0)
            {
                _ops.AddRange(_text.DrawRuns(line.Runs, centreX - (line.WidthPt / 2.0), centreY + baseline));
            }
            else if (_text.DrawTurned(line.Text, lead.Font, lead.SizePt, lead.Color, box.TurnDeg, (line.WidthPt / 2.0, -baseline), (centreX, centreY), lead.Kerned) is { } turned)
            {
                _ops.AddRange(turned);
                ReportTurnedText();
            }
            else
            {
                Warn(ChartWarnings.RotatedTextApproximated, []);
                Record(ChartConstruct.DataLabels, FeatureStatus.Approximated, RotatedTextDetail);
                _ops.AddRange(_text.DrawRuns(line.Runs, centreX - (line.WidthPt / 2.0), centreY + baseline));
            }

            top += _text.LineHeight(lead.Font, lead.SizePt);
        }

        return place;
    }

    /// <summary>The box of a label that stands slantwise, with the fill and the edge it states.</summary>
    private void PaintTurnedBox(IrRect place, LabelBox box, LabelSpec spec)
    {
        (double cos, double sin) = (ChartMath.Cos(box.TurnDeg), ChartMath.Sin(box.TurnDeg));
        (double x, double y) = (place.X + (place.W / 2.0), place.Y + (place.H / 2.0));
        (double w, double h) = (box.WidthPt / 2.0, box.HeightPt / 2.0);
        var path = new List<IrPathSeg>(5);
        foreach ((double dx, double dy) in new[] { (-w, -h), (w, -h), (w, h), (-w, h) })
        {
            path.Add(new IrPathSeg(path.Count == 0 ? 'M' : 'L', [x + (dx * cos) - (dy * sin), y + (dx * sin) + (dy * cos)]));
        }

        path.Add(new IrPathSeg('Z', []));
        if (spec.Shape is not (null or "rect"))
        {
            ReportLabels(LabelShapeDetail);
        }

        PaintLabelShape(path, spec);
    }

    /// <summary>A label's outline with the fill and the edge it states.</summary>
    private void PaintLabelShape(IReadOnlyList<IrPathSeg> path, LabelSpec spec)
    {
        if (spec.Fill is { } fill)
        {
            Paint(_ops, path, AreaFill(fill), Rich(fill));
        }

        if (spec.Line is { NoLine: false, FillUnstated: false } line)
        {
            _ops.Add(Outlined(path, line, BorderColor));
        }
    }
}

/// <summary>The labels one series asks for: its own, or its plot's, and what single points say instead (FS-05 §4.8).</summary>
internal sealed class SeriesLabels
{
    private readonly Dictionary<int, DataLabels> _points = [];
    private readonly Dictionary<int, string> _formats = [];
    private readonly Dictionary<int, string> _cells = [];
    private readonly Dictionary<int, Marker> _markers = [];
    private readonly string? _format;

    internal SeriesLabels(DataLabels stated, PlottedSeries series)
    {
        Stated = stated;
        Series = series;
        foreach (PointLabel point in stated.Points)
        {
            _points[point.Idx] = point.Labels;
        }

        DataRef? values = series.Stated?.Values ?? series.Stated?.YValues;
        _format = values?.FormatCode;
        foreach (CachePoint point in values?.Points ?? [])
        {
            if (point is { Idx: { } idx, FormatCode.Length: > 0 })
            {
                _formats[idx] = point.FormatCode;
            }
        }

        foreach (CachePoint point in series.Stated?.LabelRange?.Points ?? [])
        {
            if (point is { Idx: { } idx, Text: { } text })
            {
                _cells[idx] = text;
            }
        }

        foreach (DataPoint point in series.Stated?.Points ?? [])
        {
            if (point is { Idx: { } idx, Marker: { } marker })
            {
                _markers[idx] = marker;
            }
        }
    }

    /// <summary>The number format of a point's own cell, or <see langword="null"/> for General.</summary>
    internal string? FormatOf(int idx) => _formats.GetValueOrDefault(idx) ?? _format;

    /// <summary>What the cell says that a point's label is taken from; nothing when there is none.</summary>
    internal string CellText(int idx) => _cells.GetValueOrDefault(idx, string.Empty);

    /// <summary>
    /// Whether a label shows cells of which the chart holds no copy, which a program that writes one may leave out. Of a
    /// workbook whose formulas were calculated it has been made again (FS-11 §3.6).
    /// </summary>
    internal bool LacksCopy
    {
        get
        {
            bool isListGone = Series.Stated?.LabelRange is { HasCache: false };
            return (isListGone && Stated.ShowRange) || Stated.Points.Any(point => !point.Labels.Deleted && Lacks(point.Labels));

            bool Lacks(DataLabels label) => label.Link is { HasCache: false }
                || (isListGone && label.ShowRange)
                || (label.Runs ?? []).Any(run => run.Cells is { HasCache: false } || (isListGone && run.Field is "CELLRANGE"));
        }
    }

    /// <summary>A point's own marker, or <see langword="null"/>.</summary>
    internal Marker? MarkerOf(int idx) => _markers.GetValueOrDefault(idx);

    /// <summary>The <c>c:dLbls</c>.</summary>
    internal DataLabels Stated { get; }

    /// <summary>The series.</summary>
    internal PlottedSeries Series { get; }

    /// <summary>The display unit of the value axis, which the labels' values follow (measured, §4.8).</summary>
    internal double Unit { get; set; } = 1.0;

    /// <summary>The unit of the axis a scatter's x stands on.</summary>
    internal double UnitX { get; set; } = 1.0;

    /// <summary>Every how many-th category has one: more than one where they stand closer than a point.</summary>
    internal int Every { get; set; } = 1;

    /// <summary>
    /// One point's label, or <see langword="null"/> when it has none. What it shows a <c>c:dLbl</c> says for itself; its
    /// place, its format and its look it takes from the rest where it is silent.
    /// </summary>
    /// <param name="idx">The point.</param>
    internal LabelSpec? At(int idx)
    {
        DataLabels own = _points.GetValueOrDefault(idx, Stated);
        if (idx % Every != 0 || own.Deleted || !(own.Shows || own.Runs is not null || own.Link is not null))
        {
            return null;
        }

        // A label that is linked to cells is their text and nothing else, and with no text it is not there (measured).
        IReadOnlyList<ChartTextRun>? runs = own.Link is { HasCache: true } link ? [new ChartTextRun(string.Empty, null) { Field = "CELLREF", Cells = link }] : own.Runs;

        NumberFormat? format = own.NumberFormat ?? Stated.NumberFormat;
        return new LabelSpec(
            own.ShowLegendKey == true,
            own.ShowValue == true,
            own.ShowCategoryName == true,
            own.ShowSeriesName == true,
            own.ShowPercent == true,
            own.ShowRange,
            own.Position ?? Stated.Position,
            own.Separator ?? Stated.Separator,
            format is { SourceLinked: false, FormatCode.Length: > 0 } ? format.FormatCode : null,
            own.TxPr ?? Stated.TxPr,
            own.Fill ?? Stated.Fill,
            own.Line ?? Stated.Line)
        {
            Layout = own.Layout,
            Runs = runs,
            Shape = own.Shape ?? Stated.Shape,
            Size = own.Size,
            Body = own.Body is { Overflow: null } body ? body with { Overflow = Stated.Body?.Overflow } : own.Body ?? Stated.Body,
        };
    }
}

/// <summary>What one label shows and how, with nothing left to look up.</summary>
/// <param name="Key">The legend's sample beside it.</param>
/// <param name="Value">The value.</param>
/// <param name="Category">The category's name, or a scatter's x.</param>
/// <param name="Series">The series' name.</param>
/// <param name="Percent">The share of a pie.</param>
/// <param name="Range">The text of a cell.</param>
/// <param name="Position">The stated <c>c:dLblPos</c>, or <see langword="null"/>.</param>
/// <param name="Separator">What stands between the parts, or <see langword="null"/>.</param>
/// <param name="Format">The label's own number format, or <see langword="null"/> for the cell's.</param>
/// <param name="TxPr">Its text properties, or <see langword="null"/>.</param>
/// <param name="Fill">Its box's fill, or <see langword="null"/>.</param>
/// <param name="Line">Its box's edge, or <see langword="null"/>.</param>
internal sealed record LabelSpec(
    bool Key,
    bool Value,
    bool Category,
    bool Series,
    bool Percent,
    bool Range,
    string? Position,
    string? Separator,
    string? Format,
    TextProps? TxPr,
    FillStyle? Fill,
    LineStyle? Line)
{
    /// <summary>Where the file moves it from its place, or <see langword="null"/>.</summary>
    internal ManualLayout? Layout { get; init; }

    /// <summary>A text of its own in place of the parts, or <see langword="null"/>.</summary>
    internal IReadOnlyList<ChartTextRun>? Runs { get; init; }

    /// <summary>The preset its box is shaped by, or <see langword="null"/>.</summary>
    internal string? Shape { get; init; }

    /// <summary>The size its box was given by hand, or <see langword="null"/>.</summary>
    internal ManualLayout? Size { get; init; }

    /// <summary>How its text stands in the box, or <see langword="null"/>.</summary>
    internal TextBody? Body { get; init; }
}

/// <summary>One line of a label.</summary>
/// <param name="Runs">Its runs.</param>
/// <param name="Lead">The largest of them, which its height and its baseline are taken from.</param>
/// <param name="WidthPt">How wide it is.</param>
internal sealed record LabelLine(IReadOnlyList<StyledRun> Runs, TextSegment Lead, double WidthPt)
{
    /// <summary>Whether a blank stands behind it, where the text was broken.</summary>
    internal bool GoesOn { get; init; }

    /// <summary>Its characters.</summary>
    internal string Text => string.Concat(Runs.Select(static run => run.Text));
}

/// <summary>One label as it is set, with the margin round its text.</summary>
/// <param name="Lines">Its lines, centred on each other.</param>
/// <param name="WidthPt">How wide the box is, before it is turned.</param>
/// <param name="HeightPt">How high.</param>
/// <param name="TurnDeg">Its turn, in degrees clockwise.</param>
/// <param name="Key">The legend's sample beside it, or <see langword="null"/>.</param>
/// <param name="Sample">How large that is.</param>
internal sealed record LabelBox(
    IReadOnlyList<LabelLine> Lines,
    double WidthPt,
    double HeightPt,
    double TurnDeg,
    LegendItem? Key,
    LegendSample Sample)
{
    /// <summary>What the key takes left of the box.</summary>
    internal double KeyPt => Key is null ? 0.0 : Sample.LeadPt + ChartDefaults.LabelKeyRoomPt;

    /// <summary>How wide the turned box is, and the key beside it.</summary>
    internal double TurnedWidthPt => KeyPt + (TurnDeg == 0.0
        ? WidthPt
        : (WidthPt * ChartMath.Cos(TurnDeg)) + (HeightPt * Math.Abs(ChartMath.Sin(TurnDeg))));

    /// <summary>How high it is.</summary>
    internal double TurnedHeightPt => TurnDeg == 0.0
        ? HeightPt
        : (WidthPt * Math.Abs(ChartMath.Sin(TurnDeg))) + (HeightPt * ChartMath.Cos(TurnDeg));
}

/// <summary>One slice of a pie as it is drawn, for its label.</summary>
/// <param name="Slot">Its point.</param>
/// <param name="Value">The point's value.</param>
/// <param name="Share">Its share of the whole.</param>
/// <param name="From">Where it starts, in degrees clockwise from the top.</param>
/// <param name="To">Where it ends.</param>
/// <param name="CentreX">Its apex, which an exploded one has for itself.</param>
/// <param name="CentreY">The same down the page.</param>
internal readonly record struct DrawnSlice(int Slot, double Value, double Share, double From, double To, double CentreX, double CentreY);
