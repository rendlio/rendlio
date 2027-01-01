namespace Rendlio.Model;

/// <summary>
/// What kind of sheet a <c>workbook.xml</c> <c>sheet</c> entry names (FS-01 §4.1). Only
/// <see cref="Worksheet"/> carries a cell grid; the other three are detected so §4.9's
/// rendering rules can be applied to them.
/// </summary>
public enum SheetKind
{
    /// <summary>An ordinary worksheet: rows, cells, the whole grid (§3).</summary>
    Worksheet,

    /// <summary>A chartsheet — one page carrying its chart (FS-03 §4.3; FS-01 §4.9).</summary>
    Chartsheet,

    /// <summary>A legacy dialog sheet. Never rendered (§4.9).</summary>
    DialogSheet,

    /// <summary>An Excel 4.0 macro sheet. Never rendered (§4.9).</summary>
    MacroSheet,
}

/// <summary>
/// A sheet's <c>@state</c> (FS-01 §4.1). Hidden and very-hidden sheets differ only in whether a
/// user can unhide them in Excel; to Rendlio they are the same fact — the sheet is not part of
/// the default print selection.
/// </summary>
public enum SheetVisibility
{
    /// <summary>Visible. The default: an absent <c>@state</c> means this.</summary>
    Visible,

    /// <summary>Hidden, and unhideable through the Excel UI.</summary>
    Hidden,

    /// <summary>Hidden, and only unhideable through the object model.</summary>
    VeryHidden,
}

/// <summary>
/// A sheet's <c>sheetFormatPr</c> defaults (FS-01 §4.1). Every member is nullable because the
/// element itself is optional: absent means "this sheet states no default", and the fallback
/// values belong to the layout module (FS-03 §2), which owns grid metrics. Carrying FS-03's
/// numbers here would put the same constant in two modules.
/// </summary>
/// <param name="DefaultRowHeightPt">
/// <c>@defaultRowHeight</c> in points (row heights are stored directly in points, FS-00 §6).
/// </param>
/// <param name="CustomHeight">
/// <c>@customHeight</c>: the sheet's default row height was set by the user rather than derived
/// from the default font.
/// </param>
/// <param name="BaseColumnWidth">
/// <c>@baseColWidth</c> in characters of the Normal font's maximum digit width (FS-00 §6).
/// </param>
/// <param name="DefaultColumnWidthChars"><c>@defaultColWidth</c> in the same character units.</param>
/// <param name="ZeroHeight">
/// <c>@zeroHeight</c>: the sheet's rows are hidden by default. Not a nullable, because unlike the
/// four above it has a stated schema default (<c>false</c>) and absence therefore means something
/// definite rather than "this sheet states nothing" — the same shape as
/// <paramref name="CustomHeight"/>. What it <em>does</em> is FS-03 §3.1's: a row with no
/// <c>row</c> entry of its own resolves to height 0.
/// </param>
public sealed record SheetFormat(
    double? DefaultRowHeightPt,
    bool CustomHeight,
    int? BaseColumnWidth,
    double? DefaultColumnWidthChars,
    bool ZeroHeight)
{
    /// <summary>
    /// A sheet that states no formatting defaults — the value for a sheet with no
    /// <c>sheetFormatPr</c>, and the starting point for one that has.
    /// </summary>
    public static SheetFormat Unspecified { get; } = new(
        DefaultRowHeightPt: null,
        CustomHeight: false,
        BaseColumnWidth: null,
        DefaultColumnWidthChars: null,
        ZeroHeight: false);
}

/// <summary>
/// One <c>cols/col</c> element: the column properties for a contiguous 1-based span (FS-01 §4.1).
/// </summary>
/// <param name="Min">First column in the span, 1-based.</param>
/// <param name="Max">Last column in the span, 1-based and inclusive.</param>
/// <param name="WidthChars">
/// <c>@width</c> in characters of the Normal font's maximum digit width, or
/// <see langword="null"/> when the element states none, which is a width of 0 to Excel (FS-03 §2 owns the conversion to
/// points).
/// </param>
/// <param name="Hidden"><c>@hidden</c>: the span is not displayed and prints nothing.</param>
/// <param name="CustomWidth"><c>@customWidth</c>: the width was set by the user, not derived.</param>
/// <param name="StyleXf">
/// <c>@style</c> — an index into the cell-format table applied to the places in the span that have
/// no cell (FS-01 §6.2), or <see langword="null"/> when the element states none.
/// </param>
/// <param name="OutlineLevel"><c>@outlineLevel</c>: grouping depth, 0 when ungrouped.</param>
public sealed record ColumnSpan(
    int Min,
    int Max,
    double? WidthChars,
    bool Hidden,
    bool CustomWidth,
    int? StyleXf,
    int OutlineLevel);

/// <summary>
/// What one sheet contains that Rendlio detects but does not render (FS-01 §4.1, §4.9). As with
/// <see cref="WorkbookDetections"/> these are facts about the input; the warnings they justify
/// (W1013, W1015, W1021, W1025, and FS-03 §10's W3015) are raised where they are discovered.
/// </summary>
/// <param name="Comments">
/// A comments or threaded-comments part is attached to the sheet (W1013), or a <c>legacyDrawing</c>, the VML
/// of notes and older form controls. The VML that holds the pictures of its headers is neither.
/// </param>
/// <param name="DataValidations">
/// How many <c>dataValidation</c> rules the sheet declares (W1015 quotes the count). Dropdown
/// arrows and input messages never print, so fidelity is unaffected.
/// </param>
/// <param name="Tables">The sheet declares <c>tableParts</c>; what they hold is <see cref="Sheet.Tables"/>.</param>
/// <param name="EmbeddedObjects">The sheet anchors an embedded object, OLE object or ActiveX control (W1021).</param>
/// <param name="Phonetic">
/// Phonetic (furigana) markup is present on the sheet (W1025). Whether it is <em>displayed</em>
/// — which escalates W1025 to warn and the status to unsupported — is §4.9's rule and is decided
/// where the flag is read, not here.
/// </param>
/// <param name="Background">
/// The sheet declares a background image (§3's <c>picture</c> element, §4.9). A flag and not a
/// relationship id: the target is never resolved, because FS-03 §10 never prints a sheet
/// background and no milestone consumes those bytes. FS-03 §10 owns the reporting —
/// <c>F-LAY-background</c> and <b>W3015</b> (info), once per sheet.
/// </param>
/// <remarks>
/// <b>Appended, never inserted.</b> This is a positional record and a consumer compiles against
/// the position, so <paramref name="Background"/> sits after <paramref name="Phonetic"/> rather
/// than beside the other three booleans it reads like. FS-01 §4.1's sketch comment lists the
/// members in this order and is what pins it.
/// </remarks>
public sealed record SheetDetections(
    bool Comments,
    int DataValidations,
    bool Tables,
    bool EmbeddedObjects,
    bool Phonetic,
    bool Background)
{
    /// <summary>Nothing detected — the value for a sheet with none of these.</summary>
    public static SheetDetections None { get; } = new(
        Comments: false,
        DataValidations: 0,
        Tables: false,
        EmbeddedObjects: false,
        Phonetic: false,
        Background: false);
}

/// <summary>One sheet of the workbook model (FS-01 §4.1).</summary>
/// <param name="Index">
/// Position in workbook order, 0-based — the element's place in <c>workbook.xml</c>'s
/// <c>sheets</c> list, which is what <c>@localSheetId</c> addresses (§4.6). Ascending, and
/// consecutive for every workbook a producer writes; a gap appears only where a schema-invalid
/// <c>sheet</c> element was dropped and its position deliberately left standing so that the
/// sheets after it stay addressable (FS-01 OPEN-20). Match on this value rather than on a
/// position in <see cref="WorkbookModel.Sheets"/>.
/// </param>
/// <param name="SheetId">
/// <c>@sheetId</c>: the workbook's own identifier for the sheet, which is <em>not</em> its
/// position — Excel keeps a sheet's id across reorders and never reuses one. Carried because
/// FS-11 §2.3's calc-chain consistency check keys both of its sets on <c>(sheetId, ref)</c> and
/// nothing else in the model can answer it. <see langword="null"/> when the element declared no
/// <c>@sheetId</c> or an unreadable one — schema-invalid markup, already reported as W2010 where
/// it was read. Declared by FS-01 §4.1's sketch and its member line, which is where OPEN-31
/// settled the question this member was landed ahead of.
/// </param>
/// <param name="Name">The sheet name as written in <c>workbook.xml</c>, unescaped.</param>
/// <param name="Kind">Worksheet, chartsheet, dialog sheet or macro sheet.</param>
/// <param name="Visibility">Visible, hidden or very hidden.</param>
/// <param name="RightToLeft"><c>sheetView/@rightToLeft</c>: the grid runs right to left (§3).</param>
/// <param name="Format">The sheet's <c>sheetFormatPr</c> defaults.</param>
/// <param name="Columns">The <c>cols</c> spans, in document order.</param>
/// <param name="Rows">The rows that exist, sparse and ascending by <see cref="Row.Index1"/>.</param>
/// <param name="Merges">The merged ranges that survived §4.7's overlap rule.</param>
/// <param name="Hyperlinks">The sheet's hyperlinks (§4.8).</param>
/// <param name="ConditionalFormatting">
/// The <c>conditionalFormatting</c> blocks, in document order (§3). The XML → record mapping is
/// FS-04 §1–§2, implemented by the parse; everything from FS-04 §3 on — priority order,
/// <c>stopIfTrue</c>, statistics, matching, dxf composition, paint — is the CF module's.
/// </param>
/// <param name="ConditionalFormattingExtensions">
/// The sheet's <c>extLst</c> x14 conditional-formatting rules, parsed and <b>unmerged</b> (§3's
/// "x14 conditional formatting detected and handed to CF module"; FS-04 §1). Each entry keeps
/// §1's twin key — the rule GUID and <c>xm:sqref</c> — so FS-04 can apply its own override rule.
/// </param>
/// <param name="SparklineGroups">
/// The sheet's <c>extLst</c> x14 sparkline groups, in document order (FS-04 §9.1). A second,
/// separate <c>ext</c> from <paramref name="ConditionalFormattingExtensions"/>' — the uris differ
/// — and carried here for the same reason: the XML → record mapping is a streamed forward pass's,
/// and everything from §9.3 on (values, geometry, colours, paint) is the CF module's.
/// </param>
/// <param name="Print">
/// The sheet's print markup as the file states it (§3, §4.10), or <see langword="null"/> when the
/// sheet carries none of it. A raw carrier: every page-setup <em>semantic</em> is FS-03's.
/// </param>
/// <param name="Detections">What the sheet contains that is detected and not rendered.</param>
/// <param name="Drawings">
/// The anchored frames of the sheet's <c>xl/drawings/drawingN.xml</c> part, in document order —
/// the order the file paints them in, and the order FS-03 §12's layer 7 draws them in. Empty for a sheet
/// that anchors no drawing and for one whose drawing part could not be read (W1005).
/// <para>
/// The embedded objects and the form controls that the sheet's <em>legacy</em> drawing shows stand among them, each
/// where its stand-in is (FS-01 §4.13, §4.15). Its notes do not: a note is no drawing for Excel and is printed by a
/// setting of its own. Those of a sheet that prints them are in <see cref="Notes"/>.
/// </para>
/// </param>
/// <remarks>
/// <b>Appended, never inserted</b>, for the reason <see cref="SheetDetections"/>'s own remarks
/// give: this is a positional record and a consumer compiles against the position. FS-01 §4.1's
/// sketch lists the members in this order.
/// </remarks>
public sealed record Sheet(
    int Index,
    int? SheetId,
    string Name,
    SheetKind Kind,
    SheetVisibility Visibility,
    bool RightToLeft,
    SheetFormat Format,
    IReadOnlyList<ColumnSpan> Columns,
    IReadOnlyList<Row> Rows,
    IReadOnlyList<CellRange> Merges,
    IReadOnlyList<Hyperlink> Hyperlinks,
    IReadOnlyList<CfBlock> ConditionalFormatting,
    IReadOnlyList<CfRuleExtension> ConditionalFormattingExtensions,
    IReadOnlyList<SparklineGroup> SparklineGroups,
    PrintSettings? Print,
    SheetDetections Detections,
    IReadOnlyList<DrawingFrame> Drawings)
{
    /// <summary>
    /// Whether the part holds a <c>sheetView</c> (§3). Excel counts the row heights of a sheet that holds none in
    /// larger pixels (FS-03 §3.1).
    /// </summary>
    public bool HasView { get; init; } = true;

    /// <summary>
    /// <c>sheetView/@showZeros</c> of the sheet's first view: whether a cell that holds 0 shows it. The
    /// one thing a view states that a printed page follows (FS-03 §10).
    /// </summary>
    public bool ShowZeros { get; init; } = true;

    /// <summary>Which rows Excel's window shows when it opens the workbook (§3).</summary>
    public SheetWindow Window { get; init; } = SheetWindow.Unspecified;

    /// <summary>The sheet's tables, in the order its <c>tableParts</c> names them (FS-01 §4.11).</summary>
    public IReadOnlyList<SheetTable> Tables { get; init; } = [];

    /// <summary>
    /// The range of the sheet's own filter (<c>autoFilter/@ref</c>), its header row included, while a column of it has a
    /// criterion (FS-01 §4.9). <see langword="null"/> without a filter and for one that only shows its buttons.
    /// </summary>
    public CellRange? Filter { get; init; }

    /// <summary>
    /// Whether a filter with a criterion stands on the sheet or on one of its tables. Which rows it hides the rows say
    /// themselves. A subtotal asks for it (FS-11 §3.4).
    /// </summary>
    public bool IsFiltered => Filter is not null || Tables.Any(static table => table.Filter is not null);

    /// <summary>
    /// <c>sheetPr/@transitionEvaluation</c>: Excel calculates the sheet the way Lotus 1-2-3 did, where a text
    /// counts as 0.
    /// </summary>
    public bool TransitionEvaluation { get; init; }

    /// <summary>The sheet's pivot tables (FS-01 §4.11).</summary>
    public IReadOnlyList<SheetPivotTable> PivotTables { get; init; } = [];

    /// <summary>The pictures of the sheet's headers and footers, one for each place at most (FS-01 §4.12).</summary>
    public IReadOnlyList<HeaderFooterPicture> HeaderPictures { get; init; } = [];

    /// <summary>
    /// Whether the sheet asks for black and white (<c>pageSetup/@blackAndWhite</c>, FS-03 §5.5).
    /// </summary>
    public bool InBlackAndWhite => Print?.PageSetup?.BlackAndWhite == true;

    /// <summary>
    /// Whether the sheet's drawings print: not when it asks for draft quality (<c>pageSetup/@draft</c>, FS-03 §5.5).
    /// Excel prints a chartsheet as if it were not asked.
    /// </summary>
    public bool PrintsDrawings => Kind == SheetKind.Chartsheet || Print?.PageSetup?.Draft != true;

    /// <summary>
    /// Whether the cells print their fills, data bars, icons and sparklines: neither in black and white nor in draft
    /// quality (FS-03 §5.5).
    /// </summary>
    public bool PrintsCellFills => !InBlackAndWhite && PrintsDrawings;

    /// <summary>
    /// The notes of a sheet whose print settings ask for them (<see cref="PageSetup.Notes"/>), by row and then by
    /// column (FS-01 §4.16). Empty for every other sheet, which may have notes all the same
    /// (<see cref="SheetDetections.Comments"/>).
    /// </summary>
    public IReadOnlyList<SheetNote> Notes { get; init; } = [];

    /// <summary>The cells whose formula calls <c>HYPERLINK</c>, in document order (§4.8).</summary>
    public IReadOnlyList<LinkFormula> LinkFormulas { get; init; } = [];
}
