namespace Rendlio.NumberFormats;

/// <summary>
/// Which of FS-01 §4.3's five value kinds a cell carries (FS-02 §1, §2). The kind decides which
/// half of the engine runs: <see cref="Number"/> and <see cref="Text"/> go through the format
/// code, <see cref="Boolean"/>, <see cref="Error"/> and <see cref="Blank"/> bypass it (§13).
/// </summary>
public enum CellValueKind
{
    /// <summary>No <c>&lt;v&gt;</c>: empty output, class <see cref="ValueClass.Blank"/> (§2).</summary>
    Blank,

    /// <summary>A number — <c>c/@t</c> absent or <c>n</c>. Dates are numbers plus a date section (§2).</summary>
    Number,

    /// <summary>Text — <c>c/@t</c> of <c>s</c>, <c>str</c> or <c>inlineStr</c> (§12).</summary>
    Text,

    /// <summary>A boolean — <c>c/@t="b"</c>. Renders <c>TRUE</c>/<c>FALSE</c>, format ignored (§13).</summary>
    Boolean,

    /// <summary>An error literal — <c>c/@t="e"</c>. Renders the literal, format ignored (§13).</summary>
    Error,
}

/// <summary>
/// The error literals a cell can carry — FS-01 §4.3's canonical fifteen, spelled here because
/// <c>Rendlio.NumberFormats</c> is a leaf library and cannot name <c>Rendlio.Model.CellError</c>
/// (FS-00 §4). The two enums are value-for-value the same list, in the same order.
/// </summary>
/// <remarks>
/// Fourteen literals are spelled in the file format; <see cref="Unknown"/> is the fifteenth, for a
/// literal outside the set. FS-02 §13 renders it as the source text FS-01 preserved (W1018) rather
/// than discarding it, which is why <see cref="CellValue.Text"/> is meaningful on an error value.
/// </remarks>
public enum ExcelError
{
    /// <summary><c>#NULL!</c></summary>
    Null,

    /// <summary><c>#DIV/0!</c></summary>
    Div0,

    /// <summary><c>#VALUE!</c></summary>
    Value,

    /// <summary><c>#REF!</c></summary>
    Ref,

    /// <summary><c>#NAME?</c></summary>
    Name,

    /// <summary><c>#NUM!</c></summary>
    Num,

    /// <summary><c>#N/A</c></summary>
    NA,

    /// <summary><c>#GETTING_DATA</c></summary>
    GettingData,

    /// <summary><c>#SPILL!</c></summary>
    Spill,

    /// <summary><c>#CALC!</c></summary>
    Calc,

    /// <summary><c>#FIELD!</c></summary>
    Field,

    /// <summary><c>#CONNECT!</c></summary>
    Connect,

    /// <summary><c>#BLOCKED!</c></summary>
    Blocked,

    /// <summary><c>#PYTHON!</c></summary>
    Python,

    /// <summary>A literal FS-01 §4.3's table does not name; rendered as its own text (§13).</summary>
    Unknown,
}

/// <summary>
/// A cell's cached value as the format engine takes it (FS-02 §1). One flat value rather than a
/// closed hierarchy: the engine is called once per rendered cell occurrence, so the shape that
/// crosses the boundary is a struct passed by <see langword="in"/>.
/// </summary>
/// <param name="Kind">Which of the five kinds is live; the other members are then unused.</param>
/// <param name="Number">The numeric value when <paramref name="Kind"/> is <see cref="CellValueKind.Number"/>.</param>
/// <param name="Text">
/// The text when <paramref name="Kind"/> is <see cref="CellValueKind.Text"/>, and the preserved
/// source literal when <paramref name="Kind"/> is <see cref="CellValueKind.Error"/> with
/// <see cref="ExcelError.Unknown"/> (§13). Null otherwise.
/// </param>
/// <param name="Error">Which error when <paramref name="Kind"/> is <see cref="CellValueKind.Error"/>.</param>
/// <param name="Boolean">The value when <paramref name="Kind"/> is <see cref="CellValueKind.Boolean"/>.</param>
public readonly record struct CellValue(
    CellValueKind Kind,
    double Number,
    string? Text,
    ExcelError Error,
    bool Boolean)
{
    /// <summary>A blank cell (§2): empty output, class <see cref="ValueClass.Blank"/>.</summary>
    public static CellValue Blank => default;

    /// <summary>A numeric cell.</summary>
    /// <param name="number">The cached value, parsed in the invariant culture by FS-01.</param>
    /// <returns>The value.</returns>
    public static CellValue ForNumber(double number) =>
        new(CellValueKind.Number, number, null, ExcelError.Null, false);

    /// <summary>A text cell.</summary>
    /// <param name="text">
    /// The concatenated text. A rich-text string (FS-01) reaches this module as its characters and
    /// nothing more: §12 rule 3 makes that concatenation the <c>@</c> substitution, and keeping the
    /// runs, re-applying them and demoting them to the cell font when literals surround the <c>@</c>
    /// are FS-01's and layout's — no <see cref="FormatResult"/> describes a run.
    /// </param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static CellValue ForText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new(CellValueKind.Text, 0, text, ExcelError.Null, false);
    }

    /// <summary>A boolean cell.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The value.</returns>
    public static CellValue ForBoolean(bool value) =>
        new(CellValueKind.Boolean, 0, null, ExcelError.Null, value);

    /// <summary>An error cell.</summary>
    /// <param name="error">Which error.</param>
    /// <param name="text">
    /// The source literal, required for <see cref="ExcelError.Unknown"/> because §13 renders that
    /// kind as its own text; ignored for the fourteen named literals.
    /// </param>
    /// <returns>The value.</returns>
    public static CellValue ForError(ExcelError error, string? text = null) =>
        new(CellValueKind.Error, 0, text, error, false);
}

/// <summary>
/// What a formatted cell counts as for alignment and hash-filling (FS-02 §1, §17). Under general
/// horizontal alignment layout aligns Number and Date right, Text left, Boolean and Error centre,
/// and gives Blank no content.
/// </summary>
/// <remarks>
/// A number is class <see cref="Date"/> exactly when the applied section is a date or elapsed
/// section (§2) — the storage type never decides it.
/// </remarks>
public enum ValueClass
{
    /// <summary>A number through a numeric, fraction, scientific, General or literal-only section.</summary>
    Number,

    /// <summary>A number through a date or elapsed section (§10).</summary>
    Date,

    /// <summary>Text, or a number routed through a text section (§12 rule 4).</summary>
    Text,

    /// <summary>A boolean (§13).</summary>
    Boolean,

    /// <summary>An error literal (§13).</summary>
    Error,

    /// <summary>A blank cell (§2).</summary>
    Blank,
}
