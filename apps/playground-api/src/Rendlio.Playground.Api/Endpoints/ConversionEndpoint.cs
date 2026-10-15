using System.Globalization;
using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Errors;
using Rendlio.Playground.Api.Metrics;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Turnstile;

namespace Rendlio.Playground.Api.Endpoints;

/// <summary>
/// <c>POST /v1/conversions</c> — the FS-16 §3.1 validation ladder, all twelve steps, in §3.1's
/// order.
/// </summary>
/// <remarks>
/// <para><b>The order is the contract, not an implementation detail.</b> §3.1 says "in order (fail
/// fast, first failure wins)", and every rung is observable: an oversized request carrying a bad
/// token is 413 and not 403, a bad token on a <c>.pdf</c> is 403 and not 415, a renamed PDF is 415
/// and not a queued job. <see cref="HandleAsync"/> is therefore written as a straight run of guards
/// numbered against §3.1 rather than as a validator object, so a reviewer can read the FS beside it
/// and a reordering is a visible diff.</para>
/// <para><b>Nothing is stored and nothing is enqueued before steps 10 and 11.</b> The identifier is
/// not minted until step 9, the blob is not written until step 10, and the queue message is not sent
/// until step 11 — so every refusal above them leaves this service and its storage account exactly as
/// they were. That is what the FS-16 §13 rows <c>play-oversized-11mb</c>, <c>play-encrypted-cfb</c>
/// and <c>play-turnstile-invalid</c> assert ("nothing enqueued or stored", "no blob written").</para>
/// <para><b>The caller's filename dies here.</b> Step 6 reads its extension and step 10 does not
/// receive it: <see cref="IUploadStore.UploadAsync"/> takes a job identifier and bytes, and the §4
/// message has nowhere to put one. §3.1 step 10 is explicit — "the original filename is NOT
/// persisted anywhere and NOT passed onward … the report's optional <c>input.fileName</c> stays
/// absent (privacy)".</para>
/// <para><b>What reaches the log is the job identifier and the rung, and nothing else.</b> Not the
/// filename, not a byte of the file, not its hash, not the caller's address, not the email. The §9
/// counters carry the same discipline: their only label values are the constants §9 names.</para>
/// <para><b>With no storage configured the route answers <c>501 not_implemented</c></b>, which is
/// what it answered before this work item and what the local loop still gets. A service with nowhere
/// to put an upload cannot honestly accept one, and blaming the caller with a 4xx for a revision's
/// missing setting would be worse than saying so. The check sits below rung 3 because rungs 1 to 3
/// are decided without storage and a caller who is out of quota should hear that first.</para>
/// </remarks>
internal static partial class ConversionEndpoint
{
    /// <summary>Runs the FS-16 §3.1 ladder for one request.</summary>
    /// <param name="context">The request.</param>
    /// <param name="configuration">The configuration root the kill switch is re-read from.</param>
    /// <param name="logger">Where the ladder records what it accepted and what it could not.</param>
    /// <param name="rateLimiter">The FS-16 §8.2 rate check — step 3.</param>
    /// <param name="clientIpHeader">The header the caller's address is read from, or empty.</param>
    /// <param name="cancellationToken">The request's own token.</param>
    /// <returns>The result to write.</returns>
    internal static async Task<IResult> HandleAsync(
        HttpContext context,
        IConfiguration configuration,
        ILogger logger,
        IRateLimiter rateLimiter,
        string clientIpHeader,
        CancellationToken cancellationToken)
    {
        IUploadMetrics metrics = context.RequestServices.GetRequiredService<IUploadMetrics>();

        // ── Step 1. Kill switch ───────────────────────────────────────────────────────────────
        // First and staying first. §8.3 makes it an incident-response lever, and a lever that spent
        // a caller's rate-limit quota or read their upload before answering would be a lever with
        // side effects.
        if (KillSwitch.IsClosed(configuration))
        {
            metrics.UploadRejected(UploadRejectionReasons.Disabled);
            return ApiErrors.TemporarilyDisabledResult();
        }

        // ── Step 2. Content-Length over the cap ───────────────────────────────────────────────
        // The header's half of the cap. A body with no Content-Length at all — a chunked upload —
        // passes here and is caught by the stream cap inside UploadForm.ReadAsync, which is the
        // other half of the same rule.
        if (context.Request.ContentLength > UploadForm.MaxRequestBytes)
        {
            metrics.UploadRejected(UploadRejectionReasons.Size);
            return ApiErrors.FileTooLargeResult();
        }

        // ── Step 3. Per-IP rate check (FS-16 §8.2) ────────────────────────────────────────────
        // The address is resolved here and passed straight in: it exists as a local for the length
        // of one call and reaches nothing but the limiter's hash and — below — siteverify's
        // optional `remoteip`. It is never logged and never stored (§8.2, SEC-04).
        string clientIp = ClientIp.Resolve(context, clientIpHeader);

        RateLimitDecision decision = await rateLimiter
            .TryAcquireAsync(clientIp, cancellationToken)
            .ConfigureAwait(false);

        if (!decision.IsAllowed)
        {
            metrics.UploadRejected(UploadRejectionReasons.Rate);
            return ApiErrors.RateLimitedResult(decision.RetryAfterSeconds);
        }

        // Not a §3.1 rung: the revision has no storage account, so steps 10 and 11 have nowhere to
        // go. Answered before the body is read, because reading a caller's 10 MB workbook in order
        // to throw it away would be the one part of this ladder that costs them something for
        // nothing.
        IUploadStore? uploads = context.RequestServices.GetService<IUploadStore>();
        IConvertJobQueue? queue = context.RequestServices.GetService<IConvertJobQueue>();

        if (uploads is null || queue is null)
        {
            StorageNotConfigured(logger);
            return ApiErrors.NotImplementedResult();
        }

        // ── Step 4. Multipart parse ───────────────────────────────────────────────────────────
        UploadForm form = await UploadForm.ReadAsync(context.Request, cancellationToken).ConfigureAwait(false);

        if (form.Outcome == UploadFormOutcome.TooLarge)
        {
            // Still step 2: the bytes said what the header did not. Same code, same body — the
            // difference is not the caller's to read off the response.
            metrics.UploadRejected(UploadRejectionReasons.Size);
            return ApiErrors.FileTooLargeResult();
        }

        if (!form.HasFile || string.IsNullOrWhiteSpace(form.TurnstileToken))
        {
            // A body that is not multipart at all lands here too, and deliberately: §3.1 gives step
            // 4 one outcome, and the fields it names did not arrive whether that is because the
            // form omitted them or because there was no form. 415 would be the wrong code — on this
            // ladder it means "not a workbook" (steps 6 and 7), and reusing it here would make two
            // different failures indistinguishable to the island. Recorded as an FS-16 [OPEN].
            metrics.UploadRejected(null);
            return ApiErrors.MissingFieldResult();
        }

        // ── Step 5. Turnstile siteverify ──────────────────────────────────────────────────────
        // Above the file checks, exactly as §3.1 orders it: an unchallenged caller learns nothing
        // about what this service accepts, so the extension and magic-byte rules cannot be probed
        // without solving a challenge each time.
        ITurnstileVerifier turnstile = context.RequestServices.GetRequiredService<ITurnstileVerifier>();

        bool verified = await turnstile
            .VerifyAsync(
                form.TurnstileToken,
                clientIp == ClientIp.Unattributed ? string.Empty : clientIp,
                cancellationToken)
            .ConfigureAwait(false);

        if (!verified)
        {
            metrics.UploadRejected(UploadRejectionReasons.Turnstile);
            return ApiErrors.TurnstileFailedResult();
        }

        // ── Step 6. Filename extension ────────────────────────────────────────────────────────
        if (!HasWorkbookExtension(form.FileName))
        {
            metrics.UploadRejected(UploadRejectionReasons.Extension);
            return ApiErrors.UnsupportedTypeResult();
        }

        // ── Step 7. Magic bytes ───────────────────────────────────────────────────────────────
        switch (WorkbookSignatures.Identify(form.Content.Span))
        {
            case WorkbookSignature.Zip:
                break;

            case WorkbookSignature.CompoundFile:
                metrics.UploadRejected(UploadRejectionReasons.Encrypted);
                return ApiErrors.EncryptedFileResult();

            default:
                metrics.UploadRejected(UploadRejectionReasons.Magic);
                return ApiErrors.UnsupportedTypeResult();
        }

        // ── Step 8. The `options` JSON ────────────────────────────────────────────────────────
        if (!ConversionOptions.TryParse(form.Options, out ConversionOptions options))
        {
            metrics.UploadRejected(UploadRejectionReasons.Options);
            return ApiErrors.BadOptionsResult();
        }

        // ── Step 9. The job identifier ────────────────────────────────────────────────────────
        // §3.1: "jobId = Guid.NewGuid() lowercase hyphenated". The "D" format IS lower-case
        // hyphenated, and JobId.IsWellFormed — the grammar the status route answers to — accepts
        // exactly that spelling and no other, so the identifier this ladder issues is the identifier
        // that service answers to.
        string jobId = Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture);

        // ── Step 10. Upload uploads/{jobId}/in.xlsx ───────────────────────────────────────────
        // The first thing on this ladder that writes anything. The filename is not passed: the port
        // has nowhere to put one.
        await uploads.UploadAsync(jobId, form.Content, cancellationToken).ConfigureAwait(false);

        // ── Step 11. Enqueue the §4 message ───────────────────────────────────────────────────
        TimeProvider time = context.RequestServices.GetRequiredService<TimeProvider>();
        var message = ConvertJobMessage.For(jobId, options, time.GetUtcNow());

        await queue.EnqueueAsync(message.ToPayload(), cancellationToken).ConfigureAwait(false);

        // ── Step 12. 202 with the relative status URL ─────────────────────────────────────────
        metrics.UploadAccepted();
        JobAccepted(logger, jobId);

        return TypedResults.Accepted(
            (string?)null,
            new ConversionAccepted(jobId, StatusUrlFor(jobId)));
    }

    /// <summary>The FS-16 §3.1 step 12 <c>statusUrl</c> for a job — relative, as §3.1 writes it.</summary>
    /// <param name="jobId">The job identifier.</param>
    /// <returns>The path a caller polls.</returns>
    internal static string StatusUrlFor(string jobId) =>
        PlaygroundEndpoints.ConversionsPath + "/" + jobId;

    /// <summary>
    /// FS-16 §3.1 step 6: the filename's extension is <c>.xlsx</c> or <c>.xlsm</c>,
    /// case-insensitively.
    /// </summary>
    /// <remarks>
    /// <para>A file section with no filename at all fails here, which is the right rung for it: a
    /// part that declares no name declares no extension, and inventing a rule that lets it through
    /// on its bytes alone would put step 7 above step 6 for exactly the callers who omitted the
    /// name.</para>
    /// <para><c>Path.GetExtension</c> and not a manual scan, because the two agree on the cases
    /// that matter and disagree on none: a name with no dot has no extension, and a name that is
    /// nothing but an extension (<c>.xlsx</c>) is one — which is a filename a caller may legally
    /// have. What the name means as a PATH is never asked, because it is never used as one.</para>
    /// </remarks>
    private static bool HasWorkbookExtension(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        string extension = Path.GetExtension(fileName);
        return extension.Equals(".xlsx", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".xlsm", StringComparison.OrdinalIgnoreCase);
    }

    [LoggerMessage(
        EventId = 33,
        Level = LogLevel.Warning,
        Message = "A conversion was posted but no storage account is configured, so there is nowhere to put the upload; the route answers 501. Set PLAY_STORAGE_ACCOUNT or PLAY_STORAGE_EMULATOR.")]
    private static partial void StorageNotConfigured(ILogger logger);

    [LoggerMessage(
        EventId = 34,
        Level = LogLevel.Information,
        Message = "Conversion job {JobId} accepted: the upload is stored and the job is queued.")]
    private static partial void JobAccepted(ILogger logger, string jobId);
}
