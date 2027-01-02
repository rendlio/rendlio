using Rendlio.Report;

namespace Rendlio.Recalc;

/// <summary>
/// The FS-11 warning table: the W6xxx range, with the wording FS-11 publishes for it. FS-00 §8
/// gives FS-11 the whole range; FS-01 owns W1xxx/W2xxx and FS-12 the W8xxx guards.
/// </summary>
/// <remarks>
/// <para>Registered exactly once. <see cref="WarningMessageTable.Create"/> throws on a duplicate
/// code and <see cref="WarningMessageTable.Combine"/> throws rather than picking a winner, so a
/// second table carrying any of these rows would be a hard failure at composition. That is also
/// why FS-01's parse never mints a W1xxx twin for a missing cached value: FS-01 §4.5 rule 3 hands
/// the reporting to FS-11 §2.2 by code, and the code lives here.</para>
/// <para>Templates are the FS text verbatim. The only mechanical change is the placeholder
/// spelling: FS-11 writes named holes (<c>{sheet}</c>, <c>{n}</c>) and
/// <see cref="WarningMessageTable.Format"/> is <see cref="string.Format(IFormatProvider, string, object?[])"/>,
/// so they become positional in FS order.</para>
/// </remarks>
public static class RecalcWarnings
{
    /// <summary>
    /// A sheet holds formula cells with no cached result; they rendered empty (FS-11 §2.2).
    /// Emitted once per affected sheet, with the sheet's count in the message — the per-cell
    /// locations live in the <c>F-REC-missing-cache</c> occurrence list, not in the warnings
    /// array.
    /// </summary>
    public const string MissingCachedResult = "W6001";

    /// <summary>
    /// The workbook asks for a full recalculation on load, or its calc chain disagrees with the
    /// sheets (FS-11 §2.3). Informational, once per workbook: it changes no rendering, no status
    /// and no exit code.
    /// </summary>
    public const string ValuesMayBeStale = "W6002";

    /// <summary>W6100: a function, a form of its arguments or a value that is not known to be Excel's (FS-11 §3.3).</summary>
    public const string NotCalculatedAsExcel = "W6100";

    /// <summary>W6101: formulas that read another workbook.</summary>
    public const string AnotherWorkbookRead = "W6101";

    /// <summary>W6102: a formula that reads its own result.</summary>
    public const string CircularFormulas = "W6102";

    /// <summary>W6103: a data table, or an array formula that is not calculated.</summary>
    public const string ArrayNotCalculated = "W6103";

    /// <summary>W6104: a sheet that is not there, or a name or a table that cannot be read.</summary>
    public const string NameNotRead = "W6104";

    /// <summary>W6105: formulas the engine's parser rejects.</summary>
    public const string FormulaNotRead = "W6105";

    /// <summary>W6106: every formula was calculated.</summary>
    public const string FormulasCalculated = "W6106";

    /// <summary>W6107: there is no engine, or it failed.</summary>
    public const string EngineUnavailable = "W6107";

    /// <summary>W6109: formulas past the maxima of the file format.</summary>
    public const string FormulaTooLarge = "W6109";

    /// <summary>The FS-11 warning-code table, verbatim (FS-11 "Warning codes").</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        new(
            NotCalculatedAsExcel,
            "Formulas not calculated: {0}, in {1} formula(s)"),
        new(
            AnotherWorkbookRead,
            "Formulas not calculated: {0} of them read another workbook"),
        new(
            CircularFormulas,
            "Formulas not calculated: one of them reads its own result"),
        new(
            ArrayNotCalculated,
            "Formulas not calculated: {0}"),
        new(
            NameNotRead,
            "Formulas not calculated: {0} is not in the workbook or cannot be read, in {1} formula(s)"),
        new(
            FormulaNotRead,
            "Formulas not calculated: {0} of them could not be read"),
        new(
            FormulasCalculated,
            "{0} formula cell(s) calculated, with {1} function(s)"),
        new(
            EngineUnavailable,
            "Formulas not calculated: {0}"),
        new(
            FormulaTooLarge,
            "Formulas not calculated: {0} of them pass the limits of the file format (8192 characters, 64 levels, 255 arguments)"),
        new(
            MissingCachedResult,
            "Sheet '{0}': {1} formula cell(s) have no cached result and were rendered empty"),
        new(
            ValuesMayBeStale,
            "Workbook requests full recalculation on load or has an inconsistent calc chain; "
                + "cached values may be stale"),
    ]);
}
