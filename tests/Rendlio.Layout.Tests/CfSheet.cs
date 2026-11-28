using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// A sheet holding exactly the cells a statistics assertion names, and nothing else.
/// </summary>
/// <remarks>
/// <para><b>Hand-built, and only for the arithmetic.</b> FS-04 §4's statistics are a function of a
/// list of numbers and a range union: a percentile of <c>[10, 20, 30, 40, 50]</c> is the same
/// whether those five arrived through a container, a part graph and a worksheet stream or not, so a
/// committed workbook per rank would cost bytes and prove nothing extra. What a hand-built model
/// genuinely cannot answer — that §4's domain follows FS-01 §3's used range rather than the
/// <c>dimension</c> element, and that a hidden row's values count — is asserted in
/// <see cref="CfStatisticsDomainTests"/> against a workbook the real FS-01 front parsed.</para>
/// <para>The rows come out sparse and ascending, and each row's cells ascending by column, because
/// FS-01 §4.1 says that is what a <see cref="Sheet"/> is — and because the Welford pass is a
/// function of the order it sees the values in (FS-04 §8).</para>
/// </remarks>
internal static class CfSheet
{
    /// <summary>A sheet holding the given cells.</summary>
    /// <param name="cells">A1 reference and cached value, in any order.</param>
    /// <returns>The sheet.</returns>
    internal static Sheet Of(params (string Reference, CellValue Value)[] cells) => new(
        Index: 0,
        SheetId: 1,
        Name: "Stats",
        Kind: SheetKind.Worksheet,
        Visibility: SheetVisibility.Visible,
        RightToLeft: false,
        Format: SheetFormat.Unspecified,
        Columns: [],
        Rows:
        [
            .. cells
                .Select(static cell => (Ref: A1.Parse(cell.Reference), cell.Value))
                .GroupBy(static cell => cell.Ref.Row1)
                .OrderBy(static row => row.Key)
                .Select(static row => new Row(
                    row.Key,
                    HeightPt: null,
                    Hidden: false,
                    CustomHeight: false,
                    StyleXf: 0,
                    CustomFormat: false,
                    OutlineLevel: 0,
                    [
                        .. row.OrderBy(static cell => cell.Ref.Col1)
                            .Select(static cell => new Cell(cell.Ref, cell.Value, null, null)),
                    ])),
        ],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        Detections: SheetDetections.None,
        Drawings: []);

    /// <summary>A sheet holding one number per given A1 reference.</summary>
    /// <param name="cells">A1 reference and value.</param>
    /// <returns>The sheet.</returns>
    internal static Sheet OfNumbers(params (string Reference, double Value)[] cells) =>
        Of([.. cells.Select(static cell => (cell.Reference, (CellValue)new CellValue.Number(cell.Value)))]);

    /// <summary>A sheet holding one column of numbers, starting at row 1.</summary>
    /// <param name="column">The column letters.</param>
    /// <param name="values">The values, top to bottom.</param>
    /// <returns>The sheet.</returns>
    internal static Sheet OfColumn(string column, params double[] values) => OfNumbers(
        [
            .. values.Select((value, index) =>
                (string.Create(CultureInfo.InvariantCulture, $"{column}{index + 1}"), value)),
        ]);

    /// <summary>The range two A1 references name.</summary>
    /// <param name="from">The top-left reference.</param>
    /// <param name="to">The bottom-right reference.</param>
    /// <returns>The range.</returns>
    internal static CellRange Range(string from, string to) => new(A1.Parse(from), A1.Parse(to));

    /// <summary>Statistics over one range of a sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="from">The range's top-left reference.</param>
    /// <param name="to">The range's bottom-right reference.</param>
    /// <returns>The statistics.</returns>
    internal static CfRangeStatistics Over(Sheet sheet, string from, string to) =>
        Over(sheet, Range(from, to));

    /// <summary>Statistics over a range union of a sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="ranges">The union, in document order.</param>
    /// <returns>The statistics.</returns>
    /// <remarks>
    /// Through a <see cref="CfDomain"/> of its own, which is what one rule of a sheet costs: the
    /// used range §4 clips to is the sheet's and is derived by the first rule that asks for it.
    /// </remarks>
    internal static CfRangeStatistics Over(Sheet sheet, params CellRange[] ranges) =>
        new CfDomain(sheet).StatisticsFor(ranges);
}
