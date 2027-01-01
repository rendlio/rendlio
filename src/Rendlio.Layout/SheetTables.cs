using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>The tables and the pivot tables of one sheet with their styles, asked cell by cell (FS-01 §6.9, §6.12).</summary>
/// <remarks>
/// The answer is the style's alone. Which of it a cell shows is up to its own format: <see cref="SheetFills"/> and
/// <see cref="SheetBorders"/> take the fill and the lines where the cell states none, whether or not the file has the
/// cell, and <see cref="TableTexts"/> gives the cells of the file the font.
/// </remarks>
public sealed class SheetTables
{
    /// <summary>The detail of a table's part whose fill is not one colour.</summary>
    internal const string FillDetail =
        "A part of the style of a table or a pivot table is filled with a pattern or a gradient. This release paints one "
        + "colour in its place.";

    /// <summary>
    /// The detail of a table or a pivot table that asks for something this release does otherwise. A report keeps one
    /// sentence for all of them.
    /// </summary>
    internal const string TextDetail =
        "A table or a pivot table asks for a look that this release does not give it as Excel does. A size of the text in "
        + "its style: Excel leaves the row as high as it was, where this release fits a row without a height of its own to "
        + "the text. A number format or an alignment there: not applied. A fill or a font of a table's own, beside its "
        + "style: Excel lays them over those of the cells, this release under them. The buttons that fold the items of a "
        + "pivot table, where Excel prints them: left out.";

    private static readonly SheetTables None = new(MergeIndex.Empty, []);

    private readonly MergeIndex _ranges;
    private readonly Dictionary<CellRange, IStyledRange> _tables;

    private SheetTables(MergeIndex ranges, Dictionary<CellRange, IStyledRange> tables)
    {
        _ranges = ranges;
        _tables = tables;
    }

    /// <summary>Whether no table of the sheet has a look.</summary>
    internal bool IsEmpty => _tables.Count == 0;

    /// <summary>The tables of a sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's styles.</param>
    /// <returns>The tables.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static SheetTables Of(Sheet sheet, StyleTable styles)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        if (sheet.Tables.Count == 0 && sheet.PivotTables.Count == 0)
        {
            return None;
        }

        var rows = HiddenLines.Rows(sheet);
        var columns = HiddenLines.Columns(sheet);
        var tables = new Dictionary<CellRange, IStyledRange>();
        foreach (SheetTable table in sheet.Tables)
        {
            if (StyledTable.Of(table, styles, rows, columns) is { } styled)
            {
                _ = tables.TryAdd(table.Range, styled);
            }
        }

        foreach (StyledPivot styled in sheet.PivotTables.SelectMany(pivot => StyledPivot.Of(pivot, styles, rows, columns)))
        {
            _ = tables.TryAdd(styled.Range, styled);
        }

        return tables.Count == 0 ? None : new SheetTables(new MergeIndex([.. tables.Keys]), tables);
    }

    /// <summary>Says what of the looks that a sheet's tables are given prints otherwise than in Excel.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="styles">The workbook's styles.</param>
    /// <param name="report">The report accumulator; W2003, W2004 and an entry for <see cref="TextDetail"/> land here.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Classify(Sheet sheet, StyleTable styles, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(report);
        foreach (SheetTable table in sheet.Tables)
        {
            var where = ReportLocation.ForCell(sheet.Name, CfRanges.ToA1(table.Range));
            if (StyledTable.OwnFormatOf(table, styles) is { } own
                && !((own.Font ?? DxfFont.None).ClaimsNothing && (own.Fill ?? DxfFill.None).ClaimsNothing))
            {
                report.Add(Features.F_PARSE_Tables, FeatureStatus.Approximated, where, TextDetail);
            }

            Classify(StyledTable.FormatsOf(table, styles), where, report);
        }

        foreach (SheetPivotTable pivot in sheet.PivotTables)
        {
            var where = ReportLocation.ForCell(sheet.Name, CfRanges.ToA1(pivot.Range));
            if (pivot is { FoldButtons: true, PrintsFoldButtons: true }
                && (PivotLabels.Folds(pivot.Rows.Fields, 0) || PivotLabels.Folds(pivot.Columns.Fields, 0)))
            {
                report.Add(Features.F_PARSE_Tables, FeatureStatus.Approximated, where, TextDetail);
            }

            Classify(StyledPivot.FormatsOf(pivot, styles), where, report);
        }
    }

    private static void Classify(IEnumerable<DxfRecord> formats, ReportLocation where, ReportBuilder report)
    {
        foreach (DxfRecord format in formats)
        {
            if (format is not { Font: null or { SizePt: null }, NumberFormat: null, Alignment: null })
            {
                report.Add(Features.F_PARSE_Tables, FeatureStatus.Approximated, where, TextDetail);
            }

            if (format.Fill?.Gradient is not null)
            {
                report.Warn(ParseWarnings.GradientFillApproximated, WarningSeverity.Info, [], where);
                report.Add(Features.F_STY_FillsGradient, FeatureStatus.Approximated, where, FillDetail);
            }
            else if (CfDxfReport.HatchOf(format) is string hatch)
            {
                report.Warn(ParseWarnings.PatternFillApproximated, WarningSeverity.Info, [hatch], where);
                report.Add(Features.F_STY_FillsPattern, FeatureStatus.Approximated, where, FillDetail);
            }
        }
    }

    /// <summary>The format of the Normal style, which a cell has that states none: a table's style lies over it.</summary>
    /// <param name="styles">The workbook's styles.</param>
    /// <returns>The format.</returns>
    internal static CellFormat NormalOf(StyleTable styles)
    {
        ArgumentNullException.ThrowIfNull(styles);
        return Named(styles, styles.NormalStyle?.StyleXfId) ?? CellFormat.Default;
    }

    /// <summary>The format of the named style that a cell's format is based on.</summary>
    /// <param name="styles">The workbook's styles.</param>
    /// <param name="format">The cell's format.</param>
    /// <returns>The format; the Normal style's where the cell's names none that the workbook has.</returns>
    internal static CellFormat ParentOf(StyleTable styles, CellFormat format)
    {
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(format);
        return Named(styles, format.StyleXfId) ?? NormalOf(styles);
    }

    private static CellFormat? Named(StyleTable styles, int? index) =>
        (index ?? 0) is int at && at < styles.NamedFormats.Count ? styles.NamedFormats[at] : null;

    /// <summary>What the style of its table makes of one cell.</summary>
    /// <param name="cell">The cell; may name one the file does not have.</param>
    /// <returns>The look, or <see langword="null"/> for a cell outside every table that has one.</returns>
    internal TableLook? At(CellRef cell) =>
        _ranges.Covering(cell.Row1, cell.Col1) is CellRange range ? _tables[range].At(cell) : null;
}
