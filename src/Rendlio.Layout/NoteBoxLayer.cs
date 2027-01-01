using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// The notes that are printed as displayed (FS-03 §16.2): each in its box, with the line and the arrow that point at
/// its cell.
/// </summary>
/// <remarks>
/// They lie over everything else on the sheet and are cut at no margin, so they are drawn when the clip of the page is
/// closed. Everything is measured in printer pixels, of which 600 are an inch.
/// </remarks>
internal sealed class NoteBoxLayer
{
    private const double Pixel = PrintedGrid.PrinterPixelPt;

    /// <summary>
    /// The room between a box that has no line and its text, at every scale. One with a line keeps half of its width, and
    /// one that states margins these alone.
    /// </summary>
    private const int BareInsetPx = 8;

    /// <summary>Where the arrow points: this far right of the cell's right edge and below its upper one.</summary>
    private const double TipRightPt = 7.3 * Pixel;

    private const double TipDownPt = 8.9 * Pixel;

    /// <summary>How long the head of the arrow is, how wide at its foot, and how far from the tip the line ends.</summary>
    private const double HeadPt = 6.0;

    private const double HeadWidthPt = 6.0;

    private const double LineEndPt = 4.0;

    /// <summary>The width of the line to the cell, at every scale.</summary>
    private const double PointerWidthPt = 0.14;

    private readonly SheetAxisMetrics _metrics;
    private readonly NoteText _text;
    private readonly List<PlacedNote> _notes;
    private readonly Sheet _sheet;
    private bool _drawn;

    private NoteBoxLayer(SheetAxisMetrics metrics, NoteText text, List<PlacedNote> notes, Sheet sheet)
    {
        _metrics = metrics;
        _text = text;
        _notes = notes;
        _sheet = sheet;
    }

    /// <summary>Places the boxes of a sheet.</summary>
    /// <param name="sheet">The sheet, paginated.</param>
    /// <param name="normalFace">The Normal style's resolved font.</param>
    /// <param name="normalSizePt">Its size, in points.</param>
    /// <param name="text">The text of the notes.</param>
    /// <returns>The layer, or <see langword="null"/> for a sheet that prints no note as displayed.</returns>
    internal static NoteBoxLayer? Plan(SheetPages sheet, ResolvedFont normalFace, double normalSizePt, NoteText text)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(normalFace);
        ArgumentNullException.ThrowIfNull(text);

        IReadOnlyList<ShownNote> shown = PrintedNotes.Shown(sheet.Sheet);
        if (shown.Count == 0 || sheet.Areas.Count == 0)
        {
            return null;
        }

        SheetAxisMetrics metrics = DrawingLayer.Metrics(sheet, normalFace, normalSizePt);
        var merges = new MergeIndex(sheet.Sheet.Merges);
        List<PlacedNote> notes = [];
        foreach (ShownNote note in shown)
        {
            // A box over hidden rows or columns alone has no size and is not there.
            if (AnchorGeometry.Rect(note.Anchor, metrics) is { W: > 0.0, H: > 0.0 } rect
                && AnchorGeometry.CellsOf(note.Anchor) is { } taken)
            {
                // Of merged cells the arrow points at the corner they have together.
                CellRef cell = note.Note.Cell;
                CellRange cells = merges.Covering(cell.Row1, cell.Col1) ?? new CellRange(cell, cell);
                notes.Add(new PlacedNote(
                    note.Note,
                    note.Box,
                    rect,
                    taken,
                    metrics.ColumnOffsetPt(cells.To.Col1 + 1),
                    metrics.RowOffsetPt(cells.From.Row1)));
            }
        }

        return notes.Count > 0 ? new NoteBoxLayer(metrics, text, notes, sheet.Sheet) : null;
    }

    /// <summary>The notes of one page.</summary>
    /// <param name="placement">The page.</param>
    /// <param name="area">The print area it belongs to.</param>
    /// <param name="titleWidthPt">The width of the repeated columns; 0 where the page repeats none.</param>
    /// <param name="titleHeightPt">The height of the repeated rows, likewise.</param>
    /// <param name="setup">The sheet's page setup.</param>
    /// <returns>The ops, in page coordinates.</returns>
    internal IReadOnlyList<IrOp> Page(
        PagePlacement placement,
        AreaPages area,
        double titleWidthPt,
        double titleHeightPt,
        ResolvedPageSetup setup)
    {
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(area);
        ArgumentNullException.ThrowIfNull(setup);

        List<IrOp> ops = [];
        var paper = new IrRect(0.0, 0.0, setup.PaperWPt, setup.PaperHPt);
        foreach ((FrameTransform transform, IrRect shown, CellRange cells) in DrawingLayer.Regions(_metrics, placement.ForDrawings, area, titleWidthPt, titleHeightPt))
        {
            // A page whose columns or rows are all hidden shows nothing.
            if (shown is not { W: > 0.0, H: > 0.0 })
            {
                continue;
            }

            foreach (PlacedNote note in _notes)
            {
                // A box that takes a cell of the page, a hidden one too, is drawn whole; of one beside it nothing is, its
                // line neither. Asked by distances, a box that ends where its page does was on the next one as well
                // whenever the sums of the two edges differed in their last bit.
                if (note.Takes(cells))
                {
                    Paint(ops, note, transform.Map(note.Rect), transform, shown, paper);
                }
            }
        }

        _drawn |= ops.Count > 0;
        return ops;
    }

    /// <summary>Whether a page writes the text of a note on its own part of the sheet, and not only on what it repeats (§11.4).</summary>
    /// <param name="frame">The page's rows and columns.</param>
    /// <param name="scale">The scale it is printed at.</param>
    /// <returns>The answer; a box without room for a text has none.</returns>
    internal bool HasText(PageFrame frame, double scale)
    {
        ArgumentNullException.ThrowIfNull(frame);

        PageBand rows = frame.Rows.Own;
        PageBand columns = frame.Columns.Own;
        var cells = new CellRange(new CellRef(rows.First, columns.First), new CellRef(rows.Last, columns.Last));
        return _notes.Exists(note => note.Takes(cells) && (note.Text ??= Text(note, scale)).Lines.Count > 0);
    }

    /// <summary>Records that notes were printed.</summary>
    /// <param name="report">The run accumulator.</param>
    internal void Report(ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (_drawn)
        {
            report.Add(Features.F_LAY_CommentsPrint, FeatureStatus.Rendered, ReportLocation.ForSheet(_sheet.Name));
        }
    }

    private void Paint(List<IrOp> ops, PlacedNote note, IrRect box, FrameTransform transform, IrRect shown, IrRect paper)
    {
        double scale = transform.Scale;
        NoteBox look = note.Box;
        Pointer(ops, look.ArrowColor.Value, box, transform.MapX(note.CellRightPt), transform.MapY(note.CellTopPt), scale, shown);

        if (look.Shadow is { } shadow && (look.Fill is not null || look.Line is not null))
        {
            IrRect behind = box with { X = box.X + (scale * shadow.RightPt), Y = box.Y + (scale * shadow.DownPt) };
            if (look.Fill is null && look.Line is { } bare && !shadow.IsObscured)
            {
                ops.Add(Outline(behind, bare with { Color = shadow.Color }, scale));
            }
            else
            {
                // Of an obscured one nothing is seen through the box. Behind an opaque box that is so by itself.
                bool isWhole = !shadow.IsObscured || look.Fill is { A: byte.MaxValue };
                ops.AddRange((isWhole ? [behind] : Outside(behind, box)).Select(part => new IrFillRectOp(part, shadow.Color.Value)));
            }
        }

        if (look.Fill is { } fill)
        {
            ops.Add(new IrFillRectOp(box, fill.Value));
        }

        if (look.Line is { } line)
        {
            ops.Add(Outline(box, line, scale));
        }

        note.Text ??= Text(note, scale);
        NoteTextBlock text = note.Text;
        if (text.Lines.Count == 0)
        {
            return;
        }

        // A text is written whole, as Excel writes it. Of one that is longer than that only what stands on the paper or
        // within its size beside it: a box may lie over a thousand pages.
        var near = new IrRect(
            (-paper.W - box.X) / scale, (-paper.H - box.Y) / scale, 3.0 * paper.W / scale, 3.0 * paper.H / scale);
        ops.Add(new IrSaveOp());
        ops.Add(new IrClipRectOp(new IrRect(
            box.X + (scale * text.Room.X), box.Y + (scale * text.Room.Y), scale * text.Room.W, scale * text.Room.H)));
        for (int at = FirstBelow(text.Lines, near.Y); at < text.Lines.Count && text.Lines[at].TopPt < near.Y + near.H; at++)
        {
            ops.AddRange(text.Lines[at].Ops
                .Select(op => Within(op, near)).OfType<IrOp>().Select(op => Written(PageContent.Place(op, box.X, box.Y, scale))));
        }

        ops.Add(new IrRestoreOp());
    }

    /// <summary>§5.5: on a sheet in black and white the words alone are black. The box, its shadow and its line keep their colours.</summary>
    private IrOp Written(IrOp op) => _sheet.InBlackAndWhite ? BlackAndWhite.Ink(op) : op;

    private static IrStrokePathOp Outline(IrRect box, NoteBoxLine line, double scale)
    {
        double width = Math.Max(Pixel, scale * line.WidthPt);
        return new IrStrokePathOp(
            Corners(box),
            line.Color.Value,
            width,
            line.Dash is { } dash ? [.. dash.Select(length => width * length)] : null);
    }

    /// <summary>The first line that ends below a height.</summary>
    private static int FirstBelow(IReadOnlyList<BoxLine> lines, double y)
    {
        int low = 0;
        int high = lines.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (lines[middle].TopPt + lines[middle].HeightPt > y)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return low;
    }

    /// <summary>What of an op stands in a width: a text without the letters beside that.</summary>
    private static IrOp? Within(IrOp op, IrRect width)
    {
        double right = width.X + width.W;
        switch (op)
        {
            case IrFillRectOp fill:
                return fill.Rect.X < right && fill.Rect.X + fill.Rect.W > width.X ? op : null;

            // Only where each letter is one sign: else it is not known which letters the signs are.
            case IrTextOp { Dir: IrTextDirection.Ltr } text when text.Glyphs.Count == text.Unicode.Length:
                double pen = text.XPt;
                int first = 0;
                for (; first < text.Glyphs.Count && pen + text.Glyphs[first].AdvPt <= width.X; first++)
                {
                    pen += text.Glyphs[first].AdvPt;
                }

                double end = pen;
                int last = first;
                for (; last < text.Glyphs.Count && end < right; last++)
                {
                    end += text.Glyphs[last].AdvPt;
                }

                return first == last ? null
                    : last - first == text.Glyphs.Count ? op
                    : text with { XPt = pen, Unicode = text.Unicode[first..last], Glyphs = [.. text.Glyphs.Skip(first).Take(last - first)] };

            default:
                return op;
        }
    }

    /// <summary>The line from the box to the cell and its head, cut where the cells of the page end.</summary>
    private static void Pointer(List<IrOp> ops, uint color, IrRect box, double cellRight, double cellTop, double scale, IrRect shown)
    {
        // It begins at the box's upper left corner where the box stands right of the arrow's tip, and at a right one
        // otherwise: the lower one of a box above the tip. A box over the tip has no line.
        double tipX = cellRight + TipRightPt;
        double tipY = cellTop + TipDownPt;
        bool right = box.X > tipX;
        bool above = box.Y + box.H < tipY;
        if (!right && !above && box.X + box.W >= tipX && box.Y <= tipY)
        {
            return;
        }

        double fromX = right ? box.X : box.X + box.W;
        double fromY = above && !right ? box.Y + box.H : box.Y;
        double length = Math.Sqrt(((fromX - tipX) * (fromX - tipX)) + ((fromY - tipY) * (fromY - tipY)));
        double alongX = (fromX - tipX) / length * scale;
        double alongY = (fromY - tipY) / length * scale;
        double footX = tipX + (alongX * HeadPt);
        double footY = tipY + (alongY * HeadPt);
        double sideX = -alongY * HeadWidthPt / 2.0;
        double sideY = alongX * HeadWidthPt / 2.0;
        ops.Add(new IrSaveOp());
        ops.Add(new IrClipRectOp(shown));
        ops.Add(new IrLineOp(fromX, fromY, tipX + (alongX * LineEndPt), tipY + (alongY * LineEndPt), color, PointerWidthPt));
        ops.Add(new IrFillPathOp(
            [
                new IrPathSeg('M', [tipX, tipY]),
                new IrPathSeg('L', [footX + sideX, footY + sideY]),
                new IrPathSeg('L', [footX - sideX, footY - sideY]),
                new IrPathSeg('Z', []),
            ],
            color,
            IrFillRule.Nonzero));
        ops.Add(new IrRestoreOp());
    }

    /// <summary>The text of a note at a scale, in points at 100 %: divided into lines by the room and by the letters as they are printed.</summary>
    private NoteTextBlock Text(PlacedNote note, double scale)
    {
        if (note.Note.Text.Runs.All(static run => run.Text.Length == 0))
        {
            return NoteTextBlock.Empty;
        }

        var location = ReportLocation.ForCell(_sheet.Name, note.Note.Cell.ToA1());
        CellFont normal = _text.Fonts.Normal;
        RichRun first = note.Note.Text.Runs[0];
        StyledRun opening = CellFonts.Run(string.Empty, normal, colorOverride: null, first.Props);
        NoteBoxMargins? stated = note.Box.Margins;
        double pixel = Pixel / scale;
        double above = pixel * (note.Box.Line is { } line
            ? Math.Ceiling(Math.Round(line.WidthPt / pixel, MidpointRounding.AwayFromZero) / 2.0)
            : stated is null ? BareInsetPx : 0.0);
        double beside = above + (stated is null
            ? pixel * Math.Ceiling(_text.Measures(opening, location).PrintedDigitPx(scale * opening.SizePt) / 4.0)
            : 0.0);
        NoteBoxMargins margins = stated ?? new NoteBoxMargins(0.0, 0.0, 0.0, 0.0);
        var room = new IrRect(
            beside + margins.LeftPt,
            above + margins.TopPt,
            note.Rect.W - (2.0 * beside) - margins.LeftPt - margins.RightPt,
            note.Rect.H - (2.0 * above) - margins.TopPt - margins.BottomPt);
        if (room is not { W: > 0.0, H: > 0.0 })
        {
            return NoteTextBlock.Empty;
        }

        IReadOnlyList<NoteLine> lines = _text.Lines(note.Note.Text, normal, room.W, scale, location);
        LineReach[] reaches = [.. lines.Select(line => Reach(line, location))];
        double free = room.H - reaches.Sum(static reach => reach.HeightPt);
        double between = note.Box.Vertical is VerticalAlignment.Justify or VerticalAlignment.Distributed && lines.Count > 1
            ? Math.Max(0.0, free / (lines.Count - 1))
            : 0.0;
        double top = room.Y + (note.Box.Vertical switch
        {
            VerticalAlignment.Center => Math.Max(0.0, free / 2.0),

            // One line cannot be spread. A justified one stands at the top (both measured).
            VerticalAlignment.Distributed when lines.Count == 1 => Math.Max(0.0, free / 2.0),
            VerticalAlignment.Bottom => free >= 0.0 ? free : room.H - Begun(reaches, room.H),
            _ => 0.0,
        });

        ContentEdge edge = note.Box.Horizontal switch
        {
            HorizontalAlignment.Center => ContentEdge.Center,
            HorizontalAlignment.Right => ContentEdge.Right,
            _ => ContentEdge.Left,
        };
        IReadOnlyList<DrawnLine> drawn = _text.Draw(lines, edge, scale, location, CellOccasion.First);
        List<BoxLine> placed = [];
        for (int at = 0; at < drawn.Count && top < room.Y + room.H; at++)
        {
            // The blanks at the end of a line take no room in a box.
            double width = drawn[at].WidthPt - drawn[at].BlanksPt;
            double pen = room.X + (edge switch
            {
                ContentEdge.Center => (room.W - width) / 2.0,
                ContentEdge.Right => room.W - width,
                _ => 0.0,
            });
            placed.Add(new BoxLine(
                [.. drawn[at].Ops.Select(op => PageContent.Place(op, pen, top + reaches[at].UpPt, 1.0))], top, reaches[at].HeightPt));
            top += reaches[at].HeightPt + between;
        }

        return new NoteTextBlock(placed, room);
    }

    /// <summary>How high the lines are that begin in a room. Of a text that is too high for its box the last of them stands at the bottom.</summary>
    private static double Begun(LineReach[] lines, double room)
    {
        double height = 0.0;
        for (int at = 0; at < lines.Length && height < room; at++)
        {
            height += lines[at].HeightPt;
        }

        return height;
    }

    /// <summary>A line of a note is as high as one of a cell, and what that leaves free above the letters stands below them.</summary>
    private LineReach Reach(NoteLine line, ReportLocation location)
    {
        LineReach reach = Of(line.End);
        foreach (StyledRun run in line.Runs)
        {
            reach = reach.With(Of(run));
        }

        return new LineReach(reach.UpPt - (LineReach.PaddingPx * Pixel), reach.DownPt + (LineReach.PaddingPx * Pixel));

        LineReach Of(StyledRun run) => LineReach.Of(_text.Measures(run, location), run.SizePt, run.VertAlign, scale: 1.0);
    }

    /// <summary>What of one rectangle lies outside another: the shadow that a box without a fill lets be seen.</summary>
    private static List<IrRect> Outside(IrRect rect, IrRect other)
    {
        if (DrawingLayer.Intersect(rect, other) is not { } common)
        {
            return [rect];
        }

        List<IrRect> parts =
        [
            rect with { H = common.Y - rect.Y },
            new IrRect(rect.X, common.Y + common.H, rect.W, rect.Y + rect.H - common.Y - common.H),
            new IrRect(rect.X, common.Y, common.X - rect.X, common.H),
            new IrRect(common.X + common.W, common.Y, rect.X + rect.W - common.X - common.W, common.H),
        ];
        return [.. parts.Where(static part => part is { W: > 0.0, H: > 0.0 })];
    }

    private static IrPathSeg[] Corners(IrRect rect) =>
    [
        new IrPathSeg('M', [rect.X, rect.Y]),
        new IrPathSeg('L', [rect.X + rect.W, rect.Y]),
        new IrPathSeg('L', [rect.X + rect.W, rect.Y + rect.H]),
        new IrPathSeg('L', [rect.X, rect.Y + rect.H]),
        new IrPathSeg('Z', []),
    ];

    /// <summary>A note with the place of its box and of its cell on the sheet.</summary>
    private sealed record PlacedNote(SheetNote Note, NoteBox Box, IrRect Rect, CellRange Cells, double CellRightPt, double CellTopPt)
    {
        /// <summary>Its text, laid out when the first page shows it.</summary>
        internal NoteTextBlock? Text { get; set; }

        /// <summary>Whether its box stands on one of these cells.</summary>
        internal bool Takes(CellRange cells) =>
            Cells.From.Row1 <= cells.To.Row1 && Cells.To.Row1 >= cells.From.Row1
            && Cells.From.Col1 <= cells.To.Col1 && Cells.To.Col1 >= cells.From.Col1;
    }

    /// <summary>The text of a note relative to its box, and the room it is cut to.</summary>
    private sealed record NoteTextBlock(IReadOnlyList<BoxLine> Lines, IrRect Room)
    {
        internal static NoteTextBlock Empty { get; } = new([], new IrRect(0.0, 0.0, 0.0, 0.0));
    }

    /// <summary>One line of it.</summary>
    private sealed record BoxLine(IReadOnlyList<IrOp> Ops, double TopPt, double HeightPt);
}
