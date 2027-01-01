using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// How far down the rows of a timeline stand, in points from the top of its frame (FS-03 §14.2). Each was read off
/// Excel's pages for captions from 8 to 28 points and labels from 6 to 20, and in six fonts.
/// </summary>
internal sealed record TimelineRows
{
    /// <summary>How high a block is.</summary>
    internal const double BlockHeight = 12.12;

    /// <summary>How far under the blocks the scroll bar begins.</summary>
    internal const double ScrollBarUnderBlocks = 18.06;

    /// <summary>What a caption of these sizes, in points, puts the line under it at.</summary>
    private static readonly (double SizePt, double Line)[] Lines =
        [(10.0, 17.34), (11.0, 18.06), (12.0, 20.46), (14.0, 23.1), (16.0, 26.7), (18.0, 29.34), (20.0, 33.06), (28.0, 45.54)];

    /// <summary>The fonts whose captions, in 11 or in 20 points, leave the line where Aptos Narrow has it.</summary>
    private static readonly string[] Alike = [TimelineLooks.Family, "Arial", "Calibri", "Cambria", "Times New Roman"];

    /// <summary>The line under the caption.</summary>
    internal required double HeaderLine { get; init; }

    /// <summary>The middle of the caption.</summary>
    internal required double CaptionMiddle { get; init; }

    /// <summary>The baseline of the selection and of the name of the level.</summary>
    internal required double Selection { get; init; }

    /// <summary>The middle of the small triangle beside the name of the level.</summary>
    internal required double Triangle { get; init; }

    /// <summary>The baseline of the upper row of labels.</summary>
    internal required double FirstLabels { get; init; }

    /// <summary>The baseline of the lower one.</summary>
    internal required double SecondLabels { get; init; }

    /// <summary>The upper edge of the blocks.</summary>
    internal required double Blocks { get; init; }

    /// <summary>Whether a caption in this font was read off Excel's pages.</summary>
    /// <param name="font">The font.</param>
    /// <returns><see langword="false"/> for one whose rows are worked out.</returns>
    internal static bool IsMeasured(CellFont font) =>
        Alike.Contains(font.Key.Family, StringComparer.OrdinalIgnoreCase) && font.SizePt <= Lines[^1].SizePt;

    /// <summary>The rows of a timeline.</summary>
    /// <param name="timeline">The timeline.</param>
    /// <param name="looks">The looks of its parts.</param>
    /// <param name="writer">What knows how high a font is.</param>
    /// <param name="where">The frame, for the font resolution.</param>
    /// <returns>The rows.</returns>
    internal static TimelineRows Of(Timeline timeline, TimelineLooks looks, SlicerTexts writer, ReportLocation where)
    {
        // Without a caption the room of the lowest one stays.
        double line = timeline.ShowHeader && timeline.Caption.Length > 0 ? LineOf(looks.Header.Font.SizePt) : Lines[0].Line;
        List<CellFont> shown = [];
        if (timeline.ShowSelectionLabel)
        {
            shown.Add(looks.SelectionLabel.Font);
        }

        if (timeline.ShowTimeLevel)
        {
            shown.Add(looks.Level.Font);
        }

        double labels = line + (shown.Count > 0 ? 7.433 : 0.0) + Most(font => writer.LinePt(font, where));
        double between = labels + Row(looks.FirstLabel.Font);
        double blocks = between + Row(looks.SecondLabel.Font);
        return new TimelineRows
        {
            HeaderLine = line,
            CaptionMiddle = (line / 2.0) - 0.7,
            Selection = line + 3.262 + Most(font => writer.Reach(font, where).Ascent),
            Triangle = line + 4.26 + (0.63 * Most(static font => font.SizePt)),
            FirstLabels = between - Under(looks.FirstLabel.Font),
            SecondLabels = blocks - Under(looks.SecondLabel.Font),
            Blocks = blocks,
        };

        double Most(Func<CellFont, double> height) => shown.Count > 0 ? shown.Max(height) : 0.0;

        double Row(CellFont font) => 4.188 + writer.LinePt(font, where);

        double Under(CellFont font) => 2.826 + writer.Reach(font, where).Descent;
    }

    private static double LineOf(double sizePt)
    {
        if (sizePt <= Lines[0].SizePt)
        {
            return Lines[0].Line;
        }

        int at = Array.FindIndex(Lines, line => line.SizePt >= sizePt);
        ((double low, double from), (double high, double to)) = at < 0 ? (Lines[^2], Lines[^1]) : (Lines[at - 1], Lines[at]);
        return from + ((sizePt - low) * (to - from) / (high - low));
    }
}

/// <summary>Draws a timeline as Excel prints it, in points of its sheet (FS-03 §14.2).</summary>
internal sealed class TimelineDrawing
{
    private const double Edge = 6.0;
    private const double LinePt = 0.75;
    private const double BlockGap = 1.98;
    private const double LabelInset = 0.72;
    private const double ArrowWidth = 10.56;
    private const double ArrowHeight = 11.28;
    private const double LeastThumb = 12.0;

    /// <summary>What the view lacks of its own width when Excel counts the days in it.</summary>
    private const double ViewLess = 0.3;

    /// <summary>The pixel that Excel sets the periods in, 96 to the inch.</summary>
    private const double PixelPt = 0.75;

    /// <summary>How much wider than its pixels a day is on the page, on the average of the fonts that were read.</summary>
    private const double DayMore = 0.04;

    /// <summary>How far before the end of the blocks a label over them is cut.</summary>
    private const double LabelEnd = 1.4;

    /// <summary>The room at the right of the caption.</summary>
    private const double CaptionEnd = 17.4;

    /// <summary>The room at the right of the name of the level, where its triangle stands.</summary>
    private const double LevelEnd = 19.2;

    /// <summary>The room between the selection and the name of the level.</summary>
    private const double SelectionEnd = 0.96;

    private const uint White = 0xFFFFFFFF;
    private const uint Triangle = 0xB2B2B2FF;
    private const uint ArrowBox = 0xC4C4C4FF;
    private const uint Arrow = 0x787775FF;

    private static readonly CultureInfo English = CultureInfo.InvariantCulture;

    private readonly Timeline _timeline;
    private readonly TimelineLooks _looks;
    private readonly TimelineRows _rows;
    private readonly double _perDay;
    private readonly IrRect _rect;
    private readonly DateOnly _start;
    private readonly List<IrOp> _ops = [];
    private readonly List<SlicerText> _texts = [];

    private TimelineDrawing(Timeline timeline, TimelineLooks looks, double perDay, TimelineRows rows, IrRect rect)
    {
        _timeline = timeline;
        _looks = looks;
        _perDay = perDay;
        _rect = rect;
        _rows = rows;
        _start = Start();
    }

    private double Left => _rect.X + (_timeline.ShowScrollBar ? Edge : 21.84);

    private double Right => _rect.X + _rect.W - (_timeline.ShowScrollBar ? Edge : 21.0);

    /// <summary>
    /// How wide a day is, in points. A period is twice as wide as one label of its kind and four pixels more, where the
    /// label counts in whole pixels, 96 to the inch. Read off Excel's pages for six fonts from 6 to 18 points, at the four
    /// levels.
    /// </summary>
    /// <param name="level">What a period is.</param>
    /// <param name="font">The font of the labels over the periods.</param>
    /// <param name="writer">What measures them.</param>
    /// <param name="where">The frame, for the font resolution.</param>
    /// <returns>The width.</returns>
    internal static double PerDay(TimelineLevel level, CellFont font, SlicerTexts writer, ReportLocation where)
    {
        (string label, double days) = level switch
        {
            TimelineLevel.Years => ("2026", 365.0),
            TimelineLevel.Quarters => ("Q4", 90.0),
            TimelineLevel.Months => ("May", 30.0),
            _ => ("30", 1.0),
        };
        double period = ((2.0 * Math.Ceiling(writer.DesignWidthPt(label, font, where) / PixelPt)) + 4.0) * PixelPt;
        return (period / days) + (level == TimelineLevel.Days ? DayMore : 0.0);
    }

    /// <summary>
    /// The first day in view. Measured: the day the file states, as long as its view shows a part of the selection or
    /// touches it. Else the selection stands in the middle. A timeline that fits as a whole and has a selection begins at
    /// its first day, and one that states no day and has no selection ends at its last.
    /// </summary>
    private DateOnly Start()
    {
        int first = _timeline.First.DayNumber;
        int end = _timeline.End.DayNumber;
        double view = Math.Max(0.0, Right - Left - ViewLess) / _perDay;
        double latest = Math.Max(first, Whole(end - view));
        int? stated = _timeline.ScrollPosition?.DayNumber;
        double start;
        if (_timeline.Selection is not { } selection)
        {
            start = stated is int day && day < end ? Math.Max(day, first) : latest;
        }
        else if (view >= end - first)
        {
            start = first;
        }
        else
        {
            int from = selection.First.DayNumber;
            int to = Next(selection.Last).DayNumber;
            start = stated is int day && day >= first && day < end && day <= to && day + view >= from
                ? day
                : Math.Clamp(Whole((from + to - view) / 2.0), first, latest);
        }

        return DateOnly.FromDayNumber((int)start);

        static double Whole(double days) => Math.Round(days, MidpointRounding.AwayFromZero);
    }

    /// <summary>How many blocks a timeline shows at most.</summary>
    /// <param name="timeline">The timeline.</param>
    /// <param name="perDay"><see cref="PerDay"/>.</param>
    /// <param name="rect">Its rectangle.</param>
    /// <returns>The number, a few too high.</returns>
    internal static double Blocks(Timeline timeline, double perDay, IrRect rect)
    {
        double days = Math.Min(timeline.End.DayNumber - timeline.First.DayNumber, Math.Max(0.0, rect.W) / perDay);
        return 2.0 + (days / timeline.Level switch
        {
            TimelineLevel.Years => 365.0,
            TimelineLevel.Quarters => 90.0,
            TimelineLevel.Months => 28.0,
            _ => 1.0,
        });
    }

    /// <summary>Draws a timeline.</summary>
    /// <param name="timeline">The timeline.</param>
    /// <param name="looks">The looks of its parts.</param>
    /// <param name="perDay"><see cref="PerDay"/>.</param>
    /// <param name="rect">Its rectangle.</param>
    /// <param name="writer">What shapes its texts.</param>
    /// <param name="where">Where it is.</param>
    /// <returns>The ops, in paint order.</returns>
    internal static IReadOnlyList<IrOp> Of(
        Timeline timeline,
        TimelineLooks looks,
        double perDay,
        IrRect rect,
        SlicerTexts writer,
        ReportLocation where)
    {
        var drawing = new TimelineDrawing(timeline, looks, perDay, TimelineRows.Of(timeline, looks, writer, where), rect);
        drawing.Frame();
        drawing.Header(writer, where);
        drawing.Labels(writer, where);
        drawing.ScrollBar();
        drawing.Axis(writer, where);
        return
        [
            .. drawing._ops,
            .. writer.Shape(drawing._texts, where).SelectMany(static text => text),
            new IrRestoreOp(),
        ];
    }

    /// <summary>The frame, and behind it the clip that everything else stands in: a frame too low cuts what it holds.</summary>
    private void Frame()
    {
        _ops.Add(new IrFillRectOp(_rect, White));
        if (_looks.Whole.Fill is not null)
        {
            SlicerInk.Fill(_ops, _rect, _looks.Whole.Fill, straight: false);
        }

        SlicerLines lines = _looks.Whole.Lines;
        double right = _rect.X + _rect.W;
        double bottom = _rect.Y + _rect.H;
        const double half = LinePt / 2.0;
        Line(_rect.X, _rect.Y - half, _rect.X, bottom + half, lines.Left);
        Line(right, _rect.Y - half, right, bottom + half, lines.Right);
        Line(_rect.X - half, _rect.Y, right + half, _rect.Y, lines.Top);
        Line(_rect.X - half, bottom, right + half, bottom, lines.Bottom);
        _ops.Add(new IrSaveOp());
        _ops.Add(new IrClipRectOp(_rect));
    }

    private void Header(SlicerTexts writer, ReportLocation where)
    {
        if (!_timeline.ShowHeader)
        {
            return;
        }

        double line = _rect.Y + _rows.HeaderLine;
        Paint(
            new IrRect(_rect.X + LabelInset, _rect.Y + LabelInset, _rect.W - (2.0 * LabelInset), _rows.HeaderLine),
            _looks.Header);

        // The line under the header is the one around the timeline, whatever the header states for its own box.
        Line(_rect.X + Edge, line, _rect.X + _rect.W - Edge, line, _looks.Whole.Lines.Bottom);

        // Measured: a caption of two lines is its first one, with the dots behind it.
        string caption = _timeline.Caption;
        int end = caption.AsSpan().IndexOfAny('\r', '\n');
        CellFont font = _looks.Header.Font;
        _texts.Add(new SlicerText(
            writer.FittedWords(end < 0 ? caption : caption[..end] + "…", font, _rect.W - CaptionEnd - Edge, where),
            font,
            _rect.X + Edge,
            writer.Centred(font, _rect.Y + _rows.CaptionMiddle, where)));
    }

    /// <summary>What is selected, in words, and the name of the level.</summary>
    private void Labels(SlicerTexts writer, ReportLocation where)
    {
        double baseline = _rect.Y + _rows.Selection;
        double right = _rect.X + _rect.W;
        string level = _timeline.Level.ToString().ToUpperInvariant();
        if (_timeline.ShowSelectionLabel)
        {
            CellFont font = _looks.SelectionLabel.Font;
            double room = _rect.W - Edge - (_timeline.ShowTimeLevel
                ? LevelEnd + writer.WidthPt(level, _looks.Level.Font, where) + SelectionEnd
                : Edge);

            // Excel has a blank behind it, which needs its room as well.
            string selected = writer.FittedWords(Selected(_timeline) + " ", font, room, where).TrimEnd(' ');
            _texts.Add(new SlicerText(selected, font, _rect.X + Edge, baseline));
        }

        if (_timeline.ShowTimeLevel)
        {
            _texts.Add(new SlicerText(level, _looks.Level.Font, right - LevelEnd, baseline, EndsThere: true));
            double middle = _rect.Y + _rows.Triangle;
            Fill([(right - 14.34, middle - 1.5), (right - 9.06, middle - 1.5), (right - 11.7, middle + 1.5)], Triangle);
        }
    }

    private void ScrollBar()
    {
        double blocks = _rect.Y + _rows.Blocks;
        double top = blocks + (_timeline.ShowScrollBar ? TimelineRows.ScrollBarUnderBlocks : 0.06);
        double right = _rect.X + _rect.W;
        double from = _rect.X + 18.0;
        double length = right - 16.6 - from;
        double days = _timeline.End.DayNumber - _timeline.First.DayNumber;
        double view = Math.Max(0.0, Right - Left) / _perDay;
        if (_timeline.ShowScrollBar && length > 0.0)
        {
            Rgba bar = Light(ColourOf(_looks.SelectedBlock.Fill) ?? Rgba.White);
            double first = Along(_timeline.Selection?.First ?? _timeline.First);
            double last = Along(_timeline.Selection is { } days1 ? Next(days1.Last) : _timeline.End);
            _ops.Add(new IrFillRectOp(new IrRect(from + first, top + 2.94, last - first, 5.28), bar.Value));

            if (view < days)
            {
                double width = Math.Min(Math.Max(LeastThumb, view / days * length), length);
                double x = Math.Clamp(Along(_start), 0.0, Math.Max(0.0, length - 1.4 - width));
                Box(new IrRect(from + x, top, width, ArrowHeight));
            }
        }

        Box(new IrRect(_rect.X + 6.06, top, ArrowWidth, ArrowHeight));
        Fill([(_rect.X + 13.56, top + 2.94), (_rect.X + 13.56, top + 8.94), (_rect.X + 9.84, top + 5.94)], Arrow);
        Box(new IrRect(right - 16.62, top, ArrowWidth, ArrowHeight));
        Fill([(right - 12.96, top + 2.94), (right - 12.96, top + 8.94), (right - 9.24, top + 5.94)], Arrow);

        double Along(DateOnly day) =>
            Math.Clamp(day.DayNumber - _timeline.First.DayNumber, 0.0, days) / days * length;
    }

    /// <summary>The blocks and the labels over them, cut at the edges of the view.</summary>
    private void Axis(SlicerTexts writer, ReportLocation where)
    {
        var view = new IrRect(Left, _rect.Y, Right - Left, _rect.H);
        if (!(view.W > 0.0))
        {
            return;
        }

        double top = _rect.Y + _rows.Blocks;
        double labelEnd = view.X + view.W - LabelEnd;
        List<(double From, double To, DateOnly Start, DateOnly Next)> blocks = [];
        List<(double X, string Text)> upper = [];
        for (DateOnly start = StartOf(_start); start < _timeline.End && At(start) < Right;)
        {
            DateOnly next = After(start);
            blocks.Add((At(start), At(next) - BlockGap, start, next));
            string second = SecondLabel(start);
            Label(_looks.SecondLabel.Font, second, second, At(start), _rows.SecondLabels);
            if (At(start) >= Left - 0.01 && (upper.Count == 0 || IsNew(start)) && FirstLabel(start) is { } first)
            {
                upper.Add((At(start), first));
            }

            if (next <= start)
            {
                break;
            }

            start = next;
        }

        CellFont font = _looks.FirstLabel.Font;
        for (int at = 0; at < upper.Count; at++)
        {
            // Measured: one too long for the days before the next, or for what is left of the view, has dots at its end.
            // Where there is no room for a letter and the dots, the view cuts it, as it does the labels below.
            (double x, string text) = upper[at];
            double end = Math.Min(at + 1 < upper.Count ? upper[at + 1].X : labelEnd, labelEnd);
            string fitted = writer.FittedWords(text, font, end - x - LabelInset, where);
            Label(font, fitted.Length > 0 ? fitted : text, text, x, _rows.FirstLabels);
        }

        (double from, double to) = _timeline.Selection is { } selection
            ? (Math.Max(At(selection.First), Left), Math.Min(At(Next(selection.Last)), Right))
            : (Left, Right);
        _ops.Add(new IrSaveOp());
        _ops.Add(new IrClipRectOp(view));
        foreach ((double left, double right, _, _) in blocks)
        {
            if (left < from || right > to)
            {
                Block(left, right, _looks.UnselectedBlock);
            }
        }

        if (to > from)
        {
            var selected = new IrRect(from, top, to - from, TimelineRows.BlockHeight);
            _ops.Add(new IrClipRectOp(selected));
            if (blocks.Count > 0)
            {
                Paint(selected with { W = Math.Max(0.0, Math.Min(to, blocks[^1].To) - from) }, _looks.SelectedGap);
            }

            foreach ((double left, double right, _, _) in blocks)
            {
                if (right > from && left < to)
                {
                    Block(left, right, _looks.SelectedBlock);
                }
            }
        }

        _ops.Add(new IrRestoreOp());

        void Label(CellFont font, string text, string whole, double x, double baseline)
        {
            if (x + LabelInset >= labelEnd)
            {
                return;
            }

            // Only a label that reaches the edge of the view is clipped there; the others lie inside.
            bool cut = x < view.X || (text == whole && x + (font.SizePt * text.Length) > labelEnd);
            _texts.Add(new SlicerText(
                text, font, x + LabelInset, _rect.Y + baseline, cut ? view with { W = Math.Max(0.0, labelEnd - view.X) } : null));
        }

        void Block(double left, double right, SlicerLook look) =>
            Paint(new IrRect(left, top, right - left, TimelineRows.BlockHeight), look);
    }

    /// <summary>The fill of a part and the line around it, where the style has them.</summary>
    private void Paint(IrRect box, SlicerLook look)
    {
        if (look.Fill is not null)
        {
            SlicerInk.Fill(_ops, box, look.Fill, straight: false);
        }

        if (look.Lines.Left is { } line)
        {
            Outline(box, (line.Color ?? Rgba.Black).Value);
        }
    }

    private double At(DateOnly day) => Left + ((day.DayNumber - _start.DayNumber) * _perDay);

    private void Line(double x1, double y1, double x2, double y2, BorderEdge? edge)
    {
        if (SlicerInk.IsDrawn(edge) && (x2 > x1 || y2 > y1))
        {
            _ops.Add(new IrLineOp(x1, y1, x2, y2, (edge!.Color ?? Rgba.Black).Value, LinePt, null));
        }
    }

    /// <summary>A white box with a grey line: an arrow of the scroll bar, or its thumb.</summary>
    private void Box(IrRect box)
    {
        _ops.Add(new IrFillRectOp(box, White));
        Outline(box, ArrowBox);
    }

    private void Outline(IrRect box, uint colour)
    {
        IrPathSeg[] path =
        [
            new('M', [box.X, box.Y]),
            new('L', [box.X + box.W, box.Y]),
            new('L', [box.X + box.W, box.Y + box.H]),
            new('L', [box.X, box.Y + box.H]),
            new('Z', []),
        ];
        _ops.Add(new IrStrokePathOp(path, colour, LinePt, null));
    }

    private void Fill((double X, double Y)[] corners, uint colour) => _ops.Add(new IrFillPathOp(
        [.. corners.Select(static (corner, at) => new IrPathSeg(at == 0 ? 'M' : 'L', [corner.X, corner.Y])), new IrPathSeg('Z', [])],
        colour,
        IrFillRule.Nonzero));

    private DateOnly StartOf(DateOnly day) => _timeline.Level switch
    {
        TimelineLevel.Years => new DateOnly(day.Year, 1, 1),
        TimelineLevel.Quarters => new DateOnly(day.Year, (3 * ((day.Month - 1) / 3)) + 1, 1),
        TimelineLevel.Months => new DateOnly(day.Year, day.Month, 1),
        _ => day,
    };

    private DateOnly After(DateOnly start)
    {
        int months = _timeline.Level switch
        {
            TimelineLevel.Years => 12,
            TimelineLevel.Quarters => 3,
            TimelineLevel.Months => 1,
            _ => 0,
        };
        return months == 0
            ? Next(start)
            : ((start.Year * 12) + start.Month - 1 + months) / 12 > DateOnly.MaxValue.Year ? DateOnly.MaxValue : start.AddMonths(months);
    }

    private static DateOnly Next(DateOnly day) => day == DateOnly.MaxValue ? day : day.AddDays(1);

    /// <summary>Whether the upper row has a label of its own over this block.</summary>
    private bool IsNew(DateOnly start) => _timeline.Level == TimelineLevel.Days ? start.Day == 1 : start.Month == 1;

    private string? FirstLabel(DateOnly start) => _timeline.Level switch
    {
        TimelineLevel.Years => null,
        TimelineLevel.Days => start.ToString("MMM yyyy", English).ToUpperInvariant(),
        _ => start.Year.ToString(English),
    };

    private string SecondLabel(DateOnly start) => _timeline.Level switch
    {
        TimelineLevel.Years => start.Year.ToString(English),
        TimelineLevel.Quarters => "Q" + Quarter(start),
        TimelineLevel.Months => start.ToString("MMM", English).ToUpperInvariant(),
        _ => start.Day.ToString(English),
    };

    private static string Quarter(DateOnly day) => (((day.Month - 1) / 3) + 1).ToString(English);

    /// <summary>The selection in words, in the steps it was made in.</summary>
    internal static string Selected(Timeline timeline)
    {
        if (timeline.Selection is not { } selection)
        {
            return "All Periods";
        }

        (DateOnly first, DateOnly last) = (selection.First, selection.Last);
        bool year = first.Year == last.Year;
        return timeline.SelectionLevel switch
        {
            TimelineLevel.Years => year ? Text(first, "yyyy") : $"{Text(first, "yyyy")} - {Text(last, "yyyy")}",
            TimelineLevel.Quarters => (year && Quarter(first) == Quarter(last), year) switch
            {
                (true, _) => $"Q{Quarter(first)} {Text(first, "yyyy")}",
                (_, true) => $"Q{Quarter(first)} - Q{Quarter(last)} {Text(first, "yyyy")}",
                _ => $"Q{Quarter(first)} {Text(first, "yyyy")} - Q{Quarter(last)} {Text(last, "yyyy")}",
            },
            TimelineLevel.Months => (year && first.Month == last.Month, year) switch
            {
                (true, _) => Text(first, "MMM yyyy"),
                (_, true) => $"{Text(first, "MMM")} - {Text(last, "MMM yyyy")}",
                _ => $"{Text(first, "MMM yyyy")} - {Text(last, "MMM yyyy")}",
            },
            _ when first == last => Text(first, "MMM d, yyyy"),
            _ when year && first.Month == last.Month => $"{Text(first, "MMM d")} - {Text(last, "%d")} {Text(last, "yyyy")}",
            _ when year => $"{Text(first, "MMM d")} - {Text(last, "MMM d, yyyy")}",
            _ => $"{Text(first, "MMM d, yyyy")} - {Text(last, "MMM d, yyyy")}",
        };

        static string Text(DateOnly day, string format) => day.ToString(format, English);
    }

    /// <summary>
    /// The colour whose light shade the selection on the scroll bar has: the one of the selected periods, the last one of
    /// a gradient. A pattern has none.
    /// </summary>
    private static Rgba? ColourOf(DxfFill? fill) => fill switch
    {
        { Gradient: { Stops.Count: > 0 } gradient } => gradient.Stops[^1].Color,
        { Pattern: null or PatternType.Solid } => fill.Background,
        _ => null,
    };

    /// <summary>A colour as light as Excel makes the selection on the scroll bar: the same hue, nine tenths light.</summary>
    private static Rgba Light(Rgba colour)
    {
        const double lightness = 0.9;
        double most = Math.Max(colour.R, Math.Max(colour.G, colour.B)) / 255.0;
        double least = Math.Min(colour.R, Math.Min(colour.G, colour.B)) / 255.0;
        double sum = most + least;
        double chroma = most - least;
        double saturation = chroma <= 0.0 ? 0.0 : chroma / (sum < 1.0 ? sum : 2.0 - sum);
        double range = 2.0 * (1.0 - lightness) * saturation;
        return Rgba.FromRgb(Channel(colour.R), Channel(colour.G), Channel(colour.B));

        byte Channel(byte value) => (byte)Math.Round(
            255.0 * (lightness - (range / 2.0) + (chroma <= 0.0 ? 0.0 : range * ((value / 255.0) - least) / chroma)),
            MidpointRounding.AwayFromZero);
    }
}
