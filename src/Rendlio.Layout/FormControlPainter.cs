using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>What the form controls of one sheet ask the workbook.</summary>
/// <param name="Sheet">The sheet.</param>
/// <param name="Cells">The cells of the workbook.</param>
internal sealed record FormControlSheet(Sheet Sheet, FormControlCells Cells);

/// <summary>
/// FS-03 §14.4: a form control as Excel prints it: a check box, an option button, a group box, a label, a drop-down,
/// a list, a scroll bar, a spinner, and a button that is set to print.
/// </summary>
internal static class FormControlPainter
{
    private const string RenderedDetail =
        "FS-03 §14.4: the form control is drawn as Excel prints it, with its words, its state and its entries.";

    private const string ApproximatedDetail =
        "FS-03 §14.4: the form control is drawn, but a detail of its fill, its line or its words is not reproduced. "
        + "W3023 and W4209 name what is missing of each.";

    private const string UndrawnDetail =
        "FS-03 §14.4: the form control is missing from the page. It is a field to write in or a dialog of Excel 5, or "
        + "the legacy drawing that says whether Excel prints it cannot be read.";

    private const string EntriesDetail =
        "FS-03 §14.4: the list or the drop-down is drawn without its entries. The name that says which cells they are "
        + "in stands for a formula, which is not worked out here.";

    private const string RowsDetail =
        "FS-03 §14.4: entries of the list or the drop-down are missing. One document shows 20,000 of them at most.";

    private const string AbsentDetail =
        "FS-03 §14.4: the form control prints nothing, in Excel as here: it is hidden or set not to print, or no shape "
        + "of the legacy drawing shows it. A faithful absence, so this is skipped rather than unsupported.";

    private const string PlacelessDetail =
        "FS-03 §14.4: the form control is missing from the page, because nothing in the workbook says where it stands.";

    /// <summary>What Excel writes the entries of a list and a drop-down in.</summary>
    private static readonly TextRunProperties EntryLook = new(
        SizeHundredths: 800,
        Bold: false,
        Italic: false,
        Underline: null,
        Strike: null,
        Baseline: null,
        ShapeColor.Of(Rgba.Black),
        Typeface: "Segoe UI",
        TypefaceScheme: null);

    private static readonly BodyProperties EntryBody = BodyProperties.Default with
    {
        LeftInset = 0,
        TopInset = 0,
        RightInset = 0,
        BottomInset = 0,
        Wrap = TextWrap.None,
        Upright = true,
    };

    /// <summary>Whether this arm draws frames of one kind.</summary>
    /// <param name="kind">The frame's kind.</param>
    /// <returns><see langword="true"/> for <see cref="DrawingFrameKind.FormControl"/>.</returns>
    internal static bool Draws(DrawingFrameKind kind) => kind == DrawingFrameKind.FormControl;

    /// <summary>Plans one control whose rectangle has an area, recording the occurrence it owes.</summary>
    /// <param name="frame">The control, not hidden.</param>
    /// <param name="rect">Its rectangle in sheet points.</param>
    /// <param name="where">Its location.</param>
    /// <param name="sheet">Its sheet, or <see langword="null"/> where nobody has its cells: it keeps the state of the file.</param>
    /// <param name="text">The run's layout of text.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>The plan, or <see langword="null"/> when nothing is drawn.</returns>
    internal static IChartFramePlan? Plan(
        DrawingFrame frame,
        IrRect rect,
        ReportLocation where,
        FormControlSheet? sheet,
        ShapeTextLayout text,
        ReportBuilder report) =>
        Run(frame, rect, where, sheet, text, report);

    /// <summary>FS-09 §5's diagnose reading of <see cref="Plan"/>: the same occurrence, without a page.</summary>
    /// <param name="frame">The control, not hidden and with a place.</param>
    /// <param name="where">Its location.</param>
    /// <param name="sheet">Its sheet.</param>
    /// <param name="report">The run accumulator.</param>
    /// <remarks>
    /// What needs a font or a size is not known here: whether the words fit, and whether the lists of the document
    /// have more rows than it shows.
    /// </remarks>
    internal static void Grade(DrawingFrame frame, ReportLocation where, FormControlSheet? sheet, ReportBuilder report) =>
        _ = Run(frame, ShapeFramePainter.UnstatedBox, where, sheet, text: null, report);

    /// <summary>The occurrence a control owes when no rectangle was planned for it.</summary>
    /// <param name="frame">The control.</param>
    /// <param name="where">Its location.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="reason">Why there is none.</param>
    internal static void Skip(DrawingFrame frame, ReportLocation where, ReportBuilder report, ShapeFrameSkip reason)
    {
        bool lost = reason == ShapeFrameSkip.NoRectangle && frame.PrintsWithSheet;
        report.Add(
            Features.F_LAY_FormControl,
            lost ? FeatureStatus.Unsupported : FeatureStatus.Skipped,
            where,
            lost ? PlacelessDetail : AbsentDetail);
    }

    private static FormControlPlan? Run(
        DrawingFrame frame,
        IrRect rect,
        ReportLocation where,
        FormControlSheet? sheet,
        ShapeTextLayout? text,
        ReportBuilder report)
    {
        if (!frame.PrintsWithSheet)
        {
            report.Add(Features.F_LAY_FormControl, FeatureStatus.Skipped, where, AbsentDetail);
            return null;
        }

        if (frame.Control is not { } control)
        {
            report.Add(Features.F_LAY_FormControl, FeatureStatus.Unsupported, where, UndrawnDetail);
            return null;
        }

        bool approximated = Undrawn(frame, where, report);
        bool unknown = false;
        bool cut = false;
        FormControlEntries? entries = control.Kind is FormControlKind.DropDown or FormControlKind.ListBox
            ? sheet?.Cells.Entries(sheet.Sheet, control, out unknown)
            : null;

        FormControlPlan? plan = null;
        ShapeTextOp? words = Words(control, rect, where, text, report, ref approximated);
        if (text is not null)
        {
            plan = control.Kind switch
            {
                FormControlKind.CheckBox => new FormControlPlan(rect, control.Kind, frame.Box, words) { State = Ticked(control, sheet) },
                FormControlKind.ScrollBar => new FormControlPlan(rect, control.Kind, frame.Box, words)
                {
                    Horizontal = control.Horizontal,
                    Position = Position(control, sheet),
                    Values = (double)control.Maximum - control.Minimum + 1.0,
                },
                FormControlKind.DropDown => new FormControlPlan(rect, control.Kind, frame.Box, words) { Entries = Chosen(control, sheet, entries, where, text, out cut) },
                FormControlKind.ListBox => List(control, rect, sheet, entries, where, text, out cut),
                _ => new FormControlPlan(rect, control.Kind, frame.Box, words) { State = control.State },
            };
        }

        (FeatureStatus status, string detail) = unknown ? (FeatureStatus.Unsupported, EntriesDetail)
            : cut ? (FeatureStatus.Unsupported, RowsDetail)
            : approximated ? (FeatureStatus.Approximated, ApproximatedDetail)
            : (FeatureStatus.Rendered, RenderedDetail);
        report.Add(Features.F_LAY_FormControl, status, where, detail);
        return plan;
    }

    /// <summary>W3023 for what the fill and the line state and is not drawn.</summary>
    private static bool Undrawn(DrawingFrame frame, ReportLocation where, ReportBuilder report)
    {
        if (frame.Constructs is not { Elements.Count: > 0 } constructs)
        {
            return false;
        }

        report.Warn(
            LayoutWarnings.PictureConstructNotApplied,
            LayoutWarnings.Severity(LayoutWarnings.PictureConstructNotApplied),
            [where.ObjectId ?? string.Empty, string.Join(", ", constructs.Elements)],
            where);
        return true;
    }

    /// <summary>The words of a control, laid out in its own box, or <see langword="null"/> for none.</summary>
    private static ShapeTextOp? Words(
        FormControl control,
        IrRect rect,
        ReportLocation where,
        ShapeTextLayout? layout,
        ReportBuilder report,
        ref bool approximated)
    {
        if (control.Text is not { } stated || !ShapeTextRules.Draws(stated)
            || control.Kind is FormControlKind.DropDown or FormControlKind.ListBox or FormControlKind.ScrollBar or FormControlKind.Spinner)
        {
            return null;
        }

        var box = new IrRect(0.0, 0.0, rect.W, rect.H);
        TextBody body = control.Kind switch
        {
            // On one line from the left, whatever is stated, and never cut.
            FormControlKind.GroupBox => new TextBody(
                stated.Properties with { Wrap = TextWrap.None, VerticalOverflow = null, HorizontalOverflow = null },
                [.. stated.Paragraphs.Select(static one => one with { Properties = (one.Properties ?? ParagraphProperties.Inherited) with { Alignment = TextAlignment.Left } })])
            {
                Typeface = stated.Typeface,
            },

            // The last line that begins in the box is printed as far as the box goes.
            FormControlKind.Label => stated with { Properties = stated.Properties with { VerticalOverflow = null, HorizontalOverflow = null } },

            // A line that does not fit is left out.
            _ => stated with { Properties = stated.Properties with { VerticalOverflow = TextOverflow.Clip } },
        };

        var rules = new HashSet<ShapeTextRule>(ShapeTextRules.Rules(
            body, ShapeTextRules.ClipsExactly(body.Properties, TextOrientation.Level), fontColour: null));
        ShapeTextOp? words = null;
        if (layout is not null)
        {
            if (control.Kind is FormControlKind.CheckBox or FormControlKind.OptionButton)
            {
                // As wide as the whole control, and so past its right side: Excel moves the words over and gives them no
                // less room for it.
                box = box with { X = FormControlPlan.WordsLeftPt };
            }

            ShapeTextResult laid = layout.Lay(new ShapeTextSite(
                body, box, new ShapeTransform(1.0, 0.0, 0.0, 1.0, 0.0, 0.0), TextOrientation.Level, FontColour: null, where));
            if (laid.Uncounted)
            {
                rules.Add(ShapeTextRule.Uncounted);
            }

            if (laid.InsideKorean)
            {
                rules.Add(ShapeTextRule.Korean);
            }

            words = control.Kind == FormControlKind.Label ? new ShapeTextOp(InSight(laid.Ops, box.H), new ShapeTextClip(box, true, true))
                : new ShapeTextOp(laid.Ops, laid.Clip);
            words = words.Ops.Count == 0 ? null : words;
        }

        foreach (ShapeTextRule rule in rules.Order())
        {
            approximated |= ShapeTextRules.StatusOf(rule) == FeatureStatus.Approximated;
            if (ShapeTextRules.Reading(rule) is { } reading)
            {
                report.Warn(
                    ShapeWarnings.TextApproximated,
                    ShapeWarnings.Severity(ShapeWarnings.TextApproximated),
                    [where.ObjectId ?? string.Empty, reading],
                    where);
            }
        }

        return words;
    }

    /// <summary>What a box shows some of: a line that is above it or below it would be in the document and on no page.</summary>
    private static IReadOnlyList<IrOp> InSight(IReadOnlyList<IrOp> ops, double height) =>
        [.. ops.Where(op => op is not IrTextOp text || (text.YBaselinePt - text.SizePt < height && text.YBaselinePt + text.SizePt > 0.0))];

    /// <summary>
    /// Whether a check box is ticked: its linked cell says so, and #N/A there makes it grey. An option button has no
    /// such method because Excel does not ask the cell when it opens a workbook.
    /// </summary>
    private static FormControlState Ticked(FormControl control, FormControlSheet? sheet) =>
        sheet?.Cells.Linked(sheet.Sheet, control.LinkedCell) switch
        {
            null => control.State,
            ModelValue.Error { Value: CellError.NA } => FormControlState.Mixed,
            { } value => FormControlCells.Whole(value) switch
            {
                null => control.State,
                0 => FormControlState.Off,
                _ => FormControlState.On,
            },
        };

    /// <summary>
    /// How far down its track the thumb of a scroll bar stands, from 0 to 1, or <see langword="null"/> when there is
    /// nothing to scroll and Excel draws none.
    /// </summary>
    private static double? Position(FormControl control, FormControlSheet? sheet)
    {
        if (control.Minimum >= control.Maximum)
        {
            return null;
        }

        int value = sheet?.Cells.Linked(sheet.Sheet, control.LinkedCell) is { } linked && FormControlCells.Whole(linked) is int whole
            ? whole
            : control.Value;
        return ((double)Math.Clamp(value, control.Minimum, control.Maximum) - control.Minimum)
            / ((double)control.Maximum - control.Minimum);
    }

    /// <summary>The number of the entry that is chosen: the last for one past the end, 0 for none.</summary>
    private static int ChosenEntry(FormControl control, FormControlSheet? sheet, FormControlEntries entries)
    {
        int chosen = sheet?.Cells.Linked(sheet.Sheet, control.LinkedCell) is { } linked && FormControlCells.Whole(linked) is int whole
            ? whole
            : control.Chosen;
        return Math.Clamp(chosen, 0, entries.Count);
    }

    private static IReadOnlyList<FormControlEntry> Chosen(
        FormControl control, FormControlSheet? sheet, FormControlEntries? entries, ReportLocation where, ShapeTextLayout text, out bool cut)
    {
        cut = false;
        if (entries is null || sheet is null || ChosenEntry(control, sheet, entries) is not (> 0 and int chosen))
        {
            return [];
        }

        cut = sheet.Cells.Take(1) == 0;
        return cut ? [] : [Entry(sheet.Cells.Text(entries, chosen), isChosen: true, where, text)];
    }

    private static FormControlPlan List(
        FormControl control,
        IrRect rect,
        FormControlSheet? sheet,
        FormControlEntries? entries,
        ReportLocation where,
        ShapeTextLayout text,
        out bool cut)
    {
        cut = false;
        int count = entries?.Count ?? 0;
        int first = Math.Clamp(control.Value, 0, Math.Max(0, count - control.Rows));
        var shown = new List<FormControlEntry>();
        if (entries is not null && sheet is not null)
        {
            HashSet<int> chosen = control.AllChosen is { } several ? sheet.Cells.Several(several) : [ChosenEntry(control, sheet, entries)];
            int asked = Math.Min(control.Rows, count);
            int taken = sheet.Cells.Take(asked);
            cut = taken < asked;
            for (int at = 1; at <= taken; at++)
            {
                shown.Add(Entry(sheet.Cells.Text(entries, first + at), chosen.Contains(first + at), where, text));
            }
        }

        return new FormControlPlan(rect, FormControlKind.ListBox, box: null, words: null)
        {
            Entries = shown,
            First = first,
            Count = count,
            Rows = control.Rows,
        };
    }

    /// <summary>One entry on a line of its own, its baseline at the height nought.</summary>
    private static FormControlEntry Entry(string entry, bool isChosen, ReportLocation where, ShapeTextLayout layout)
    {
        if (entry.Length == 0)
        {
            return new FormControlEntry([], 0.0, isChosen);
        }

        var body = new TextBody(
            EntryBody, [new TextParagraph(ParagraphProperties.Inherited, [new TextRun.Text(entry, EntryLook)], EndProperties: null)]);
        IReadOnlyList<IrOp> ops = layout.Lay(new ShapeTextSite(
            body, new IrRect(0.0, 0.0, 1.0, 1.0), new ShapeTransform(1.0, 0.0, 0.0, 1.0, 0.0, 0.0), TextOrientation.Level, FontColour: null, where)).Ops;
        IrTextOp? first = ops.OfType<IrTextOp>().FirstOrDefault();
        return first is null
            ? new FormControlEntry([], 0.0, isChosen)
            : new FormControlEntry(
                [.. ops.Select(op => PageContent.Place(op, 0.0, -first.YBaselinePt, 1.0))],
                FormControlPlan.WidthOf(ops),
                isChosen);
    }
}
