using Rendlio.Ir;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §5.3: categories whose names stand in several levels. Each level has a row of its own along the axis, the innermost
/// next to it, with a line between two names of it.
/// </summary>
/// <remarks>
/// Beside horizontal bars the rows stand upright from the axis outwards, and the names round the categories' own are written
/// on end, to be read upwards.
/// </remarks>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>
    /// Whether the names have several levels that stand in rows of their own along an axis. It is so for an axis too that is
    /// not drawn, or not labelled (measured).
    /// </summary>
    private static bool HasLevelRows(ChartAxis? axis, CategoryLabels names) =>
        names.Outer.Count > 0 && axis is not { NoMultiLevelLabels: true };

    /// <summary>Gives an axis the levels of its names: in rows, or all of a category in one label.</summary>
    private static void TakeLevels(AxisPlan plan, CategoryLabels names)
    {
        if (HasLevelRows(plan.Axis, names))
        {
            plan.Levels = names.Outer;
        }
        else if (names.Outer.Count > 0)
        {
            plan.Names = names.Stacked();
        }
    }

    /// <summary>The fit of the innermost names, which Excel never sets aslant over other levels: those stand on end (measured).</summary>
    private LabelFit OnEnd(AxisPlan plan, LabelFit fit, CategoryLabels names, double slot, double width, IrRect body) =>
        LabelTurn(plan.Text) == 0.0 && Math.Abs(fit.TurnDeg) is > 0.0 and < 90.0
            ? FitLabels(plan.Axis with { TickLabelSkip = fit.Skip }, plan.Text with { RotationDeg = -90.0 }, names, slot, width, body)
            : fit;

    /// <summary>Lays the rows of an axis's levels out, and says what they take beside the plot in all.</summary>
    /// <param name="plan">The axis, which takes the rows.</param>
    /// <param name="innermost">How high the categories' own names stand, or how wide they are beside horizontal bars.</param>
    /// <param name="slots">The slots, as long as the plot is.</param>
    /// <param name="half">The most that the lines of a name may take together: half of what the chart has for plot and names.</param>
    private double LayOutLevels(AxisPlan plan, double innermost, CategorySlots slots, double half)
    {
        AxisText text = plan.Text;
        double gap = (slots.Transposed ? text.SideGapPt : text.UnderGapPt) + ChartDefaults.LevelPadPt;
        double reach = slots.Transposed ? _frame.W : _frame.H;
        int most = Math.Max(1, (int)Math.Floor(half / text.LineHeightPt));

        var rows = new List<LevelRow> { new(gap + innermost, []) };
        double taken = gap + innermost;

        // What begins beyond the chart's edge is not laid out: the plot is as small as it gets, and nothing of the row is seen.
        for (int level = 0; level < plan.Levels.Count && taken < reach; level++)
        {
            (List<LevelText> names, int lines) = LayOutLevel(plan, plan.Levels.Names(level), slots, most);
            rows.Add(new LevelRow(gap + text.LineHeightPt + ((lines - 1) * text.PitchPt), names));
            taken += rows[^1].SizePt;
        }

        plan.Rows = rows;
        return taken - ChartDefaults.LevelEdgePt;
    }

    /// <summary>The names of one level in their lines, and how many lines the row has room for.</summary>
    /// <remarks>
    /// Measured. A name has the room of its categories, times the <c>c:tickLblSkip</c> the file states. Beside horizontal bars
    /// it is broken to that whatever it is. Under columns it is broken at its pieces alone, and where that does not do for
    /// every name of the level — a piece is wider, or the lines are more than half of the chart holds — every name of it has
    /// five times the room, whatever stands beside it, and only then a longer piece is broken and a name of more lines cut.
    /// Names that are not drawn count as the others do.
    /// </remarks>
    private (List<LevelText> Names, int Lines) LayOutLevel(AxisPlan plan, IEnumerable<LevelName> level, CategorySlots slots, int most)
    {
        AxisText text = plan.Text;
        int skip = Math.Max(1, plan.Axis.TickLabelSkip ?? 1);

        // Names whose middles are nearer than a point are one on top of the other, of which the first is enough.
        List<LevelName> apart = [];
        (double lastDrawn, double lastHidden) = (double.NegativeInfinity, double.NegativeInfinity);
        foreach (LevelName name in level)
        {
            double middle = (name.From + name.To) / 2.0 * slots.Width;
            ref double last = ref (name.From % skip == 0 ? ref lastDrawn : ref lastHidden);
            if (middle - last >= 1.0)
            {
                last = middle;
                apart.Add(name);
            }
        }

        double room = slots.Width * skip;
        if (!slots.Transposed && apart.Exists(name => !Fits(name)))
        {
            room *= ChartDefaults.WideLevelFactor;
        }

        List<LevelText> names = [];
        int lines = 1;
        foreach (LevelName name in apart)
        {
            List<(string Text, double WidthPt)> own = LinesOf(name, most);
            lines = Math.Max(lines, own.Count);
            if (name.From % skip == 0)
            {
                names.Add(new LevelText(name.From, name.To, own));
            }
        }

        return (names, lines);

        bool Fits(LevelName name) =>
            Pieces(name.Text).All(piece => _text.Measure(name.Text.Substring(piece.Start, piece.Length).TrimEnd(), text.Font, text.SizePt) <= RoomOf(name))
            && LinesOf(name, most + 1).Count <= most;

        List<(string Text, double WidthPt)> LinesOf(LevelName name, int atMost) =>
            SideLines(string.Join('\n', Broken(name.Text, text, RoomOf(name)).Take(atMost + 1)), text, new SideFit(1, atMost, RoomOf(name)));

        double RoomOf(LevelName name) => ((name.To - name.From) * room) + LabelSlack;
    }

    /// <summary>
    /// The lines of a name in a level: broken where a line may end, and inside a piece only where there is no such place. What is
    /// left of that piece then stands in one line with those after it (measured).
    /// </summary>
    private IEnumerable<string> Broken(string name, AxisText text, double room)
    {
        for (string rest = name; rest.Length > 0;)
        {
            (int fits, int high) = (1, rest.Length);
            while (fits < high)
            {
                int middle = (fits + high + 1) / 2;
                (fits, high) = _text.MeasureUpTo(rest[..middle].TrimEnd(), text.Font, text.SizePt, room) <= room ? (middle, high) : (fits, middle - 1);
            }

            fits += fits < rest.Length && char.IsLowSurrogate(rest[fits]) ? 1 : 0;
            int end = 0;
            foreach (LineBreakUnit unit in Pieces(rest))
            {
                if (rest[..(unit.Start + unit.Length)].TrimEnd().Length > fits)
                {
                    break;
                }

                end = unit.Start + unit.Length;
                if (unit.Mandatory)
                {
                    break;
                }
            }

            end = end > 0 ? end : fits;
            yield return rest[..end].TrimEnd();
            rest = rest[end..];
        }
    }

    /// <summary>The pieces of a name that a line of it may end between.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The pieces, each with the blanks behind it; one that a line break ends says so.</returns>
    /// <remarks>
    /// Measured with fifty-nine signs between two words: Excel ends a line behind a blank — the one that keeps words together,
    /// the en, the em and the ideographic space and the tab are such, a narrower one is none — behind a hyphen, an en dash and
    /// an em dash whatever follows, a digit too, and beside a character of Chinese or Japanese where Unicode's rules let one
    /// end. It ends none behind a slash, a full stop or any other sign, and none behind a Korean letter.
    /// </remarks>
    private static IEnumerable<LineBreakUnit> Pieces(string name)
    {
        int[]? opportunities = null;
        bool korean = false;
        int start = 0;
        for (int at = 1; at < name.Length; at++)
        {
            (char before, char next) = (name[at - 1], name[at]);
            korean = (korean && at - 1 > start) || IsKorean(before);
            if (before == '\n'
                || ((IsBlank(before) || before is '-' or '\u2013' or '\u2014') && !IsBlank(next))
                || (!korean && (before >= FirstWithoutBlanks || (next >= FirstWithoutBlanks && !IsKorean(next)))
                    && Array.BinarySearch(opportunities ??= [.. LineBreaker.Segment(name).Select(static unit => unit.Start)], at) >= 0))
            {
                yield return new LineBreakUnit(start, at - start, before == '\n');
                start = at;
            }
        }

        if (name.Length > start)
        {
            yield return new LineBreakUnit(start, name.Length - start, name[^1] == '\n');
        }

        static bool IsBlank(char sign) => sign is ' ' or '\t' or '\u00A0' or '\u2002' or '\u2003' or '\u3000';

        static bool IsKorean(char sign) => sign is (>= '\u3130' and <= '\u318F') or (>= '\uA960' and <= '\uA97F') or (>= '\uAC00' and <= '\uD7FF');
    }

    /// <summary>The first code unit of the scripts that are written without blanks between their words.</summary>
    private const char FirstWithoutBlanks = '\u2E80';

    /// <summary>
    /// The names of an axis's levels round the categories' own, and the lines between all of them. Excel ends them at the
    /// chart's frame: a name wider than its group, and a row that a low chart has no room for (measured).
    /// </summary>
    /// <param name="slots">The slots.</param>
    /// <param name="plan">The axis.</param>
    /// <param name="edge">What its labels stand beside.</param>
    /// <param name="pen">What the axis is drawn with, or <see langword="null"/>: then there are no lines between the names either (measured).</param>
    /// <param name="floorSkip">How many slots one point holds.</param>
    private void PaintLevels(CategorySlots slots, AxisPlan plan, double edge, AxisPen? pen, int floorSkip)
    {
        if (plan.Rows.Count == 0)
        {
            return;
        }

        // Excel draws the line round the chart last, over what of them reaches under it (measured).
        _ops.Add(new IrSaveOp());
        _ops.Add(new IrClipRectOp(Deflate(_frame, Math.Min(_borderPt, Math.Min(_frame.W, _frame.H)) / 2.0)));

        // Away from the plot is down under it and left of it.
        double away = slots.Transposed == plan.Place.LabelsFar ? 1.0 : -1.0;
        double at = edge;
        for (int row = 0; row < plan.Rows.Count; row++)
        {
            double size = plan.Rows[row].SizePt;
            if (pen is { } line)
            {
                PaintEdges(slots, plan, row, at, away * size, line, floorSkip);
            }

            int most = plan.Rows[row].Names.Select(static name => name.Lines.Count).DefaultIfEmpty(0).Max();
            foreach (LevelText name in plan.Rows[row].Names)
            {
                double middle = (slots.Boundary(name.From) + slots.Boundary(name.To)) / 2.0;
                if (slots.Transposed)
                {
                    PaintUpwards(name.Lines, plan.Text, Math.Min(at, at + (away * size)), most, middle);
                }
                else
                {
                    // The line next to the plot is where the other names of the row have theirs: under it the first, over it the last (measured).
                    DrawLines(name.Lines, plan.Text, middle, at, plan.Place.LabelsFar, 0.0, ChartConstruct.AxisCategory);
                }
            }

            at += away * size;
        }

        _ops.Add(new IrRestoreOp());
    }

    /// <summary>One name beside the plot, on end: its lines from the left to the right, the last of them where every name of the row ends.</summary>
    private void PaintUpwards(List<(string Text, double WidthPt)> lines, AxisText text, double left, int most, double middle)
    {
        for (int at = 0; at < lines.Count; at++)
        {
            (string line, double width) = lines[at];
            double baseline = left + ChartDefaults.LevelPadPt + text.AscentPt + ((most - lines.Count + at) * text.PitchPt);
            if (_text.DrawTurned(line, text.Font, text.SizePt, text.Color, -90.0, (width / 2.0, 0.0), (baseline, middle)) is { } ops)
            {
                _ops.AddRange(ops);
                ReportTurnedText();
                continue;
            }

            Warn(ChartWarnings.RotatedTextApproximated, []);
            Record(ChartConstruct.AxisCategory, FeatureStatus.Approximated, RotatedTextDetail);
            _ops.AddRange(_text.DrawVertical(
                line,
                text.Font,
                text.SizePt,
                text.Color,
                baseline - text.AscentPt + (text.LineHeightPt / 2.0),
                middle - (StackHeight(line, text.SizePt) / 2.0)).Ops);
        }
    }

    /// <summary>The lines across one row, in the axis's own pen.</summary>
    /// <remarks>
    /// Measured. They stand where a name of the level begins, or one further out, and in the innermost row where the next level
    /// has them — or at every mark of the axis, where it has marks. Under marks that cross the axis each of them begins as far
    /// over its row as the mark over the axis.
    /// </remarks>
    private void PaintEdges(CategorySlots slots, AxisPlan plan, int row, double near, double size, AxisPen pen, int floorSkip)
    {
        TickExtents marks = Extents(plan.Axis.MajorTickMark, ChartDefaults.TickLengthPt);
        int skip = Math.Max(1, plan.Axis.TickMarkSkip ?? 1);
        int end = plan.Levels.Slots;
        double from = near - (marks is { OutwardPt: > 0.0, InwardPt: > 0.0 } ? Math.Sign(size) * marks.InwardPt : 0.0);
        double last = double.NegativeInfinity;
        foreach (int boundary in row == 0 && marks.Drawn ? Marks() : Edges())
        {
            double along = boundary * slots.Width;
            if (along - last < 1.0)
            {
                continue;
            }

            last = along;
            double at = slots.At(along);
            _ops.Add(slots.Transposed
                ? new IrLineOp(from, at, near + size, at, pen.Color, pen.WidthPt, pen.Dash)
                : new IrLineOp(at, from, at, near + size, pen.Color, pen.WidthPt, pen.Dash));
        }

        IEnumerable<int> Marks()
        {
            for (long index = 0; index < slots.Boundaries; index += Math.Max(floorSkip, skip))
            {
                yield return (int)index;
            }
        }

        // With a mark at every n-th category alone the line before a name stands n - 1 categories late, and one that would
        // stand past the last category is not there; what begins before it is passed over.
        IEnumerable<int> Edges()
        {
            yield return 0;
            long next = 1;
            foreach (int edge in plan.Levels.Edges(Math.Max(0, row - 1)).Append(end))
            {
                long late = edge + skip - 1L;
                if (edge >= next && late <= end)
                {
                    yield return (int)late;
                    next = late + 1;
                }
            }
        }
    }
}

/// <summary>One row of names along an axis (FS-05 §5.3).</summary>
/// <param name="SizePt">How high it is, or how wide beside horizontal bars.</param>
/// <param name="Names">Its names; none for the categories' own, which are drawn as those of a single level.</param>
internal readonly record struct LevelRow(double SizePt, IReadOnlyList<LevelText> Names);

/// <summary>One name of a row.</summary>
/// <param name="From">The first category under it.</param>
/// <param name="To">The first that is no longer.</param>
/// <param name="Lines">Its lines, each with its width.</param>
internal readonly record struct LevelText(int From, int To, List<(string Text, double WidthPt)> Lines);
