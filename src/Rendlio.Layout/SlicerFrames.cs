using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// Layer 7's arm for slicers and timelines (FS-03 §14.2): what is drawn for each of them, and what the report says of it.
/// </summary>
/// <remarks>
/// One instance for a workbook. A diagnose asks the same questions through <see cref="Grade"/>, without a page.
/// </remarks>
internal sealed class SlicerFrames
{
    /// <summary>
    /// How many buttons all the slicers of a workbook may show together, with the periods of its timelines. Ten slicers
    /// that fill a page each show five hundred. A text counts as one more for every
    /// <see cref="SlicerItems.CharactersOfOne"/>, and a gradient as <see cref="GradientCost"/>.
    /// </summary>
    internal const int MaxButtons = 100_000;

    /// <summary>How many periods one timeline may show: 27 years in days, which stand side by side on four hundred pages.</summary>
    internal const int MaxBlocks = 10_000;

    /// <summary>What the bands of a gradient cost beside a button of one colour: a quarter of one for each.</summary>
    private const int GradientCost = GradientBands.MaxCount / 4;

    private const string HiddenDetail =
        "Excel does not show a hidden slicer or timeline, on the screen or on paper (FS-03 §14.2).";

    private const string NotPrintedDetail =
        "The slicer or timeline is set not to print with its sheet, so Excel leaves it off the page (FS-03 §14.2).";

    private const string NoRectangleDetail =
        "The anchor of the slicer or timeline does not say where it stands, so it is not drawn (FS-03 §14).";

    private const string NoAreaDetail =
        "The slicer or timeline stands over hidden rows or columns alone and has no area, so Excel prints nothing of it "
        + "(FS-03 §14).";

    private const string NoSlicerDetail =
        "The slicer is not drawn: the file has no description of the name that its frame gives (FS-03 §14.2).";

    private const string NoTimelineDetail =
        "The timeline is not drawn: the file has no description of the name that its frame gives, or none of the dates "
        + "it runs over (FS-03 §14.2).";

    private const string NoItemsDetail =
        "The slicer is not drawn: the file does not list its items in a way that is read. That is so for the slicer of a "
        + "data model, and where the table or the pivot cache it filters is missing (FS-03 §14.2).";

    private const string TooManyRowsDetail =
        "The slicer is not drawn: the slicers of this workbook go through more rows of their tables, or have more items, "
        + "than are looked at (FS-03 §14.2).";

    private const string TooManyButtonsDetail =
        "The slicer is not drawn: the slicers of this workbook show more buttons than are drawn (FS-03 §14.2).";

    private const string TooManyBlocksDetail =
        "The timeline is not drawn: it shows more periods than are drawn (FS-03 §14.2).";

    private readonly WorkbookModel _workbook;
    private readonly StyleTable _styles;
    private readonly SlicerItems _items;
    private readonly SlicerTexts? _texts;
    private readonly CellFont _normal;
    private double? _firstScale;
    private int _left = MaxButtons;

    /// <summary>Binds the arm to one workbook.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="styles">Its styles.</param>
    /// <param name="items">What finds the items of its slicers.</param>
    /// <param name="texts">What shapes their texts, or <see langword="null"/> for a diagnose, which draws nothing.</param>
    internal SlicerFrames(WorkbookModel workbook, StyleTable styles, SlicerItems items, SlicerTexts? texts)
    {
        _workbook = workbook;
        _styles = styles;
        _items = items;
        _texts = texts;
        FontRecord record = styles.ResolveFont(StyleTable.DefaultFontId);
        _normal = new CellFont(
            NormalFont.KeyOf(styles), NormalFont.SizePtOf(styles), record.Color, record.VertAlign, record.Underline, record.Strike);
    }

    /// <summary>Whether a frame is one of this arm's.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns><see langword="true"/> for a slicer and for a timeline.</returns>
    internal static bool Draws(DrawingFrame frame) => frame is
    {
        Kind: DrawingFrameKind.GraphicFrame,
        Graphic: GraphicFrameContent.Slicer or GraphicFrameContent.Timeline,
    };

    /// <summary>Records a frame that no page shows.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="where">Where it is.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="reason">Why.</param>
    internal static void Skip(DrawingFrame frame, ReportLocation where, ReportBuilder report, ShapeFrameSkip reason)
    {
        if (reason == ShapeFrameSkip.Hidden)
        {
            report.Add(Features.F_LAY_Slicer, FeatureStatus.Skipped, where, HiddenDetail);
        }
        else if (!frame.PrintsWithSheet)
        {
            report.Add(Features.F_LAY_Slicer, FeatureStatus.Skipped, where, NotPrintedDetail);
        }
        else if (reason == ShapeFrameSkip.NoRectangle)
        {
            report.Add(Features.F_LAY_Slicer, FeatureStatus.Unsupported, where, NoRectangleDetail);
        }
        else
        {
            report.Add(Features.F_LAY_Slicer, FeatureStatus.Skipped, where, NoAreaDetail);
        }
    }

    /// <summary>Records what a conversion would, but for what only a page can tell: its scale and how many buttons it shows.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="where">Where it is.</param>
    /// <param name="report">The run accumulator.</param>
    internal void Grade(DrawingFrame frame, ReportLocation where, ReportBuilder report)
    {
        if (!frame.PrintsWithSheet)
        {
            Skip(frame, where, report, ShapeFrameSkip.NoArea);
        }
        else if (frame.Graphic == GraphicFrameContent.Timeline)
        {
            if (Timeline(frame, where, report) is { } timeline)
            {
                Record(report, where, TimelineNotes(timeline.Timeline, timeline.Looks));
            }
        }
        else if (Slicer(frame, where, report) is { } slicer)
        {
            Record(report, where, SlicerNotes(slicer.Slicer, slicer.Looks, slicer.Buttons.Doubts));
        }
    }

    /// <summary>Lays one frame out and records how it came out.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="rect">Its rectangle, in points of the sheet.</param>
    /// <param name="scale">The scale its sheet prints at, 1 for 100 %.</param>
    /// <param name="where">Where it is.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>What paints it, or <see langword="null"/> when nothing is drawn.</returns>
    internal IChartFramePlan? Plan(DrawingFrame frame, IrRect rect, double scale, ReportLocation where, ReportBuilder report)
    {
        if (_texts is null)
        {
            return null;
        }

        if (!frame.PrintsWithSheet)
        {
            Skip(frame, where, report, ShapeFrameSkip.NoArea);
            return null;
        }

        if (frame.Graphic == GraphicFrameContent.Timeline)
        {
            if (Timeline(frame, where, report) is not { } timeline)
            {
                return null;
            }

            double perDay = TimelineDrawing.PerDay(timeline.Timeline.Level, timeline.Looks.SecondLabel.Font, _texts, where);
            double blocks = TimelineDrawing.Blocks(timeline.Timeline, perDay, rect);
            double price = (blocks * (1 + Bands(timeline.Looks.SelectedBlock) + Bands(timeline.Looks.UnselectedBlock)))
                + Characters(timeline.Timeline.Caption);
            if (blocks > MaxBlocks || price > _left)
            {
                report.Add(Features.F_LAY_Slicer, FeatureStatus.Unsupported, where, TooManyBlocksDetail);
                return null;
            }

            _left -= (int)price;
            Record(report, where, TimelineNotes(timeline.Timeline, timeline.Looks));
            return new TimelineFramePlan(TimelineDrawing.Of(timeline.Timeline, timeline.Looks, perDay, rect, _texts, where));
        }

        if (Slicer(frame, where, report) is not { } found)
        {
            return null;
        }

        (Slicer slicer, SlicerLooks looks, SlicerButtons buttons) = found;
        (double ascent, double descent) = _texts.Reach(looks.Header.Font, where);
        var grid = SlicerGrid.Of(
            slicer,
            buttons.Buttons.Count,
            rect.W,
            rect.H,
            slicer.ShowCaption ? SlicerGrid.HeaderPt(looks.Header.Font, ascent, descent) : 0.0);
        SlicerButton[] shown = [.. buttons.Buttons.Skip(grid.First).Take(grid.Count)];
        long cost = 1L + Characters(slicer.Caption) + shown.Sum(button => 1L + Characters(button.Text) + Bands(looks.Of(button)));
        if (cost > _left)
        {
            report.Add(Features.F_LAY_Slicer, FeatureStatus.Unsupported, where, TooManyButtonsDetail);
            return null;
        }

        _left -= (int)cost;
        List<string> notes = SlicerNotes(slicer, looks, buttons.Doubts);
        _firstScale ??= scale;
        if (_firstScale != scale)
        {
            notes.Add("Excel writes the text of every slicer in the size that suits the sheet of the first one; here it "
                + "has the size that suits its own sheet.");
        }

        Record(report, where, notes);
        return new SlicerFramePlan(rect, looks, grid, shown, Texts(slicer, looks, grid, shown, rect, where), slicer.Caption is not null);
    }

    /// <summary>What the length of a text adds to the cost of its frame.</summary>
    private static int Characters(string? text) =>
        Math.Min(text?.Length ?? 0, SlicerTexts.MostCharacters) / SlicerItems.CharactersOfOne;

    /// <summary>What the fill of a look adds to the cost of each box that has it.</summary>
    private static int Bands(SlicerLook look) => look.Fill is { } fill && SlicerInk.HasBands(fill) ? GradientCost : 0;

    private static void Record(ReportBuilder report, ReportLocation where, List<string> notes)
    {
        if (notes.Count == 0)
        {
            report.Add(Features.F_LAY_Slicer, FeatureStatus.Rendered, where);
        }
        else
        {
            report.Add(Features.F_LAY_Slicer, FeatureStatus.Approximated, where, string.Join(' ', notes) + " (FS-03 §14.2)");
        }
    }

    /// <summary>What is known to differ from Excel's page.</summary>
    private List<string> SlicerNotes(Slicer slicer, SlicerLooks looks, SlicerDoubts doubts)
    {
        List<string> notes = [];
        if (!looks.Known)
        {
            notes.Add($"The slicer names \"{slicer.Style ?? _styles.SlicerStyles.DefaultSlicerStyle}\", which is no slicer style of the workbook: it has the frame of "
                + $"{SlicerStyles.FirstSlicerStyle} and plain buttons.");
        }

        if (doubts.HasFlag(SlicerDoubts.Order))
        {
            notes.Add("Some of its buttons may stand in another order: their texts are ones that Excel's order is not "
                + "known for.");
        }

        if (doubts.HasFlag(SlicerDoubts.Data))
        {
            notes.Add("A button that looks as if it had no data may have some: another column of the table has a filter "
                + "that is not worked out.");
        }

        if (slicer.ShowCaption && !SlicerGrid.IsMeasured(looks.Header.Font.Key.Family))
        {
            notes.Add($"The height of its header was not measured for \"{looks.Header.Font.Key.Family}\" and is worked out "
                + "from the font.");
        }

        AddFills(
            notes, looks.Whole, looks.Header, looks.Selected, looks.SelectedNoData, looks.Unselected, looks.UnselectedNoData);
        return notes;
    }

    /// <summary>
    /// What is known of the fills. The bands of a button are thinner than a pixel of a screen; those of the whole are not.
    /// </summary>
    private static void AddFills(List<string> notes, SlicerLook whole, SlicerLook header, params ReadOnlySpan<SlicerLook> parts)
    {
        if ((whole.Fill is { } behind && SlicerInk.HasBands(behind)) || (header.Fill is { } above && SlicerInk.HasBands(above)))
        {
            notes.Add($"The gradient behind it is drawn as {GradientBands.MaxCount} bands of one colour each.");
        }

        bool pattern = SlicerInk.HasPattern(whole.Fill) || SlicerInk.HasPattern(header.Fill);
        foreach (SlicerLook part in parts)
        {
            pattern |= SlicerInk.HasPattern(part.Fill);
        }

        if (pattern)
        {
            notes.Add("A pattern of its style is drawn as the mixture of its two colours.");
        }
    }

    /// <summary>What is known to differ from Excel's page.</summary>
    private List<string> TimelineNotes(Timeline timeline, TimelineLooks looks)
    {
        List<string> notes = [];
        if (!looks.Known)
        {
            notes.Add($"The timeline names \"{timeline.Style ?? _styles.SlicerStyles.DefaultTimelineStyle}\", which is no timeline style of the workbook: it has the "
                + "workbook's default one.");
        }

        if (!looks.IsMeasured)
        {
            notes.Add("The heights of its rows were measured in Excel for the texts of Excel's own styles and are worked out "
                + "for the ones of this style.");
        }

        AddFills(notes, looks.Whole, looks.Header, looks.SelectedBlock, looks.UnselectedBlock, looks.SelectedGap);
        return notes;
    }

    private (Slicer Slicer, SlicerLooks Looks, SlicerButtons Buttons)? Slicer(
        DrawingFrame frame,
        ReportLocation where,
        ReportBuilder report)
    {
        if (frame.SlicerName is not { } name || !_workbook.Slicers.TryGetValue(name, out Slicer? slicer))
        {
            report.Add(Features.F_LAY_Slicer, FeatureStatus.Unsupported, where, NoSlicerDetail);
            return null;
        }

        SlicerButtons buttons = _items.Of(slicer.Source);
        if (buttons.Doubts.HasFlag(SlicerDoubts.Missing))
        {
            report.Add(Features.F_LAY_Slicer, FeatureStatus.Unsupported, where, NoItemsDetail);
            return null;
        }

        if (buttons.Doubts.HasFlag(SlicerDoubts.TooManyRows))
        {
            report.Add(Features.F_LAY_Slicer, FeatureStatus.Unsupported, where, TooManyRowsDetail);
            return null;
        }

        return (slicer, SlicerLooks.Of(_styles.SlicerStyles, slicer.Style, _normal), buttons);
    }

    private (Timeline Timeline, TimelineLooks Looks)? Timeline(DrawingFrame frame, ReportLocation where, ReportBuilder report)
    {
        if (frame.SlicerName is not { } name || !_workbook.Timelines.TryGetValue(name, out Timeline? timeline))
        {
            report.Add(Features.F_LAY_Slicer, FeatureStatus.Unsupported, where, NoTimelineDetail);
            return null;
        }

        return (timeline, TimelineLooks.Of(_styles.SlicerStyles, timeline.Style));
    }

    /// <summary>The caption and, after it, the text of each button in view; the caption empty when there is none.</summary>
    private IReadOnlyList<IReadOnlyList<IrOp>> Texts(
        Slicer slicer,
        SlicerLooks looks,
        SlicerGrid grid,
        SlicerButton[] buttons,
        IrRect rect,
        ReportLocation where)
    {
        SlicerTexts writer = _texts!;
        CellFont caption = looks.Header.Font;
        List<SlicerText> texts = new(buttons.Length + 1)
        {
            new SlicerText(
                slicer.ShowCaption
                    ? writer.Fitted(slicer.Caption ?? string.Empty, caption, rect.W - SlicerGrid.CaptionEnd - SlicerGrid.CaptionX + SlicerGrid.TextTolerance, where)
                    : string.Empty,
                caption,
                rect.X + SlicerGrid.CaptionX,
                rect.Y + writer.Centred(caption, grid.Header / 2.0, where)),
        };

        for (int at = 0; at < buttons.Length; at++)
        {
            CellFont font = looks.Of(buttons[at]).Font;
            IrRect box = grid.Button(at);
            box = box with { X = rect.X + box.X, Y = rect.Y + box.Y };
            (double ascent, double descent) = writer.Reach(font, where);
            double baseline = writer.Centred(font, box.Y + (box.H / 2.0), where);

            // A button of the last row can be cut above its text, which is then not in Excel's file either.
            bool seen = baseline - ascent < rect.Y + grid.Bottom;
            texts.Add(new SlicerText(
                seen
                    ? writer.Fitted(buttons[at].Text, font, box.W - (2.0 * SlicerGrid.TextInset) + SlicerGrid.TextTolerance, where)
                    : string.Empty,
                font,
                box.X + SlicerGrid.TextInset,
                baseline,
                ascent + descent > box.H ? box : null));
        }

        return writer.Shape(texts, where);
    }
}

/// <summary>One slicer, laid out.</summary>
/// <param name="rect">Its rectangle, in points of the sheet.</param>
/// <param name="looks">The looks of its parts.</param>
/// <param name="grid">Where its header and its buttons stand.</param>
/// <param name="buttons">The buttons in view.</param>
/// <param name="texts">The caption, then the text of each button, in points of the sheet.</param>
/// <param name="captioned">Whether the file states a caption: without one the room of the header stays empty.</param>
internal sealed class SlicerFramePlan(
    IrRect rect,
    SlicerLooks looks,
    SlicerGrid grid,
    IReadOnlyList<SlicerButton> buttons,
    IReadOnlyList<IReadOnlyList<IrOp>> texts,
    bool captioned)
    : IChartFramePlan
{
    /// <summary>The track of the scroll bar. Excel prints it without its thumb.</summary>
    private const uint Track = 0xF0F0F0FF;

    /// <inheritdoc/>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip)
    {
        List<IrOp> ops = [];
        double scale = transform.Scale;
        IrRect frame = transform.Map(rect);
        SlicerInk.Fill(ops, frame, null);
        if (looks.Whole.Fill is not null)
        {
            SlicerInk.Fill(ops, frame, looks.Whole.Fill);
        }

        SlicerInk.Box(ops, frame, looks.Whole.Lines);
        if (grid.Header > 0.0 && captioned)
        {
            Header(ops, frame, scale);
            Place(ops, texts[0], transform);
        }

        double top = frame.Y + (scale * grid.Top);
        double bottom = frame.Y + (scale * grid.Bottom);
        if (bottom <= top)
        {
            return ops;
        }

        if (grid.Scrolls)
        {
            double right = frame.X + frame.W - (scale * SlicerGrid.Inset);
            double width = Math.Min(scale * SlicerGrid.ScrollBarWidth, right - frame.X);
            ops.Add(new IrFillRectOp(new IrRect(right - width, top, width, bottom - top), Track));
        }

        for (int first = 0; first < buttons.Count; first += grid.Columns)
        {
            int last = (int)Math.Min(buttons.Count, (long)first + grid.Columns);
            IrRect row = Box(first, transform);
            if (row.Y + row.H + SlicerInk.Reach >= clip.Y && row.Y - SlicerInk.Reach <= clip.Y + clip.H)
            {
                Row(ops, first, last, transform, clip, row.Y + row.H > bottom ? bottom : null);
            }

            if (last == buttons.Count)
            {
                break;
            }
        }

        return ops;
    }

    private static void Place(List<IrOp> into, IReadOnlyList<IrOp> text, FrameTransform transform)
    {
        foreach (IrOp op in text)
        {
            into.Add(PageContent.Place(op, transform.OriginXPt, transform.OriginYPt, transform.Scale));
        }
    }

    /// <summary>The band behind the caption, with the line under it.</summary>
    private void Header(List<IrOp> ops, IrRect frame, double scale)
    {
        double height = scale * grid.Header;
        bool cut = height > frame.H;
        if (cut)
        {
            ops.Add(new IrSaveOp());
            ops.Add(new IrClipRectOp(frame));
        }

        IrRect band = frame with { H = height };
        SlicerLines lines = looks.Header.Lines;
        SlicerInk.Fill(ops, band, looks.Header.Fill);
        SlicerInk.Box(ops, band, lines with { Bottom = null });

        double inset = looks.FullLine ? 0.0 : (scale * SlicerGrid.Inset) + SlicerInk.Near(lines.Left);
        SlicerInk.Horizontal(
            ops,
            band.Y + band.H - Math.Max(0.0, SlicerInk.Far(lines.Bottom) - BorderStroke.PrinterPixelPt),
            band.X + inset,
            band.X + band.W - inset,
            lines.Bottom);
        if (cut)
        {
            ops.Add(new IrRestoreOp());
        }
    }

    private void Row(List<IrOp> ops, int first, int last, FrameTransform transform, IrRect clip, double? bottom)
    {
        if (bottom is double end)
        {
            IrRect frame = transform.Map(rect);
            ops.Add(new IrSaveOp());
            ops.Add(new IrClipRectOp(frame with { H = end - frame.Y }));
        }

        for (int at = first; at < last; at++)
        {
            IrRect box = Box(at, transform);
            if (box.X > clip.X + clip.W || box.X + box.W < clip.X)
            {
                continue;
            }

            SlicerLook look = looks.Of(buttons[at]);
            if (look.Fill is not null)
            {
                SlicerInk.Fill(ops, box, look.Fill);
            }

            SlicerInk.Box(ops, box, look.Lines);
            Place(ops, texts[at + 1], transform);
        }

        if (bottom is not null)
        {
            ops.Add(new IrRestoreOp());
        }
    }

    private IrRect Box(int at, FrameTransform transform)
    {
        IrRect box = grid.Button(at);
        return transform.Map(box with { X = rect.X + box.X, Y = rect.Y + box.Y });
    }
}

/// <summary>One timeline, laid out.</summary>
/// <param name="ops">What it draws, in points of the sheet: a timeline shrinks with the page, its lines with it.</param>
internal sealed class TimelineFramePlan(IReadOnlyList<IrOp> ops) : IChartFramePlan
{
    private readonly (IrOp Op, double From, double To)[] _ops = [.. ops.Select(Across)];

    /// <inheritdoc/>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip)
    {
        // A timeline can run over hundreds of pages, and each has only its own part of the blocks.
        double left = ((clip.X - transform.OriginXPt) / transform.Scale) - SlicerInk.Reach;
        double right = ((clip.X + clip.W - transform.OriginXPt) / transform.Scale) + SlicerInk.Reach;
        List<IrOp> placed = [];
        foreach ((IrOp op, double from, double to) in _ops)
        {
            if (to >= left && from <= right)
            {
                placed.Add(PageContent.Place(op, transform.OriginXPt, transform.OriginYPt, transform.Scale));
            }
        }

        return placed;
    }

    /// <summary>An op with from where to where it draws, or more.</summary>
    private static (IrOp Op, double From, double To) Across(IrOp op) => op switch
    {
        IrFillRectOp fill => (op, fill.Rect.X, fill.Rect.X + fill.Rect.W),
        IrLineOp line => (op, Math.Min(line.X1, line.X2), Math.Max(line.X1, line.X2)),
        IrTextOp text => (op, text.XPt - text.SizePt, text.XPt + text.SizePt + text.Glyphs.Sum(static glyph => glyph.AdvPt)),
        IrFillPathOp path when PathBounds.TryMeasure([.. path.Path], out IrRect box) => (op, box.X, box.X + box.W),
        _ => (op, double.NegativeInfinity, double.PositiveInfinity),
    };
}
