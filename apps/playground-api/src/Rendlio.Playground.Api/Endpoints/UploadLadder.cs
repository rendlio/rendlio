using System.Globalization;
using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Errors;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Turnstile;
using Rendlio.Playground.Telemetry;

namespace Rendlio.Playground.Api.Endpoints;

/// <summary>
/// The FS-16 §3.1 validation ladder, all twelve steps, in §3.1's order — and, per §3.4, the ladder
/// both <c>POST /v1/conversions</c> and <c>POST /v1/diagnose</c> run.
/// </summary>
/// <remarks>
/// <para><b>The order is the contract, not an implementation detail.</b> §3.1 says "in order (fail
/// fast, first failure wins)", and every rung is observable: an oversized request carrying a bad
/// token is 413 and not 403, a bad token on a <c>.pdf</c> is 403 and not 415, a renamed PDF is 415
/// and not a queued job. <see cref="HandleAsync"/> is therefore written as a straight run of guards
/// numbered against §3.1 rather than as a validator object, so a reviewer can read the FS beside it
/// and a reordering is a visible diff.</para>
/// <para><b>One ladder, two routes, and that is §3.4's own wording rather than a saving.</b> §3.4
/// specifies the diagnose endpoint as "identical fields and identical validation ladder to §3.1
/// (kill switch, size, rate limit, Turnstile, extension, magic bytes, options — same guards, same
/// error codes)". A second copy of these twelve rungs would make "identical" a thing somebody has to
/// keep true; one pipeline parameterised by <see cref="JobMode"/> makes it a thing that cannot come
/// apart. Every difference §3.4 does state is a named branch on that parameter and there are exactly
/// two of them — the queue message's <c>mode</c> at step 11, and the <c>options.pdfa</c> rule inside
/// step 8.</para>
/// <para><b>What §3.4 does NOT change is as load-bearing as what it does.</b> The status URL step 12
/// answers with is <c>/v1/conversions/{jobId}</c> for both ("status is polled via the same
/// <c>GET /v1/conversions/{jobId}</c>"), the §8.2 rate check counts both against one allowance
/// ("conversions + diagnoses combined" — the route never reaches
/// <see cref="IRateLimiter.TryAcquireAsync"/>), the §9 counters and their label values are the same
/// instruments, and the upload still lands at <c>uploads/{jobId}/in.xlsx</c>. A diagnose request is
/// not a different shape of job to this service; it is the same job with a different discriminator on
/// it.</para>
/// <para><b>Nothing is stored and nothing is enqueued before steps 10 and 11.</b> The identifier is
/// not minted until step 9, the blob is not written until step 10, and the queue message is not sent
/// until step 11 — so every refusal above them leaves this service and its storage account exactly as
/// they were. That is what the FS-16 §13 rows <c>play-oversized-11mb</c>, <c>play-encrypted-cfb</c>
/// and <c>play-turnstile-invalid</c> assert ("nothing enqueued or stored", "no blob written"). It is
/// also the whole of what <c>play-diagnose-privacy</c> asks of the POST side: step 10 writes one
/// blob, and this ladder has no other port to write through.</para>
/// <para><b>A refusal that leaves body on the wire answers first, and then reads what it
/// refused.</b> There are five rungs that CAN answer with body still outstanding — the kill switch,
/// both halves of step 2, the rate check, the 501 below rung 3, and step 4's <c>missing_field</c>.
/// Four of them have read none of the caller's body at all when they decide. Step 2's stream half
/// has read the cap with the tail still coming. Step 4 is the one that reaches its answer by more
/// than one road, and the reason the count is not four: after a parse that walked every section
/// there is nothing left to read, but a request that was never a multipart form is refused off its
/// <c>Content-Type</c> alone with the whole declared body untouched, and a body the reader could not
/// finish leaves an arbitrary remainder. Each of the five would otherwise hand its answer to the
/// framework's five-second drain of an unread body and lose it to the abort that follows. One shape
/// for all of them (<see cref="AnswerThenDrainAsync"/>, which carries the measurement and the
/// argument), because "which refusals actually reach a caller who is still uploading" is not a
/// property any of them should have separately. Steps 5 to 8 are reached only through a parse that
/// walked every section, so there the question does not arise.</para>
/// <para><b>The caller's filename dies here.</b> Step 6 reads its extension and step 10 does not
/// receive it: <see cref="IUploadStore.UploadAsync"/> takes a job identifier and bytes, and the §4
/// message has nowhere to put one. §3.1 step 10 is explicit — "the original filename is NOT
/// persisted anywhere and NOT passed onward … the report's optional <c>input.fileName</c> stays
/// absent (privacy)".</para>
/// <para><b>What reaches the log is the job identifier, its mode and the rung, and nothing else.</b>
/// Not the filename, not a byte of the file, not its hash, not the caller's address, not the email.
/// The mode is the route the request arrived on rather than anything the caller chose to put in it,
/// and it is there because §9's counters have no <c>mode</c> label — the log is where the two
/// pipelines are separable at all. The §9 counters carry the same discipline as the rest: their only
/// label values are the constants §9 names.</para>
/// <para><b>With no storage configured the routes answer <c>501 not_implemented</c></b>, which is
/// what they answered before this work item and what the local loop still gets. A service with
/// nowhere to put an upload cannot honestly accept one, and blaming the caller with a 4xx for a
/// revision's missing setting would be worse than saying so. The check sits below rung 3 because
/// rungs 1 to 3 are decided without storage and a caller who is out of quota should hear that
/// first.</para>
/// </remarks>
internal static partial class UploadLadder
{
    /// <summary>Runs the FS-16 §3.1 ladder for one request.</summary>
    /// <param name="context">The request.</param>
    /// <param name="mode">
    /// Which of the two FS-16 pipelines this request is for — the route it arrived on, not anything
    /// the caller supplied. §3.4's two differences from §3.1 are the only things it decides.
    /// </param>
    /// <param name="configuration">The configuration root the kill switch is re-read from.</param>
    /// <param name="logger">Where the ladder records what it accepted and what it could not.</param>
    /// <param name="rateLimiter">The FS-16 §8.2 rate check — step 3.</param>
    /// <param name="clientIpHeader">The header the caller's address is read from, or empty.</param>
    /// <param name="cancellationToken">The request's own token.</param>
    /// <returns>The result to write.</returns>
    internal static async Task<IResult> HandleAsync(
        HttpContext context,
        JobMode mode,
        IConfiguration configuration,
        ILogger logger,
        IRateLimiter rateLimiter,
        string clientIpHeader,
        CancellationToken cancellationToken)
    {
        IPlaygroundMetrics metrics = context.RequestServices.GetRequiredService<IPlaygroundMetrics>();

        // ── Step 1. Kill switch ───────────────────────────────────────────────────────────────
        // First and staying first, on both routes. §8.3 makes it an incident-response lever, and a
        // lever that spent a caller's rate-limit quota or read their upload BEFORE answering would be
        // a lever with side effects. It still does neither: it answers, and then reads what it
        // refused, which spends nothing and keeps nothing.
        //
        // This rung's answer is the one that carries `killSwitch: true` — the island's cue to fall
        // back to the §3.3 gallery (FS-17 §6) — and a reset socket carries no body at all, so without
        // the drain that cue reached only callers whose upload had already finished.
        if (KillSwitch.IsClosed(configuration))
        {
            metrics.UploadRejected(UploadRejectionReasons.Disabled);

            return await AnswerThenDrainAsync(
                context,
                ApiErrors.TemporarilyDisabledResult(),
                cancellationToken).ConfigureAwait(false);
        }

        // ── Step 2. Content-Length over the cap ───────────────────────────────────────────────
        // The header's half of the cap. A body with no Content-Length at all — a chunked upload —
        // passes here and is caught by the stream cap inside UploadForm.ReadAsync, which is the
        // other half of the same rule.
        if (context.Request.ContentLength > UploadForm.MaxRequestBytes)
        {
            metrics.UploadRejected(UploadRejectionReasons.Size);

            // This half answers before a byte of the body is read, so the WHOLE declared body is what
            // has to drain — and no ordinary uplink delivers 10 MB inside the five seconds the
            // framework's own drain allows before it resets the connection.
            return await AnswerThenDrainAsync(
                context,
                ApiErrors.FileTooLargeResult(),
                cancellationToken).ConfigureAwait(false);
        }

        // ── Step 3. Per-IP rate check (FS-16 §8.2) ────────────────────────────────────────────
        // The address is resolved here and passed straight in: it exists as a local for the length
        // of one call and reaches nothing but the limiter's hash and — below — siteverify's
        // optional `remoteip`. It is never logged and never stored (§8.2, SEC-04).
        //
        // `mode` is deliberately NOT part of what is passed. §8.2's limits are "conversions +
        // diagnoses combined", so the key is the caller and the window and that is the whole of it;
        // a limiter that knew which route it was refusing would be two allowances.
        string clientIp = ClientIp.Resolve(context, clientIpHeader);

        RateLimitDecision decision = await rateLimiter
            .TryAcquireAsync(clientIp, cancellationToken)
            .ConfigureAwait(false);

        if (!decision.IsAllowed)
        {
            metrics.UploadRejected(UploadRejectionReasons.Rate);

            // The rung where losing the envelope costs the caller the most, because on this one the
            // envelope is not the whole answer: `Retry-After` says when to come back, and a reset
            // socket carries neither it nor the code. A caller who is out of quota until the hour
            // turns would be unable to tell that from the site being down — the argument RE-549
            // accepted for `file_too_large`, on the rung that refuses far more callers. The quota is
            // spent by the line above whatever happens next; the drain adds nothing to it.
            return await AnswerThenDrainAsync(
                context,
                ApiErrors.RateLimitedResult(decision.RetryAfterSeconds),
                cancellationToken).ConfigureAwait(false);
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

            // And then read, which costs them nothing they were not already sending — the "for
            // nothing" above is about the ORDER, and the order is kept. Without this the revisions
            // that answer 501 most often, the local loop and one whose storage setting is missing,
            // answer it with a reset socket instead — which sends whoever is looking at the network
            // rather than at PLAY_STORAGE_ACCOUNT.
            return await AnswerThenDrainAsync(
                context,
                ApiErrors.NotImplementedResult(),
                cancellationToken).ConfigureAwait(false);
        }

        // ── Step 4. Multipart parse ───────────────────────────────────────────────────────────
        UploadForm form = await UploadForm.ReadAsync(context.Request, cancellationToken).ConfigureAwait(false);

        if (form.Outcome == UploadFormOutcome.TooLarge)
        {
            // Still step 2: the bytes said what the header did not. Same code, same body — the
            // difference is not the caller's to read off the response.
            metrics.UploadRejected(UploadRejectionReasons.Size);

            // And the same answer-then-drain, for the same reason. Here the reader has already spent
            // the cap, so what is left is the allowance and the framework's five seconds would
            // usually have been enough — "usually" being the word this removes.
            return await AnswerThenDrainAsync(
                context,
                ApiErrors.FileTooLargeResult(),
                cancellationToken).ConfigureAwait(false);
        }

        if (!form.HasFile || string.IsNullOrWhiteSpace(form.TurnstileToken))
        {
            // A body that is not multipart at all lands here too, and deliberately: §3.1 gives step
            // 4 one outcome, and the fields it names did not arrive whether that is because the
            // form omitted them or because there was no form. 415 would be the wrong code — on this
            // ladder it means "not a workbook" (steps 6 and 7), and reusing it here would make two
            // different failures indistinguishable to the island. Recorded as an FS-16 [OPEN].
            metrics.UploadRejected(null);

            // And that second road is why this rung drains, which at first glance it cannot need to:
            // step 4 sits BELOW the parse, so its body reads as already spent. On the road where
            // there was no form it is not. UploadForm.ReadAsync takes the multipart boundary off
            // `Content-Type` and gives up there — before the reader is constructed, before a byte is
            // touched — so this 400 is decided with the WHOLE declared body outstanding and lost the
            // same five-second window as the four rungs above it. Measured under RE-564, the same
            // reset, on a well-formed multipart body whose declaration carried no boundary.
            //
            // Drained on every road into this rung rather than on a test of `form.Outcome`, because
            // the road is not something the drain has to know: a body already read to its end ends
            // the drain on its first read, at the cost of that read. A discriminator here would be a
            // second standing claim about which outcomes consume the body — and that claim being
            // wrong once is why this rung was missed.
            return await AnswerThenDrainAsync(
                context,
                ApiErrors.MissingFieldResult(),
                cancellationToken).ConfigureAwait(false);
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
        // Two rules and one rung. The parse is §3.1's, identical on both routes; the second call is
        // §3.4's one addition — "`options.pdfa` is rejected (400 `bad_options`)" — and it is a rung
        // rather than a separate refusal because §3.4 gives it §3.1's own code. One guard, one
        // `bad_options`, one §9 `reason`, so nothing about which of the two rules refused reaches
        // the caller: an unknown member is rejected precisely so this service cannot be probed, and
        // a distinguishable pdfa refusal would answer that probe on the diagnose route.
        if (!ConversionOptions.TryParse(form.Options, out ConversionOptions options)
            || !options.IsAllowedIn(mode))
        {
            metrics.UploadRejected(UploadRejectionReasons.Options);
            return ApiErrors.BadOptionsResult();
        }

        // ── Step 9. The job identifier ────────────────────────────────────────────────────────
        // §3.1: "jobId = Guid.NewGuid() lowercase hyphenated". The "D" format IS lower-case
        // hyphenated, and JobId.IsWellFormed — the grammar the status route answers to — accepts
        // exactly that spelling and no other, so the identifier this ladder issues is the identifier
        // that service answers to. One namespace for both modes: a diagnose job and a convert job
        // are told apart by the record, never by the shape of their identifier.
        string jobId = Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture);

        // ── Step 10. Upload uploads/{jobId}/in.xlsx ───────────────────────────────────────────
        // The first thing on this ladder that writes anything, and — on either route — the only
        // thing. The filename is not passed: the port has nowhere to put one.
        await uploads.UploadAsync(jobId, form.Content, cancellationToken).ConfigureAwait(false);

        // ── Step 11. Enqueue the §4 message ───────────────────────────────────────────────────
        // The one message member `mode` decides, onto the one queue §4 gives a discriminator for.
        TimeProvider time = context.RequestServices.GetRequiredService<TimeProvider>();
        var message = ConvertJobMessage.For(jobId, mode, options, time.GetUtcNow());

        await queue.EnqueueAsync(message.ToPayload(), cancellationToken).ConfigureAwait(false);

        // ── Step 12. 202 with the relative status URL ─────────────────────────────────────────
        // §3.4: "status is polled via the same GET /v1/conversions/{jobId}". So a diagnose job's
        // statusUrl names the conversions path, and that is the contract rather than an oversight —
        // there is deliberately no GET /v1/diagnose/{jobId}.
        metrics.UploadAccepted();

        // The mode goes in, spelled as §4 spells it rather than as the enum does, so an operator
        // grepping a log line and a queue message is grepping one token. It is the route the request
        // arrived on and nothing the caller chose, so it is the one thing about a request this
        // ladder may name — and it is the only place the two pipelines ARE separable in
        // observability, since §9's counters carry no `mode` label (an FS-16 §9 [OPEN]).
        JobAccepted(logger, jobId, message.Mode);

        return TypedResults.Accepted(
            (string?)null,
            new ConversionAccepted(jobId, StatusUrlFor(jobId)));
    }

    /// <summary>The FS-16 §3.1 step 12 <c>statusUrl</c> for a job — relative, as §3.1 writes it.</summary>
    /// <param name="jobId">The job identifier.</param>
    /// <returns>The path a caller polls.</returns>
    /// <remarks>
    /// No mode parameter, and that is §3.4's requirement rather than a simplification: both ladders
    /// answer with the conversions path, because there is one status route for both.
    /// </remarks>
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

    /// <summary>
    /// A refusal decided with body still on the wire, written and flushed BEFORE that body is
    /// drained.
    /// </summary>
    /// <param name="context">The request being refused.</param>
    /// <param name="refusal">The FS-16 §3 envelope this rung answers with.</param>
    /// <param name="cancellationToken">The request's own token.</param>
    /// <returns>
    /// An empty result. The response has already been written by the time this returns, so there is
    /// nothing left for the framework to execute.
    /// </returns>
    /// <remarks>
    /// <para><b>Every rung that answers before reading the body needs this, and for one reason.</b> A
    /// handler that returns without having read the whole body leaves the rest of it on the socket,
    /// and the framework drains that remainder afterwards under a wall clock of its own that is not
    /// configurable and is not a member of <c>KestrelServerLimits</c> — <b>five seconds</b>, after
    /// which it ABORTS the connection. The response has already been delivered by then; the reset
    /// takes it away, and what the caller is left holding is
    /// <c>An existing connection was forcibly closed by the remote host</c>, which is not a status
    /// code and cannot be told apart from the site being down. Five seconds is shorter than an
    /// ordinary upload, so on these rungs that is the usual case and not an edge: measured on all
    /// five — RE-549 on step 2, RE-564 on the kill switch, the rate check, the 501 and step 4's
    /// unparsed road — each losing its envelope to the same window, with Kestrel naming it in its own
    /// log (<c>RequestBodyDrainTimedOut</c>).</para>
    /// <para><b>It does not contradict what those rungs say about not reading the upload.</b> They
    /// each answer WITHOUT reading it and still do — this reads afterwards, not before. A drain
    /// spends no rate-limit quota, calls no upstream, writes no blob, sends no message and keeps no
    /// byte: what it reads goes into one reused chunk and is dropped. Every "nothing is stored and
    /// nothing is enqueued" claim on this ladder is exactly as true as it was, and so is step 1's
    /// "a lever with side effects", which is what that sentence is about. What changes is only
    /// whether the answer already on the wire survives long enough to be read.</para>
    /// <para><b>The argument against, and why it does not carry.</b> §8.3 makes step 1 an
    /// incident-response lever, and the cheapest possible refusal has an obvious appeal during an
    /// incident: a closed playground that reads every caller's upload looks like it is doing the work
    /// it was closed to avoid. But the bytes cross the wire either way — the framework reads them
    /// too, it just gives up at five seconds — and what the switch closes is NEW WORK: the blob, the
    /// queue message, the worker, the conversion. It has never been a connection-count lever, which
    /// is why §3.3's gallery and <c>/health</c> stay open through it and why §8.1's Cloudflare rule is
    /// the layer that sheds load. Nor is the cheap refusal lost: the answer goes out before Kestrel
    /// would emit <c>100 Continue</c>, so a client that ASKS before it uploads is still refused
    /// without sending a byte.</para>
    /// <para><b>Answer first, then drain, and both orders were measured.</b> Draining first also
    /// survives the reset — but it makes every caller send their whole rejected upload before hearing
    /// anything, and it asks the waiting client above for all 10 MB. That order is also why this
    /// writes the response rather than returning it: a result RETURNED from a rung is executed only
    /// after the handler returns, so the answer could not precede the drain. The flush is explicit
    /// because a buffered response is not a delivered one, and delivery is the entire subject.</para>
    /// <para><see cref="UploadForm.DrainAsync"/> has how far the read goes and whose ceiling it
    /// deliberately leaves alone.</para>
    /// </remarks>
    private static async Task<IResult> AnswerThenDrainAsync(
        HttpContext context,
        IResult refusal,
        CancellationToken cancellationToken)
    {
        await refusal.ExecuteAsync(context).ConfigureAwait(false);
        await context.Response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
        await UploadForm.DrainAsync(context.Request, cancellationToken).ConfigureAwait(false);

        return Results.Empty;
    }

    [LoggerMessage(
        EventId = 33,
        Level = LogLevel.Warning,
        Message = "An upload was posted but no storage account is configured, so there is nowhere to put it; the route answers 501. Set PLAY_STORAGE_ACCOUNT or PLAY_STORAGE_EMULATOR.")]
    private static partial void StorageNotConfigured(ILogger logger);

    [LoggerMessage(
        EventId = 34,
        Level = LogLevel.Information,
        Message = "Job {JobId} accepted in {Mode} mode: the upload is stored and the job is queued.")]
    private static partial void JobAccepted(ILogger logger, string jobId, string mode);
}
