using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads one <c>xl/worksheets/sheetN.xml</c> in a single forward streamed pass (FS-01 §3): the
/// sheet's format defaults, its column spans, its RTL flag, and the sparse row/cell grid, with
/// A1 references resolved per §4.2 and every cell counted against FS-12's W8108 cap.
/// </summary>
/// <remarks>
/// <para>One pass, no DOM. Rows and cells are materialised as immutable records as they are read
/// (§3); the row loop advances a <see cref="CheckpointCounter"/>, which is the primitive FS-12 §6's
/// Implementation paragraph makes normative for item 2's "every 1,000 rows inside worksheet
/// parsing"; and the cells are counted against <see cref="UsedRangeBudget"/> one by one, before each is
/// read. The rectangle round them is not counted: two cells far apart are two cells.</para>
/// <para>What this reader deliberately does not decide:</para>
/// <list type="bullet">
/// <item><description>what a cell <em>holds</em> — FS-01 §4.3–§4.5, behind
/// <see cref="ICellValueReader"/>;</description></item>
/// <item><description>what the elements FS-01 §3 assigns to sibling modules mean — merges and
/// print settings — both claimed by <see cref="WorksheetChildren"/>, which is where
/// <see cref="MergedCellsReader"/> and <see cref="PrintSettingsReader"/> put their
/// results;</description></item>
/// <item><description>how §4.8's hyperlinks and §4.9's detect-only content are reported —
/// <see cref="DetectOnlyContent"/> owns that, and this pass owns only where in the document
/// order each of them sits.</description></item>
/// </list>
/// <para>The one seam left is internal: every implementation of <see cref="ICellValueReader"/> is
/// FS-01's, so it lives in this assembly and the public surface stays the model contract §4.1
/// states. §3's sibling-owned elements no longer sit behind a seam at all — every module §3 names
/// has landed, so each element goes straight to the reader that owns it.</para>
/// <para>§3's two conditional-formatting rows are read from inside this pass for the same reason:
/// their owner has landed, so <see cref="ConditionalFormattingReader"/> reads
/// <c>conditionalFormatting</c> and the sheet's <c>extLst</c> here and the records land on the
/// sheet it returns.</para>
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
    private const string ConditionalFormattingElement = "conditionalFormatting";
    private const string ExtensionListElement = "extLst";
    private const string DrawingElement = "drawing";
    private const string LegacyDrawingElement = "legacyDrawing";
    private const string HeaderPicturesElement = "legacyDrawingHF";
    private const string OleObjectsElement = "oleObjects";
    private const string ControlsElement = "controls";
    private const string SheetProtectionElement = "sheetProtection";
    private const string AutoFilterElement = "autoFilter";
    private const string DataValidationsElement = "dataValidations";
    private const string HyperlinksElement = "hyperlinks";
    private const string TablePartsElement = "tableParts";
    private const string PictureElement = "picture";

    /// <summary>
    /// Whether dropping this cell loses something the file states. A blank, formula-less cell of
    /// format 0, written out or not, is a placeholder, and superseding one changes no output — so it
    /// is not a deviation to report. On the outer class because both the streamed pass and
    /// <c>RowDraft.NormaliseCells</c> ask the question.
    /// </summary>
    private static bool Carries(Cell cell) =>
        cell.Value is not CellValue.Blank || cell.Formula is not null || cell.XfIndex != StyleTable.DefaultStyleIndex;

    /// <summary>
    /// Reads a worksheet part into the sheet it belongs to.
    /// </summary>
    /// <param name="package">The container, already validated by the FS-12 §3 walk.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">The run's governor, checkpointed on the row cadence.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="budget">The workbook's cell budget (FS-12 §5, W8108).</param>
    /// <param name="sheet">
    /// The sheet as <see cref="WorkbookReader"/> left it — name, kind, visibility and workbook
    /// index from <c>workbook.xml</c>, with everything a worksheet part carries still empty.
    /// </param>
    /// <param name="part">
    /// The worksheet part. Supplied by the caller rather than looked up here, because the
    /// relationship that binds a sheet to its part lives in <c>workbook.xml</c> and the model
    /// (§4.1) has no member for it.
    /// </param>
    /// <param name="theme">
    /// The workbook's theme, from <see cref="ThemeReader.Read"/>, or <see langword="null"/> when
    /// the caller has none. Needed because the sheet's conditional formatting carries
    /// <c>color</c> elements, and FS-04 §1 requires them resolved to sRGB before its module runs
    /// — which is FS-01 §6.7's ladder, whose <c>@theme</c> rung this is.
    /// </param>
    /// <param name="palette">
    /// The workbook's legacy palette (FS-01 §6.7.1), or <see langword="null"/> for
    /// <see cref="IndexedPalette.Default"/> — which is also what an <c>indexedColors</c>-free
    /// <c>styles.xml</c> yields.
    /// </param>
    /// <param name="sharedStrings">
    /// The workbook's shared-string table, from <see cref="SharedStringReader.Read"/>, for the
    /// cells carrying <c>t="s"</c> (§4.3). Omit it only for a workbook that has no such part:
    /// every <c>t="s"</c> index is then out of range and reported W1017, which is what §4.3 asks
    /// for and not a silent blank.
    /// </param>
    /// <param name="strings">
    /// The workbook's rich-text reader, for cells carrying <c>t="inlineStr"</c> (§4.3, §5). Pass
    /// the same instance the shared-string pass used — W2009 is once per workbook. Omitted, one
    /// is made from <paramref name="theme"/> and <paramref name="palette"/>.
    /// </param>
    /// <param name="dateSystem">
    /// The workbook's date system (§4.4), for the <c>t="d"</c> inverse. The default is the one an
    /// absent <c>workbookPr/@date1904</c> means.
    /// </param>
    /// <returns>The same sheet with its format, columns, rows and RTL flag filled in.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="InvalidContainerException">
    /// The part is not well-formed XML: W1004, <c>invalid-input</c>, exit 3 (§1.4 — a worksheet is
    /// <see cref="PartRequirement.RequiredWhenReferenced"/>).
    /// </exception>
    /// <exception cref="ResourceLimitException">
    /// The workbook's cells pass <see cref="ResourceLimits.MaxUsedRangeCells"/> (W8108,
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
        OpcPart part,
        ResolvedTheme? theme = null,
        IndexedPalette? palette = null,
        IReadOnlyList<RichText>? sharedStrings = null,
        RichTextReader? strings = null,
        DateSystem dateSystem = DateSystem.Date1900) =>
        ReadContent(
            package,
            graph,
            governor,
            report,
            budget,
            sheet,
            part,
            valueReader: null,
            theme,
            palette,
            sharedStrings,
            strings,
            dateSystem).Sheet;

    /// <summary>
    /// The same read, returning the fact FS-01 §3 asks to be recorded and §4.1 has nowhere to put:
    /// the <c>drawing</c> / <c>legacyDrawing</c> relationships (see FS-01 <b>OPEN-22</b>). The other
    /// half of that conflict is closed — <c>pageSetUpPr/@fitToPage</c> reaches the sheet's own
    /// <see cref="Rendlio.Model.PrintSettings.FitToPage"/> (§4.10) and is no longer carried here.
    /// </summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="budget">The workbook's cell budget.</param>
    /// <param name="sheet">The sheet from <c>workbook.xml</c>.</param>
    /// <param name="part">The worksheet part.</param>
    /// <param name="valueReader">
    /// The §4.3–§4.5 seam, or <see langword="null"/> for the implementation this milestone ships
    /// (<see cref="TypedCellValueReader"/>).
    /// </param>
    /// <param name="theme">The workbook's theme, or <see langword="null"/>; see <see cref="Read"/>.</param>
    /// <param name="palette">The workbook's legacy palette, or <see langword="null"/>; see <see cref="Read"/>.</param>
    /// <param name="sharedStrings">The workbook's string table, or <see langword="null"/>; see <see cref="Read"/>.</param>
    /// <param name="strings">The workbook's rich-text reader, or <see langword="null"/>; see <see cref="Read"/>.</param>
    /// <param name="dateSystem">The workbook's date system; see <see cref="Read"/>.</param>
    /// <param name="richValues">The workbook's rich values (§4.3), or <see langword="null"/> when it has none.</param>
    /// <returns>Everything one pass over the part found.</returns>
    internal static WorksheetContent ReadContent(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        UsedRangeBudget budget,
        Sheet sheet,
        OpcPart part,
        ICellValueReader? valueReader,
        ResolvedTheme? theme = null,
        IndexedPalette? palette = null,
        IReadOnlyList<RichText>? sharedStrings = null,
        RichTextReader? strings = null,
        DateSystem dateSystem = DateSystem.Date1900,
        RichValues? richValues = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(part);

        IndexedPalette colours = palette ?? IndexedPalette.Default;
        RichTextReader texts = strings ?? new RichTextReader(report, theme, colours);
        var pass = new WorksheetPass(
            sheet.Name,
            graph,
            part.Name,
            governor,
            report,
            budget,
            valueReader ?? new TypedCellValueReader(
                report,
                sharedStrings ?? [],
                texts,
                dateSystem,
                richValues ?? RichValues.None),
            new WorksheetChildren(report, sheet.Name, governor),
            theme,
            colours);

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

        WorksheetContent content = pass.Complete(sheet);

        // The boxes of the notes are wanted only where they are printed (FS-01 §4.16).
        NotePrinting printed = content.Sheet.Print?.PageSetup?.Notes ?? NotePrinting.None;
        LegacyDrawing? legacy = LegacyDrawingReader.Read(
            package, governor, report, sheet.Name, content.LegacyDrawing, printed == NotePrinting.AsDisplayed);
        Func<string, GraphPart?> ofSheet = graph.RelatedTo(part.Name);
        var controlParts = new Dictionary<string, StatedControl?>(StringComparer.Ordinal);

        // §3's `drawing` r:id, followed. The relationship was resolved by the pass against the
        // graph; opening what it points at is this line, and it happens AFTER the worksheet part is
        // closed rather than from inside the pass — two parts of one container open at once is a
        // second decompression stream FS-12 §1.2's budget is not written for, and nothing in the
        // drawing depends on where the sheet's own reader stands.
        //
        // The frames land on the sheet because FS-03 §4.2(e) is stated over them and FS-03 §14
        // resolves them: a rectangle that extends the printed extent is a fact about the sheet, not
        // about the relationship. The embedded objects and the form controls come out of the legacy
        // drawing and stand among them (§4.13, §4.15).
        return content with
        {
            Sheet = content.Sheet with
            {
                Drawings = SheetObjects.Place(
                    DrawingReader.ReadAnchored(
                        package,
                        graph,
                        governor,
                        report,
                        sheet.Name,
                        content.Drawing,
                        theme,
                        SheetObjects.Listed(pass.Objects, pass.Forms)),
                    pass.Objects,
                    pass.Forms,
                    legacy,
                    ofSheet,
                    graph.RelatedTo(content.LegacyDrawing?.Part?.Name),
                    OfControl),
                Tables = TableReader.Read(package, graph, governor, report, part.Name, pass.TableRelationshipIds),
                PivotTables = PivotTableReader.Read(package, graph, governor, report, budget, part.Name),
                HeaderPictures = HeaderPictureReader.Read(
                    package, graph, governor, report, part.Name, pass.HeaderPicturesRelationshipId),
                Notes = printed == NotePrinting.None
                    ? []
                    : NoteReader.Read(
                        package,
                        graph,
                        governor,
                        report,
                        budget,
                        texts,
                        sheet.Name,
                        part.Name,
                        plain: printed == NotePrinting.AtEnd,
                        legacy?.Notes ?? new Dictionary<CellRef, NoteBox>()),
            },
        };

        // Once per part: a sheet may name one part for as many controls, and by as many relationships, as its bytes hold.
        StatedControl? OfControl(string id)
        {
            if (ofSheet(id) is not { Part: { } properties } leads)
            {
                return null;
            }

            if (!controlParts.TryGetValue(properties.Name, out StatedControl? read))
            {
                read = FormControlReader.Read(package, governor, report, leads);
                controlParts.Add(properties.Name, read);
            }

            return read;
        }
    }

    /// <summary>
    /// One streamed pass over one worksheet part. A class rather than a chain of arguments
    /// because the pass carries genuinely sequential state — the previous row index, the previous
    /// column, the running count of cells, whether the order has been disturbed — and §3's
    /// implicit-index rules are stated in terms of exactly that state.
    /// </summary>
    private sealed class WorksheetPass(
        string sheetName,
        OpcPartGraph graph,
        string partName,
        ResourceGovernor governor,
        ReportBuilder report,
        UsedRangeBudget budget,
        ICellValueReader valueReader,
        WorksheetChildren children,
        ResolvedTheme? theme,
        IndexedPalette palette)
    {
        private readonly List<RowDraft> _rows = [];
        private readonly List<ColumnSpan> _columns = [];

        // FS-01 §3 assigns `conditionalFormatting` and the sheet's `extLst` to the CF module, and
        // FS-04 §1–§2 is the mapping — read from inside this pass rather than by a sibling child
        // because the records land on the Sheet this pass returns.
        private readonly ConditionalFormattingReader _conditionalFormatting =
            new(report, theme, palette, sheetName);

        // FS-04 §9.1's sparkline groups ride in the same `extLst` under a uri of their own, so
        // they are read by the same pass and dispatched by `SheetExtensionList`. A sibling of the
        // reader above rather than a part of it: nothing in either subtree refers to the other.
        private readonly SparklineReader _sparklines = new(report, theme, palette, sheetName);

        // FS-01 §4.8 and §4.9 — the sheet children that are read for what they say about the
        // sheet rather than for what they put on the page. Owned by the pass rather than by
        // `children`: that router holds the elements §3 hands to a *sibling* module, and these
        // are FS-01's own.
        private readonly DetectOnlyContent _detections = new(report, sheetName);
        private readonly List<LinkFormula> _linkFormulas = [];

        // The HYPERLINK formulas that were filled into other cells, by the @si those cells have (§4.8).
        private readonly Dictionary<string, LinkFormula> _sharedLinkFormulas = new(StringComparer.Ordinal);

        // The same for the formulas whose saved value FS-11 §2.4 has something to say of.
        private readonly Dictionary<string, SavedFormulaTraits> _sharedTraits = new(StringComparer.Ordinal);

        private SheetFormat _format = SheetFormat.Unspecified;
        private bool _rightToLeft;
        private bool _showZeros = true;
        private SheetWindow _window = SheetWindow.Unspecified;
        private bool _transitionEvaluation;
        private bool _sawSheetView;
        private CellRange? _filter;

        // Which child of `worksheet` the pass is currently inside, for the grandchild match in
        // DispatchGrandchild. Only the three elements Dispatch walks into can be the answer; the
        // rest are consumed whole, so no grandchild follows them.
        private string? _openChild;
        private bool? _fitToPage;
        private string? _drawingRelationshipId;
        private string? _legacyDrawingRelationshipId;

        /// <summary><c>legacyDrawingHF/@r:id</c>: the pictures of the headers and footers (§4.12).</summary>
        internal string? HeaderPicturesRelationshipId { get; private set; }

        // The relationships of this sheet that lead to a form control, asked for when a `control` is read.
        private HashSet<string>? _forms;

        // False for a part whose first element is no `worksheet`: nothing of it is read (§1.4).
        private bool _isWorksheet = true;

        // §3's "accepted and normalised by a stable sort, and emit W1030 once per affected sheet".
        private bool _orderDisturbed;

        // Set when two `row` elements declared the same index. Normalising is needed — a merged
        // row's cells can be unordered even when neither element was — but W1030 is not: §3 makes
        // it "a row/@r lower than a preceding row's", and equal is not lower (FS-01 OPEN-23 (d)).
        private bool _merged;

        // Set when a declaration the file made was not applied because a later one for the same
        // row or cell superseded it. Separate from _merged: a merge is the mechanism, a superseded
        // declaration is the loss, and only the loss is a report entry.
        private bool _superseded;

        private int _lastRowIndex;
        private int _maxRowIndex;
        // FS-12 §6 item 2's cadence, through the primitive §6's Implementation paragraph makes
        // normative rather than through arithmetic of its own: "the cadence is a primitive, not a
        // habit each stage is trusted to keep". Created lazily-in-field because the pass is
        // constructed with the governor.
        private readonly CheckpointCounter _rows1000 = CheckpointCounter.PerRow(governor, PipelineStage.Parse);

        // How many cells the sheet states: every `c` that names a place on the grid, a repeated one too.
        private long _statedCells;

        /// <summary>The <c>tablePart/@r:id</c> values of the sheet.</summary>
        internal IReadOnlyList<string> TableRelationshipIds => _detections.TableRelationshipIds;

        /// <summary>The parse callback handed to <see cref="PartReader"/>.</summary>
        /// <param name="reader">A hardened, MC-filtered reader over the part.</param>
        /// <returns>This pass, so <see cref="PartReader"/>'s reference-type constraint is met.</returns>
        internal WorksheetPass Run(XmlReader reader)
        {
            _isWorksheet = PartRoot.MoveToWorksheet(reader);
            while (_isWorksheet && reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (!Ours(reader))
                {
                    // §2.3: content in a namespace this module does not read is ignored — and
                    // ignoring an element is not walking into it, which is the same rule
                    // DispatchWorksheetChild's default arm already applies to a SpreadsheetML name
                    // it does not own. Consuming it is what keeps _openChild exact: a foreign
                    // element that was merely stepped over left the cursor naming the *previous*
                    // sibling, so a grandchild one level inside it passed Inside(...) against the
                    // wrong parent and a `col` or a `sheetView` the file placed elsewhere landed in
                    // the model. One `mc:Ignorable` wrapper was enough, and §2.3 makes that
                    // ordinary in-contract input rather than a hostile shape.
                    //
                    // This cannot swallow an MC branch: the §2.3 filter hides
                    // mc:AlternateContent / mc:Choice / mc:Fallback and splices the selected
                    // branch's *content*, which is SpreadsheetML and so still dispatched.
                    XmlSubtree.Skip(reader);
                    continue;
                }

                Dispatch(reader);
            }

            // A sheet under the row cadence still has to observe cancellation and the deadline,
            // and a workbook of ten thousand small sheets is exactly that case.
            governor.Checkpoint(PipelineStage.Parse);
            return this;
        }

        /// <summary>The embedded objects and ActiveX controls the part names (§4.13).</summary>
        internal List<SheetObject> Objects { get; } = [];

        /// <summary>The ids of the shapes of its form controls, which its <c>controls</c> lists too.</summary>
        internal List<SheetControl> Forms { get; } = [];

        /// <summary>Assembles what the pass found, and spends the sheet's cells.</summary>
        internal WorksheetContent Complete(Sheet sheet)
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
            bool values = false;
            bool formulas = false;
            foreach (RowDraft draft in _rows)
            {
                var row = draft.ToRow();
                rows.Add(row);
                foreach (Cell cell in row.Cells)
                {
                    values |= cell.Value is not CellValue.Blank;
                    formulas |= cell.Formula is not null;
                }
            }

            // §4.3 and §4.5 read faithfully. **The unit of both counts is the sheet**, and the
            // sheet-only locations beside them say so: FS-09 §3 shows `rendered` entries in
            // diagnose mode only, where the question is "what did you find in this file", and a
            // per-cell answer would make these two counts a census of the workbook — millions of
            // ReportBuilder.Add calls under a lock for a number nobody reads that way.
            //
            // F-PARSE-date-systems is per *cell*, deliberately: a t="d" conversion is rare and its
            // location is the actionable part, which is also why F-PARSE-inline-strings is
            // per-cell. A consumer tells the two apart by the locations — cell refs mean the count
            // is cells, a bare sheet name means it is sheets.
            //
            // The deviating cells recorded their own occurrences at their own locations as they
            // were read.
            if (values)
            {
                report.Add(Features.F_PARSE_CellValues, FeatureStatus.Rendered, ReportLocation.ForSheet(sheetName));
            }

            if (formulas)
            {
                report.Add(
                    Features.F_PARSE_FormulaCached,
                    FeatureStatus.Rendered,
                    ReportLocation.ForSheet(sheetName));
            }

            budget.Commit(_statedCells);

            // §7's status policy decides between the two. A sheet whose order was disturbed
            // renders every value the markup names but not in the order the markup wrote them, so
            // the pass deviated from the input and FS-00 §3 wants that recorded where it was
            // decided; the sheet-level occurrence goes in here, and the per-declaration ones went
            // in at their own drop sites (see Supersede). A sheet read as written is `rendered`,
            // which FS-09 §3 shows only in diagnose mode — and a sheet that had a declaration
            // superseded is not that, so it gets no `rendered` entry even when its order was fine.
            if (!_isWorksheet)
            {
                report.Add(
                    Features.F_PARSE_Worksheet,
                    FeatureStatus.Unsupported,
                    ReportLocation.ForSheet(sheetName),
                    NotAWorksheetDetail);
            }
            else if (_orderDisturbed)
            {
                report.Add(
                    Features.F_PARSE_Worksheet,
                    FeatureStatus.Approximated,
                    ReportLocation.ForSheet(sheetName),
                    NotAsWrittenDetail);
            }
            else if (!_superseded)
            {
                report.Add(Features.F_PARSE_Worksheet, FeatureStatus.Rendered, ReportLocation.ForSheet(sheetName));
            }

            // §4.9's two part-level sheet facts. Which sheet a comments or oleObject part belongs
            // to is only knowable from the relationship that reached it — its Source is this
            // worksheet part — so the answer is read off the graph here rather than guessed from
            // a part name. The warnings those parts carry are DetectOnlyParts', not this pass's.
            GraphPart? legacyDrawing = Resolve(graph, partName, _legacyDrawingRelationshipId);
            SheetDetections detections = _detections.Complete(
                Attached(PartRole.Comments) || legacyDrawing is { Role: PartRole.VmlDrawing },
                Attached(PartRole.EmbeddedObject));

            return new WorksheetContent(
                sheet with
                {
                    RightToLeft = _rightToLeft,
                    HasView = _sawSheetView,
                    Filter = _filter,
                    ShowZeros = _showZeros,
                    Window = _window,
                    TransitionEvaluation = _transitionEvaluation,
                    Format = _format,
                    Columns = _columns,
                    Rows = rows,
                    ConditionalFormatting = _conditionalFormatting.Blocks,
                    ConditionalFormattingExtensions = _conditionalFormatting.Extensions,
                    SparklineGroups = _sparklines.Groups,
                    Hyperlinks = _detections.Hyperlinks,
                    LinkFormulas = _linkFormulas,
                    Detections = detections,
                    Merges = children.Merges,

                    // §4.10: the carrier is null exactly when the sheet stated nothing about
                    // printing — including the pageSetUpPr flag this pass read itself, which is a
                    // grandchild of `sheetPr` and so never reaches the print child directly.
                    Print = children.Print(_fitToPage),
                },
                _drawingRelationshipId,
                Resolve(graph, partName, _drawingRelationshipId),
                _legacyDrawingRelationshipId,
                legacyDrawing,
                _statedCells);
        }

        /// <summary>Keeps a formula that makes a link of its cell (§4.8); every other one is let go.</summary>
        private void RecordLinkFormula(CellRef cell, CellContent content)
        {
            if (content.LinkText is { } text)
            {
                var written = new LinkFormula(cell, text, cell);
                _linkFormulas.Add(written);
                if (content.SharedIndex is { } shared)
                {
                    _sharedLinkFormulas[shared] = written;
                }
            }
            else if (content.SharedIndex is { } shared
                && _sharedLinkFormulas.TryGetValue(shared, out LinkFormula? first))
            {
                _linkFormulas.Add(first with { Cell = cell });
            }
        }

        /// <summary>
        /// The formula of a cell with what its saved value depends on (FS-11 §2.4). A cell that a formula was filled
        /// into has it from the one that holds the text.
        /// </summary>
        private CellFormula? FormulaOf(CellContent content)
        {
            SavedFormulaTraits traits = content.Traits;
            if (content.SharedIndex is { } shared)
            {
                if (traits != SavedFormulaTraits.None)
                {
                    _sharedTraits[shared] = traits;
                }
                else
                {
                    traits = _sharedTraits.GetValueOrDefault(shared);
                }
            }

            return traits == SavedFormulaTraits.None || content.Formula is not { } formula
                ? content.Formula
                : formula with
                {
                    IsVolatile = traits.HasFlag(SavedFormulaTraits.DependsOnMore),
                    ReadsAnotherWorkbook = traits.HasFlag(SavedFormulaTraits.AnotherWorkbook),
                };
        }

        private static GraphPart? Resolve(OpcPartGraph graph, string partName, string? relationshipId) =>
            relationshipId is null ? null : graph.Related(partName, relationshipId);

        /// <summary>Whether a part of this role hangs off <em>this</em> worksheet part.</summary>
        private bool Attached(PartRole role) => graph.Parts.Any(part =>
            part.Role == role && OpcPartName.Comparer.Equals(part.Source, partName));

        /// <summary>
        /// Routes one element to whatever owns it, by <b>where the schema puts it</b> and not by
        /// its local name alone.
        /// </summary>
        /// <remarks>
        /// <para>FS-01 §3's document-order list is a list of the <c>worksheet</c> element's
        /// <em>own</em> children, and SpreadsheetML puts each of those names at exactly one place:
        /// <c>sheetPr</c>, <c>dimension</c>, <c>sheetViews</c>, <c>sheetFormatPr</c>, <c>cols</c>,
        /// <c>sheetData</c>, <c>drawing</c> and <c>legacyDrawing</c> are children of
        /// <c>worksheet</c>; the three grandchildren this pass wants — <c>pageSetUpPr</c>,
        /// <c>sheetView</c> and <c>col</c> — each sit inside exactly one of them. So the routing
        /// keys on depth <em>and</em> parent, which is not a heuristic layered over §3 but the
        /// shape §3 is describing.</para>
        /// <para>Matching on local name at any depth is what let markup §3 does not place on the
        /// worksheet be read as the sheet's own. Three of the elements above are deliberately
        /// walked into rather than consumed — they have to be, because their children are what the
        /// pass is after — so a <c>sheetData</c> inside <c>sheetPr</c>, a <c>col</c> inside
        /// <c>sheetViews</c>, or a <c>sheetFormatPr</c> inside <c>cols</c> all used to arrive here
        /// and be taken at face value. That put rows, column spans, format defaults, the print flag
        /// and a drawing relationship — the last of which FS-03 §14 and FS-05 anchor to — into a
        /// sheet the file never placed them in, silently. It also gave a file a second door into the
        /// used-range extent that <c>dimension</c> being ignored (§3) exists to shut.</para>
        /// <para>The §2.3 filter preserves these depths at <em>both</em> levels:
        /// <see cref="AlternateContent"/>'s reader subtracts the branch wrappers it hides, so an
        /// <c>mc:Fallback/sheetData</c> at the top level still reports depth 1 and a
        /// <c>cols/mc:Fallback/col</c> still reports depth 2. A depth guard therefore cannot break
        /// MC-wrapped markup.</para>
        /// </remarks>
        private void Dispatch(XmlReader reader)
        {
            switch (reader.Depth)
            {
                case 0:
                    // The `worksheet` root itself; its children are the next case.
                    break;

                case 1:
                    // Recorded before dispatching, so a grandchild below can be matched against the
                    // element it is actually inside. Exact because Run leaves exactly two fates for
                    // an element — dispatched here, or consumed whole — so the only elements that
                    // can still be *inside* something are the three this pass walks into, all of
                    // them at depth 1. That was not true while a foreign-namespace element was
                    // merely stepped over: the cursor then named the previous sibling and a
                    // grandchild one level inside the foreign element matched the wrong parent.
                    _openChild = reader.LocalName;
                    DispatchWorksheetChild(reader);
                    break;

                case 2:
                    DispatchGrandchild(reader);
                    break;

                default:
                    // Unreachable while the two methods below consume everything they do not walk
                    // into — which is everything except `sheetPr`, `sheetViews` and `cols`, all of
                    // them at depth 1. Kept as the backstop that makes that an invariant rather
                    // than a property of the current case list.
                    XmlSubtree.Skip(reader);
                    break;
            }
        }

        /// <summary>One child of the <c>worksheet</c> element — FS-01 §3's list.</summary>
        private void DispatchWorksheetChild(XmlReader reader)
        {
            switch (reader.LocalName)
            {
                // §4.13: what the embedded objects and ActiveX controls of the sheet show, and where.
                case OleObjectsElement:
                case ControlsElement:
                    SheetObjects.Read(reader, Objects, Forms, IsForm, governor, report, ReportLocation.ForSheet(sheetName));
                    break;

                // §3: "tabColor ignored; pageSetUpPr/@fitToPage stored for print module". Walked
                // into, not consumed, because @fitToPage is a grandchild of this element.
                case SheetPropertiesElement:
                    _transitionEvaluation =
                        reader.GetAttribute("transitionEvaluation") is "1" or "true";
                    break;

                // §3: "ignored; used range computed from actual cells". Reading it would let a
                // file spoof the extent, which is half of FS-12's threat T9.
                case DimensionElement:
                    XmlSubtree.Skip(reader);
                    break;

                // Walked into for `sheetView`.
                case SheetViewsElement:
                    break;

                case SheetFormatPropertiesElement:
                    ReadSheetFormat(reader);
                    XmlSubtree.Skip(reader);
                    break;

                // Walked into for `col`.
                case ColumnsElement:
                    break;

                case SheetDataElement:
                    ReadSheetData(reader);
                    break;

                // §2.2/§4.9 — W1027 (info), "no rendering effect".
                case SheetProtectionElement:
                    _detections.ReadSheetProtection(reader);
                    break;

                // §4.9 — the buttons are for the screen. The rows of a filter that is on have their
                // printed numbers in blue (FS-03 §7).
                case AutoFilterElement:
                    CellRange? filter = AutoFilterReader.Read(reader, report, ReportLocation.ForSheet(sheetName), out _);
                    _filter ??= filter;
                    break;

                // §3: "conditionalFormatting* (parsed into CfRule records, semantics owned by the
                // CF module)". Consumed whole by the reader that owns it.
                case ConditionalFormattingElement:
                    _conditionalFormatting.ReadBlock(reader);
                    break;

                // §4.9 — counted, W1015 (warn), status skipped.
                case DataValidationsElement:
                    _detections.ReadDataValidations(reader);
                    break;

                // §4.8 — parsed always; no visual effect until the M4 PDF annotations.
                case HyperlinksElement:
                    _detections.ReadHyperlinks(reader, graph, partName);
                    break;

                // §4.11 — the sheet names its tables. TableReader reads them, and reports the ones
                // that it cannot read; this is the model flag.
                case TablePartsElement:
                    _detections.ReadTableParts(reader);
                    break;

                // §3: "extLst (x14 conditional formatting detected and handed to CF module)".
                case ExtensionListElement:
                    SheetExtensionList.Read(reader, _conditionalFormatting, _sparklines);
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

                case HeaderPicturesElement:
                    HeaderPicturesRelationshipId = RelationshipId(reader);
                    XmlSubtree.Skip(reader);
                    break;

                // §3's sheet-background row, "picture (detected)". The @r:id is deliberately NOT
                // taken — see DetectOnlyContent.ReadBackground — and the report entry FS-03 §10
                // owes for it is raised in the layout module, off the flag this sets.
                case PictureElement:
                    _detections.ReadBackground(reader);
                    break;

                default:
                    // §3's merge and print rows, claimed by the router that owns them. The names
                    // live with the readers that parse them rather than in a table here, so the
                    // two cannot drift apart.
                    if (children.Read(reader))
                    {
                        break;
                    }

                    // A producer's own element, mc:Ignorable content (§2.3), or one of §3's
                    // grandchild names written where §3 does not put it. Consumed whole rather than
                    // walked into, so its children can never be read as the sheet's
                    // (FS-01 OPEN-23 (f)).
                    XmlSubtree.Skip(reader);
                    break;
            }
        }

        /// <summary>
        /// One grandchild — matched only inside the element §3 places it in, so the same name
        /// somewhere else is markup this pass ignores rather than content it adopts.
        /// </summary>
        private void DispatchGrandchild(XmlReader reader)
        {
            switch (reader.LocalName)
            {
                case PageSetUpPropertiesElement when Inside(SheetPropertiesElement):
                    _fitToPage = XmlAttributes.ReadBoolean(
                        reader.GetAttribute("fitToPage"),
                        "pageSetUpPr/@fitToPage",
                        report,
                        ReportLocation.ForSheet(sheetName));
                    XmlSubtree.Skip(reader);
                    break;

                case SheetViewElement when Inside(SheetViewsElement):
                    // §3 names two flags on one element, `@rightToLeft` and `@showZeros`, and which rows
                    // its window shows, and ignores the rest. `sheetViews` may hold one view per window,
                    // and the first is taken: a later one cannot re-decide the sheet's reading direction,
                    // and Excel prints the zeros by the first one too.
                    if (!_sawSheetView)
                    {
                        _sawSheetView = true;
                        _rightToLeft = XmlAttributes.ReadBoolean(
                            reader.GetAttribute("rightToLeft"),
                            "sheetView/@rightToLeft",
                            report,
                            ReportLocation.ForSheet(sheetName));
                        _showZeros = XmlAttributes.ReadBoolean(
                            reader.GetAttribute("showZeros"),
                            "sheetView/@showZeros",
                            report,
                            ReportLocation.ForSheet(sheetName),
                            fallback: true);
                        _window = SheetWindowReader.Read(reader);
                        break;
                    }

                    // Consumed whole. §3 says "rest ignored", and ignoring an element is not the same
                    // as walking into it: `sheetView` has an `extLst` child of its own, and a pass that
                    // stepped inside would hand a *view* extension to ConditionalFormattingReader, which
                    // §3 scopes to the sheet's own extLst ("x14 conditional formatting … handed to CF
                    // module").
                    XmlSubtree.Skip(reader);
                    break;

                case ColumnElement when Inside(ColumnsElement):
                    ReadColumn(reader);
                    XmlSubtree.Skip(reader);
                    break;

                default:
                    // `tabColor` and `outlinePr` (§3: "tabColor ignored"), a pane or a selection
                    // inside a `sheetView` this pass already consumed, and any of §3's own names
                    // nested one level down. All consumed whole (FS-01 OPEN-23 (f)).
                    XmlSubtree.Skip(reader);
                    break;
            }
        }

        /// <summary>
        /// Whether the element being read is one this module reads at all — SpreadsheetML, as
        /// opposed to a producer's own extension namespace or anything <c>mc:Ignorable</c> names
        /// (§2.3).
        /// </summary>
        private static bool Ours(XmlReader reader) =>
            string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal);

        /// <summary>Whether the element being read sits inside the named depth-1 element.</summary>
        private bool Inside(string parent) => string.Equals(_openChild, parent, StringComparison.Ordinal);

        private bool IsForm(string? relationshipId)
        {
            _forms ??= new HashSet<string>(
                graph.OfRole(PartRole.FormControl)
                    .Where(part => OpcPartName.Comparer.Equals(part.Source, partName))
                    .Select(static part => part.RelationshipId),
                StringComparer.Ordinal);
            return relationshipId is not null && _forms.Contains(relationshipId);
        }

        private static string? RelationshipId(XmlReader reader) =>
            reader.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships);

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
                    location),

                // FS-03 §3.1's hidden-by-default sheets. Read here rather than derived downstream
                // because it is the one row-height input that is *not* recoverable from the rows:
                // its whole effect is on rows that have no `row` element at all, so a grid builder
                // handed the sheet without it cannot tell a zeroHeight sheet from an ordinary one.
                XmlAttributes.ReadBoolean(
                    reader.GetAttribute("zeroHeight"),
                    "sheetFormatPr/@zeroHeight",
                    report,
                    location));
        }

        private void ReadColumn(XmlReader reader)
        {
            var location = ReportLocation.ForSheet(sheetName);

            // §4.9's third phonetic construct. Presence, not display: §4.9 makes displaying it
            // "a flag set on a rendered cell", and a column default is not a cell. Read before
            // the span is validated below, because a `col` the grid cannot hold still tells the
            // truth about the file containing phonetic markup.
            if (XmlAttributes.ReadBoolean(reader.GetAttribute("phonetic"), "col/@phonetic", report, location))
            {
                _detections.RecordPhonetic(displayed: false);
            }

            int? min = XmlAttributes.ReadIndex(reader.GetAttribute("min"), "col/@min", report, location);
            int? max = XmlAttributes.ReadIndex(reader.GetAttribute("max"), "col/@max", report, location);

            // @min and @max are required by the schema and bound the span; a col without both, or
            // one naming columns outside §4.2's range, spans nothing this grid holds. Dropped and
            // reported rather than clamped — clamping would silently widen or narrow a width the
            // file states (FS-01 OPEN-23 (e)).
            if (min is not int first
                || max is not int last
                || first < 1
                || last > CellRef.MaxColumn
                || first > last)
            {
                report.Add(Features.F_PARSE_Worksheet, FeatureStatus.Skipped, location, NotAddressableDetail);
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

                if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1)
                {
                    continue;
                }

                // Same rule as Run's: a name this module does not read is consumed, not stepped
                // over. No `row` could have been injected through a foreign element here — the
                // depth guard above already refuses one — but a loop that walks into markup §2.3
                // tells it to ignore is the shape the OPEN-23 (f) vector came out of.
                if (Ours(reader) && string.Equals(reader.LocalName, RowElement, StringComparison.Ordinal))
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
            // indices the file chose — and counted before the out-of-grid return below, so a file
            // made entirely of unaddressable rows still checkpoints.
            _rows1000.Advance();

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
                // that could not be placed (FS-01 OPEN-23 (b)).
                report.Warn(
                    ParseWarnings.CellOutsideSheetLimits,
                    WarningSeverity.Warn,
                    [declared ?? index.ToString(CultureInfo.InvariantCulture)],
                    location);
                report.Add(Features.F_PARSE_Worksheet, FeatureStatus.Skipped, location, NotAddressableDetail);
                XmlSubtree.Skip(reader);

                // The implicit-index cursor still advances to the index the file declared, even
                // though the row itself is gone. §3's rule is "previous row + 1", and the previous
                // row is this one whatever became of it: leaving the cursor behind would put the
                // *next* implicit row somewhere the file never named — after `row r="1048577"`, at
                // row 1 — which is relocating data rather than skipping it. Advanced this way the
                // next implicit row is out of range too and earns its own W1016.
                //
                // _maxRowIndex deliberately does NOT advance. It is the out-of-order cursor, and a
                // row that is not in the model cannot make the model unordered — bumping it would
                // make a following, perfectly ordered `row r="5"` look like §3's out-of-order case
                // and claim a normalisation that never happened.
                _lastRowIndex = index;
                return;
            }

            if (index < _maxRowIndex)
            {
                // §3: "a row/@r lower than a preceding row's". Equal is not lower, so a repeated
                // index is not this case — see the merge below.
                _orderDisturbed = true;
            }

            RowDraft draft;

            // "The same index as the last row in the model" — read off the model rather than off
            // _lastRowIndex, which is the *implicit-rule* cursor and holds the index of the last
            // row element read whether or not it was accepted. The two coincided until the skip
            // path above began advancing the cursor past an out-of-grid row; after that,
            // `<row r="5"/><row r="0"/><row r="5"/>` defeated both this guard and the
            // `index < _maxRowIndex` one at once and let two rows numbered 5 into the model. One
            // field, one meaning: the cursor answers "what does the next omitted @r mean", this
            // answers "is this a duplicate of the row I last kept".
            if (_rows.Count > 0 && index == _rows[^1].Index1)
            {
                // Two row elements carrying the same @r. §3 states no rule; the oracle probe
                // recorded Excel accepting the file and merging the two elements' cells
                // (the unpublished oracle-probe record FS-01-open-1-6-7-9 §6), which is what is
                // implemented — the first element's own properties stand, because nothing says the
                // second re-declares the row's height or style (FS-01 OPEN-23 (d)).
                draft = _rows[^1];
                draft.Merged = true;
                _merged = true;

                // Reported only when the second element actually declares a row property, because
                // only then is a declaration lost. The merge itself is a structural fix and
                // renders exactly what the file names — which is the probe's own canonical shape,
                // two `<row r="1">` elements carrying nothing but cells — and calling that
                // `approximated` would claim a deviation that did not happen (§7: "rendered
                // inexactly").
                if (DeclaresRowProperties(reader))
                {
                    Supersede(RowLocation(index));
                }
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
        }

        /// <summary>
        /// Whether a <c>row</c> element declares any of the properties <see cref="NewDraft"/> reads
        /// — the ones a merge into an earlier element drops.
        /// </summary>
        /// <remarks>
        /// Presence, not value. A second element that re-declares <c>ht="30"</c> where the first
        /// already said <c>ht="30"</c> loses nothing in effect, and this reports it anyway; the
        /// alternative is a second full attribute read whose W2010s would double up on a malformed
        /// value. The bound is deliberate: a producer writing one row twice with identical
        /// properties is a stranger shape than the one this guard exists to stop reporting.
        /// </remarks>
        private static bool DeclaresRowProperties(XmlReader reader) =>
            reader.GetAttribute("ht") is not null
            || reader.GetAttribute("hidden") is not null
            || reader.GetAttribute("customHeight") is not null
            || reader.GetAttribute("s") is not null
            || reader.GetAttribute("customFormat") is not null
            || reader.GetAttribute("outlineLevel") is not null;

        private RowDraft NewDraft(XmlReader reader, int index, ReportLocation location) => new(
            index,
            XmlAttributes.ReadDouble(reader.GetAttribute("ht"), "row/@ht", report, location),
            XmlAttributes.ReadBoolean(reader.GetAttribute("hidden"), "row/@hidden", report, location),
            XmlAttributes.ReadBoolean(reader.GetAttribute("customHeight"), "row/@customHeight", report, location),
            XmlAttributes.ReadIndex(reader.GetAttribute("s"), "row/@s", report, location) ?? 0,
            XmlAttributes.ReadBoolean(reader.GetAttribute("customFormat"), "row/@customFormat", report, location),
            XmlAttributes.ReadIndex(reader.GetAttribute("outlineLevel"), "row/@outlineLevel", report, location) ?? 0)
        {
            ThickEdges =
                (XmlAttributes.ReadBoolean(reader.GetAttribute("thickTop"), "row/@thickTop", report, location) ? 1 : 0)
                + (XmlAttributes.ReadBoolean(reader.GetAttribute("thickBot"), "row/@thickBot", report, location) ? 1 : 0),
        };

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

                if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1)
                {
                    continue;
                }

                if (exhausted
                    || !Ours(reader)
                    || !string.Equals(reader.LocalName, CellElement, StringComparison.Ordinal))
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
                // file never opened (FS-01 OPEN-23 (c)).
                column = parsed;
            }
            else
            {
                // §4.2: "a reference outside these limits → the cell is skipped with W1016". A
                // reference that is not a well-formed A1 cell token at all lands here too — it
                // names no cell either, and W1016 is the module's only code for a skipped one
                // (FS-01 OPEN-23 (a)).
                // An empty @r names no place at all, and the row is all that can be said.
                ReportLocation location = declared.Length > 0
                    ? ReportLocation.ForCell(sheetName, declared)
                    : RowLocation(draft.Index1);
                report.Warn(ParseWarnings.CellOutsideSheetLimits, WarningSeverity.Warn, [declared], location);
                report.Add(Features.F_PARSE_Worksheet, FeatureStatus.Skipped, location, NotAddressableDetail);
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
                report.Add(Features.F_PARSE_Worksheet, FeatureStatus.Skipped, location, NotAddressableDetail);
                XmlSubtree.Skip(reader);
                return false;
            }

            // Before the cell is read, and for each one: a row has no end of cells when its @r go back and
            // forth, so a test after the row would come after the memory (FS-12 §5, T9).
            budget.Verify(++_statedCells);

            var cellRef = new CellRef(draft.Index1, column);
            var cellLocation = ReportLocation.ForCell(sheetName, Reference(cellRef));

            // A cell without @s has format 0, also in a row or a column with a format of its own: only a
            // place without a cell takes theirs (§6.2, measured). Excel writes such cells itself, mostly in
            // pivot tables. An @s that cannot be read is W2010 and 0 too. Read before the value seam runs:
            // that call consumes the element, and an XmlReader's attributes go with its position.
            int xf = XmlAttributes.ReadIndex(reader.GetAttribute("s"), "c/@s", report, cellLocation) ?? StyleTable.DefaultStyleIndex;

            // §4.3: "the @ph phonetic display flag is routed to §4.9's detect-only channel and is
            // read there, not here". This is that read, and §4.9's "flag set on a rendered cell"
            // is this attribute — so it sits past every skip path above, and a cell the grid could
            // not hold cannot escalate the sheet's status to unsupported.
            if (XmlAttributes.ReadBoolean(reader.GetAttribute("ph"), "c/@ph", report, cellLocation))
            {
                _detections.RecordPhonetic(displayed: true);
            }

            CellContent content = valueReader.Read(reader, cellLocation);
            var cell = new Cell(cellRef, content.Value, xf, FormulaOf(content));
            RecordLinkFormula(cellRef, content);

            if (column == lastColumn && draft.Cells.Count > 0)
            {
                // Two c elements addressing the same column. §3 states no rule and the model
                // contract makes a row's cells ascending, so the later element stands — the same
                // "last write wins" the duplicate-row merge above rests on (FS-01 OPEN-23 (d)).
                // The earlier cell's whole value goes with it, which is why it is reported — unless
                // it carried nothing to lose.
                Cell dropped = draft.Cells[^1];
                draft.Cells[^1] = cell;
                if (Carries(dropped))
                {
                    Supersede(cellLocation);
                }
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

            return true;
        }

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

                    // The same loss as the adjacent merge in ReadRow, reached by the sorted path:
                    // this element's own row properties are not applied.
                    Supersede(RowLocation(row.Index1));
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
                    // Each dropped cell is a value the file states and this sheet does not render,
                    // so NormaliseCells hands them back rather than deciding on its own that a
                    // duplicate is not worth mentioning.
                    foreach (CellRef dropped in row.NormaliseCells())
                    {
                        Supersede(ReportLocation.ForCell(sheetName, Reference(dropped)));
                    }
                }
            }
        }

        /// <summary>
        /// Records that a declaration the file made is not applied because a later one for the same
        /// row or cell superseded it (FS-01 OPEN-23 (d)).
        /// </summary>
        /// <remarks>
        /// CONTRIBUTING.md's hard rule and FS-00 §3: every deviation from faithful rendering is a
        /// <see cref="ReportBuilder"/> entry at the moment of decision. Dropping a duplicate row
        /// element's height, or the earlier of two cells in a column, discards something the file
        /// states — so it cannot be the silent half of a sheet that otherwise reports
        /// <c>rendered</c>. Called at the drop site rather than counted up in
        /// <see cref="Complete"/>, so the location names what was lost;
        /// <see cref="ReportBuilder"/> keeps a count plus the first
        /// <see cref="ReportBuilder.MaxLocations"/> of them, so a hostile file with a million
        /// duplicates costs a counter and not a million entries.
        /// </remarks>
        private void Supersede(ReportLocation location)
        {
            _superseded = true;
            report.Add(Features.F_PARSE_Worksheet, FeatureStatus.Approximated, location, NotAsWrittenDetail);
        }

        /// <summary>
        /// A row-level report location, spelled as the whole-row range <c>N:N</c>.
        /// </summary>
        /// <remarks>
        /// In <see cref="ReportLocation.Ref"/>, which the type documents as "A1 cell <em>or
        /// range</em>", rather than in <c>objectId</c> — whose documented meaning is a
        /// drawing/chart part-relative id, and repurposing it would lean on FS-01 OPEN-12 for no
        /// reason. <c>N:N</c> is A1's own spelling for a row (it is FS-01 §4.6's <c>rowRange</c>
        /// production), so it needs no new vocabulary, and it sorts among the cell locations rather
        /// than after them under <see cref="ReportLocationComparer"/>.
        /// </remarks>
        private ReportLocation RowLocation(int index1) => ReportLocation.ForCell(
            sheetName,
            string.Format(CultureInfo.InvariantCulture, "{0}:{0}", index1));

        private static string Reference(CellRef cell) => cell.ToA1();

        /// <summary>
        /// An A1 reference for a row/column pair, including the pair §4.2 cannot address — the
        /// W1016 that reports such a cell has to name it. <see cref="CellRef.ToA1"/> is §4.2's
        /// inverse and lives on the model, so FS-11's own report entries spell a cell the same way
        /// this pass does.
        /// </summary>
        private static string Reference(int row, int column) => new CellRef(row, column).ToA1();

        /// <summary>
        /// The one wording for every <c>skipped</c> occurrence this reader records:
        /// markup that names nothing the grid can hold.
        /// </summary>
        /// <remarks>
        /// One string because <see cref="ReportBuilder.Add"/> aggregates by (feature, status) and
        /// keeps the first non-null detail — "a stage must not vary the wording per occurrence,
        /// vary the location instead". So the three sites that reach this status (an unaddressable
        /// cell reference, a row whose implicit column counter ran off the grid, and a
        /// <c>cols/col</c> span outside the grid) share the wording and are told apart by their
        /// locations. What they have in common is the sentence that matters: nothing renderable
        /// was lost, which is why §7's status policy keeps them at exit 1.
        /// </remarks>
        private const string NotAddressableDetail =
            "Markup naming a row, column or cell outside the addressable grid (rows 1..1 048 576, columns 1..16 "
            + "384), or a cell reference that is not a well-formed A1 reference, was skipped — including the "
            + "remainder of a row whose implicit \"previous cell + 1\" counter ran past column 16 384. No workbook "
            + "can address any of it, so nothing that would have printed is lost. Locations name each occurrence.";

        /// <summary>The words for a sheet whose part is no worksheet (§1.4).</summary>
        private const string NotAWorksheetDetail =
            "The part of this sheet is not a worksheet: its first element is another one. Nothing of the sheet is read or "
            + "printed. Excel shows such a sheet empty.";

        /// <summary>
        /// The one wording for every <c>approximated</c> occurrence: content the file states that
        /// this sheet renders, but not exactly as written.
        /// </summary>
        /// <remarks>
        /// Same aggregation rule as <see cref="NotAddressableDetail"/>, and the same reason for a
        /// single wording. Two shapes reach it, and FS-01 §3 and OPEN-23 (d) respectively are why
        /// neither can be silent: rows or cells emitted out of document order (normalised by a
        /// stable sort, alongside W1030), and the same row or cell declared twice, where only one
        /// declaration can apply.
        /// </remarks>
        private const string NotAsWrittenDetail =
            "The sheet's markup is not in the form the model requires and was normalised. Rows or cells emitted "
            + "out of document order are recovered by a stable sort on their declared indices, so every value "
            + "renders where its @r names but not in the order the file wrote them; and where the same row or cell "
            + "is declared twice only one declaration is applied — the first row element's own height and style, "
            + "and the last of two cells in a column. Every superseded declaration is one of the locations below.";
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

        /// <summary><see cref="Row.ThickEdges"/>.</summary>
        internal int ThickEdges { get; init; }

        internal List<Cell> Cells { get; } = [];

        /// <summary>Whether a <c>c/@r</c> in this row arrived earlier than a preceding one (§3).</summary>
        internal bool CellsDisturbed { get; set; }

        /// <summary>Whether this row absorbed another <c>row</c> element declaring the same index.</summary>
        internal bool Merged { get; set; }

        internal Row ToRow() =>
            new(Index1, heightPt, hidden, customHeight, styleXf, customFormat, outlineLevel, Cells) { ThickEdges = ThickEdges };

        /// <summary>Stable-sorts the row's cells by column and keeps the last of any duplicates.</summary>
        internal List<CellRef> NormaliseCells()
        {
            List<Cell> sorted = [.. Cells.OrderBy(static cell => cell.Ref.Col1)];
            List<CellRef>? superseded = null;

            Cells.Clear();
            foreach (Cell cell in sorted)
            {
                if (Cells.Count > 0 && Cells[^1].Ref.Col1 == cell.Ref.Col1)
                {
                    // The stable sort kept the file's order within the group, so the one being
                    // replaced is the earlier declaration and the one arriving is the later. Only
                    // a cell that carried something is a loss worth reporting.
                    if (Carries(Cells[^1]))
                    {
                        (superseded ??= []).Add(cell.Ref);
                    }

                    Cells[^1] = cell;
                    continue;
                }

                Cells.Add(cell);
            }

            return superseded ?? [];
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
/// warning is raised here: the part's detection and its W1013 belong to
/// <see cref="DetectOnlyParts"/>.
/// </param>
/// <param name="StatedCells">
/// How many cells the sheet states — what it spent from the workbook's <see cref="UsedRangeBudget"/>.
/// </param>
/// <remarks>
/// <b>Internal, and still the point — but for a smaller claim than it used to make.</b> FS-01 §3
/// requires the <c>drawing</c> and <c>legacyDrawing</c> <c>r:id</c>s to be recorded, and neither
/// §4.1's <see cref="Sheet"/> record nor <see cref="SheetDetections"/> has anywhere to hold
/// <em>them</em>. What is carried here is the <b>association</b> — which relationship id, and which
/// part it resolves to — and that is a different fact from the frames the part contains.
/// <para>
/// Those frames are no longer deferred: FS-03 §14 has stated what it needs, and
/// <see cref="Rendlio.Model.Sheet.Drawings"/> is the public member that answers it —
/// <see cref="DrawingReader"/> is handed <see cref="Drawing"/> from this record and returns the
/// anchors. So the reason the ids stay internal is not "no consumer has spoken" any more; it is
/// that no consumer has asked for the <em>ids</em>. §14 asked for the frames and got a member;
/// FS-05's half is untouched, and <c>legacyDrawing</c> is VML, which carries no <c>xdr:</c> anchor
/// and so has no frame it could ever contribute.
/// </para>
/// FS-01 <b>OPEN-22</b> holds what is left of the conflict and records which half moved. The
/// <c>@fitToPage</c> half is closed outright: it now lives on
/// <see cref="Rendlio.Model.PrintSettings.FitToPage"/>, the member §4.1 declares and §4.10
/// states.
/// </remarks>
internal sealed record WorksheetContent(
    Sheet Sheet,
    string? DrawingRelationshipId,
    GraphPart? Drawing,
    string? LegacyDrawingRelationshipId,
    GraphPart? LegacyDrawing,
    long StatedCells);
