using Microsoft.AspNetCore.Diagnostics;

namespace Rendlio.Playground.Api.Errors;

/// <summary>
/// The error codes this work item's surface can return, and the results that carry them.
/// </summary>
/// <remarks>
/// FS-16 §3 fixes the envelope and §3.1 names <see cref="TemporarilyDisabled"/>; it publishes no
/// catalogue for the codes a bare framework response would otherwise return with no body at all.
/// Recorded as an FS-16 [OPEN]; the documented fallback is the three additional codes below, kept
/// deliberately few. B2-08 and B2-10 bring their own ladder codes with their own FS rows.
/// </remarks>
internal static class ApiErrors
{
    /// <summary>FS-16 §3.1 step 1 — the kill switch is closed.</summary>
    internal const string TemporarilyDisabled = "temporarily_disabled";

    /// <summary>No route matched.</summary>
    internal const string NotFound = "not_found";

    /// <summary>The path exists; this method does not.</summary>
    internal const string MethodNotAllowed = "method_not_allowed";

    /// <summary>A route reserved for a later work item's ladder.</summary>
    internal const string NotImplemented = "not_implemented";

    /// <summary>Anything else that would otherwise answer with an empty body.</summary>
    internal const string Unexpected = "error";

    /// <summary>
    /// The kill switch's refusal: 503 with <c>temporarily_disabled</c> and top-level
    /// <c>killSwitch: true</c> (FS-16 §3.1 step 1, §8.3; the island's cue to show the §3.3 gallery).
    /// </summary>
    /// <returns>The 503 result.</returns>
    internal static IResult TemporarilyDisabledResult() =>
        Results.Json(
            new ErrorEnvelope(TemporarilyDisabled, "The playground is temporarily disabled.")
            {
                KillSwitch = true,
            },
            statusCode: StatusCodes.Status503ServiceUnavailable);

    /// <summary>A route that exists in the grammar but whose ladder has not landed yet.</summary>
    /// <param name="workItem">The work item that implements it, for the caller's log.</param>
    /// <returns>The 501 result.</returns>
    internal static IResult NotImplementedResult(string workItem) =>
        Results.Json(
            new ErrorEnvelope(NotImplemented, "This endpoint is not implemented yet (" + workItem + ")."),
            statusCode: StatusCodes.Status501NotImplemented);

    /// <summary>
    /// Fills in the envelope for a response the framework would otherwise return with no body —
    /// a 404 for an unmatched path, a 405 for the wrong verb.
    /// </summary>
    /// <remarks>
    /// Wired through <c>UseStatusCodePages</c>, which only calls this when the status is 4xx/5xx
    /// AND nothing has written a body or a content type. Every enveloped result above sets both, so
    /// this can never rewrite one of them.
    /// </remarks>
    /// <param name="context">The status-code-pages context.</param>
    /// <returns>A task that completes when the envelope has been written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    internal static Task WriteEnvelopeAsync(StatusCodeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        HttpResponse response = context.HttpContext.Response;
        (string code, string message) = response.StatusCode switch
        {
            StatusCodes.Status404NotFound => (NotFound, "No such path on this API."),
            StatusCodes.Status405MethodNotAllowed => (MethodNotAllowed, "That method is not allowed on this path."),
            _ => (Unexpected, "The request could not be completed."),
        };

        return response.WriteAsJsonAsync(
            new ErrorEnvelope(code, message),
            context.HttpContext.RequestAborted);
    }
}
