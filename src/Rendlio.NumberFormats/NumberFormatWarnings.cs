namespace Rendlio.NumberFormats;

/// <summary>
/// One row of FS-02's Warning-codes table, as plain data (FS-02 §1 consequence 2).
/// </summary>
/// <remarks>
/// Severity rides in the row because <c>ReportBuilder.Warn</c> takes it and FS-02's table is where
/// it is decided — a call site choosing its own severity would be a second, unversioned copy of
/// that column.
/// </remarks>
/// <param name="Code">The W21xx code.</param>
/// <param name="Severity">The severity FS-02's table assigns the row.</param>
/// <param name="Template">
/// The message template as a composite format string. See
/// <see cref="NumberFormatWarnings.Rows"/> for the one mechanical change made to the FS wording.
/// </param>
public sealed record NumberFormatWarning(string Code, DiagnosticSeverity Severity, string Template);

/// <summary>
/// The FS-02 warning table: every code the module owns, with the wording FS-02 publishes for it.
/// FS-02 owns sub-range <b>W2100–W2199</b> of the W2xxx styles/number-format range (FS-00 §8).
/// </summary>
/// <remarks>
/// <para><b>Why this is data and not a <c>WarningMessageTable</c>.</b> FS-09 §6 requires a
/// code → template table whose wording lives beside the owning module's code table.
/// <c>WarningMessageDefinition</c>/<c>WarningMessageTable</c> are <c>Rendlio.Report</c> types and
/// <c>Rendlio.NumberFormats</c> is a leaf library (FS-00 §4), so this module publishes the rows and
/// a thin adapter in the referencing project builds the table from <see cref="Rows"/> (FS-02 §1
/// consequence 2). The wording is still owned and versioned here; only the table's construction
/// moves. <c>Rendlio.Ooxml</c>'s <c>ParseWarnings</c> is the in-module form of the same table and is
/// not a counter-example — that project references <c>Rendlio.Report</c> and is not a leaf.</para>
/// <para><b>Registered exactly once, and complete.</b> <see cref="Rows"/> carries every row of
/// FS-02's table — the ten the module landed with, plus <see cref="DateSerialOutOfRange"/>, which
/// §10.1's dates child added to the FS together with the emitter that raises it — so a child in the
/// FS-02 front <em>emits</em> these codes and never re-publishes them. The "registered exactly once" invariant belongs to the
/// adapter: <c>WarningMessageTable.Create</c> throws on a duplicate code and <c>Combine</c> throws
/// rather than picking a winner, so a second FS-02 table carrying any of these rows is a hard
/// failure at composition.</para>
/// <para><b>The one rewrite of the FS text.</b> FS-02 writes named holes (<c>{code}</c>,
/// <c>{reason}</c>) and <c>WarningMessageTable.Format</c> is
/// <see cref="string.Format(IFormatProvider, string, object?[])"/>, so the holes become positional
/// in FS order. Format specifiers survive the conversion — W2104's <c>0x{lcid:X4}</c> becomes
/// <c>0x{0:X4}</c> — because dropping one is the bug FS-02 §1 consequence 3 rules against.
/// Everything else is the FS text.</para>
/// <para><b><see cref="SystemFormatExpanded"/>'s either/or is brace-escaped.</b> FS-02 prints the
/// template as <c>System format [$-{{F800|F400}}] expanded to fixed pattern</c>: the doubled braces
/// are <see cref="string.Format(IFormatProvider, string, object?[])"/>'s own escape, so the row
/// declares no hole and renders as <c>System format [$-{F800|F400}] expanded to fixed pattern</c> —
/// the either/or a human reader is meant to see. The single-brace spelling was published first and
/// was not a valid composite format string at all: it threw the moment §15 rule 2 first fired it.
/// FS-02's table is where that was repaired (a maintainer decision), and this row is that table transcribed
/// verbatim, as §1 consequence 2 requires. <c>NumberFormatWarningsTests</c> now pins <em>every</em>
/// published row as formattable, so a new unescaped brace fails the build rather than reaching an
/// operator.</para>
/// <para><b>The emitter fills no hole.</b> §15 rule 2's expansion
/// (<c>FormatSectionScanner.ExpandSystemFormat</c>) raises this row with no message argument,
/// because the escaped wording declares none — the doubled braces are literal text, not a
/// placeholder.</para>
/// </remarks>
public static class NumberFormatWarnings
{
    /// <summary>Any grammar violation in §4/§5; the compiled General program is substituted.</summary>
    public const string InvalidFormatCode = "W2101";

    /// <summary>A format modifier this milestone does not support; the token is dropped (§4).</summary>
    public const string UnsupportedModifier = "W2102";

    /// <summary>
    /// A built-in <c>numFmtId</c> approximated with the code of the id it aliases (§16.2). Raised
    /// by FS-01 §6.3's id → code resolution for the reserved ids, and by §15 rule 1 for an LCID
    /// whose calendar/numeral high bits were stripped.
    /// </summary>
    /// <remarks>
    /// Independent of <see cref="BuiltInMachineComposed"/>, and not exclusive with it: a reserved
    /// id aliasing a machine-composed one owes both (§16.3).
    /// </remarks>
    public const string BuiltInApproximated = "W2103";

    /// <summary>An LCID outside the culture snapshot; the engine culture is used (§15 rule 3).</summary>
    public const string UnknownLocaleId = "W2104";

    /// <summary>Every section carries a condition and none matched; the cell is hashed (§6 step 1.4).</summary>
    public const string NoConditionalSectionMatched = "W2105";

    /// <summary>A negative date/time value under the 1900 date system; the cell is hashed (§10.1, §10.5).</summary>
    public const string NegativeDateUnder1900 = "W2106";

    /// <summary>A subsecond token longer than <c>.000</c>; precision clamped to 3 digits (§4).</summary>
    public const string SubSecondClamped = "W2107";

    /// <summary>The second and later <c>*</c> fill tokens in a section emit nothing (§4, OPEN-8).</summary>
    public const string ExtraFillIgnored = "W2108";

    /// <summary>A format code past the 255-UTF-16-unit hostile limit (§4, registered FS-12 §5).</summary>
    public const string FormatCodeTooLong = "W2109";

    /// <summary>A system format <c>[$-F800]</c>/<c>[$-F400]</c> expanded to a fixed pattern (§15 rule 2).</summary>
    public const string SystemFormatExpanded = "W2110";

    /// <summary>
    /// A date/time value past the 9999-12-31 serial bound FS-01 §4.4 stops at, in either date
    /// system; the cell is hashed (§10.1 rule 6, OPEN-19). Negative serials are not this code's:
    /// the 1900 system's are <see cref="NegativeDateUnder1900"/> and the 1904 system's render with
    /// a leading minus (§10.1 rule 7, §10.5 rule 4).
    /// </summary>
    public const string DateSerialOutOfRange = "W2111";

    /// <summary>
    /// A built-in <c>numFmtId</c> whose code Excel composes from the authoring machine's regional
    /// settings, pinned by §16 to one string because FS-00 §3 R4 forbids the engine a machine to
    /// read (§16 point 4). Raised by FS-01 §6.3's id → code resolution, once per distinct id.
    /// </summary>
    /// <remarks>
    /// <b>Info, not warn, and the severity is the decision.</b> Ids 14 and 22 are the ordinary date
    /// formats, so this fires on very nearly every real workbook — a <c>warn</c> there would drown
    /// <see cref="BuiltInApproximated"/>'s genuine substitutions in a message no reader can act on.
    /// The fidelity claim is not carried by the severity anyway: §16 records an <c>approximated</c>
    /// occurrence of <c>F-NUM-builtin</c> beside this row, and FS-10's ladder reaches exit 1 on that
    /// alone.
    /// </remarks>
    public const string BuiltInMachineComposed = "W2112";

    /// <summary>
    /// The same id as <see cref="BuiltInMachineComposed"/>, resolved the other way: the host passed
    /// a <see cref="RegionalProfile"/> and §16.3's code was <b>composed</b> from it rather than
    /// pinned (§16.4). Raised by FS-01 §6.3's id → code resolution, once per distinct id.
    /// </summary>
    /// <remarks>
    /// <para><b>A second code rather than a second wording of W2112, because it is a different
    /// verdict.</b> W2112 says one of several equally real codes was chosen for the reader and
    /// grades <c>F-NUM-builtin</c> <c>approximated</c>; this says the reader supplied the machine's
    /// own answer and nothing was approximated, so the same id grades <c>rendered</c>. A consumer
    /// filtering on a code has to be able to tell those apart, and one code carrying both verdicts
    /// could not be filtered on at all.</para>
    /// <para><b>Info, and it stays said.</b> It is not a deviation, so nothing turns on it — but an
    /// id that composes from a profile is an id whose printed string depends on a value the command
    /// line supplied, and a report that went silent the moment the answer was supplied would leave
    /// no record of <em>which</em> answer. That is the same reason W2112 exists.</para>
    /// </remarks>
    public const string BuiltInProfileComposed = "W2113";

    /// <summary>
    /// FS-02's Warning-codes table, in FS order. The referencing project's adapter turns these into
    /// the report's own <c>WarningMessageTable</c>; see the remarks on this type.
    /// </summary>
    public static IReadOnlyList<NumberFormatWarning> Rows { get; } =
    [
        new(InvalidFormatCode, DiagnosticSeverity.Warn, "Invalid number format code '{0}': {1}; General used"),
        new(UnsupportedModifier, DiagnosticSeverity.Warn, "Format modifier '{0}' not supported; token ignored"),
        new(BuiltInApproximated, DiagnosticSeverity.Warn, "Built-in numFmtId {0} approximated with '{1}'"),
        new(UnknownLocaleId, DiagnosticSeverity.Info, "Unknown locale id 0x{0:X4}; engine culture '{1}' used"),
        new(
            NoConditionalSectionMatched,
            DiagnosticSeverity.Warn,
            "Value {0} matched no conditional section in '{1}'; cell hashed"),
        new(
            NegativeDateUnder1900,
            DiagnosticSeverity.Warn,
            "Negative date/time value under 1900 date system; cell hashed"),
        new(SubSecondClamped, DiagnosticSeverity.Info, "Fractional-second precision clamped to 3 digits"),
        new(ExtraFillIgnored, DiagnosticSeverity.Info, "Additional '*' fill tokens ignored (one per section)"),
        new(
            FormatCodeTooLong,
            DiagnosticSeverity.Warn,
            "Format code longer than 255 UTF-16 units rejected; General used"),
        new(SystemFormatExpanded, DiagnosticSeverity.Info, "System format [$-{{F800|F400}}] expanded to fixed pattern"),
        new(
            DateSerialOutOfRange,
            DiagnosticSeverity.Warn,
            "Date/time value {0} is outside the renderable serial range for the workbook date system; cell hashed"),
        new(
            BuiltInMachineComposed,
            DiagnosticSeverity.Info,
            "Built-in numFmtId {0} has no single code; pinned to '{1}'"),
        new(
            BuiltInProfileComposed,
            DiagnosticSeverity.Info,
            "Built-in numFmtId {0} composed from regional profile '{1}' as '{2}'"),
    ];
}
