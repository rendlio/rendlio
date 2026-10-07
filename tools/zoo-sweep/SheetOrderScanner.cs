using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Tools.ZooSweep;

/// <summary>
/// One forward pass over a worksheet part counting the shapes FS-01 <b>OPEN-9</b> asks about:
/// out-of-order <c>row/@r</c>, out-of-order <c>c/@r</c> within a row, and omitted <c>@r</c>.
/// </summary>
/// <remarks>
/// <para>A separate pass rather than a reading of the engine's own warnings, for two reasons.
/// W1030 conflates out-of-order rows with out-of-order cells and fires once per sheet, so it can
/// answer neither "how many rows" nor "which of the two"; and the third quantity — omitted
/// <c>@r</c> — is by FS-01 §3's own rule never warned about, so no code exists to count.</para>
/// <para>Three definitions are taken verbatim from FS-01 §3 rather than from the reader, because
/// a census that borrowed the reader's implementation could not disagree with it, and disagreeing
/// is the only way either could catch the other being wrong:</para>
/// <list type="bullet">
/// <item><b>Out of order is strictly lower.</b> §3 says "a <c>row/@r</c> lower than a preceding
/// row's"; a repeated index is equal, not lower, and gets its own counter.</item>
/// <item><b>An unaddressable index is not evidence.</b> A reference outside the
/// <c>CellRef</c> grid, or one that is not a number at all, is counted as unusable and left out
/// of the comparison. Treating it as an ordinary index is how a fuzzer's
/// <c>r="231999999999940"</c> makes the following <c>r="23"</c> look out of order.</item>
/// <item><b>An omitted <c>@r</c> is in order by construction.</b> §3 makes it "previous + 1".</item>
/// </list>
/// <para>The pass still runs through <see cref="GuardedXml"/> and the governor, so a part that is
/// hostile to the census is hostile to the engine too.</para>
/// </remarks>
internal static class SheetOrderScanner
{
    private const string SheetDataElement = "sheetData";
    private const string RowElement = "row";
    private const string CellElement = "c";
    private const string ReferenceAttribute = "r";

    /// <summary>Letters in the longest column reference Excel addresses (<c>XFD</c>).</summary>
    private const int A1Letters = 3;

    /// <summary>Scans one worksheet part.</summary>
    /// <param name="package">The container the part belongs to.</param>
    /// <param name="governor">The run's governor; the pass is checkpointed by the reader it uses.</param>
    /// <param name="part">The worksheet part.</param>
    /// <returns>The counters for that one sheet.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static OrderCensus Scan(GuardedPackage package, ResourceGovernor governor, OpcPart part)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(part);

        using MemoryStream bytes = package.OpenPart(part);
        using XmlReader reader = GuardedXml.CreateReader(bytes, governor, part.Name);
        return Scan(reader);
    }

    /// <summary>Scans an already-open reader over one worksheet part.</summary>
    /// <param name="reader">A reader positioned before the document element.</param>
    /// <returns>The counters for that one sheet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    internal static OrderCensus Scan(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        long rows = 0;
        long rowsWithoutR = 0;
        long rowsOutOfOrder = 0;
        long rowsDuplicate = 0;
        long cells = 0;
        long cellsWithoutR = 0;
        long cellsOutOfOrder = 0;
        long cellsDuplicate = 0;
        long unusable = 0;

        // Depth of the sheetData element, so a `row` inside some other container — an extLst
        // payload, an MC branch the engine did not take — is not counted as sheet content.
        int sheetDataDepth = -1;
        int previousRow = 0;
        int previousColumn = 0;
        bool insideRow = false;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement)
            {
                if (sheetDataDepth >= 0 && reader.Depth <= sheetDataDepth)
                {
                    sheetDataDepth = -1;
                }
                else if (insideRow && Is(reader, RowElement))
                {
                    insideRow = false;
                }

                continue;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (sheetDataDepth < 0)
            {
                if (Is(reader, SheetDataElement) && !reader.IsEmptyElement)
                {
                    sheetDataDepth = reader.Depth;
                }

                continue;
            }

            if (Is(reader, RowElement) && reader.Depth == sheetDataDepth + 1)
            {
                rows++;
                previousColumn = 0;
                insideRow = !reader.IsEmptyElement;

                string? reference = reader.GetAttribute(ReferenceAttribute);
                if (reference is null)
                {
                    // §3: the index is the previous row + 1, which is in order by construction.
                    rowsWithoutR++;
                    previousRow = Advance(previousRow, CellRef.MaxRow);
                    continue;
                }

                if (!TryParseRowIndex(reference, out int index))
                {
                    unusable++;
                    continue;
                }

                if (index < previousRow)
                {
                    rowsOutOfOrder++;
                }
                else if (index == previousRow)
                {
                    rowsDuplicate++;
                }

                previousRow = index;
                continue;
            }

            if (!insideRow || !Is(reader, CellElement) || reader.Depth != sheetDataDepth + 2)
            {
                continue;
            }

            cells++;
            string? cellReference = reader.GetAttribute(ReferenceAttribute);
            if (cellReference is null)
            {
                cellsWithoutR++;
                previousColumn = Advance(previousColumn, CellRef.MaxColumn);
                continue;
            }

            if (!TryParseColumn(cellReference, out int column))
            {
                unusable++;
                continue;
            }

            if (column < previousColumn)
            {
                cellsOutOfOrder++;
            }
            else if (column == previousColumn)
            {
                cellsDuplicate++;
            }

            previousColumn = column;
        }

        return new OrderCensus(
            SheetsScanned: 1,
            SheetsWithOutOfOrderRows: rowsOutOfOrder > 0 ? 1 : 0,
            SheetsWithOutOfOrderCells: cellsOutOfOrder > 0 ? 1 : 0,
            SheetsWithImplicitRows: rowsWithoutR > 0 ? 1 : 0,
            SheetsWithImplicitCells: cellsWithoutR > 0 ? 1 : 0,
            Rows: rows,
            RowsWithoutR: rowsWithoutR,
            RowsOutOfOrder: rowsOutOfOrder,
            Cells: cells,
            CellsWithoutR: cellsWithoutR,
            CellsOutOfOrder: cellsOutOfOrder,
            RowsDuplicate: rowsDuplicate,
            CellsDuplicate: cellsDuplicate,
            UnusableRefs: unusable);
    }

    /// <summary>
    /// Matches on local name and on either SpreadsheetML namespace. Transitional and strict are
    /// both counted: a strict workbook is refused by FS-01 §2.3 before it renders, but its rows
    /// are still rows a producer wrote, and OPEN-9 is a question about producers.
    /// </summary>
    private static bool Is(XmlReader reader, string localName) =>
        string.Equals(reader.LocalName, localName, StringComparison.Ordinal)
        && (string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal)
            || string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMlStrict, StringComparison.Ordinal));

    /// <summary>The implicit cursor, held inside the grid so it can never overflow.</summary>
    private static int Advance(int previous, int ceiling) => previous < ceiling ? previous + 1 : ceiling;

    private static bool TryParseRowIndex(string value, out int index) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out index)
        && index is >= 1 and <= CellRef.MaxRow;

    /// <summary>
    /// The column half of an A1 reference, as a 1-based index. A local parser rather than the
    /// engine's <c>A1Reference</c>, which is internal to <c>Rendlio.Ooxml</c> — and deliberately
    /// so: a census that shared the parser under test could not disagree with it, and disagreeing
    /// is the only way this scan could catch the engine mis-reading a reference.
    /// </summary>
    private static bool TryParseColumn(string reference, out int column)
    {
        column = 0;
        int at = 0;
        while (at < reference.Length && reference[at] == '$')
        {
            at++;
        }

        int start = at;
        while (at < reference.Length && reference[at] is >= 'A' and <= 'Z')
        {
            column = (column * 26) + (reference[at] - 'A' + 1);
            at++;

            // XFD is the last column Excel addresses. Bailing on the fourth letter also keeps the
            // accumulator inside int, which is why the bound is checked here and not after.
            if (at - start > A1Letters)
            {
                column = 0;
                return false;
            }
        }

        return at > start && column is >= 1 and <= CellRef.MaxColumn;
    }
}
