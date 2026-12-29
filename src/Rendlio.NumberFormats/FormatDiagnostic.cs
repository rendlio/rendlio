namespace Rendlio.NumberFormats;

/// <summary>
/// The subset of FS-09's <c>FeatureStatus</c> vocabulary this module can produce (FS-02 §1),
/// spelled locally because <c>Rendlio.NumberFormats</c> is a leaf library and cannot reference
/// <c>Rendlio.Report</c> (FS-00 §4). The report adapter in the referencing project maps each
/// value 1:1 onto <c>FeatureStatus</c>.
/// </summary>
/// <remarks>
/// The omissions are deliberate, not gaps: <c>FeatureStatus.Rendered</c> and <c>.Skipped</c> have
/// no member here because a faithful rendering emits no diagnostic at all, and nothing this module
/// does is outside conversion semantics.
/// </remarks>
public enum DiagnosticStatus
{
    /// <summary>Rendered, with a documented deviation — maps to <c>FeatureStatus.Approximated</c>.</summary>
    Approximated,

    /// <summary>Detected and not rendered — maps to <c>FeatureStatus.Unsupported</c>.</summary>
    Unsupported,
}

/// <summary>
/// The subset of FS-09's <c>WarningSeverity</c> vocabulary this module can produce (FS-02 §1).
/// Severity is decided by the Warning-codes table, so it travels with the published row rather
/// than being chosen at the call site.
/// </summary>
/// <remarks>
/// <c>WarningSeverity.Error</c> has no member here because no row of FS-02's Warning-codes table
/// carries it.
/// </remarks>
public enum DiagnosticSeverity
{
    /// <summary>Informational — maps to <c>WarningSeverity.Info</c>.</summary>
    Info,

    /// <summary>A warning — maps to <c>WarningSeverity.Warn</c>.</summary>
    Warn,
}

/// <summary>
/// One decision this module made that FS-09 must publish (FS-02 §1). There is one member per
/// distinct feature a W21xx code reports against — which is why the single code W2102 has three —
/// because RENDLIO003 requires the <c>Features.*</c> reference to be at the reporting call site,
/// and a module-local table forwarding an id as a string is the indirection that rule refuses.
/// </summary>
/// <remarks>
/// <para><b>This list is the exhaustive index the report adapter looks up.</b> Each member's
/// comment states three things — its W21xx code, the <c>Features.*</c> id the adapter reports it
/// against (or "no id"), and the status that goes with it — so the adapter never derives them.
/// Five of the thirteen members carry an id and a status; the other eight carry
/// <see cref="FormatDiagnostic.Status"/> <see langword="null"/>, and for those the W21xx warning
/// <i>is</i> the report entry for that path.</para>
/// <para>The enum grows with the FS-02 front: a child landing a W21xx emitter adds the member(s)
/// its Warning-codes row needs. Every member below has its emitter; a member added ahead of one
/// says so in its own summary.</para>
/// </remarks>
public enum DiagnosticKind
{
    /// <summary>W2101 | no id | Status = null | §5 step 6 — any grammar violation; General substituted.</summary>
    InvalidFormatCode,

    /// <summary>W2102 | <c>F-NUM-cjk-era</c> | Unsupported | §4 — <c>g/gg/ggg/e/ee</c>, <c>[DBNum1..4]</c>; token dropped.</summary>
    CjkEraModifier,

    /// <summary>W2102 | <c>F-NUM-thai-calendar</c> | Unsupported | §4 — <c>B1</c>/<c>B2</c>; token dropped.</summary>
    ThaiCalendarModifier,

    /// <summary>
    /// W2102 | <c>F-NUM-lang-modifier</c> | Unsupported | §4 — a letters-only bracketed modifier
    /// §4's grammar table does not name, the <c>[ENG]</c> family included; token dropped.
    /// </summary>
    UnrecognisedBracketedModifier,

    /// <summary>
    /// W2103 | <c>F-NUM-locale</c> | Approximated | §15 rule 1 — the LCID asks for a calendar
    /// the engine does not print. §16.2's reserved-id half of W2103 is not a member of this enum, and neither is any
    /// of W2112: both fire upstream of <c>Compile</c>, in FS-01 §6.3's id → code resolution, where
    /// no <c>CompiledFormat</c> exists to carry a kind. The two holes the shared
    /// template prints are filled from this path's own facts — see
    /// <c>FormatSectionScanner.ScanVariant</c>.
    /// </summary>
    LocaleHighBitsStripped,

    /// <summary>W2104 | no id | Status = null | §15 rule 3 — LCID outside the snapshot; engine culture used.</summary>
    UnknownLocaleId,

    /// <summary>
    /// W2105 | no id | Status = null | §6 step 1.4 — every section conditional and none matched;
    /// cell hashed. Emitted per occurrence by <see cref="INumberFormatEngine.Format"/>, because the
    /// value is what decides it (§5's carrier table).
    /// </summary>
    NoConditionalSectionMatched,

    /// <summary>
    /// W2106 | no id | Status = null | §10.1 / §10.5 — negative serial under the 1900 date system;
    /// cell hashed.
    /// </summary>
    NegativeDateUnder1900,

    /// <summary>W2107 | no id | Status = null | §4 (<c>s.0</c> row) — subsecond precision clamped to 3 digits.</summary>
    SubSecondPrecisionClamped,

    /// <summary>W2108 | no id | Status = null | §4 (<c>*x</c> row) — of several fill tokens the last one counts.</summary>
    ExtraFillTokenIgnored,

    /// <summary>W2109 | no id | Status = null | §4 Hostile limits — code longer than 255 UTF-16 units.</summary>
    FormatCodeTooLong,

    /// <summary>
    /// W2110 | <c>F-NUM-locale</c> | Approximated | §15 rule 2 — <c>[$-F800]</c>/<c>[$-F400]</c>
    /// expanded to an <c>en-US</c> machine's pattern, when no regional profile brings its own, and
    /// the published wording declares no hole, so this kind carries no message argument.
    /// </summary>
    SystemFormatExpanded,

    /// <summary>
    /// W2111 | no id | Status = null | §10.1 rule 6 — a serial FS-01 §4.4 maps to
    /// <c>InvalidDate</c> and rule 1 does not word: past the 9999-12-31 bound in either system.
    /// Cell hashed. A negative serial under 1904 is <b>not</b> one of these since rule 7
    /// measured it — it renders, signed.
    /// </summary>
    DateSerialOutOfRange,
}

/// <summary>
/// One report entry, as plain data (FS-02 §1). The module records; the caller — FS-03 layout /
/// <c>Rendlio.Engine</c>, which does reference <c>Rendlio.Report</c> — maps each diagnostic onto
/// <c>ReportBuilder.Warn(code, severity, messageArgs, location)</c> and, when
/// <paramref name="Status"/> is non-null, <c>ReportBuilder.Add(featureId, status, location)</c>.
/// </summary>
/// <remarks>
/// <para><b>The location is the caller's to build, and its spelling is pinned here so every caller
/// renders the same string.</b> A compile-time diagnostic belongs to a format code, not to a cell:
/// report it at <c>ReportLocation.ForObject(null, "numFmt:&lt;code&gt;")</c> with the code
/// truncated to <see cref="NumberFormatLimits.DiagnosticCodeExcerptLength"/> UTF-16 units. A
/// per-occurrence diagnostic (<see cref="FormatResult.Diagnostics"/>) carries the cell's own
/// location instead.</para>
/// <para><b>How often to report.</b> <see cref="CompiledFormat.Diagnostics"/> is a deterministic
/// function of the compile cache key, so the caller holds a per-conversion set of already-reported
/// keys and reports a compiled format's diagnostics exactly once per distinct key: a cache hit
/// re-reports nothing, and a cache eviction followed by a recompile re-reports nothing either
/// (§5 "Caching vs diagnostics").</para>
/// <para><b>Arguments travel unformatted.</b> <paramref name="MessageArgs"/> holds each template
/// hole's <i>value</i>, not a string this module rendered — W2104's <c>{lcid}</c> is the
/// <see cref="int"/>, W2105's <c>{value}</c> the <see cref="double"/>. The report's message table
/// formats under the invariant culture on purpose, and a pre-stringified argument silently
/// disables the format specifiers the table publishes: <see cref="string"/> is not
/// <see cref="IFormattable"/>, so <c>0x{lcid:X4}</c> would print <c>0x409</c> rather than
/// <c>0x0409</c> (§1 consequence 3).</para>
/// </remarks>
/// <param name="Kind">What was decided; maps to at most one feature id.</param>
/// <param name="Code">The W21xx code from <see cref="NumberFormatWarnings"/>.</param>
/// <param name="Status">
/// The feature status to record, or <see langword="null"/> for a warning-only path with no feature
/// status. Which it is, is pinned per <see cref="DiagnosticKind"/> member.
/// </param>
/// <param name="MessageArgs">
/// Template hole values, in the order the published template prints them, unformatted.
/// </param>
public sealed record FormatDiagnostic(
    DiagnosticKind Kind,
    string Code,
    DiagnosticStatus? Status,
    IReadOnlyList<object?> MessageArgs);
