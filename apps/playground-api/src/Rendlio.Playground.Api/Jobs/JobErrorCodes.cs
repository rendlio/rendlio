namespace Rendlio.Playground.Api.Jobs;

/// <summary>
/// The closed set of codes a <c>failed</c> job answers with (FS-16 §3.2), and the sentence each one
/// carries.
/// </summary>
/// <remarks>
/// <para>Four codes, exactly: <c>invalid_input</c>, <c>resource_limit</c>, <c>timeout</c>,
/// <c>internal_error</c>. Clients switch on them and B1 mocks them from the FS text (FS-17 Open
/// decision 1), so a fifth code — or a renamed one — is an FS-16 §3.2 change and therefore an RFC,
/// never something this API invents because a worker sent it.</para>
/// <para><b>The message is ours, never the worker's.</b> The job record names a code; this class
/// turns it into a fixed sentence. Passing a worker-authored string through would put text derived
/// from a caller's workbook — a sheet name in a parser message, a path in an I/O error — on
/// <c>api.rendlio.com</c>, and this lane returns nothing content-derived in a body or in a log.</para>
/// </remarks>
internal static class JobErrorCodes
{
    /// <summary>The upload was not something the pipeline could read.</summary>
    internal const string InvalidInput = "invalid_input";

    /// <summary>The job exceeded one of the playground's limits (FS-16 §4).</summary>
    internal const string ResourceLimit = "resource_limit";

    /// <summary>The job ran past its deadline and was stopped.</summary>
    internal const string Timeout = "timeout";

    /// <summary>Anything else — including a code this API does not publish.</summary>
    internal const string InternalError = "internal_error";

    /// <summary>The four codes, in the order FS-16 §3.2 lists them.</summary>
    internal static readonly string[] All = [InvalidInput, ResourceLimit, Timeout, InternalError];

    /// <summary>
    /// Projects a job record's failure code onto the published set: a code outside it, or a
    /// <c>failed</c> record with no code at all, becomes <see cref="InternalError"/>.
    /// </summary>
    /// <param name="code">The code the record carries, if any.</param>
    /// <returns>One of <see cref="All"/>.</returns>
    /// <remarks>
    /// Not an exception, deliberately, and this is the one place a value is projected rather than
    /// refused. The record is self-consistent — the job failed, and that is the fact the caller
    /// needs — so refusing it would replace a true <c>failed</c> with a 500 the caller can do even
    /// less with. <c>internal_error</c> is also accurate: a worker writing a code this API does not
    /// publish is an internal fault. It is logged where it happens, so the drift is visible to an
    /// operator rather than only to a caller.
    /// </remarks>
    internal static string Project(string? code) =>
        Array.IndexOf(All, code) >= 0 ? code! : InternalError;

    /// <summary>The caller-facing sentence for a code. Carries nothing about the request.</summary>
    /// <param name="code">One of <see cref="All"/>.</param>
    /// <returns>The sentence.</returns>
    internal static string Message(string code) => code switch
    {
        InvalidInput => "The upload was not a workbook this service could read.",
        ResourceLimit => "The job exceeded a playground limit.",
        Timeout => "The job ran for too long and was stopped.",
        _ => "The job failed.",
    };
}
