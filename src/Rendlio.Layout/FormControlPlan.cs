using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>One entry of a list or a drop-down, laid out.</summary>
/// <param name="Ops">Its text, from the left at nought and with its baseline at nought.</param>
/// <param name="WidthPt">How wide the text is.</param>
/// <param name="IsChosen">Whether it is chosen.</param>
internal sealed record FormControlEntry(IReadOnlyList<IrOp> Ops, double WidthPt, bool IsChosen);

/// <summary>One form control layer 7 will draw (FS-03 §14.4).</summary>
/// <remarks>
/// Every length is one that Excel prints at 100 %, in points of the sheet and so scaled with the page. Many are whole
/// dots of its printer, 0.12 pt each. A few are the same on the paper at every scale or go by its square, and those say
/// so.
/// </remarks>
/// <param name="rect">Its rectangle in sheet points.</param>
/// <param name="kind">What it is.</param>
/// <param name="box">What is drawn behind it, or <see langword="null"/>.</param>
/// <param name="words">Its words, in its own box, or <see langword="null"/>.</param>
internal sealed class FormControlPlan(IrRect rect, FormControlKind kind, LegacyBox? box, ShapeTextOp? words) : IChartFramePlan
{
    /// <summary>How far right of the control the words of a check box or an option button begin, their inset not counted.</summary>
    internal const double WordsLeftPt = 72 * Dot;

    private const uint Black = 0x000000FFu;
    private const uint White = 0xFFFFFFFFu;
    private const uint Face = 0xF0F0F0FFu;
    private const uint Shade = 0xA0A0A0FFu;
    private const uint Track = 0xC8C8C8FFu;

    /// <summary>A dot of Excel's printer at 600 to the inch.</summary>
    private const double Dot = 0.12;

    // A check box, and the circle of an option button.
    private const double MarkPt = 45 * Dot;
    private const double MarkLeftPt = 18 * Dot;
    private const double MarkLinePt = 4 * Dot;
    private const double ChoicePt = 27 * Dot;

    // The line of a group box, the frame around a chosen row, and the straight part of an arrow.
    private const double BoldLinePt = 8 * Dot;

    // A list.
    private const double RowsTopPt = 0.2;
    private const double EntryLeftPt = 1.8;
    private const double EntryBaselinePt = 8.6;
    private const double EntryHeightPt = 10.5;
    private const double ListBarPt = 14.9;
    private const double ListRightPt = 15.0;

    /// <summary>The state of a check box or an option button.</summary>
    internal FormControlState State { get; init; }

    /// <summary>Whether a scroll bar lies across.</summary>
    internal bool Horizontal { get; init; }

    /// <summary>Where the thumb of a scroll bar stands, from 0 to 1; <see langword="null"/> for none.</summary>
    internal double? Position { get; init; }

    /// <summary>How many values a scroll bar has. The more, the shorter its thumb.</summary>
    internal double Values { get; init; } = 1.0;

    /// <summary>Whether the sheet prints in black and white (§5.5), where a scroll bar with a thumb has other greys.</summary>
    internal bool InBlackAndWhite { get; init; }

    /// <summary>The rows of a list from the first it shows, or the chosen entry of a drop-down.</summary>
    internal IReadOnlyList<FormControlEntry> Entries { get; init; } = [];

    /// <summary>How many entries stand above the first that a list shows.</summary>
    internal int First { get; init; }

    /// <summary>How many entries a list has.</summary>
    internal int Count { get; init; }

    /// <summary>How many rows a list has. They are as high as it takes to fill it, and with 0 there is a bold line around none.</summary>
    internal int Rows { get; init; }

    /// <summary>How wide a text is.</summary>
    /// <param name="ops">Its ops.</param>
    /// <returns>The sum of what its glyphs advance.</returns>
    internal static double WidthOf(IEnumerable<IrOp> ops) =>
        ops.OfType<IrTextOp>().Sum(static text => text.Glyphs.Sum(static glyph => glyph.AdvPt));

    /// <inheritdoc/>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip)
    {
        double scale = transform.Scale;
        double left = transform.MapX(rect.X);
        double top = transform.MapY(rect.Y);
        var drawing = new Drawing(new IrRect((clip.X - left) / scale, (clip.Y - top) / scale, clip.W / scale, clip.H / scale));
        switch (kind)
        {
            case FormControlKind.CheckBox:
                CheckBox(drawing);
                break;

            case FormControlKind.OptionButton:
                OptionButton(drawing);
                break;

            case FormControlKind.GroupBox:
                GroupBox(drawing, scale);
                break;

            case FormControlKind.Button:
                Button(drawing);
                break;

            case FormControlKind.DropDown:
                DropDown(drawing);
                break;

            case FormControlKind.ListBox:
                List(drawing, scale);
                break;

            case FormControlKind.ScrollBar:
                ScrollBar(drawing);
                break;

            case FormControlKind.Spinner:
                Spinner(drawing);
                break;

            default:
                drawing.Text(words);
                break;
        }

        return
        [
            .. box is null ? [] : new EmbeddedObjectPlan(rect, box, picture: null).Paint(transform, clip),
            .. drawing.Ops.Select(op => PageContent.Place(op, left, top, scale)),
        ];
    }

    private void CheckBox(Drawing drawing)
    {
        double y = (rect.H - MarkPt) / 2.0;
        drawing.Fill(MarkLeftPt, y, MarkPt, MarkPt, Black);
        drawing.Fill(
            MarkLeftPt + MarkLinePt,
            y + MarkLinePt,
            MarkPt - (2.0 * MarkLinePt),
            MarkPt - (2.0 * MarkLinePt),
            State == FormControlState.Mixed ? 0x808080FFu : White);
        if (State == FormControlState.On)
        {
            drawing.Fill(
                Black,
                [(13, 23), (16, 23), (21.5, 29), (31, 13), (34, 13), (34, 17), (23, 34), (20, 34), (13, 27)],
                MarkLeftPt,
                y);
        }

        drawing.Text(words);
    }

    private void OptionButton(Drawing drawing)
    {
        double x = MarkLeftPt + (MarkPt / 2.0);
        double y = rect.H / 2.0;
        drawing.Disc(x, y, MarkPt, Black);
        drawing.Disc(x, y, MarkPt - (2.0 * MarkLinePt), White);
        if (State == FormControlState.On)
        {
            drawing.Disc(x, y, ChoicePt, Black);
        }

        drawing.Text(words);
    }

    /// <summary>
    /// A frame with its words in a gap of the line. The gap is as wide as all of them in one row, and it and where the
    /// words stand go by the square of the page's scale.
    /// </summary>
    private void GroupBox(Drawing drawing, double scale)
    {
        double from = 0.0;
        double to = 0.0;
        if (words is not null)
        {
            from = 6.0 * scale;
            to = Math.Min(from + ((WidthOf(words.Ops) + 8.0) * scale), rect.W - from);
        }

        drawing.Fill(0.0, 0.0, to > from ? from : rect.W, BoldLinePt, Black);
        if (to > from)
        {
            drawing.Fill(to, 0.0, rect.W - to, BoldLinePt, Black);
        }

        drawing.Fill(0.0, 0.0, BoldLinePt, rect.H, Black);
        drawing.Fill(rect.W - BoldLinePt, 0.0, BoldLinePt, rect.H, Black);
        drawing.Fill(0.0, rect.H - BoldLinePt, rect.W, BoldLinePt, Black);
        drawing.Text(words, 7.2 * scale, -5.16 * scale);
    }

    private void Button(Drawing drawing)
    {
        var line = new IrRect(Dot / 2.0, Dot / 2.0, rect.W - Dot, rect.H - Dot);
        if (line is { W: > 0.0, H: > 0.0 })
        {
            List<IrPathSeg> outline = FigurePaths.Rounded(line, 4.8);
            drawing.Ops.Add(new IrFillPathOp(outline, White, IrFillRule.Nonzero));
            drawing.Ops.Add(new IrStrokePathOp(outline, Black, Dot));
        }

        drawing.Text(words);
    }

    private void DropDown(Drawing drawing)
    {
        drawing.Frame(rect.W, rect.H);
        double button = Math.Min(rect.H, rect.W) - 0.2;
        double left = rect.W - button;
        if (Entries is [{ } entry])
        {
            drawing.Text(
                new ShapeTextOp(
                    [.. entry.Ops.Select(op => PageContent.Place(op, EntryLeftPt, (rect.H / 2.0) + 3.5, 1.0))],
                    new ShapeTextClip(new IrRect(Dot, Dot, Math.Max(0.0, left - Dot), Math.Max(0.0, rect.H - (2.0 * Dot))), true, true)));
        }

        drawing.Fill(left, 0.0, button, rect.H, Face);
        drawing.Fill(rect.W - (2.0 * Dot), 0.0, 2.0 * Dot, rect.H, Shade);
        drawing.Fill(left, rect.H - Dot, button, Dot, Shade);
        drawing.Arrow(left + (button / 2.0), (rect.H / 2.0) + 0.57, button / 2.0, up: false);
    }

    private void Spinner(Drawing drawing)
    {
        double half = rect.H / 2.0;
        double arrow = Math.Min(rect.W, half) / 2.0;
        drawing.Fill(0.0, 0.0, rect.W, rect.H, Face);
        drawing.Fill(rect.W - Dot, 0.0, Dot, rect.H, Shade);
        drawing.Fill(0.0, half - (2.0 * Dot), rect.W, 2.0 * Dot, Shade);
        drawing.Fill(0.0, rect.H - Dot, rect.W, Dot, Shade);
        drawing.Arrow(rect.W / 2.0, (half / 2.0) + 0.5, arrow, up: true);
        drawing.Arrow(rect.W / 2.0, half + (half / 2.0) + 0.5, arrow, up: false);
    }

    private void ScrollBar(Drawing drawing)
    {
        double thick = Horizontal ? rect.H : rect.W;
        double length = Horizontal ? rect.W : rect.H;
        double end = Math.Min(thick, length / 2.0);
        if (length < 2.0 * thick)
        {
            Across(0.0, length, Face);
            return;
        }

        uint blank = InBlackAndWhite ? Face : White;
        Across(0.0, length, Position is null ? Face : blank);

        // The track, with one line of dots along its left or upper side.
        double track = length - (2.0 * end);
        Across(end, track, Position is null ? White : InBlackAndWhite ? Track : 0xCCCCCCFFu);
        drawing.Fill(Horizontal ? end : 0.0, Horizontal ? 0.0 : end, Horizontal ? track : Dot, Horizontal ? Dot : track, 0x666666FFu);
        if (Position is { } position)
        {
            // It is drawn eight dots longer than it counts, and so reaches over the end of its track.
            double thumb = Math.Max(8 * Dot, track / Values);
            double at = end + ((track - thumb) * position);
            Across(at, thumb - Dot, blank);
            Across(at + thumb - Dot, 8 * Dot, InBlackAndWhite ? 0xA7A7A7FFu : 0xAAAAAAFFu);
            Across(at + thumb + (7 * Dot), Dot, Black);
        }

        void Across(double at, double along, uint colour)
        {
            if (Horizontal)
            {
                drawing.Fill(at, 0.0, along, thick, colour);
            }
            else
            {
                drawing.Fill(0.0, at, thick, along, colour);
            }
        }
    }

    /// <summary>A list, with a bar whose width goes by the square of the page's scale.</summary>
    private void List(Drawing drawing, double scale)
    {
        double right = rect.W - ListRightPt;
        double bar = ListBarPt * scale;
        drawing.Frame(rect.W, rect.H);
        if (Rows == 0)
        {
            drawing.Fill(0.0, 0.0, rect.W - bar, BoldLinePt, Black);
            drawing.Fill(0.0, rect.H - BoldLinePt, rect.W - bar, BoldLinePt, Black);
            drawing.Fill(0.0, 0.0, BoldLinePt, rect.H, Black);
            ListBar(drawing, bar);
            return;
        }

        double pitch = (rect.H - 0.5) / Rows;
        int from = 0;
        int to = 0;
        if (pitch > 0.0)
        {
            // Only what this page can show of a list that is higher than a page. One no higher than its line has no room
            // for a row, and 0 / 0 is no number.
            from = (int)Math.Clamp(Math.Floor(drawing.Region.Y / pitch) - 1.0, 0.0, Entries.Count);
            to = (int)Math.Clamp(Math.Ceiling((drawing.Region.Y + drawing.Region.H) / pitch) + 1.0, from, Entries.Count);
        }

        for (int at = from; at < to; at++)
        {
            FormControlEntry entry = Entries[at];
            double top = RowsTopPt + (at * pitch);
            if (entry.IsChosen)
            {
                drawing.Fill(0.0, top, right, BoldLinePt, Black);
                drawing.Fill(0.0, Math.Max(top, top + pitch - BoldLinePt), right, BoldLinePt, Black);
                drawing.Fill(0.0, top, BoldLinePt, pitch, Black);
                drawing.Fill(right - BoldLinePt, top, BoldLinePt, pitch, Black);

                // The white behind the text covers the line above it, most of the one under it where the rows are low, and
                // the one at the end where the text is long.
                drawing.Fill(EntryLeftPt, top, Math.Min(entry.WidthPt, right - EntryLeftPt), Math.Min(EntryHeightPt, pitch), White);
            }

            drawing.Text(new ShapeTextOp(
                [.. entry.Ops.Select(op => PageContent.Place(op, EntryLeftPt, top + EntryBaselinePt, 1.0))],
                new ShapeTextClip(new IrRect(Dot, top, Math.Max(0.0, right - Dot), pitch), true, true)));
        }

        // On a page that is made smaller a strip is left between the rows and the bar, with a bold line at the top and at
        // the bottom; on a larger one the bar covers the rows.
        drawing.Fill(right, 0.0, ListRightPt - bar, BoldLinePt, Black);
        drawing.Fill(right, rect.H - BoldLinePt, ListRightPt - bar, BoldLinePt, Black);
        ListBar(drawing, bar);
    }

    private void ListBar(Drawing drawing, double bar)
    {
        double left = rect.W - bar;
        if (rect.H < bar)
        {
            // Not even one end of it has room, and only its outline is left.
            const uint outline = 0x666666FFu;
            drawing.Fill(left, 0.0, bar, BoldLinePt, outline);
            drawing.Fill(left, rect.H - BoldLinePt, bar, BoldLinePt, outline);
            drawing.Fill(left, 0.0, BoldLinePt, rect.H, outline);
            drawing.Fill(rect.W - BoldLinePt, 0.0, BoldLinePt, rect.H, outline);
            return;
        }

        if (rect.H < 2.0 * bar)
        {
            drawing.Fill(left, 0.0, bar, rect.H, Face);
            return;
        }

        double track = rect.H - (2.0 * bar);
        drawing.Fill(left, 0.0, bar, bar, Face);
        drawing.Fill(left, rect.H - bar, bar, bar, Face);
        if (Count <= Rows)
        {
            drawing.Fill(left, bar, bar - Dot, track, White);
            return;
        }

        // The thumb is a little longer than its share, and so past the end of the track in a list scrolled to its last entry.
        double thumb = Math.Min(track, Math.Max(8 * Dot, track * Rows / Count) + (8 * Dot));
        double before = track * First / Count;
        drawing.Fill(left, bar, bar, before, Track);
        drawing.Fill(left, bar + before, bar, thumb, Face);
        drawing.Fill(left, bar + before + thumb - (9 * Dot), bar, 8 * Dot, Shade);
        drawing.Fill(left, bar + before + thumb - Dot, bar, Dot, Black);
        drawing.Fill(left, bar + before + thumb, bar, track - before - thumb, Track);
    }

    /// <summary>The ops of one control in its own box.</summary>
    /// <param name="region">What the page shows of that box.</param>
    private sealed class Drawing(IrRect region)
    {
        internal IrRect Region => region;

        internal List<IrOp> Ops { get; } = [];

        internal void Fill(double x, double y, double width, double height, uint colour)
        {
            if (width > 0.0 && height > 0.0)
            {
                Ops.Add(new IrFillRectOp(new IrRect(x, y, width, height), colour));
            }
        }

        /// <summary>A polygon whose corners are counted in dots from one place.</summary>
        internal void Fill(uint colour, (double X, double Y)[] corners, double x, double y) =>
            Ops.Add(new IrFillPathOp(
                FigurePaths.Polygon([.. corners.Select(corner => (x + (corner.X * Dot), y + (corner.Y * Dot)))]),
                colour,
                IrFillRule.Nonzero));

        /// <summary>White with a line of one dot around it.</summary>
        internal void Frame(double width, double height)
        {
            Fill(0.0, 0.0, width, height, Black);
            Fill(Dot, Dot, width - (2.0 * Dot), height - (2.0 * Dot), White);
        }

        internal void Disc(double x, double y, double across, uint colour) =>
            Ops.Add(new IrFillPathOp(
                FigurePaths.Rounded(new IrRect(x - (across / 2.0), y - (across / 2.0), across, across), across / 2.0),
                colour,
                IrFillRule.Nonzero));

        /// <summary>An arrow: a triangle as high as half its width, on a straight part.</summary>
        internal void Arrow(double x, double y, double width, bool up)
        {
            if (width <= 0.0)
            {
                return;
            }

            double half = width / 2.0;
            double base_ = (half + BoldLinePt) / 2.0;
            double turn = up ? -1.0 : 1.0;
            Ops.Add(new IrFillPathOp(
                FigurePaths.Polygon(
                    (x - half, y - (turn * base_)),
                    (x + half, y - (turn * base_)),
                    (x + half, y - (turn * (base_ - BoldLinePt))),
                    (x, y + (turn * base_)),
                    (x - half, y - (turn * (base_ - BoldLinePt)))),
                Black,
                IrFillRule.Nonzero));
        }

        /// <summary>A text in its clip, moved by so much.</summary>
        internal void Text(ShapeTextOp? text, double right = 0.0, double down = 0.0)
        {
            if (text is null)
            {
                return;
            }

            IReadOnlyList<IrOp> ops = text.On(new FrameTransform(right, down, 1.0), Region);
            if (text.Turned is not null && ops.Count == 0)
            {
                // The page shows the control and none of its letters.
                return;
            }

            if (text.Clip is { } clip)
            {
                Ops.Add(new IrSaveOp());
                Ops.Add(new IrClipRectOp(new IrRect(
                    clip.Horizontal ? clip.Rect.X : Region.X,
                    clip.Vertical ? clip.Rect.Y : Region.Y,
                    clip.Horizontal ? clip.Rect.W : Region.W,
                    clip.Vertical ? clip.Rect.H : Region.H)));
            }

            Ops.AddRange(ops.Select(op => PageContent.Place(op, right, down, 1.0)));
            if (text.Clip is not null)
            {
                Ops.Add(new IrRestoreOp());
            }
        }
    }
}
