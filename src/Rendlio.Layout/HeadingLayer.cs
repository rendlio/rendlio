using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §7: the printed row numbers and column letters of one sheet, with the lines round them.
/// </summary>
/// <remarks>
/// <para>
/// Every line is as heavy as the outline of a sheet that prints its gridlines, and black: one round everything that
/// is printed, one between the headings and the cells on each side, and one between every two letters and every two
/// numbers. They are drawn whether or not the sheet prints its gridlines.
/// </para>
/// <para>
/// A page that repeats titles repeats their letters and numbers with them; a hidden column or row has none.
/// </para>
/// <para>
/// All of it is black but the numbers of the rows a filter chooses among: those are blue, as on the screen.
/// </para>
/// <para>
/// <b>Of a sheet in draft only the letters print</b> (§5.5): neither a line nor a number, though their room stays.
/// </para>
/// </remarks>
internal sealed class HeadingLayer
{
    // The half of a line that lies on a heading's own side.
    private const double InsetPt = LayoutConstants.BlockOutlineWidthPt / 2.0;

    // How far left of the middle a heading stands on a sheet that is read from the right: ten printer pixels.
    private const double LeftOfMiddlePt = 1.2;

    private static readonly Rgba Filtered = Rgba.FromRgb(0x00, 0x00, 0xFF);

    private readonly TextShaper _shaper;
    private readonly FontKey _font;
    private readonly FontMetrics _metrics;
    private readonly double _sizePt;
    private readonly ReportLocation _location;
    private readonly bool _isDraft;
    private readonly Dictionary<int, ShapedLine> _letters = [];
    private readonly bool[] _filtered;

    /// <summary>The layer of one sheet.</summary>
    /// <param name="inputs">The conversion's inputs: the shaper, and the font the columns are measured in.</param>
    /// <param name="fonts">The conversion's fonts.</param>
    /// <param name="sheet">The sheet.</param>
    /// <param name="isDraft">Whether the sheet prints in draft (§5.5).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal HeadingLayer(LayoutInputs inputs, CellFonts fonts, Sheet sheet, bool isDraft = false)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(sheet);

        _shaper = inputs.Shaper;
        _font = inputs.NormalFace.Requested;
        _metrics = fonts.MetricsOf(inputs.NormalFace);
        _sizePt = inputs.NormalSizePt;
        _location = ReportLocation.ForSheet(sheet.Name);
        _isDraft = isDraft;
        _filtered = FilteredRows(sheet);
    }

    /// <summary>The headings of one page.</summary>
    /// <param name="page">The page's placement.</param>
    /// <param name="frame">The columns and rows of the page.</param>
    /// <returns>The lines, then the letters, then the numbers; empty for a page whose cells have no extent.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal IReadOnlyList<IrOp> Page(PagePlacement page, PageFrame frame)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(frame);

        List<(int Index, double From, double To)> columns = Visible(frame.Columns, page.OriginXPt, page.ScaleFactor);
        List<(int Index, double From, double To)> rows = Visible(frame.Rows, page.OriginYPt, page.ScaleFactor);
        if (columns.Count == 0 || rows.Count == 0)
        {
            return [];
        }

        double left = page.BlockXPt;
        double top = page.BlockYPt;
        double right = left + page.BlockWidthPt;
        double bottom = top + page.BlockHeightPt;
        double numbersFrom = page.NumbersAtRight ? right - page.NumbersWidthPt : left;
        double numbersTo = numbersFrom + page.NumbersWidthPt;
        double beside = page.NumbersAtRight ? numbersFrom : numbersTo;
        double lettersTo = top + page.LettersHeightPt;

        List<IrOp> ops = _isDraft ? [] :
        [
            .. GridlinePage.Frame(left, top, page.BlockWidthPt, page.BlockHeightPt),
            GridlinePage.Heavy(beside, top, beside, bottom),
            GridlinePage.Heavy(left, lettersTo, right, lettersTo),
            .. columns.SkipLast(1).Select(column => GridlinePage.Heavy(column.To, top, column.To, lettersTo)),
            .. rows.SkipLast(1).Select(row => GridlinePage.Heavy(numbersFrom, row.To, numbersTo, row.To)),
        ];

        foreach ((int column, double from, double to) in columns)
        {
            if (!_letters.TryGetValue(column, out ShapedLine? letters))
            {
                letters = Shape(new CellRef(1, column).ToA1()[..^1], Rgba.Black);
                _letters.Add(column, letters);
            }

            double baseline = lettersTo - InsetPt - (_metrics.Descent * _sizePt * page.ScaleFactor);
            Write(ops, letters, new IrRect(from, top, to - from, page.LettersHeightPt), baseline, page);
        }

        foreach ((int row, double from, double to) in _isDraft ? [] : rows)
        {
            // A number stands as a cell of its row would stand that is aligned to the bottom, as cells are.
            double height = (to - from) / page.ScaleFactor;
            double block = ContentGeometry.BlockTop(
                VerticalAlignment.Bottom,
                LayoutConstants.VerticalTextInsetPt,
                ContentGeometry.InnerHeight(height),
                _metrics.LineHeightPt(_sizePt));
            double baseline = from + (ContentGeometry.Baseline(block, _metrics, _sizePt) * page.ScaleFactor);
            Rgba color = row < _filtered.Length && _filtered[row] ? Filtered : Rgba.Black;
            Write(ops, Shape(row.ToString(CultureInfo.InvariantCulture), color), new IrRect(numbersFrom, from, page.NumbersWidthPt, to - from), baseline, page);
        }

        return ops;
    }

    private static List<(int Index, double From, double To)> Visible(PageAxis axis, double origin, double scale)
    {
        List<(int Index, double From, double To)> visible = [];
        foreach (PageBand band in axis.Bands)
        {
            for (int index = band.First; index <= band.Last; index++)
            {
                if (axis.TryLocate(index, out double offset, out double extent, out _) && extent > 0.0)
                {
                    visible.Add((index, origin + (scale * offset), origin + (scale * (offset + extent))));
                }
            }
        }

        return visible;
    }

    /// <summary>For every row, whether a filter that is on chooses among it: all of its range but the first row.</summary>
    /// <remarks>In order and each row once: a sheet can have thousands of tables over one another.</remarks>
    private static bool[] FilteredRows(Sheet sheet)
    {
        List<CellRange> filters = [.. sheet.Tables.Select(static table => table.Filter).Append(sheet.Filter).OfType<CellRange>()];
        if (filters.Count == 0)
        {
            return [];
        }

        bool[] filtered = new bool[filters.Max(static filter => filter.To.Row1) + 1];
        int next = 0;
        foreach (CellRange filter in filters.OrderBy(static filter => filter.From.Row1))
        {
            for (next = Math.Max(next, filter.From.Row1 + 1); next <= filter.To.Row1; next++)
            {
                filtered[next] = true;
            }
        }

        return filtered;
    }

    private ShapedLine Shape(string text, Rgba color) =>
        _shaper.Shape([new StyledRun(text, _font, _sizePt, color.Value)], _location);

    /// <summary>One heading in its box: near the middle, or cut to the box where it is larger.</summary>
    private void Write(List<IrOp> ops, ShapedLine text, IrRect box, double baseline, PagePlacement page)
    {
        var inner = new IrRect(box.X + InsetPt, box.Y + InsetPt, box.W - (2.0 * InsetPt), box.H - (2.0 * InsetPt));
        if (inner is not { W: > 0.0, H: > 0.0 })
        {
            return;
        }

        double width = text.AdvancePt * page.ScaleFactor;
        double free = Math.Max(0.0, Math.Floor((box.W - width) / 2.0 / PrintedGrid.PrinterPixelPt) * PrintedGrid.PrinterPixelPt);
        double x = Math.Max(inner.X, box.X + free + (page.NumbersAtRight ? -LeftOfMiddlePt : InsetPt));
        bool isCut = width > inner.W || (_metrics.Ascent + _metrics.Descent) * _sizePt * page.ScaleFactor > inner.H;
        if (isCut)
        {
            ops.Add(new IrSaveOp());
            ops.Add(new IrClipRectOp(inner));
        }

        ops.AddRange(text.Ops.Select(op => PageContent.Place(op, x, baseline, page.ScaleFactor)));
        if (isCut)
        {
            ops.Add(new IrRestoreOp());
        }
    }
}
