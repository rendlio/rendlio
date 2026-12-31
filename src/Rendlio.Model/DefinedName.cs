namespace Rendlio.Model;

/// <summary>
/// Which of FS-01 §4.6's three <c>area</c> productions a reference was written as. The area is
/// always carried as a full <see cref="CellRange"/>, so the kind is what remains of the spelling
/// — and it is load-bearing: §4.6's <c>Print_Titles</c> rule is stated in terms of "one row range
/// and one column range", a distinction a rectangle alone cannot make.
/// </summary>
public enum NameAreaKind
{
    /// <summary>A cell or rectangle: <c>$A$1</c> or <c>$A$1:$B$5</c>.</summary>
    Rectangle,

    /// <summary>A row range: <c>$1:$3</c>. Spans every column.</summary>
    RowRange,

    /// <summary>A column range: <c>$A:$C</c>. Spans every row.</summary>
    ColumnRange,
}

/// <summary>
/// One <c>ref</c> of a defined name's reference union (FS-01 §4.6): a sheet name and an area on
/// it.
/// </summary>
/// <param name="Sheet">
/// The sheet the reference names, with the <c>'…'</c> quoting removed and <c>''</c> unescaped to a
/// single apostrophe. Never matched against the workbook here — resolution belongs to the module
/// that consumes the name.
/// </param>
/// <param name="Kind">Which of §4.6's three area productions was written.</param>
/// <param name="Range">
/// The area as a rectangle. A row range spans columns 1 to <see cref="CellRef.MaxColumn"/>, a
/// column range spans rows 1 to <see cref="CellRef.MaxRow"/> — which is also the clamp FS-03 §4.1
/// asks for, applied once here rather than at each consumer. Corners are ordered, so
/// <see cref="CellRange.From"/> is always the top-left.
/// </param>
public sealed record NameArea(string Sheet, NameAreaKind Kind, CellRange Range);

/// <summary>
/// One <c>definedNames/definedName</c> entry (FS-01 §4.6). Every name in the workbook is
/// recorded, including the ones whose text is not a literal reference union — those are reported
/// (W1023) and carry no <see cref="Areas"/>, rather than being dropped from the model.
/// </summary>
/// <param name="Name">
/// <c>@name</c> verbatim, including the <c>_xlnm.</c> prefix on the built-ins.
/// </param>
/// <param name="LocalSheetId">
/// <c>@localSheetId</c> — the 0-based index of the sheet the name is scoped to, matching
/// <see cref="Sheet.Index"/>, or <see langword="null"/> for a workbook-scoped name. Recorded as
/// written: an index past the end of the sheet list scopes the name to no sheet, which is what a
/// consumer matching on <see cref="Sheet.Index"/> already concludes.
/// </param>
/// <param name="Text">
/// The element's text content verbatim — the reference union as the producer wrote it. Retained
/// even when it parsed, because it is the only thing a report can quote (W1023) and the only
/// record of a name Rendlio does not otherwise use.
/// </param>
/// <param name="Areas">
/// The parsed reference union, in the order written, or empty when <see cref="Text"/> did not
/// match §4.6's grammar. A sheet's print area that is a formula has the areas the formula gives.
/// </param>
public sealed record DefinedName(
    string Name,
    int? LocalSheetId,
    string Text,
    IReadOnlyList<NameArea> Areas)
{
    /// <summary>The built-in name carrying a sheet's print area (§4.6, FS-03 §4.1).</summary>
    public const string PrintArea = "_xlnm.Print_Area";

    /// <summary>The built-in name carrying a sheet's repeated title rows/columns (§4.6, FS-03 §6.1).</summary>
    public const string PrintTitles = "_xlnm.Print_Titles";

    /// <summary>
    /// The built-in name an autofilter leaves behind. §4.6: recorded and ignored — it describes a
    /// screen-only feature, and filter arrows never print.
    /// </summary>
    public const string FilterDatabase = "_xlnm._FilterDatabase";

    /// <summary>
    /// Whether <see cref="Text"/> matched §4.6's grammar. False for a constant, a formula, a 3-D
    /// or external reference, or an address outside the sheet's addressable range — every one of
    /// which is W1023 and ignored for print.
    /// </summary>
    public bool IsReferenceUnion => Areas.Count > 0;
}
