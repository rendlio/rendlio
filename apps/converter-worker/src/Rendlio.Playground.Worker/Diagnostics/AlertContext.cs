namespace Rendlio.Playground.Worker.Diagnostics;

/// <summary>
/// The keys an <see cref="IOpsAlerter"/> context carries.
/// </summary>
/// <remarks>
/// <para>Spelled once, because an alert's context is what an operator greps and two spellings of
/// <c>exitCode</c> would be two alerts. They were metric dimension names until B2-14, when FS-16 §9
/// fixed the metric label sets and <c>mode</c> stopped being one of them — an alert is not a metric,
/// so what §9 removed from the counter it did not remove from here.</para>
/// <para><b>Facts about the job, never about its content.</b> The job id, the mode, the exit code,
/// an exception's type. Not the blob path, not the workbook, not the email, and never the child's
/// stderr — FS-10 §6 puts sheet and chart names there.</para>
/// </remarks>
internal static class AlertContext
{
    /// <summary>The job the alert is about.</summary>
    internal const string JobId = "jobId";

    /// <summary><c>convert</c> or <c>diagnose</c>.</summary>
    internal const string Mode = "mode";

    /// <summary>The CLI's exit code.</summary>
    internal const string ExitCode = "exitCode";

    /// <summary>An exception's type name — never its message.</summary>
    internal const string Failure = "failure";
}
