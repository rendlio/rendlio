using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §9.3: the points of one sheet's sparklines, read out of the workbook's cached cell values.
/// </summary>
/// <remarks>
/// <para><b>Cached only, and no formula is evaluated</b> (ADR-002). <c>xm:f</c> reached the model as a
/// parsed <em>reference</em> (<c>Rendlio.Ooxml.SparklineFormula</c>); this type does nothing but look up
/// the cells it names.</para>
/// <para><b>What a cell counts as is measured</b> (Excel 16.0.20625): text of any kind is zero, the empty
/// one and one of digits among it; TRUE is one and FALSE zero; and every error is zero but <c>#N/A</c>,
/// which gives no point.</para>
/// <para><b>In reading order</b>, along the one row or down the one column that §9.1 takes for a
/// source.</para>
/// </remarks>
internal sealed class SparklineValues
{
    private readonly Sheet _ownSheet;
    private readonly IReadOnlyList<Sheet> _sheets;
    private readonly Dictionary<string, SheetCells?> _named = new(StringComparer.Ordinal);
    private readonly int _activeTab;
    private SheetCells? _own;
    private LoadOrder? _order;

    /// <summary>Creates the lookup for one sheet's sparklines.</summary>
    /// <param name="ownSheet">The sheet they are on — what an unqualified <c>xm:f</c> means (§9.1).</param>
    /// <param name="sheets">The workbook's sheets, for a qualified reference's target.</param>
    /// <param name="activeTab">The <see cref="Sheet.Index"/> of the workbook's active sheet.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal SparklineValues(Sheet ownSheet, IReadOnlyList<Sheet> sheets, int activeTab = 0)
    {
        ArgumentNullException.ThrowIfNull(ownSheet);
        ArgumentNullException.ThrowIfNull(sheets);

        _ownSheet = ownSheet;
        _sheets = sheets;
        _activeTab = activeTab;
    }

    /// <summary>One sparkline's points, each in its slot, or why it has none.</summary>
    /// <param name="group">The group it stands in.</param>
    /// <param name="sparkline">The sparkline.</param>
    /// <param name="refusal">The detail §9.6 gives the sparkline when nothing is returned.</param>
    /// <returns>The points, or null when a range names no cells of this workbook or a date is past the calendar.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal SparklineSeries? Of(SparklineGroup group, Sparkline sparkline, out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(sparkline);

        refusal = null;
        if (sparkline.Source is not CellRange source || CellsOf(sparkline.SheetName) is not SheetCells cells)
        {
            refusal = SparklineLayer.UnresolvedRangeDetail;
            return null;
        }

        var values = new Line(cells, source);
        if (!group.DateAxis)
        {
            return SparklineSeries.InOrder(
                group,
                [
                    .. Enumerable.Range(0, values.Count)
                        .Where(at => group.DisplayHidden || !values.IsHidden(at))
                        .Select(at => Worth(values.At(at))),
                ]);
        }

        if (group.Dates is null)
        {
            return SparklineSeries.ByDate(group, []);
        }

        if (group.Dates.Source is not CellRange days
            || (days.From.Row1 != days.To.Row1 && days.From.Col1 != days.To.Col1)
            || CellsOf(group.Dates.SheetName) is not SheetCells calendar)
        {
            refusal = SparklineLayer.UnresolvedDatesDetail;
            return null;
        }

        // Measured: a hidden cell on either side of the pair, the value's or the date's, leaves the point out.
        var dates = new Line(calendar, days);
        var series = SparklineSeries.ByDate(
            group,
            [
                .. Enumerable.Range(0, Math.Min(values.Count, dates.Count))
                    .Where(at => group.DisplayHidden || !(values.IsHidden(at) || dates.IsHidden(at)))
                    .Select(at => (Worth(values.At(at)), (dates.At(at) as CellValue.Number)?.Value)),
            ]);
        refusal = series is null ? SparklineLayer.DateRangeDetail : null;
        return series;
    }

    /// <summary>
    /// Whether Excel has worked out the axis of a group while the cells of one of its sparklines were still
    /// blank to it (§9.4, measured).
    /// </summary>
    /// <param name="group">The group, one of the sheet's.</param>
    /// <param name="sparkline">The sparkline.</param>
    /// <returns>
    /// Whether the sheet of its values is loaded after its own, and another group is met between the two; but
    /// at dates that are not there yet either, nothing is worked out.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal bool AreBlankAtFirst(SparklineGroup group, Sparkline sparkline)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(sparkline);

        _order ??= LoadOrder.Of(_sheets, _activeTab, _ownSheet.Name);
        int values = _order.At(sparkline.SheetName);
        return values > _order.Own
            && (values > _order.NextWithGroups || !ReferenceEquals(group, _ownSheet.SparklineGroups[^1]))
            && !(group.DateAxis && _order.At(group.Dates?.SheetName) > _order.Own);
    }

    private static SparklineValue Worth(CellValue value) => value switch
    {
        CellValue.Number number => new SparklineValue(number.Value),
        CellValue.Boolean { Value: true } => new SparklineValue(1d),
        CellValue.Blank => new SparklineValue(null),
        CellValue.Error { Value: CellError.NA } => new SparklineValue(null, NotAvailable: true),
        _ => new SparklineValue(0d),
    };

    /// <summary>The cells of the sheet a reference names, or null when the workbook holds no such sheet.</summary>
    /// <remarks>
    /// Ordinal comparison, which is what FS-01 §4.1 leaves a sheet name as — the element's text,
    /// unescaped, with no folding stated anywhere. Two sheets cannot share a name in a workbook
    /// Excel wrote, so the first match is the only one.
    /// </remarks>
    private SheetCells? CellsOf(string? name)
    {
        if (name is null)
        {
            return _own ??= new SheetCells(_ownSheet);
        }

        if (!_named.TryGetValue(name, out SheetCells? cells))
        {
            Sheet? sheet = _sheets.FirstOrDefault(sheet => string.Equals(sheet.Name, name, StringComparison.Ordinal));
            cells = sheet is null ? null : new SheetCells(sheet);
            _named.Add(name, cells);
        }

        return cells;
    }

    /// <summary>One sheet's cell values, and which of its rows and columns are hidden.</summary>
    private sealed class SheetCells(Sheet sheet)
    {
        private readonly HiddenLines _hiddenColumns = HiddenLines.Columns(sheet);

        internal CfSheetValues Values { get; } = new(sheet.Rows);

        internal bool IsHidden(CellRef cell) =>
            _hiddenColumns.Contains(cell.Col1)
            || SheetGridBuilder.RowIsHidden(Values.RowAt(cell.Row1), sheet.Format.ZeroHeight);
    }

    /// <summary>
    /// The order in which Excel loads the sheets: the active one first, then the others as their tabs stand.
    /// </summary>
    /// <param name="Places">The place of each sheet, by its name.</param>
    /// <param name="Own">The place of the sheet the sparklines are on.</param>
    /// <param name="NextWithGroups">The place of the first sheet after it that has sparklines too.</param>
    private sealed record LoadOrder(IReadOnlyDictionary<string, int> Places, int Own, int NextWithGroups)
    {
        internal static LoadOrder Of(IReadOnlyList<Sheet> sheets, int activeTab, string own)
        {
            var places = new Dictionary<string, int>(StringComparer.Ordinal);
            int next = int.MaxValue;
            foreach (Sheet sheet in sheets.OrderBy(sheet => sheet.Index != activeTab))
            {
                int place = places.Count;
                if (places.TryAdd(sheet.Name, place) && sheet.SparklineGroups.Count > 0
                    && next == int.MaxValue && places.TryGetValue(own, out int here) && here < place)
                {
                    next = place;
                }
            }

            return new LoadOrder(places, places.GetValueOrDefault(own, -1), next);
        }

        /// <summary>The place of the sheet a reference names, which is the sparklines' own where it names none.</summary>
        internal int At(string? name) => name is null ? Own : Places.GetValueOrDefault(name, -1);
    }

    /// <summary>The cells of one row or one column of a sheet, counted from its first.</summary>
    private readonly struct Line(SheetCells cells, CellRange range)
    {
        private readonly bool _down = range.From.Row1 != range.To.Row1;

        internal int Count => 1 + (_down ? range.To.Row1 - range.From.Row1 : range.To.Col1 - range.From.Col1);

        internal CellValue At(int at) => cells.Values.At(Cell(at));

        internal bool IsHidden(int at) => cells.IsHidden(Cell(at));

        private CellRef Cell(int at) => _down
            ? new CellRef(range.From.Row1 + at, range.From.Col1)
            : new CellRef(range.From.Row1, range.From.Col1 + at);
    }
}
