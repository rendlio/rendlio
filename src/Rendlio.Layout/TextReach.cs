using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;
using CellValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>FS-03 §4.2 (f), as <see cref="PrintRegions"/> asks it: how far to the right the text of a cell runs.</summary>
/// <remarks>
/// An interface because the range is decided before the grid of the sheet is built, and because the tests of the
/// range state texts without a font.
/// </remarks>
internal interface ITextReach
{
    /// <summary>The last column the text of a cell touches.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="row">The cell's row.</param>
    /// <param name="cell">The cell: the last one of its row that holds a value and is shown.</param>
    /// <param name="fittedPt">The height in points that a row is fitted to (§3.2), asked only where a text reaches by it.</param>
    /// <param name="widestColumnPt">The width no column is wider than (§6.6), in points at 100 %.</param>
    /// <returns>The 1-based column; the cell's own when the text stays in it.</returns>
    public int LastColumn(Sheet sheet, Row row, Cell cell, Func<Row, double> fittedPt, double widestColumnPt = double.PositiveInfinity);
}

/// <summary>The seam of a caller with no fonts to offer: every text stays in its cell.</summary>
internal sealed class NoTextReach : ITextReach
{
    /// <summary>The single instance; the type has no state.</summary>
    internal static NoTextReach Instance { get; } = new();

    /// <inheritdoc/>
    public int LastColumn(Sheet sheet, Row row, Cell cell, Func<Row, double> fittedPt, double widestColumnPt = double.PositiveInfinity)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return cell.Ref.Col1;
    }
}

/// <summary>
/// How far to the right a text that is wider than its column runs, counted as Excel counts it when it decides
/// which columns to print.
/// </summary>
/// <remarks>
/// <para>
/// Excel prints every column such a text touches, though nothing stands in it. It counts on the printer: the
/// advance of each character there in whole pixels, against the printed columns, with a quarter of a digit before a
/// left-aligned text. The text runs over the columns §8.8 lets it run over: past one without width, and up to a
/// merged range. A turned one ends where its row ends. On a sheet that states a scale all of it is counted at the
/// printed size, but for an indent, which keeps its width at 100 %. All of it measured (FS-03 §4.2).
/// </para>
/// <para>
/// Nothing is recorded here. The cell is laid out on its page, and what its format or its font has to report is
/// reported there.
/// </para>
/// </remarks>
internal sealed class TextReach : ITextReach
{
    private readonly StyleTable _styles;
    private readonly CellFonts _fonts;
    private readonly CellDisplayFormatter _display;
    private readonly ExcelTextWidths _widths;
    private readonly PrintedGrid _printed;
    private readonly int _spacePx;
    private Sheet? _sheet;
    private MergeIndex _merges = MergeIndex.Empty;
    private SheetColumnWidths? _columns;
    private ShownColumns? _shown;
    private int _scalePercent = PageSetupResolver.DefaultScalePercent;
    private bool _listedRowsKeepTheDefault;
    private double _widestColumnPt = double.PositiveInfinity;

    /// <summary>Binds the seam to one conversion's inputs, culture and date system.</summary>
    /// <param name="inputs">The engine's inputs: styles, the grid font, and the FS-06 §1 resolver.</param>
    /// <param name="culture">The render culture (<see cref="RenderOptions.Culture"/>).</param>
    /// <param name="dateSystem">The workbook's date system.</param>
    /// <param name="report">The run's accumulator; read for its <see cref="ReportBuilder.Messages"/> and never written to.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal TextReach(LayoutInputs inputs, CultureSpec culture, DateSystem dateSystem, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(report);

        _styles = inputs.Styles;
        _fonts = new CellFonts(inputs.Styles, inputs.Fonts, inputs.NormalFace, inputs.NormalSizePt);
        _display = new CellDisplayFormatter(
            inputs.Styles, culture, dateSystem, new ReportBuilder(report.Messages), inputs.Regional);
        _widths = new ExcelTextWidths(_fonts, inputs.Shaper);
        _printed = PrintedGrid.For(inputs.NormalFace, inputs.NormalSizePt);
        _spacePx = ExcelFonts.Of(inputs.NormalFace).PrintedAdvancePx(' ', inputs.NormalSizePt) ?? 0;
    }

    /// <inheritdoc/>
    public int LastColumn(Sheet sheet, Row row, Cell cell, Func<Row, double> fittedPt, double widestColumnPt = double.PositiveInfinity)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(fittedPt);

        int own = cell.Ref.Col1;
        CellFormat format = _styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns));
        CellAlignment alignment = format.Alignment;
        int angle = CellContentLayout.AngledRotation(alignment) ?? 0;
        bool filled = angle == 0 && alignment.Horizontal == HorizontalAlignment.Fill;
        bool words = cell.Value is CellValue.Text;
        if (!words && !filled)
        {
            return own;
        }

        RichText stored = cell.Value is CellValue.Text { Value: RichText typed } ? typed : RichText.Plain(string.Empty);
        if (angle == 0 && (CellContentLayout.WrapApplies(alignment) || alignment.TextRotation != 0 || (alignment.ShrinkToFit && !filled)))
        {
            return own;
        }

        Bind(sheet, widestColumnPt);
        if (_merges.Covering(row.Index1, own) is not null)
        {
            return own;
        }

        var location = ReportLocation.ForCell(sheet.Name, cell.Ref.ToA1());
        CellFont font = _fonts.Of(format.FontId);
        CellDisplay display = _display.Display(cell.Value, format, ErrorDisplay.Displayed, location);
        if (display.HashesIn(alignment) && words)
        {
            // Hashes where it is too long for the column, and they end with it (FS-02 §17 rule 1).
            return own;
        }

        // As much of it as is printed. A turned text is counted whole all the same (measured).
        if (angle == 0 && OneLineText.Of(cell.Value, display) is (CellValue.Text { Value: RichText printed }, CellDisplay shown))
        {
            (stored, display) = (printed, shown);
        }

        if (filled && CellContentLayout.Repeated(new CellValue.Text(stored), display) is (CellValue.Text { Value: RichText plain }, CellDisplay repeated))
        {
            (stored, display) = (plain, repeated);
        }

        List<StyledRun> runs = Runs(stored, display, font);
        int text = TextPx(runs, location);
        ExcelFont excel = _fonts.ExcelOf(_fonts.Resolve(font.Key, location));
        int pad = (excel.PrintedDigitPx(PrintedPt(font.SizePt)) + 3) / 4;
        if (!words && text > WidthPx(own) - pad)
        {
            // What is no text is shortened to its cell before it is repeated, and hashes stand there once (measured).
            return display.General is null ? own : LastTouched(row, own, FilledPx(sheet, row, cell, WidthPx(own) - pad, hidden: 0, pad));
        }

        if (angle != 0)
        {
            bool wraps = CellContentLayout.WrapApplies(alignment);
            bool leans = angle > 0 && _styles.ResolveBorder(format.BorderId).IsDrawn;
            bool byHeight = (wraps || leans) && !CellContentLayout.IsQuarterTurn(alignment);
            double heightPx = RowPx(sheet, row, byHeight ? fittedPt : null);
            if (byHeight)
            {
                return LastTouched(row, own, SlantedPx(sheet, row, cell, runs, format, wraps, angle, heightPx, pad, location));
            }

            double radians = Math.Abs(angle) * Math.PI / 180.0;
            text = (int)(Math.Min(text * Math.Cos(radians), heightPx / Math.Tan(radians))
                + (ExcelFont.EmPx(PrintedPt(font.SizePt), PrintedGrid.PrinterDpi) * Math.Sin(radians)));
        }

        int width = WidthPx(own);
        double reach = alignment.Horizontal switch
        {
            // Text turned downwards, or straight up, ends at its cell and runs to the left (§8.2).
            HorizontalAlignment.General when angle is < 0 or 90 => width,

            // The indent counts as wide as at 100 %, however small the page is printed (measured).
            HorizontalAlignment.General or HorizontalAlignment.Left =>
                pad + ContentGeometry.Indent(alignment.Indent, _spacePx) + text,
            HorizontalAlignment.Center => (width + text + pad - 1) / 2.0,
            HorizontalAlignment.CenterContinuous => (AcrossPx(sheet, row, cell) + text + pad - 1) / 2.0,
            HorizontalAlignment.Fill when filled => FilledPx(sheet, row, cell, text, HiddenPx(runs, location), pad),
            _ => width,
        };

        return LastTouched(row, own, reach);
    }

    /// <summary>The columns from the cell's own on, up to the one the text ends in.</summary>
    private int LastTouched(Row row, int own, double reachPx)
    {
        int last = own;
        double left = reachPx - WidthPx(own);
        for (int column = _shown!.From(own + 1, step: 1);
            left > 0.0 && column <= CellRef.MaxColumn;
            column = _shown.From(column + 1, step: 1))
        {
            if (_merges.Covering(row.Index1, column) is not null)
            {
                break;
            }

            last = column;
            left -= WidthPx(column);
        }

        return last;
    }

    /// <summary>How far a repeated text reaches (§8.2's <c>fill</c> row), in printer pixels.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="row">The cell's row.</param>
    /// <param name="cell">The cell.</param>
    /// <param name="text">How long one copy is.</param>
    /// <param name="hidden">What its line feeds and tabs take of that: fewer copies fit, and none of them moves the next one.</param>
    /// <param name="pad">What is left free beside the edge of the cell.</param>
    private double FilledPx(Sheet sheet, Row row, Cell cell, int text, int hidden, int pad)
    {
        int run = RunPx(row, cell, CenterContinuousRuns.LastFilledColumn(sheet, _styles, row, cell, _merges, column => WidthPx(column) <= 0));
        int copies = Math.Max(1, (run - pad - CellContentLayout.FillFreePx) / Math.Max(1, text));
        return Math.Min(run, pad + ((double)copies * (text - hidden)));
    }

    /// <summary>
    /// How far a slanted text reaches that wraps or that leans with its borders, in printer pixels: its lines stand side by
    /// side (§8.6), and a leaning cell moves them.
    /// </summary>
    /// <remarks>Only a border that the cell states itself makes it lean here; the page asks the cells around it too.</remarks>
    private double SlantedPx(
        Sheet sheet,
        Row row,
        Cell cell,
        List<StyledRun> runs,
        CellFormat format,
        bool wraps,
        int angle,
        double heightPx,
        int padPx,
        ReportLocation location)
    {
        CellAlignment alignment = format.Alignment;
        CellFont font = _fonts.Of(format.FontId);
        ContentEdge edge = alignment.Horizontal switch
        {
            HorizontalAlignment.Left => ContentEdge.Left,
            HorizontalAlignment.Center or HorizontalAlignment.CenterContinuous => ContentEdge.Center,
            HorizontalAlignment.Right or HorizontalAlignment.Fill => ContentEdge.Right,
            _ => angle > 0 ? ContentEdge.Left : ContentEdge.Right,
        };
        int width = alignment.Horizontal == HorizontalAlignment.CenterContinuous
            ? AcrossPx(sheet, row, cell)
            : WidthPx(cell.Ref.Col1);
        if (edge == ContentEdge.Right)
        {
            return width;
        }

        double scale = _scalePercent / 100.0;
        double pixelPt = PrintedGrid.PrinterPixelPt / scale;
        var frame = new TurnedFrame(
            _fonts.ExcelOf(_fonts.Resolve(font.Key, location)),
            font.SizePt,
            scale,
            angle,
            width * pixelPt,
            heightPx * pixelPt,
            _styles.ResolveBorder(format.BorderId).IsDrawn,
            font.Key.Italic,
            merged: false);
        var fill = new LineFill(
            frame.DividedPt / pixelPt, part => TextPx(part, location), Cell: true, MostLines: frame.MostLines);
        double[] lines = wraps
            ? [.. CellLines.Lines(runs, fill, LineShare.None).Select(line => TextPx(line, location) * pixelPt)]
            : [Math.Min(TextPx(runs, location) * pixelPt, frame.UndividedPt)];
        (double XPt, double YPt)[] places = frame.Place(
            lines, edge, alignment.Vertical, edge, spread: false, ContentGeometry.Indent(alignment.Indent, _spacePx) * pixelPt, rightPt: 0.0);
        return (edge == ContentEdge.Left ? padPx / 2.0 : 0.0) + (frame.Covers(places, lines, centred: false).ToPt / pixelPt);
    }

    /// <summary>The columns a text is centred across (§8.2), in printer pixels.</summary>
    /// <remarks>Up to the last cell the row states: a row or a column formatted as a whole would run to the sheet's end.</remarks>
    private int AcrossPx(Sheet sheet, Row row, Cell cell) => RunPx(row, cell, CenterContinuousRuns.LastColumn(
        sheet, _styles, row, cell, row.Cells[^1].Ref.Col1, _merges, column => WidthPx(column) <= 0));

    /// <summary>The columns from a cell's own to the last one of its run, in printer pixels.</summary>
    private int RunPx(Row row, Cell cell, int last)
    {
        int width = 0;
        for (int column = cell.Ref.Col1; column <= last; column++)
        {
            width += WidthPx(column);
        }

        return width;
    }

    /// <summary>The text of a cell in its fonts, or in the one of the cell where a number format changes it.</summary>
    private static List<StyledRun> Runs(RichText stored, CellDisplay display, CellFont font)
    {
        string shown = string.Concat(display.Segments.OfType<OutText>().Select(static segment => segment.Text));
        return string.Equals(shown, CfCellText.Flatten(stored), StringComparison.Ordinal)
            ? [.. stored.Runs.Select(run => CellFonts.Run(run.Text, font, null, run.Props))]
            : [CellFonts.Run(shown, font, null, null)];
    }

    private int TextPx(IReadOnlyList<StyledRun> runs, ReportLocation location) =>
        runs.Sum(run => _widths.PrintedPx(run with { SizePt = PrintedPt(run.SizePt) }, location));

    /// <summary>What the line feeds and the tabs of a text take of its length.</summary>
    private int HiddenPx(List<StyledRun> runs, ReportLocation location) => TextPx(
        [.. runs.Select(static run => run with { Text = string.Concat(run.Text.Where(static letter => letter is CellLines.Tab or CellLines.HardBreak)) })],
        location);

    /// <summary>A size as it stands on the paper.</summary>
    private double PrintedPt(double sizePt) => sizePt * _scalePercent / 100.0;

    /// <summary>A column's width or a row's height on the paper, in printer pixels.</summary>
    private double PaperPx(double lengthPt) =>
        PrintedPt(PrintedGrid.AtScale(lengthPt, _scalePercent)) / PrintedGrid.PrinterPixelPt;

    /// <summary>The height a row prints in, in printer pixels.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="row">The row.</param>
    /// <param name="fittedPt">
    /// What gives the height of one that is fitted, whatever the file stores for it (measured); <see langword="null"/> for a
    /// text that such a row holds whole, so that the most a row can become is its only bound.
    /// </param>
    private double RowPx(Sheet sheet, Row row, Func<Row, double>? fittedPt)
    {
        PrintedGrid printed = _printed.On(sheet);
        double heightPt = row switch
        {
            { CustomHeight: true, HeightPt: double stated } => printed.RowHeightPt(GridMath.ClampStoredHeight(stated)),
            { HeightPt: null } when _listedRowsKeepTheDefault => SheetGridBuilder.DefaultRowHeightPt(sheet.Format, printed),
            _ => fittedPt?.Invoke(row) ?? printed.FittedRowHeightPt(RowAutoHeight.MaxRowPx),
        };
        return PaperPx(heightPt);
    }

    private int WidthPx(int column) =>
        (int)Math.Floor(PaperPx(Math.Min(_columns!.At(column).WidthPt, _widestColumnPt)) + 0.5);

    private void Bind(Sheet sheet, double widestColumnPt)
    {
        _widestColumnPt = widestColumnPt;
        if (!ReferenceEquals(_sheet, sheet))
        {
            _sheet = sheet;
            _scalePercent = PageSetupResolver.StatedScalePercent(sheet.Print);
            _merges = new MergeIndex(sheet.Merges);
            _columns = new SheetColumnWidths(sheet, _printed);
            _listedRowsKeepTheDefault = RowAutoHeight.ListedRowsKeepTheDefault(sheet);
            _shown = new ShownColumns(column => WidthPx(column));
        }
    }
}
