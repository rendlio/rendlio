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
/// <para>Only the two M1 codes are registered. W6100–W6109 are strict-v1's (FS-11 §3), and a
/// template registered before its emitter exists is a promise the engine cannot keep — the table
/// would accept a call no code makes and the CI cross-check could not tell an unused row from a
/// missing one. They land with the M4 front.</para>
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

    /// <summary>The FS-11 warning-code table, verbatim (FS-11 "Warning codes").</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
    [
        new(
            MissingCachedResult,
            "Sheet '{0}': {1} formula cell(s) have no cached result and were rendered empty"),
        new(
            ValuesMayBeStale,
            "Workbook requests full recalculation on load or has an inconsistent calc chain; "
                + "cached values may be stale"),
    ]);
}
