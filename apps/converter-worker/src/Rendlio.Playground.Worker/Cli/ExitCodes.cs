namespace Rendlio.Playground.Worker.Cli;

/// <summary>
/// The FS-10 §4 exit-code table, which is normative and frozen (FS-10 §9).
/// </summary>
/// <remarks>
/// Named constants rather than literals at the mapping site, because "4" appears in FS-16 §5 step 4
/// under two different outcomes and the discriminator between them is a warning code, not the number.
/// A reader of <see cref="Jobs.JobOutcome.FromCli"/> should be able to see which row of FS-10 §4 each
/// branch is.
/// </remarks>
internal static class ExitCodes
{
    /// <summary>0 — clean: no warnings, nothing approximated or unsupported.</summary>
    internal const int Clean = 0;

    /// <summary>1 — rendered with warnings. Output written; the report carries the detail.</summary>
    internal const int Warnings = 1;

    /// <summary>2 — unsupported content. Output written; the report lists <c>unsupported</c> entries.</summary>
    internal const int UnsupportedContent = 2;

    /// <summary>3 — invalid input or invalid usage. No output.</summary>
    internal const int InvalidInput = 3;

    /// <summary>4 — resource limit. Partial outputs deleted; the message names the limit.</summary>
    internal const int ResourceLimit = 4;

    /// <summary>5 — internal error. A bug; never silently swallowed.</summary>
    internal const int InternalError = 5;

    /// <summary>
    /// The FS-12 §5 wall-clock-timeout warning, and the whole of the FS-16 §5 step 4 discriminator
    /// between <c>failed/timeout</c> and <c>failed/resource_limit</c>.
    /// </summary>
    /// <remarks>
    /// Both outcomes are exit 4 with <c>result.status: "resource-limit"</c>, so the exit code alone
    /// cannot tell them apart; the report's <c>warnings[]</c> carries <c>W8109</c> when the limit was
    /// the clock and (for example) <c>W8110</c> when it was memory. CONFORMANCE.md row T9 exists to
    /// hold the CLI to producing it.
    /// </remarks>
    internal const string TimeoutWarningCode = "W8109";

    /// <summary>
    /// Whether the run produced a document and a report, i.e. FS-10 §4's "exit &lt;= 2" scripting
    /// contract — which is exactly FS-16 §5 step 4's "0/1/2 → proceed as <c>done</c>".
    /// </summary>
    /// <param name="exitCode">The child's exit code.</param>
    /// <returns><see langword="true"/> for 0, 1 and 2.</returns>
    internal static bool IsSuccess(int exitCode) => exitCode is >= Clean and <= UnsupportedContent;
}
