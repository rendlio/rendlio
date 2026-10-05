using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads one <c>xl/worksheets/sheetN.xml</c> in a single forward streamed pass (FS-01 §3): the
/// sheet's format defaults, its column spans, its RTL flag, and the sparse row/cell grid, with
/// A1 references resolved per §4.2 and the used range accounted against FS-12's W8108 cap.
/// </summary>
/// <remarks>
/// <para>One pass, no DOM. Rows and cells are materialised as immutable records as they are read
/// (§3), the governor is checkpointed every
/// <see cref="ResourceGovernor.RowCheckpointInterval"/> rows (FS-12 §6 item 2), and the running
/// used range is tested against <see cref="UsedRangeBudget"/> as it grows, so a 1.6 KB file
/// declaring sixty million cells is refused before those cells exist.</para>
/// <para>What this reader deliberately does not decide:</para>
/// <list type="bullet">
/// <item><description>what a cell <em>holds</em> — FS-01 §4.3–§4.5, behind
/// <see cref="ICellValueReader"/>;</description></item>
/// <item><description>what the elements FS-01 §3 assigns to sibling modules mean — merges,
/// conditional formatting, validations, hyperlinks, print settings, tables, extensions — all
/// routed through <see cref="IWorksheetElementHandler"/>.</description></item>
/// </list>
/// <para>Both seams are internal: every implementation of either is FS-01's, so all of them live
/// in this assembly and the public surface stays the model contract §4.1 states.</para>
/// </remarks>
public static class WorksheetReader
{
    private const string SheetPropertiesElement = "sheetPr";
    private const string PageSetUpPropertiesElement = "pageSetUpPr";
    private const string DimensionElement = "dimension";
    private const string SheetViewsElement = "sheetViews";
    private const string SheetViewElement = "sheetView";
    private const string SheetFormatPropertiesElement = "sheetFormatPr";
    private const string ColumnsElement = "cols";
    private const string ColumnElement = "col";
    private const string SheetDataElement = "sheetData";
    private const string RowElement = "row";
    private const string CellElement = "c";
    private const string DrawingElement = "drawing";
    private const string LegacyDrawingElement = "legacyDrawing";

    /// <summary>
    /// Reads a worksheet part into the sheet it belongs to.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">The run's governor, checkpointed on the row cadence.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="budget">The workbook's used-range budget (FS-12 §5, W8108).</param>
    /// <param name="sheet">
    /// The sheet as <see cref="WorkbookReader"/> left it — name, kind, visibility and workbook
    /// index from <c>workbook.xml</c>, with everything a worksheet part carries still empty.
    /// </param>
    /// <param name="part">
    /// The worksheet part. Supplied by the caller rather than looked up here, because the
    /// relationship that binds a sheet to its part lives in <c>workbook.xml</c> and the model
    /// (§4.1) has no member for it.
    /// </param>
    /// <returns>The same sheet with its format, columns, rows and RTL flag filled in.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// The part is not well-formed XML: W1004, <c>invalid-input</c>, exit 3 (§1.4 — a worksheet is
    /// <see cref="PartRequirement.RequiredWhenReferenced"/>).
    /// </exception>
    /// <exception cref="ResourceLimitException">
    /// The workbook's used range passes <see cref="ResourceLimits.MaxUsedRangeCells"/> (W8108,
    /// exit 4), or the run passed its deadline or memory cap at a row checkpoint.
    /// </exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    public static Sheet Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        UsedRangeBudget budget,
        Sheet sheet,
        OpcPart part) =>
        ReadContent(package, graph, governor, report, budget, sheet, part, valueReader: null).Sheet;

    /// <summary>
    /// The same read, returning the two facts FS-01 §3 asks to be recorded and §4.1 has nowhere to
    /// put: the <c>drawing</c> / <c>legacyDrawing</c> relationships, and
    /// <c>pageSetUpPr/@fitToPage</c> for the print module (see FS-01 <b>OPEN-21</b>).
    /// </summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="budget">The workbook's used-range budget.</param>
    /// <param name="sheet">The sheet from <c>workbook.xml</c>.</param>
    /// <param name="part">The worksheet part.</param>
    /// <param name="valueReader">
    /// The §4.3–§4.5 seam, or <see langword="null"/> for the implementation this milestone ships
    /// (<see cref="NumericCellValueReader"/>).
    /// </param>
    /// <returns>Everything one pass over the part found.</returns>
    internal static WorksheetContent ReadContent(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        UsedRangeBudget budget,
        Sheet sheet,
        OpcPart part,
        ICellValueReader? valueReader)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(part);

        var pass = new WorksheetPass(
            sheet.Name,
            governor,
            report,
            budget,
            valueReader ?? new NumericCellValueReader(report),
            DeferredWorksheetElements.Instance);

        _ = PartReader.Read(
                package,
                governor,
                report,
                part,
                PartRequirement.RequiredWhenReferenced,
                pass.Run)

            // Unreachable: PartReader returns null only for an *optional* part it skipped, and a
            // worksheet is required once workbook.xml references it — a malformed one is W1004 and
            // ends the run first.
            ?? throw new InvalidOperationException("The worksheet part yielded no content.");

        return pass.Complete(sheet, graph, part.Name);
    }

    /// <summary>
    /// One streamed pass over one worksheet part. A class rather than a chain of arguments
    /// because the pass carries genuinely sequential state — the previous row index, the previous
    /// column, the running used-range extent, whether the order has been disturbed — and §3's
    /// implicit-index rules are stated in terms of exactly that state.
    /// </summary>
    private sealed class WorksheetPass(
        string sheetName,
        ResourceGovernor governor,
        ReportBuilder report,
        UsedRangeBudget budget,
        ICellValueReader valueReader,
        IWorksheetElementHandler elements)
    {
        private readonly List<RowDraft> _rows = [];
        private readonly List<ColumnSpan> _columns = [];

        private SheetFormat _format = SheetFormat.Unspecified;
        private bool _rightToLeft;
        private bool _sawSheetView;
        private bool? _fitToPage;
        private string? _drawingRelationshipId;
        private string? _legacyDrawingRelationshipId;

        // §3's "accepted and normalised by a stable sort, and emit W1030 once per affected sheet".
        private bool _orderDisturbed;

        // Set when two `row` elements declared the same index. Normalising is needed — a merged
        // row's cells can be unordered even when neither element was — but W1030 is not: §3 makes
        // it "a row/@r lower than a preceding row's", and equal is not lower (FS-01 OPEN-22 (d)).
        private bool _merged;

        private int _lastRowIndex;
        private int _maxRowIndex;
        private int _rowsRead;

        // The used range, "computed from actual cells" (§3) — the extent accepted cells span, not
        // how many there are. 0 means no cell has been accepted yet.
        private int _minRow;
        private int _maxRow;
        private int _minColumn;
        private int _maxColumn;

        /// <summary>The parse callback handed to <see cref="PartReader"/>.</summary>
        /// <param name="reader">A hardened, MC-filtered reader over the part.</param>
        /// <returns>This pass, so <see cref="PartReader"/>'s reference-type constraint is met.</returns>
        internal WorksheetPass Run(XmlReader reader)
        {
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element
                    || !string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal))
                {
                    continue;
                }

                Dispatch(reader);
            }

            // A sheet under the row cadence still has to observe cancellation and the deadline,
            // and a workbook of ten thousand small sheets is exactly that case.
            governor.Checkpoint(PipelineStage.Parse);
            return this;
        }

        /// <summary>Assembles what the pass found, and spends the sheet's used range.</summary>
        internal WorksheetContent Complete(Sheet sheet, OpcPartGraph graph, string partName)
        {
            if (_orderDisturbed || _merged)
            {
                Normalise();
            }

            if (_orderDisturbed)
            {
                // §3: Excel refuses to open such a workbook at all, so tolerating it is a decision
                // and not a silence — one warning for the sheet, never one per row (OPEN-9).
                report.Warn(
                    ParseWarnings.OutOfOrderRowsOrCells,
                    WarningSeverity.Warn,
                    [sheetName],
                    ReportLocation.ForSheet(sheetName));
            }

            var rows = new List<Row>(_rows.Count);
            foreach (RowDraft draft in _rows)
            {
                rows.Add(draft.ToRow());
            }

            long used = UsedRange();
            budget.Commit(used);

            // §7's status policy decides between the two: a normalised sheet renders every value
            // the markup names, but not in the order the markup wrote them, so the pass deviated
            // from the input and FS-00 §3 wants that recorded where it was decided. A sheet read
            // as written is `rendered`, which FS-09 §3 shows only in diagnose mode.
            report.Add(
                Features.F_PARSE_Worksheet,
                _orderDisturbed ? FeatureStatus.Approximated : FeatureStatus.Rendered,
                ReportLocation.ForSheet(sheetName),
                _orderDisturbed
                    ? "Rows or cells were emitted out of document order (FS-01 §3); the grid is "
                        + "recovered by a stable sort on the declared indices, so every value "
                        + "renders where its @r names but not in the order the file wrote them."
                    : null);

            return new WorksheetContent(
                sheet with
                {
                    RightToLeft = _rightToLeft,
                    Format = _format,
                    Columns = _columns,
                    Rows = rows,
                },
                _fitToPage,
                _drawingRelationshipId,
                Resolve(graph, partName, _drawingRelationshipId),
                _legacyDrawingRelationshipId,
                Resolve(graph, partName, _legacyDrawingRelationshipId),
                used);
        }

        private static GraphPart? Resolve(OpcPartGraph graph, string partName, string? relationshipId) =>
            relationshipId is null ? null : graph.Related(partName, relationshipId);

        private void Dispatch(XmlReader reader)
        {
            switch (reader.LocalName)
            {
                // §3: "tabColor ignored; pageSetUpPr/@fitToPage stored for print module". Not
                // skipped whole, because @fitToPage is a grandchild of this element.
                case SheetPropertiesElement:
                    break;

                case PageSetUpPropertiesElement:
                    _fitToPage = XmlAttributes.ReadBoolean(
                        reader.GetAttribute("fitToPage"),
                        "pageSetUpPr/@fitToPage",
                        report,
                        ReportLocation.ForSheet(sheetName));
                    break;

                // §3: "ignored; used range computed from actual cells". Reading it would let a
                // file spoof the extent, which is half of FS-12's threat T9.
                case DimensionElement:
                    XmlSubtree.Skip(reader);
                    break;

                case SheetViewsElement:
                    break;

                case SheetViewElement:
                    // §3 names one flag on one element: "sheetView/@rightToLeft for RTL sheet
                    // flag, rest ignored". `sheetViews` may hold one view per window, so the first
                    // is taken — a later pane cannot re-decide the sheet's reading direction.
                    if (!_sawSheetView)
                    {
                        _sawSheetView = true;
                        _rightToLeft = XmlAttributes.ReadBoolean(
                            reader.GetAttribute("rightToLeft"),
                            "sheetView/@rightToLeft",
                            report,
                            ReportLocation.ForSheet(sheetName));
                    }

                    break;

                case SheetFormatPropertiesElement:
                    ReadSheetFormat(reader);
                    break;

                case ColumnsElement:
                    break;

                case ColumnElement:
                    ReadColumn(reader);
                    break;

                case SheetDataElement:
                    ReadSheetData(reader);
                    break;

                // §3's last two rows, "drawing/legacyDrawing (r:id recorded)". No warning here:
                // the vmlDrawing *part* detection and its W1013 belong to the detect-only reader,
                // and one code emitted from two places is a duplicate the report cannot dedupe.
                case DrawingElement:
                    _drawingRelationshipId = RelationshipId(reader);
                    XmlSubtree.Skip(reader);
                    break;

                case LegacyDrawingElement:
                    _legacyDrawingRelationshipId = RelationshipId(reader);
                    XmlSubtree.Skip(reader);
                    break;

                default:
                    if (Deferred(reader.LocalName) is WorksheetElement owned)
                    {
                        elements.Handle(owned, reader, sheetName);
                    }

                    break;
            }
        }

        private static string? RelationshipId(XmlReader reader) =>
            reader.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships);

        /// <summary>
        /// The FS-01 §3 elements a sibling module owns. Everything not named here and not handled
        /// above is markup §3 does not list, and is passed over — <c>mc:Ignorable</c> content and
        /// a producer's own extensions both arrive that way (§2.3).
        /// </summary>
        private static WorksheetElement? Deferred(string localName) => localName switch
        {
            "sheetProtection" => WorksheetElement.SheetProtection,
            "autoFilter" => WorksheetElement.AutoFilter,
            "mergeCells" => WorksheetElement.MergeCells,
            "conditionalFormatting" => WorksheetElement.ConditionalFormatting,
            "dataValidations" => WorksheetElement.DataValidations,
            "hyperlinks" => WorksheetElement.Hyperlinks,
            "printOptions" => WorksheetElement.PrintOptions,
            "pageMargins" => WorksheetElement.PageMargins,
            "pageSetup" => WorksheetElement.PageSetup,
            "headerFooter" => WorksheetElement.HeaderFooter,
            "rowBreaks" => WorksheetElement.RowBreaks,
            "colBreaks" => WorksheetElement.ColBreaks,
            "tableParts" => WorksheetElement.TableParts,
            "extLst" => WorksheetElement.ExtensionList,
            _ => null,
        };

        private void ReadSheetFormat(XmlReader reader)
        {
            var location = ReportLocation.ForSheet(sheetName);
            _format = new SheetFormat(
                XmlAttributes.ReadDouble(
                    reader.GetAttribute("defaultRowHeight"),
                    "sheetFormatPr/@defaultRowHeight",
                    report,
                    location),
                XmlAttributes.ReadBoolean(
                    reader.GetAttribute("customHeight"),
                    "sheetFormatPr/@customHeight",
                    report,
                    location),
                XmlAttributes.ReadIndex(
                    reader.GetAttribute("baseColWidth"),
                    "sheetFormatPr/@baseColWidth",
                    report,
                    location),
                XmlAttributes.ReadDouble(
                    reader.GetAttribute("defaultColWidth"),
                    "sheetFormatPr/@defaultColWidth",
                    report,
                    location));
        }

        private void ReadColumn(XmlReader reader)
        {
            var location = ReportLocation.ForSheet(sheetName);
            int? min = XmlAttributes.ReadIndex(reader.GetAttribute("min"), "col/@min", report, location);
            int? max = XmlAttributes.ReadIndex(reader.GetAttribute("max"), "col/@max", report, location);

            // @min and @max are required by the schema and bound the span; a col without both, or
            // one naming columns outside §4.2's range, spans nothing this grid holds. Dropped and
            // reported rather than clamped — clamping would silently widen or narrow a width the
            // file states (FS-01 OPEN-22 (e)).
            if (min is not int first
                || max is not int last
                || first < 1
                || last > CellRef.MaxColumn
                || first > last)
            {
                report.Add(
                    Features.F_PARSE_Worksheet,
                    FeatureStatus.Skipped,
                    location,
                    "A cols/col element does not name a column span inside the grid (FS-01 §4.2's "
                        + "1..16 384); the widths and flags it declares are not applied.");
                return;
            }

            _columns.Add(new ColumnSpan(
                first,
                last,
                XmlAttributes.ReadDouble(reader.GetAttribute("width"), "col/@width", report, location),
                XmlAttributes.ReadBoolean(reader.GetAttribute("hidden"), "col/@hidden", report, location),
                XmlAttributes.ReadBoolean(
                    reader.GetAttribute("customWidth"),
                    "col/@customWidth",
                    report,
                    location),
                XmlAttributes.ReadIndex(reader.GetAttribute("style"), "col/@style", report, location),
                XmlAttributes.ReadIndex(
                    reader.GetAttribute("outlineLevel"),
                    "col/@outlineLevel",
                    report,
                    location) ?? 0));
        }

        private void ReadSheetData(XmlReader reader)
        {
            if (reader.IsEmptyElement)
            {
                return;
            }

            int depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    return;
                }

                if (reader.NodeType != XmlNodeType.Element
                    || reader.Depth != depth + 1
                    || !string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal))
                {
                    continue;
                }

                if (string.Equals(reader.LocalName, RowElement, StringComparison.Ordinal))
                {
                    ReadRow(reader);
                }
                else
                {
                    XmlSubtree.Skip(reader);
                }
            }
        }

        private void ReadRow(XmlReader reader)
        {
            // FS-12 §6 item 2: "every 1,000 rows inside worksheet parsing". Counted on row
            // elements read, so the cadence is a property of the work done rather than of the
            // indices the file chose.
            if (++_rowsRead % ResourceGovernor.RowCheckpointInterval == 0)
            {
                governor.Checkpoint(PipelineStage.Parse);
            }

            var location = ReportLocation.ForSheet(sheetName);
            string? declared = reader.GetAttribute("r");

            // §3: "row/@r is optional — when absent the index is previous row + 1. Omitting @r is
            // ordinary, in-contract input and is never warned about." A malformed @r is not an
            // omission: XmlAttributes reports it (W2010, OPEN-19) and returns null, and the
            // implicit rule then supplies the index the file failed to.
            int index = XmlAttributes.ReadIndex(declared, "row/@r", report, location)
                ?? _lastRowIndex + 1;

            if (index is < 1 or > CellRef.MaxRow)
            {
                // §4.2's range, applied to the row: no cell in this row can be addressed, so the
                // row and everything in it is skipped. W1016 is the module's only code for a cell
                // that could not be placed (FS-01 OPEN-22 (b)).
                report.Warn(
                    ParseWarnings.CellOutsideSheetLimits,
                    WarningSeverity.Warn,
                    [declared ?? index.ToString(CultureInfo.InvariantCulture)],
                    location);
                report.Add(Features.F_PARSE_Worksheet, FeatureStatus.Skipped, location, SkippedCellDetail);
                XmlSubtree.Skip(reader);
                return;
            }

            if (index < _maxRowIndex)
            {
                // §3: "a row/@r lower than a preceding row's". Equal is not lower, so a repeated
                // index is not this case — see the merge below.
                _orderDisturbed = true;
            }

            RowDraft draft;
            if (_rows.Count > 0 && index == _lastRowIndex)
            {
                // Two row elements carrying the same @r. §3 states no rule; the oracle probe
                // recorded Excel accepting the file and merging the two elements' cells
                // (docs/internal/oracle-probes/FS-01-open-1-6-7-9.md §6), which is what is
                // implemented — the first element's own properties stand, because nothing says the
                // second re-declares the row's height or style (FS-01 OPEN-22 (d)).
                draft = _rows[^1];
                draft.Merged = true;
                _merged = true;
            }
            else
            {
                draft = NewDraft(reader, index, location);
                _rows.Add(draft);
            }

            _lastRowIndex = index;
            if (index > _maxRowIndex)
            {
                _maxRowIndex = index;
            }

            ReadCells(reader, draft);

            // The extent is tested as it grows, not once at the end: a dense sheet crossing the
            // cap would otherwise have allocated every cell behind the breach first (FS-12 §5, T9).
            if (_maxRow != 0)
            {
                budget.Verify(UsedRange());
            }
        }

        private RowDraft NewDraft(XmlReader reader, int index, ReportLocation location) => new(
            index,
            XmlAttributes.ReadDouble(reader.GetAttribute("ht"), "row/@ht", report, location),
            XmlAttributes.ReadBoolean(reader.GetAttribute("hidden"), "row/@hidden", report, location),
            XmlAttributes.ReadBoolean(reader.GetAttribute("customHeight"), "row/@customHeight", report, location),
            XmlAttributes.ReadIndex(reader.GetAttribute("s"), "row/@s", report, location) ?? 0,
            XmlAttributes.ReadBoolean(reader.GetAttribute("customFormat"), "row/@customFormat", report, location),
            XmlAttributes.ReadIndex(reader.GetAttribute("outlineLevel"), "row/@outlineLevel", report, location) ?? 0);

        private void ReadCells(XmlReader reader, RowDraft draft)
        {
            if (reader.IsEmptyElement)
            {
                return;
            }

            int depth = reader.Depth;

            // §3: "c/@r optional — when absent the column is previous cell + 1 in the current
            // row". Restarted per row element, and per row element rather than per row index, so a
            // second element for the same row counts from its own first cell.
            int lastColumn = 0;
            int maxColumn = 0;

            // Set once the implicit counter has run off the grid. Every cell after that point is
            // outside §4.2's range too, so the row's remaining cells are consumed under the one
            // W1016 already raised rather than each raising an identical copy of it — a single row
            // of a million `c` elements would otherwise grow the report's warning list by a
            // million entries, and FS-12 asks a hostile file to be refused gracefully.
            bool exhausted = false;

            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    return;
                }

                if (reader.NodeType != XmlNodeType.Element
                    || reader.Depth != depth + 1
                    || !string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal))
                {
                    continue;
                }

                if (exhausted || !string.Equals(reader.LocalName, CellElement, StringComparison.Ordinal))
                {
                    XmlSubtree.Skip(reader);
                    continue;
                }

                exhausted = !ReadCell(reader, draft, ref lastColumn, ref maxColumn);
            }
        }

        /// <summary>Reads one <c>c</c>. Returns false when the row has no addressable column left.</summary>
        private bool ReadCell(XmlReader reader, RowDraft draft, ref int lastColumn, ref int maxColumn)
        {
            string? declared = reader.GetAttribute("r");
            int column;

            if (declared is null)
            {
                column = lastColumn + 1;
            }
            else if (A1Reference.TryParse(declared, out int parsed, out _) == A1TokenKind.Cell)
            {
                // §4.2's algorithm resolved the whole reference; the row comes from the containing
                // `row` element, which is what Row.Index1 is and what §3's nesting addresses. A @r
                // whose row disagrees with its parent is markup §3 does not describe, and letting
                // the cell keep its parent is the reading that cannot move data into a row the
                // file never opened (FS-01 OPEN-22 (c)).
                column = parsed;
            }
            else
            {
                // §4.2: "a reference outside these limits → the cell is skipped with W1016". A
                // reference that is not a well-formed A1 cell token at all lands here too — it
                // names no cell either, and W1016 is the module's only code for a skipped one
                // (FS-01 OPEN-22 (a)).
                var location = ReportLocation.ForCell(sheetName, declared);
                report.Warn(ParseWarnings.CellOutsideSheetLimits, WarningSeverity.Warn, [declared], location);
                report.Add(Features.F_PARSE_Worksheet, FeatureStatus.Skipped, location, SkippedCellDetail);
                XmlSubtree.Skip(reader);

                // The row continues: this reference is the file's own, so the next one may be
                // perfectly addressable.
                return true;
            }

            if (column > CellRef.MaxColumn)
            {
                // Only reachable from the implicit rule: an explicit @r past XFD cannot parse as a
                // cell token at all. The 16 385th cell of a row that never spelled its columns is
                // still a cell §4.2 cannot address — and so is every cell after it, which is why
                // this ends the row rather than repeating itself down the rest of it.
                var location = ReportLocation.ForSheet(sheetName);
                report.Warn(
                    ParseWarnings.CellOutsideSheetLimits,
                    WarningSeverity.Warn,
                    [Reference(draft.Index1, column)],
                    location);
                report.Add(Features.F_PARSE_Worksheet, FeatureStatus.Skipped, location, ExhaustedRowDetail);
                XmlSubtree.Skip(reader);
                return false;
            }

            var cellRef = new CellRef(draft.Index1, column);
            var cellLocation = ReportLocation.ForCell(sheetName, Reference(cellRef));

            // @s is the cell's own format index; §6.2 owns its precedence against the row and
            // column defaults, so nothing is resolved here. Read before the value seam runs: that
            // call consumes the element, and an XmlReader's attributes go with its position.
            int xf = XmlAttributes.ReadIndex(reader.GetAttribute("s"), "c/@s", report, cellLocation) ?? 0;

            CellContent content = valueReader.Read(reader, cellLocation);
            var cell = new Cell(cellRef, content.Value, xf, content.Formula);

            if (column == lastColumn && draft.Cells.Count > 0)
            {
                // Two c elements addressing the same column. §3 states no rule and the model
                // contract makes a row's cells ascending, so the later element stands — the same
                // "last write wins" the duplicate-row merge above rests on (FS-01 OPEN-22 (d)).
                draft.Cells[^1] = cell;
            }
            else
            {
                if (column < maxColumn)
                {
                    // §3: "a c/@r earlier than a preceding cell's within a row".
                    _orderDisturbed = true;
                    draft.CellsDisturbed = true;
                }

                draft.Cells.Add(cell);
            }

            lastColumn = column;
            if (column > maxColumn)
            {
                maxColumn = column;
            }

            Extend(cellRef);
            return true;
        }

        /// <summary>Grows the sheet's used-range extent to cover one accepted cell.</summary>
        private void Extend(CellRef cell)
        {
            if (_maxRow == 0)
            {
                _minRow = cell.Row1;
                _maxRow = cell.Row1;
                _minColumn = cell.Col1;
                _maxColumn = cell.Col1;
                return;
            }

            if (cell.Row1 < _minRow)
            {
                _minRow = cell.Row1;
            }
            else if (cell.Row1 > _maxRow)
            {
                _maxRow = cell.Row1;
            }

            if (cell.Col1 < _minColumn)
            {
                _minColumn = cell.Col1;
            }
            else if (cell.Col1 > _maxColumn)
            {
                _maxColumn = cell.Col1;
            }
        }

        private long UsedRange() => _maxRow == 0
            ? 0
            : UsedRangeBudget.Extent(_maxRow - _minRow + 1, _maxColumn - _minColumn + 1);

        /// <summary>
        /// §3's "accepted and normalised by a stable sort". Run only when the order was actually
        /// disturbed, so an in-contract sheet — every sheet a producer writes — never pays for it.
        /// </summary>
        private void Normalise()
        {
            // OrderBy is documented stable, which is the property §3 asks for: two rows declaring
            // the same index keep the order the file wrote them in, so the merge below is the same
            // merge the streamed pass would have made had they arrived adjacent.
            List<RowDraft> sorted = [.. _rows.OrderBy(static row => row.Index1)];

            _rows.Clear();
            foreach (RowDraft row in sorted)
            {
                if (_rows.Count > 0 && _rows[^1].Index1 == row.Index1)
                {
                    RowDraft target = _rows[^1];
                    target.Cells.AddRange(row.Cells);
                    target.Merged = true;
                    continue;
                }

                _rows.Add(row);
            }

            foreach (RowDraft row in _rows)
            {
                // A merge can leave a row's cells unordered even when neither element was, so the
                // two flags are both triggers.
                if (row.CellsDisturbed || row.Merged)
                {
                    row.NormaliseCells();
                }
            }
        }

        private static string Reference(CellRef cell) => Reference(cell.Row1, cell.Col1);

        /// <summary>
        /// An A1 reference, for a report location or a W1016 message about a cell the file never
        /// spelled. The inverse of §4.2's algorithm, so <c>value(A) = 1</c> makes the arithmetic
        /// bijective rather than positional.
        /// </summary>
        private static string Reference(int row, int column)
        {
            Span<char> letters = stackalloc char[A1Reference.MaxColumnLetters + 1];
            int at = letters.Length;
            for (int remaining = column; remaining > 0; remaining = (remaining - 1) / 26)
            {
                letters[--at] = (char)('A' + ((remaining - 1) % 26));
            }

            return string.Concat(letters[at..], row.ToString(CultureInfo.InvariantCulture));
        }

        private const string SkippedCellDetail =
            "A cell reference lies outside the addressable grid (FS-01 §4.2: rows 1..1 048 576, "
            + "columns 1..16 384) or is not a well-formed A1 reference; the cell is skipped. No "
            + "workbook can address it, so nothing that would have printed is lost.";

        private const string ExhaustedRowDetail =
            "A row's implicit column counter (FS-01 §3: \"previous cell + 1\") ran past column "
            + "16 384, so neither that cell nor any cell after it in the row is addressable "
            + "(FS-01 §4.2); the rest of the row is skipped. No workbook can address those "
            + "columns, so nothing that would have printed is lost.";
    }

    /// <summary>
    /// One row being built. Mutable and private on purpose: the immutable <see cref="Row"/> the
    /// model publishes is produced once, at the end of the pass, from this.
    /// </summary>
    private sealed class RowDraft(
        int index1,
        double? heightPt,
        bool hidden,
        bool customHeight,
        int styleXf,
        bool customFormat,
        int outlineLevel)
    {
        internal int Index1 { get; } = index1;

        internal List<Cell> Cells { get; } = [];

        /// <summary>Whether a <c>c/@r</c> in this row arrived earlier than a preceding one (§3).</summary>
        internal bool CellsDisturbed { get; set; }

        /// <summary>Whether this row absorbed another <c>row</c> element declaring the same index.</summary>
        internal bool Merged { get; set; }

        internal Row ToRow() =>
            new(Index1, heightPt, hidden, customHeight, styleXf, customFormat, outlineLevel, Cells);

        /// <summary>Stable-sorts the row's cells by column and keeps the last of any duplicates.</summary>
        internal void NormaliseCells()
        {
            List<Cell> sorted = [.. Cells.OrderBy(static cell => cell.Ref.Col1)];
            Cells.Clear();
            foreach (Cell cell in sorted)
            {
                if (Cells.Count > 0 && Cells[^1].Ref.Col1 == cell.Ref.Col1)
                {
                    Cells[^1] = cell;
                    continue;
                }

                Cells.Add(cell);
            }
        }
    }
}

/// <summary>
/// Everything one streamed pass over a worksheet part found, including the two facts FS-01 §3
/// requires to be recorded that §4.1's <see cref="Sheet"/> sketch has no member for.
/// </summary>
/// <param name="Sheet">The sheet, with its format, columns, rows and RTL flag filled in.</param>
/// <param name="DrawingRelationshipId">
/// The <c>drawing/@r:id</c>, or <see langword="null"/> when the sheet anchors no drawing.
/// </param>
/// <param name="Drawing">
/// The drawing relationship as the part graph already recorded it (§2.1, <c>PartRole.Drawing</c>),
/// or <see langword="null"/> when there is none. Resolved from the graph rather than by a second
/// lookup, so the sheet and the images pipeline cannot disagree about which part they mean.
/// </param>
/// <param name="LegacyDrawingRelationshipId">
/// The <c>legacyDrawing/@r:id</c>, or <see langword="null"/> when the sheet anchors none.
/// </param>
/// <param name="LegacyDrawing">
/// The VML drawing relationship as the graph recorded it (§2.2, <c>PartRole.VmlDrawing</c>). No
/// warning is raised here: the part's detection and its W1013 belong to the detect-only reader.
/// </param>
/// <param name="FitToPage">
/// <c>sheetPr/pageSetUpPr/@fitToPage</c> (§3, "stored for print module"), or
/// <see langword="null"/> when the sheet declares no <c>pageSetUpPr</c> at all.
/// </param>
/// <param name="UsedRangeCells">
/// The extent this sheet's cells span (§3, "used range computed from actual cells") — what it
/// spent from the workbook's <see cref="UsedRangeBudget"/>.
/// </param>
/// <remarks>
/// <b>Internal, and that is the point.</b> FS-01 §3 requires the <c>drawing</c> and
/// <c>legacyDrawing</c> <c>r:id</c>s to be recorded, and neither §4.1's <see cref="Sheet"/> record
/// nor <see cref="SheetDetections"/> has anywhere to hold them; the same is true of
/// <c>pageSetUpPr/@fitToPage</c>, which §3 hands to a print module whose
/// <c>PrintSettings</c> member §4.1 has not landed yet. Inventing public members for them would
/// fix a model shape before FS-03 §14 (drawing anchors) and FS-05 (charts, M1S) — the consumers —
/// have stated what they need. So the facts are carried here and the FS conflict is filed as
/// FS-01 <b>OPEN-21</b> rather than resolved by invention.
/// </remarks>
internal sealed record WorksheetContent(
    Sheet Sheet,
    bool? FitToPage,
    string? DrawingRelationshipId,
    GraphPart? Drawing,
    string? LegacyDrawingRelationshipId,
    GraphPart? LegacyDrawing,
    long UsedRangeCells);
