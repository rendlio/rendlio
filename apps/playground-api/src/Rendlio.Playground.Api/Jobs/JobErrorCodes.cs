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
    /// The longest a worker's own code may be before <see cref="DescribeDrift"/> stops repeating it.
    /// A code is a short token; anything longer is a sentence, and a sentence is where content gets
    /// in.
    /// </summary>
    internal const int MaxLoggableLength = 40;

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
    /// publish is an internal fault. Because it IS a fault, the projection is not silent:
    /// <see cref="DescribeDrift"/> renders what was rewritten and <see cref="JobStatusResolver"/>
    /// logs it, so a worker that starts emitting a fifth code reaches an operator and not only a
    /// caller. Without that half, every failure would quietly become <c>internal_error</c> with
    /// nothing anywhere to say the worker's contract had moved.
    /// </remarks>
    internal static string Project(string? code) => IsPublished(code) ? code! : InternalError;

    /// <summary>
    /// Describes a code <see cref="Project"/> rewrote, for a log and never for a body.
    /// </summary>
    /// <param name="code">The code the record carries, if any.</param>
    /// <returns>
    /// What to log, or <see langword="null"/> when the record's code was one this API publishes and
    /// nothing was rewritten.
    /// </returns>
    /// <remarks>
    /// <para><b>The value is repeated only where repeating it is safe.</b> A worker's code is not
    /// vouched for by this API — that it is not is the whole reason it is being projected — so it
    /// could be a sentence carrying a sheet name out of a parser message or a path out of an I/O
    /// error, and this lane puts nothing content-derived in a log any more than in a body. A bare
    /// lowercase token of at most <see cref="MaxLoggableLength"/> characters cannot be one of those,
    /// so it is named: an operator reading <c>disk_full</c> knows exactly which contract moved.
    /// Anything else is elided to a fixed word, which still says a worker is writing something this
    /// API does not publish — the signal survives, the content does not.</para>
    /// </remarks>
    internal static string? DescribeDrift(string? code) => IsPublished(code)
        ? null
        : code switch
        {
            null => "(absent)",
            _ when IsCodeShaped(code) => code,
            _ => "(not a code)",
        };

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

    /// <summary>Whether a code is one of the four FS-16 §3.2 publishes.</summary>
    /// <param name="code">The code the record carries, if any.</param>
    /// <returns><see langword="true"/> when it is one of <see cref="All"/>.</returns>
    /// <remarks>
    /// One predicate for both <see cref="Project"/> and <see cref="DescribeDrift"/>, so "published"
    /// cannot come to mean two things — a log that disagreed with the wire about what drifted would
    /// be worse than no log.
    /// </remarks>
    private static bool IsPublished(string? code) => Array.IndexOf(All, code) >= 0;

    /// <summary>Whether a string has the shape of a code rather than of a sentence.</summary>
    /// <param name="code">The worker's value.</param>
    /// <returns><see langword="true"/> when it is a short bare lowercase token.</returns>
    private static bool IsCodeShaped(string code)
    {
        if (code.Length is 0 or > MaxLoggableLength)
        {
            return false;
        }

        // Lowercase, digits and underscore — the alphabet the four published codes are spelled in.
        // A space, a quote, a dot or a separator is what a file name, a sheet name or a path needs,
        // and none of them is here.
        foreach (char character in code)
        {
            if (character is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_'))
            {
                return false;
            }
        }

        return true;
    }
}
