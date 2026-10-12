namespace Rendlio.CliConformance.Tests;

/// <summary>
/// What rows T7 and T12 expect of a workbook carrying <c>xl/vbaProject.bin</c> — the whole of it, in
/// one place, because CONFORMANCE.md OPEN-A says this is the expectation that moves.
/// </summary>
/// <remarks>
/// <para>OPEN-A, verbatim: "FS-16 §13 (<c>play-xlsm-with-vba</c>) expects the VBA feature as
/// <c>unsupported</c> → exit 2, but FS-09 §3 classifies a VBA project as <c>skipped</c> …
/// The stub follows FS-16's fixture expectation for now (playground is its consumer); whichever text
/// the RFC amends, row T7 and the stub change the same day." The RFC is filed — RFC-0001, work item
/// RE-236 (`docs/rfc/`) — and recommends the FS-09 side, which would make this
/// <c>ExitCode = 1</c>, <c>Status = "warnings"</c>, <c>FeatureStatus = "skipped"</c> and
/// <c>RequiredWarningCodes = ["W1010"]</c>.</para>
/// <para>So the members below are deliberately the only place either row states any of it. That is
/// the point of the type: the day the ruling lands, this file changes and the rows do not. Nothing
/// here anticipates the ruling — the values are what CONFORMANCE.md §2 states today, and a suite
/// that pre-applied a recommendation would have made the ruling by commit.</para>
/// <para><see cref="RequiredWarningCodes"/> is empty rather than absent for the same reason: the
/// FS-09 side of the conflict pairs the status with a warning (FS-01 §2.2's W1010), and
/// <c>skipped</c> alone carries no exit code, so the row needs somewhere to say "and this warning"
/// without gaining a branch on the day it does.</para>
/// </remarks>
internal static class VbaContract
{
    /// <summary>The exit code rows T7 (convert) and T12 (diagnose) expect.</summary>
    internal const int ExitCode = 2;

    /// <summary><c>result.status</c> — the FS-09 §4 ladder's value for <see cref="ExitCode"/>.</summary>
    internal const string Status = "unsupported-content";

    /// <summary>The <c>features[].status</c> of the VBA entry.</summary>
    internal const string FeatureStatus = "unsupported";

    /// <summary>
    /// The VBA entry's feature id. The registered one from <c>spec/features.yaml</c>, not an ad-hoc
    /// string: the report is a machine contract, so an unregistered id is unresolvable to a
    /// consumer. Not part of the OPEN-A conflict — both sides of it name this feature.
    /// </summary>
    internal const string FeatureId = "F-PARSE-macros";

    /// <summary>
    /// Warning codes <c>warnings[]</c> must carry alongside the VBA entry. Empty under
    /// CONFORMANCE.md as it stands: exit 2 comes from the entry's status, so no warning is required
    /// to reach it.
    /// </summary>
    internal static readonly string[] RequiredWarningCodes = [];
}
