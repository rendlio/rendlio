namespace Rendlio.Report;

/// <summary>
/// What Rendlio did with one occurrence of a feature (FS-09 §3). The four values are the
/// whole honesty vocabulary: anything the engine touches ends up as exactly one of them.
/// </summary>
public enum FeatureStatus
{
    /// <summary>Faithful per the FS rule for this feature.</summary>
    Rendered,

    /// <summary>Rendered, but a documented deviation applies — the detail says which.</summary>
    Approximated,

    /// <summary>Present in the file, not rendered; the space it would occupy follows the FS rule.</summary>
    Unsupported,

    /// <summary>Present but intentionally outside conversion semantics — not a fidelity gap.</summary>
    Skipped,
}

/// <summary>Which command produced the report (FS-09 §2).</summary>
public enum ReportMode
{
    /// <summary>A conversion: documents are written and only deviations are listed.</summary>
    Convert,

    /// <summary>Structure-only inspection: no documents, no cell contents, all statuses listed.</summary>
    Diagnose,
}

/// <summary>The run's overall verdict (FS-09 §4). Order matches the ladder, worst last.</summary>
public enum ReportStatus
{
    /// <summary>Nothing to report.</summary>
    Success,

    /// <summary>At least one warning or one approximated feature.</summary>
    Warnings,

    /// <summary>At least one unsupported feature occurrence.</summary>
    UnsupportedContent,

    /// <summary>Not a workbook, encrypted, or corrupt beyond recovery.</summary>
    InvalidInput,

    /// <summary>A resource limit was hit; outputs are deleted.</summary>
    ResourceLimit,

    /// <summary>An internal bug.</summary>
    Error,
}

/// <summary>
/// A failure the pipeline reports out of band, outranking every content-derived status
/// (FS-09 §4, FS-00 §10). Content is never an error; these are.
/// </summary>
public enum TerminalCondition
{
    /// <summary>The run completed; the status comes from the content.</summary>
    None,

    /// <summary>Invalid input — not a workbook, encrypted, corrupt beyond recovery.</summary>
    InvalidInput,

    /// <summary>A resource limit was hit.</summary>
    ResourceLimit,

    /// <summary>An internal bug.</summary>
    InternalError,
}

/// <summary>Warning severity (FS-09 §2). Ascending, so descending sort puts errors first.</summary>
public enum WarningSeverity
{
    /// <summary>Informational: no fidelity impact.</summary>
    Info,

    /// <summary>The user should check something.</summary>
    Warn,

    /// <summary>A failure severe enough to change the run's outcome.</summary>
    Error,
}

/// <summary>Why a requested font was not used (FS-09 §2).</summary>
public enum FontSubstitutionReason
{
    /// <summary>A metric-compatible substitute was used (widths preserved).</summary>
    MetricSubstitute,

    /// <summary>A general fallback was used; metrics may differ.</summary>
    Fallback,

    /// <summary>The workbook's default font was missing and had to be replaced.</summary>
    MissingDefault,
}

/// <summary>Recalculation mode in force for the run (FS-09 §2, FS-11).</summary>
public enum RecalcMode
{
    /// <summary>Cached values only — no formula evaluation.</summary>
    Off,

    /// <summary>Every formula was calculated, or the run was to calculate every one and refused.</summary>
    StrictV1,

    /// <summary>
    /// The option's default: a workbook whose formulas have no saved results is calculated, and any other
    /// prints the saved ones. A report says which of the two it was and never this.
    /// </summary>
    Auto,
}

/// <summary>
/// The wire spellings of the report enums. Written out by hand rather than derived from a
/// naming policy: these tokens are a published schema, so they must not move when a
/// framework naming convention changes.
/// </summary>
public static class ReportEnumNames
{
    /// <summary>Schema token for a feature status.</summary>
    /// <param name="status">The status to spell.</param>
    /// <returns>The schema token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a declared status.</exception>
    public static string ToToken(this FeatureStatus status) => status switch
    {
        FeatureStatus.Rendered => "rendered",
        FeatureStatus.Approximated => "approximated",
        FeatureStatus.Unsupported => "unsupported",
        FeatureStatus.Skipped => "skipped",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>Schema token for a report mode.</summary>
    /// <param name="mode">The mode to spell.</param>
    /// <returns>The schema token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a declared mode.</exception>
    public static string ToToken(this ReportMode mode) => mode switch
    {
        ReportMode.Convert => "convert",
        ReportMode.Diagnose => "diagnose",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };

    /// <summary>Schema token for a result status.</summary>
    /// <param name="status">The status to spell.</param>
    /// <returns>The schema token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a declared status.</exception>
    public static string ToToken(this ReportStatus status) => status switch
    {
        ReportStatus.Success => "success",
        ReportStatus.Warnings => "warnings",
        ReportStatus.UnsupportedContent => "unsupported-content",
        ReportStatus.InvalidInput => "invalid-input",
        ReportStatus.ResourceLimit => "resource-limit",
        ReportStatus.Error => "error",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>Schema token for a warning severity.</summary>
    /// <param name="severity">The severity to spell.</param>
    /// <returns>The schema token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a declared severity.</exception>
    public static string ToToken(this WarningSeverity severity) => severity switch
    {
        WarningSeverity.Info => "info",
        WarningSeverity.Warn => "warn",
        WarningSeverity.Error => "error",
        _ => throw new ArgumentOutOfRangeException(nameof(severity), severity, null),
    };

    /// <summary>Schema token for a font-substitution reason.</summary>
    /// <param name="reason">The reason to spell.</param>
    /// <returns>The schema token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a declared reason.</exception>
    public static string ToToken(this FontSubstitutionReason reason) => reason switch
    {
        FontSubstitutionReason.MetricSubstitute => "metric-substitute",
        FontSubstitutionReason.Fallback => "fallback",
        FontSubstitutionReason.MissingDefault => "missing-default",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };

    /// <summary>Schema token for a recalculation mode.</summary>
    /// <param name="mode">The mode to spell.</param>
    /// <returns>The schema token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a declared mode.</exception>
    public static string ToToken(this RecalcMode mode) => mode switch
    {
        RecalcMode.Off => "off",
        RecalcMode.StrictV1 => "strict-v1",
        RecalcMode.Auto => "auto",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };
}
