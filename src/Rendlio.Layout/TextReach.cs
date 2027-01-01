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
    /// <param name="widestColumnPt">The width no column is wider than (§6.6), in points at 100 %.</param>
    /// <returns>The 1-based column; the cell's own when the text stays in it.</returns>
    public int LastColumn(Sheet sheet, Row row, Cell cell, double widestColumnPt = double.PositiveInfinity);
}

/// <summary>The seam of a caller with no fonts to offer: every text stays in its cell.</summary>
internal sealed class NoTextReach : ITextReach
{
    /// <summary>The single instance; the type has no state.</summary>
    internal static NoTextReach Instance { get; } = new();

    /// <inheritdoc/>
    public int LastColumn(Sheet sheet, Row row, Cell cell, double widestColumnPt = double.PositiveInfinity)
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
    public int LastColumn(Sheet sheet, Row row, Cell cell, double widestColumnPt = double.PositiveInfinity)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(cell);

        int own = cell.Ref.Col1;
        if (cell.Value is not CellValue.Text { Value: RichText stored })
        {
            return own;
        }

        CellFormat format = _styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns));
        CellAlignment alignment = format.Alignment;
        int angle = CellContentLayout.AngledRotation(alignment) ?? 0;
        if (CellContentLayout.WrapApplies(alignment)
            || (angle == 0 && (alignment.TextRotation != 0 || alignment.ShrinkToFit)))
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
        if (display.HashesIn(alignment))
        {
            // Hashes where it is too long for the column, and they end with it (FS-02 §17 rule 1).
            return own;
        }

        // As much of it as is printed. A turned text is counted whole all the same (measured).
        if (angle == 0 && OneLineText.Of(cell.Value, display) is (CellValue.Text { Value: RichText printed }, CellDisplay shown))
        {
            (stored, display) = (printed, shown);
        }

        int text = TextPx(stored, display, font, location);
        int pad = (_fonts.ExcelOf(_fonts.Resolve(font.Key, location)).PrintedDigitPx(PrintedPt(font.SizePt)) + 3) / 4;
        if (angle != 0)
        {
            double radians = Math.Abs(angle) * Math.PI / 180.0;
            text = (int)(Math.Min(text * Math.Cos(radians), RowPx(sheet, row) / Math.Tan(radians))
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
            HorizontalAlignment.CenterContinuous => (RunPx(sheet, row, cell) + text + pad - 1) / 2.0,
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

    /// <summary>The columns a text is centred over (§8.2's <c>centerContinuous</c> row), in printer pixels.</summary>
    /// <remarks>Up to the last cell the row states: a row or a column formatted as a whole would run to the sheet's end.</remarks>
    private int RunPx(Sheet sheet, Row row, Cell cell)
    {
        int last = CenterContinuousRuns.LastColumn(sheet, _styles, row, cell, row.Cells[^1].Ref.Col1, _merges);
        int width = 0;
        for (int column = cell.Ref.Col1; column <= last; column++)
        {
            width += WidthPx(column);
        }

        return width;
    }

    private int TextPx(RichText stored, CellDisplay display, CellFont font, ReportLocation location)
    {
        string shown = string.Concat(display.Segments.OfType<OutText>().Select(static segment => segment.Text));
        return string.Equals(shown, CfCellText.Flatten(stored), StringComparison.Ordinal)
            ? stored.Runs.Sum(run => Px(CellFonts.Run(run.Text, font, null, run.Props)))
            : Px(CellFonts.Run(shown, font, null, null));

        int Px(StyledRun run) => _widths.PrintedPx(run with { SizePt = PrintedPt(run.SizePt) }, location);
    }

    /// <summary>A size as it stands on the paper.</summary>
    private double PrintedPt(double sizePt) => sizePt * _scalePercent / 100.0;

    /// <summary>A column's width or a row's height on the paper, in printer pixels.</summary>
    private double PaperPx(double lengthPt) =>
        PrintedPt(PrintedGrid.AtScale(lengthPt, _scalePercent)) / PrintedGrid.PrinterPixelPt;

    /// <summary>The height of a row in printer pixels; of one that Excel fits to its content, the most it can become.</summary>
    /// <remarks>A fitted row holds its turned texts whole up to that height, so there it is the only bound.</remarks>
    private double RowPx(Sheet sheet, Row row)
    {
        PrintedGrid printed = _printed.On(sheet);
        double heightPt = row switch
        {
            { CustomHeight: true, HeightPt: double stated } => printed.RowHeightPt(GridMath.ClampStoredHeight(stated)),
            { HeightPt: null } when _listedRowsKeepTheDefault => SheetGridBuilder.DefaultRowHeightPt(sheet.Format, printed),
            _ => printed.FittedRowHeightPt(RowAutoHeight.MaxRowPx),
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
