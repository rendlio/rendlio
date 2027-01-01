using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §11.4: which font the last cell of a page is written in, in the order Excel goes through them. The first text
/// of a footer in the same font is black there.
/// </summary>
/// <remarks>
/// <para>
/// <b>Excel's order, measured:</b> the cells row by row and in a row from the left, and after all of them the merged
/// ranges. What counts is a value and not a text on the page: a value that its format hides and a formula that gives an
/// empty text count; a cell without a value and one in a hidden row or column do not. Repeated rows or columns are part
/// of a page that begins right behind them, and of no other.
/// </para>
/// <para>
/// <b>Cells beside the page count too,</b> whether anything of them is printed there or not. In a row that is the
/// nearest value to the left, if it is a text or has an indent; then the page's own; then the nearest value to the right,
/// if it is a text that is centred or aligned to the right. A slanted one counts on both sides, whatever it is. Any value
/// and any merged range on the way stops the look, and so does the first column of the page with an empty cell that is
/// filled or centred across columns. A merged range counts when it reaches the row right behind the last one the page
/// shows, or the next shown column to the right of the page.
/// </para>
/// <para>
/// <b>The font is the record of the cell's style,</b> not its look: the same font in another record is another one, and
/// neither the runs of a rich text nor the colour of a number format change it. Where a conditional format or a table
/// style states something of the font, it is the first record of the file that looks like what comes out, if there is
/// one. A text that is made smaller to fit its cell (§8.7) is in no record, unless it stands to the right of the page.
/// </para>
/// </remarks>
/// <param name="sheet">The sheet.</param>
/// <param name="styles">The workbook's styles.</param>
/// <param name="facets">What the sheet's rules decided per cell.</param>
/// <param name="isShrunk">Whether the text of a cell, in one print area's columns, is made smaller to fit it.</param>
internal sealed class LastCellFont(Sheet sheet, StyleTable styles, ICellFacets facets, Func<Row, Cell, SheetGrid, bool> isShrunk)
{
    private readonly Dictionary<CellRef, int> _records = [];
    private readonly Dictionary<CellRef, bool> _shrunk = [];

    /// <summary>
    /// The most merged ranges of a sheet that Excel was seen to take in the order the file lists them. With more of
    /// them the order is one of Excel's own.
    /// </summary>
    internal const int MergesInFileOrder = 5;

    /// <summary>Whether the last cell of a page is written in one font record.</summary>
    /// <param name="fontId">The record.</param>
    /// <param name="grid">The columns of the print area the page belongs to.</param>
    /// <param name="frame">The page's rows and columns.</param>
    /// <returns>
    /// The answer; <see langword="null"/> where it hangs on something that is not known: the order of many merged
    /// ranges, or which cell beside a page counts when the page has no value of its own.
    /// </returns>
    internal bool? IsRecord(int fontId, SheetGrid grid, PageFrame frame)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(frame);

        int[] rows = Body(frame.Rows);
        int[] columns = Body(frame.Columns);
        if (rows.Length == 0 || columns.Length == 0)
        {
            return false;
        }

        int below = rows[^1] + 1;
        bool belowIsShown = !SheetGridBuilder.RowIsHidden(PageContent.RowAt(sheet.Rows, below), sheet.Format.ZeroHeight);
        int beyond = CellContentLayout.NextShown(grid, frame.Columns.Bands[^1].Last + 1, step: 1);
        CellRange[] merges =
            [.. sheet.Merges.Where(merge => Meets(rows, merge.From.Row1, merge.To.Row1) || (belowIsShown && merge.From.Row1 <= below && merge.To.Row1 >= below))];
        (Row Row, Cell Cell)[] merged =
        [
            .. merges
                .Where(merge => Meets(columns, merge.From.Col1, merge.To.Col1) || (merge.From.Col1 <= beyond && merge.To.Col1 >= beyond))
                .Select(Anchor)
                .OfType<(Row, Cell)>(),
        ];
        if (merged.Length > 0)
        {
            bool one = IsPrintedIn(merged[^1]);
            return sheet.Merges.Count <= MergesInFileOrder || Array.TrueForAll(merged, cell => IsPrintedIn(cell) == one) ? one : null;
        }

        (Row Row, Cell Cell)? last = null;
        bool beside = false;
        for (int at = rows.Length - 1; at >= 0; at--)
        {
            if (PageContent.RowAt(sheet.Rows, rows[at]) is not Row row)
            {
                continue;
            }

            Cell? inner = PageContent.NearestValue(row, columns[^1] + 1, step: -1, grid);
            Cell? right = PageContent.NearestValue(row, columns[^1], step: 1, grid);
            bool own = inner?.Ref.Col1 >= columns[0];
            if (last is null)
            {
                Cell? counting = inner?.Ref.Col1 != columns[^1] && RunsIn(row, right) ? right : own || RunsIn(row, inner) ? inner : null;
                last = counting is null ? null : (row, counting);
            }

            if (own)
            {
                return IsIn(last!.Value);
            }

            beside = beside || (inner is not null && IsIn((row, inner))) || (right is not null && IsIn((row, right)));
        }

        return beside ? null : false;

        // The page's own rows or columns, and the repeated ones where they stand right before them.
        static int[] Body(PageAxis axis)
        {
            IReadOnlyList<PageBand> bands = axis.Bands;
            bool all = bands.Count == 1 || bands[0].Last + 1 == bands[^1].First;
            return [.. axis.Shown.Where(entry => all || entry.Band == bands.Count - 1).Select(static entry => entry.Index)];
        }

        // Whether Excel has the font of a cell beside the page in hand, looking for a text that may run in.
        bool RunsIn(Row row, Cell? cell)
        {
            if (cell is null)
            {
                return false;
            }

            bool left = cell.Ref.Col1 < columns[0];
            CellAlignment alignment = AlignmentOf(row, cell);
            bool looked = BorderLayer.IsSlanted(alignment)
                || (left
                    ? cell.Value is CellValue.Text || (alignment.Indent > 0
                        && alignment.Horizontal is HorizontalAlignment.Left or HorizontalAlignment.Right or HorizontalAlignment.Distributed)
                    : cell.Value is CellValue.Text
                        && alignment.Horizontal is HorizontalAlignment.Right or HorizontalAlignment.Center or HorizontalAlignment.CenterContinuous);
            if (left && CenterContinuousRuns.CellAt(row, columns[0]) is { Value: CellValue.Blank } edge)
            {
                looked &= AlignmentOf(row, edge).Horizontal is not (HorizontalAlignment.Fill or HorizontalAlignment.CenterContinuous);
            }

            int from = left ? cell.Ref.Col1 : columns[^1];
            int to = left ? columns[0] : cell.Ref.Col1;
            return looked && !Array.Exists(merges, merge =>
                merge.From.Row1 <= row.Index1 && merge.To.Row1 >= row.Index1 && merge.From.Col1 <= to && merge.To.Col1 >= from);
        }

        static bool Meets(int[] shown, int from, int to)
        {
            int at = Array.BinarySearch(shown, from);
            at = at < 0 ? ~at : at;
            return at < shown.Length && shown[at] <= to;
        }

        CellAlignment AlignmentOf(Row row, Cell cell) =>
            styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns)).Alignment;

        (Row Row, Cell Cell)? Anchor(CellRange merge) =>
            PageContent.RowAt(sheet.Rows, merge.From.Row1) is Row row
            && CenterContinuousRuns.CellAt(row, merge.From.Col1) is { Value: not CellValue.Blank } cell
                ? (row, cell)
                : null;

        // Of a cell to the right Excel has the font in hand before it makes the text smaller, of every other one after.
        bool IsIn((Row Row, Cell Cell) at) => at.Cell.Ref.Col1 > columns[^1] ? RecordOf(at.Row, at.Cell) == fontId : IsPrintedIn(at);

        bool IsPrintedIn((Row Row, Cell Cell) at) => RecordOf(at.Row, at.Cell) == fontId && !IsShrunk(at.Row, at.Cell, grid);
    }

    private bool IsShrunk(Row row, Cell cell, SheetGrid grid)
    {
        if (!_shrunk.TryGetValue(cell.Ref, out bool shrunk))
        {
            shrunk = isShrunk(row, cell, grid);
            _shrunk.Add(cell.Ref, shrunk);
        }

        return shrunk;
    }

    /// <summary>The font record a cell is written in, its rules and its table's style included; the number of records for none of the file's.</summary>
    private int RecordOf(Row row, Cell cell)
    {
        if (_records.TryGetValue(cell.Ref, out int known))
        {
            return known;
        }

        int style = StyleTable.StyleIndexFor(cell, row, sheet.Columns);
        int font = styles.Resolve(style).FontId;
        CfResolvedFacets rules = facets.For(sheet, cell.Ref);
        bool restated = rules.Claims.Any(static claim => claim.Facet
            is CfFacet.FontBold or CfFacet.FontItalic or CfFacet.FontStrike or CfFacet.FontUnderline or CfFacet.FontColor);

        // A negative one is the font that a table style made.
        if (restated || font < 0)
        {
            CfCellFormat look = CfComposition.Compose(rules, CfComposition.Base(styles, style), styles);
            FontRecord own = styles.ResolveFont(font);
            FontRecord printed = own with
            {
                Bold = look.Bold,
                Italic = look.Italic,
                Strike = look.Strike,
                Underline = look.Underline,
                Color = look.FontColor,
                ColorKind = look.FontColor == own.Color ? own.ColorKind : FontColorKind.Stated,
            };
            font = HeaderFooterComposer.FirstLike(styles.Fonts, printed, printed.Family is not null);
        }

        _records.Add(cell.Ref, font);
        return font;
    }
}
