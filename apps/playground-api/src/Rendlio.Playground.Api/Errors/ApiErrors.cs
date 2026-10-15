using System.Globalization;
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

    /// <summary>FS-16 §3.1 step 3 — the caller has used their §8.2 allowance.</summary>
    internal const string RateLimited = "rate_limited";

    /// <summary>
    /// No route matched — or, on the FS-16 §3.2 status route, no such job. One code for both:
    /// clients switch on it, and there is one kind of "not found" on this API.
    /// </summary>
    internal const string NotFound = "not_found";

    /// <summary>
    /// What a caller is told about a job identifier that is unknown, expired, or not a job
    /// identifier at all — one sentence for all three, because FS-16 §3.2 makes them one answer.
    /// </summary>
    private const string NoSuchJobMessage = "No such job, or its results have expired.";

    /// <summary>The path exists; this method does not.</summary>
    internal const string MethodNotAllowed = "method_not_allowed";

    /// <summary>A route reserved for a later work item's ladder.</summary>
    internal const string NotImplemented = "not_implemented";

    /// <summary>
    /// An unhandled exception (500), or any other status that would otherwise answer with an empty
    /// body. See <see cref="WriteUnexpectedAsync"/> and <see cref="WriteEnvelopeAsync"/>.
    /// </summary>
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

    /// <summary>
    /// FS-16 §3.2's 404: the one answer an unknown job, an expired job and a malformed job
    /// identifier all get.
    /// </summary>
    /// <remarks>
    /// The same code the unmatched-path 404 carries — clients switch on the code, and there is only
    /// one kind of "not found" on this API — but its own message, because "no such path" would be
    /// false about a path that exists. §3.2 makes the three cases deliberately inseparable ("expiry
    /// looks identical to unknown"), so they share one body rather than three; the sentence says the
    /// ambiguity out loud instead of leaving a caller to guess which of them it hit.
    /// </remarks>
    /// <returns>The 404 result.</returns>
    internal static IResult NoSuchJobResult() =>
        Results.Json(
            new ErrorEnvelope(NotFound, NoSuchJobMessage),
            statusCode: StatusCodes.Status404NotFound);

    /// <summary>
    /// The FS-16 §3.1 step 3 refusal: 429 <c>rate_limited</c> with a <c>Retry-After</c> in seconds.
    /// </summary>
    /// <remarks>
    /// <para>The header is the actionable half. A 429 with no <c>Retry-After</c> leaves a client to
    /// guess, and a client that guesses either backs off longer than it needed to or comes straight
    /// back and is refused again — which on this surface is a browser island showing a user an error
    /// it could have told them the end of.</para>
    /// <para>It says nothing about which window refused, how many requests the caller has made, or
    /// how many they are allowed. A body that published the limits would be publishing the abuse
    /// budget; the log line carries the window for the operator (FS-16 §8.2 keeps the counts on the
    /// server side).</para>
    /// </remarks>
    /// <param name="retryAfterSeconds">Seconds until the refusing window closes; at least 1.</param>
    /// <returns>The 429 result.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="retryAfterSeconds"/> is not positive.</exception>
    internal static IResult RateLimitedResult(int retryAfterSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(retryAfterSeconds);
        return new RateLimitedResponse(retryAfterSeconds);
    }

    /// <summary>A route that exists in the grammar but whose ladder has not landed yet.</summary>
    /// <remarks>
    /// The message names no work item. Which item implements the route is planning metadata, and
    /// <c>api.rendlio.com</c> is not where a caller should read our backlog; the ladder logs it
    /// instead (<see cref="Endpoints.PlaygroundEndpoints"/>).
    /// </remarks>
    /// <returns>The 501 result.</returns>
    internal static IResult NotImplementedResult() =>
        Results.Json(
            new ErrorEnvelope(NotImplemented, "This endpoint is not implemented yet."),
            statusCode: StatusCodes.Status501NotImplemented);

    /// <summary>
    /// The envelope for an unhandled exception: 500 <c>error</c>, and nothing about what threw.
    /// </summary>
    /// <remarks>
    /// <para>Wired through <c>UseExceptionHandler</c>, which is a different mechanism from
    /// <see cref="WriteEnvelopeAsync"/> and is needed as well as it. <c>UseStatusCodePages</c> only
    /// inspects the response AFTER the rest of the pipeline returns, so it never sees an exception —
    /// that unwinds straight past it to Kestrel, which answers 500 with an empty body. An empty body
    /// is not the FS-16 §3 envelope, and this service is the base B2-08 and B2-10 plug genuinely
    /// throwing paths into (a storage timeout, a siteverify failure): the island would be handed a
    /// bodiless 500 to read <c>error.code</c> out of during exactly the incident the envelope exists
    /// for.</para>
    /// <para>The body says nothing about the exception. The exception itself is already logged by
    /// the exception-handler middleware at Error level, which is where a stack trace belongs — and a
    /// message echoing it could echo request content, which this lane never returns.</para>
    /// </remarks>
    /// <param name="context">The request being failed.</param>
    /// <returns>A task that completes when the envelope has been written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    internal static Task WriteUnexpectedAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        return context.Response.WriteAsJsonAsync(
            new ErrorEnvelope(Unexpected, "The request could not be completed."),
            context.RequestAborted);
    }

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

    /// <summary>
    /// The 429, as a result rather than a <c>Results.Json</c> call: it has to set a header as well
    /// as a body, and doing that at the call site would put half of the FS-16 §3.1 step 3 contract
    /// in the endpoint and half here.
    /// </summary>
    private sealed class RateLimitedResponse : IResult
    {
        private readonly int _retryAfterSeconds;

        internal RateLimitedResponse(int retryAfterSeconds)
        {
            _retryAfterSeconds = retryAfterSeconds;
        }

        /// <inheritdoc />
        public Task ExecuteAsync(HttpContext httpContext)
        {
            ArgumentNullException.ThrowIfNull(httpContext);

            httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            httpContext.Response.Headers.RetryAfter =
                _retryAfterSeconds.ToString(CultureInfo.InvariantCulture);

            // Writing a body here is also what keeps UseStatusCodePages off this response: it only
            // fills in a 4xx that nobody gave a body or a content type.
            return httpContext.Response.WriteAsJsonAsync(
                new ErrorEnvelope(RateLimited, "Too many requests. Try again later."),
                httpContext.RequestAborted);
        }
    }
}
