using System.Globalization;
using Microsoft.AspNetCore.Diagnostics;

namespace Rendlio.Playground.Api.Errors;

/// <summary>
/// The error codes this work item's surface can return, and the results that carry them.
/// </summary>
/// <remarks>
/// <para>FS-16 §3 fixes the envelope and §3.1 names every code the conversion ladder returns; it
/// publishes no catalogue for the codes a bare framework response would otherwise return with no
/// body at all. Recorded as an FS-16 [OPEN]; the documented fallback is the three additional codes
/// (<see cref="NotFound"/>, <see cref="MethodNotAllowed"/>, <see cref="Unexpected"/>) plus
/// <see cref="NotImplemented"/>, kept deliberately few.</para>
/// <para>The diagnose ladder adds none of its own. §3.4 gives it the "same error codes" as §3.1 and
/// its one extra refusal is <see cref="BadOptions"/> — step 8's code, because the rule it breaks is
/// step 8's rule.</para>
/// </remarks>
internal static class ApiErrors
{
    /// <summary>FS-16 §3.1 step 1 — the kill switch is closed.</summary>
    internal const string TemporarilyDisabled = "temporarily_disabled";

    /// <summary>FS-16 §3.1 step 2 — the upload is over the 10 MB cap.</summary>
    internal const string FileTooLarge = "file_too_large";

    /// <summary>FS-16 §3.1 step 3 — the caller has used their §8.2 allowance.</summary>
    internal const string RateLimited = "rate_limited";

    /// <summary>FS-16 §3.1 step 4 — <c>file</c> or <c>turnstileToken</c> did not arrive.</summary>
    internal const string MissingField = "missing_field";

    /// <summary>FS-16 §3.1 step 5 — Turnstile siteverify did not answer success.</summary>
    internal const string TurnstileFailed = "turnstile_failed";

    /// <summary>
    /// FS-16 §3.1 steps 6 and 7 — the filename's extension, or the file's first bytes, are not a
    /// workbook this service accepts.
    /// </summary>
    internal const string UnsupportedType = "unsupported_type";

    /// <summary>FS-16 §3.1 step 7 — a CFB wrapper, which is how Excel stores an encrypted workbook.</summary>
    internal const string EncryptedFile = "encrypted_file";

    /// <summary>
    /// FS-16 §3.1 step 8 — the <c>options</c> JSON is not the object §3.1 specifies. On the §3.4
    /// diagnose ladder, also an <c>options.pdfa</c> that asked for PDF/A.
    /// </summary>
    internal const string BadOptions = "bad_options";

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

    /// <summary>
    /// The FS-16 §3.1 step 2 refusal: 413 <c>file_too_large</c>.
    /// </summary>
    /// <remarks>
    /// One result for both halves of step 2 — the <c>Content-Length</c> that says so and the bytes
    /// that turn out to say so after a header that did not. A caller who lied about the length
    /// learns exactly what a caller who did not learns, because the truth of the matter is the same
    /// and the difference is not theirs to know.
    /// </remarks>
    /// <returns>The 413 result.</returns>
    internal static IResult FileTooLargeResult() =>
        Results.Json(
            new ErrorEnvelope(FileTooLarge, "The upload is larger than the 10 MB limit."),
            statusCode: StatusCodes.Status413PayloadTooLarge);

    /// <summary>
    /// The FS-16 §3.1 step 4 refusal: 400 <c>missing_field</c>.
    /// </summary>
    /// <remarks>
    /// It does not name which field is missing. §3.1 gives one code for both, the island knows the
    /// form it posted, and a message naming the field would be the one place on this ladder where
    /// the response is derived from what arrived.
    /// </remarks>
    /// <returns>The 400 result.</returns>
    internal static IResult MissingFieldResult() =>
        Results.Json(
            new ErrorEnvelope(
                MissingField,
                "The request must be multipart/form-data carrying a 'file' and a 'turnstileToken'."),
            statusCode: StatusCodes.Status400BadRequest);

    /// <summary>The FS-16 §3.1 step 5 refusal: 403 <c>turnstile_failed</c>.</summary>
    /// <remarks>
    /// The same answer whether the token was wrong, expired, replayed, or never checked because
    /// this revision has no secret configured. Which of those it was is an operator's question, and
    /// it is in the log; telling a caller would be telling whoever is probing the challenge.
    /// </remarks>
    /// <returns>The 403 result.</returns>
    internal static IResult TurnstileFailedResult() =>
        Results.Json(
            new ErrorEnvelope(TurnstileFailed, "The challenge was not passed. Try again."),
            statusCode: StatusCodes.Status403Forbidden);

    /// <summary>The FS-16 §3.1 steps 6 and 7 refusal: 415 <c>unsupported_type</c>.</summary>
    /// <remarks>
    /// One code and one sentence for both rungs. The extension and the first four bytes are two
    /// checks on the same question — is this a workbook this service converts — and a caller who
    /// renamed a PDF to <c>.xlsx</c> is told what to upload rather than which of the two caught it.
    /// </remarks>
    /// <returns>The 415 result.</returns>
    internal static IResult UnsupportedTypeResult() =>
        Results.Json(
            new ErrorEnvelope(UnsupportedType, "Only .xlsx and .xlsm workbooks can be converted."),
            statusCode: StatusCodes.Status415UnsupportedMediaType);

    /// <summary>The FS-16 §3.1 step 7 refusal for a password-protected workbook: 422 <c>encrypted_file</c>.</summary>
    /// <remarks>
    /// The one message on this ladder that tells a caller what to DO, because §3.1 asks for exactly
    /// that: "422 <c>encrypted_file</c> with message telling the user to remove the password". It is
    /// also the one refusal a caller can act on without changing what they wanted — the file is a
    /// workbook, and the service simply has no key for it.
    /// </remarks>
    /// <returns>The 422 result.</returns>
    internal static IResult EncryptedFileResult() =>
        Results.Json(
            new ErrorEnvelope(
                EncryptedFile,
                "This workbook is password-protected. Remove the password in Excel and upload it again."),
            statusCode: StatusCodes.Status422UnprocessableEntity);

    /// <summary>The FS-16 §3.1 step 8 refusal — and §3.4's <c>options.pdfa</c> one: 400 <c>bad_options</c>.</summary>
    /// <remarks>
    /// It names neither the offending member nor its value, and it does not say which of step 8's
    /// rules refused. An unknown field is rejected precisely so a caller cannot probe what this
    /// service accepts, and echoing the field back — or giving the diagnose route's pdfa refusal a
    /// message of its own — would answer the probe.
    /// </remarks>
    /// <returns>The 400 result.</returns>
    internal static IResult BadOptionsResult() =>
        Results.Json(
            new ErrorEnvelope(BadOptions, "The 'options' field is not valid."),
            statusCode: StatusCodes.Status400BadRequest);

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
