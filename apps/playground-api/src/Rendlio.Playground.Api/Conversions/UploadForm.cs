using System.Text;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Rendlio.Playground.Api.Conversions;

/// <summary>Why <see cref="UploadForm.ReadAsync"/> gave up, or that it did not.</summary>
internal enum UploadFormOutcome
{
    /// <summary>The body was read. Whether the required fields are there is step 4's question.</summary>
    Read = 0,

    /// <summary>
    /// More bytes arrived than FS-16 §3.1 step 2 allows — the stream cap, for a request whose
    /// <c>Content-Length</c> said otherwise or said nothing. 413 <c>file_too_large</c>.
    /// </summary>
    TooLarge = 1,

    /// <summary>
    /// The body is not a <c>multipart/form-data</c> this reader can walk, so no field arrived at
    /// all. Step 4's 400 <c>missing_field</c>.
    /// </summary>
    NotMultipart = 2,
}

/// <summary>
/// The FS-16 §3.1 <c>multipart/form-data</c> body, read once: <c>file</c>, <c>turnstileToken</c>,
/// <c>options</c>.
/// </summary>
/// <param name="Outcome">Whether the body was read, and why not when it was not.</param>
/// <param name="HasFile">Whether a section named <c>file</c> arrived.</param>
/// <param name="FileName">
/// The filename the section declared, or empty when it declared none. Used by step 6 for its
/// extension and then dropped: FS-16 §3.1 step 10 is explicit that "the original filename is NOT
/// persisted anywhere and NOT passed onward".
/// </param>
/// <param name="Content">The file's bytes, empty when no <c>file</c> section arrived.</param>
/// <param name="TurnstileToken">The <c>turnstileToken</c> field, or null when absent.</param>
/// <param name="Options">The <c>options</c> field, or null when absent.</param>
internal readonly record struct UploadForm(
    UploadFormOutcome Outcome,
    bool HasFile,
    string FileName,
    ReadOnlyMemory<byte> Content,
    string? TurnstileToken,
    string? Options)
{
    /// <summary>The <c>file</c> field's name, as FS-16 §3.1 spells it.</summary>
    internal const string FileField = "file";

    /// <summary>The <c>turnstileToken</c> field's name, as FS-16 §3.1 spells it.</summary>
    internal const string TurnstileTokenField = "turnstileToken";

    /// <summary>The <c>options</c> field's name, as FS-16 §3.1 spells it.</summary>
    internal const string OptionsField = "options";

    /// <summary>
    /// FS-16 §3.1 step 2's cap: 10 MB, spelled as the exact byte count §3.1 gives.
    /// </summary>
    /// <remarks>
    /// <para>The number is 10 × 1024 × 1024 and §3.1 writes it out, so it is written out here too
    /// rather than computed — the value on the wire is the contract, and a reader comparing this
    /// file to the FS should not have to multiply.</para>
    /// <para><b>It bounds the whole request body, not the file part alone</b>, which is what §3.1
    /// itself does when it compares <c>Content-Length</c> — a header that counts the multipart
    /// boundaries and the other two fields as well. Applying the same number to both halves of step
    /// 2 keeps the honest-header case and the lying-header case one rule instead of two nearly-equal
    /// ones.</para>
    /// </remarks>
    internal const long MaxRequestBytes = 10_485_760;

    /// <summary>
    /// How much past <see cref="MaxRequestBytes"/> the SERVER may read before it stops the
    /// connection outright: 128 KB.
    /// </summary>
    /// <remarks>
    /// <para><b>This is half of what turns a refusal into an answer</b> — the byte half.
    /// <see cref="DrainAsync"/> is the other, and neither works alone. When this code stops reading
    /// at the cap and writes 413, the caller is usually still sending, and the server has to consume
    /// the rest of that body before it can hand the response over on a healthy connection. Bound the
    /// server at exactly the cap and it cannot: it aborts the connection instead, and a caller who
    /// went a little over the limit gets a reset socket rather than FS-16 §3.1's
    /// <c>file_too_large</c>. Measured, not reasoned: with no allowance the chunked case answered
    /// the 413 about two times in three and reset the rest.</para>
    /// <para><b>128 KB, and why a number at all.</b> It is the ordinary case — a caller a little over
    /// the limit — that has to get the FS's answer, and their overshoot is kilobytes. A caller who is
    /// megabytes over gets the connection closed after 10 MB and 128 KB, which is what refusing an
    /// upload means. The app itself still never holds more than
    /// <see cref="MaxRequestBytes"/>: this bounds the SOCKET, not the buffer.</para>
    /// </remarks>
    internal const long DrainAllowanceBytes = 131_072;

    /// <summary>
    /// How much of a non-file section this reader will hold. Cloudflare's Turnstile token is under
    /// 2 KB and the <c>options</c> object is a handful of members, so 64 KB is generous by an order
    /// of magnitude and still small enough that a body full of them cannot be a memory cost.
    /// </summary>
    /// <remarks>
    /// A field longer than this is truncated rather than refused, and the ladder then rejects it on
    /// its merits: an over-long <c>options</c> value cannot parse (400 <c>bad_options</c>) and an
    /// over-long token cannot verify (403 <c>turnstile_failed</c>). There is no rung in §3.1 for
    /// "that field was too long", so none is invented — and the request's total is bounded by
    /// <see cref="MaxRequestBytes"/> either way.
    /// </remarks>
    internal const int MaxFieldBytes = 64 * 1024;

    /// <summary>The media type FS-16 §3.1 posts.</summary>
    private const string MultipartFormData = "multipart/form-data";

    /// <summary>An outcome that carried no fields, for the two arms that have none to carry.</summary>
    private static UploadForm Failed(UploadFormOutcome outcome) =>
        new(outcome, false, string.Empty, default, null, null);

    /// <summary>
    /// Reads the three FS-16 §3.1 fields out of the request body, streaming, and stops the moment
    /// more than <see cref="MaxRequestBytes"/> has arrived.
    /// </summary>
    /// <param name="request">
    /// The request. Its body is consumed — except when it is not a multipart form at all, which is
    /// decided off <c>Content-Type</c> before a byte of it is touched, and except when the reader
    /// gives up part-way. Both come back as <see cref="UploadFormOutcome.NotMultipart"/>, and both
    /// leave body on the wire for the rung above to drain.
    /// </param>
    /// <param name="cancellationToken">Abandons the read when the caller hangs up.</param>
    /// <returns>What arrived, or why nothing did.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was signalled.</exception>
    /// <remarks>
    /// <para><b>A <see cref="MultipartReader"/>, not <c>ReadFormAsync</c>.</b> The form reader
    /// buffers the whole body — to disk, past a threshold — before the handler sees a byte of it,
    /// applies its own limits with its own error shapes, and would put the caller's workbook in the
    /// container's filesystem on the way to the blob it is going to anyway. Walking the sections
    /// keeps the body in one place, under one cap, and never on disk.</para>
    /// <para><b>The file is held in memory, bounded by the same 10 MB step 2 already allows.</b>
    /// That is a deliberate ceiling rather than an accident of buffering: §3.1's rungs 4 to 8 have
    /// to be decided in the FS's order and a multipart body may present its parts in any order, so
    /// a request whose <c>file</c> section precedes its <c>turnstileToken</c> would otherwise be
    /// judged on its bytes (step 7) before its token (step 5) — the ladder's order becoming a
    /// property of the client's serialiser. Nothing is written anywhere until step 10; "held" here
    /// means one bounded buffer for the length of one request.</para>
    /// <para><b>The first occurrence of each field wins.</b> A repeated <c>file</c> cannot smuggle
    /// a second payload past the checks, because the section that is validated is the section that
    /// is uploaded — later ones are drained and discarded. §3.1 does not legislate duplicates; this
    /// is the reading that cannot be exploited.</para>
    /// </remarks>
    internal static async Task<UploadForm> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!TryGetBoundary(request, out string boundary))
        {
            return Failed(UploadFormOutcome.NotMultipart);
        }

        // The connection-level bound, and the one that actually stops an attacker: this code stops
        // BUFFERING at the cap, but a multipart body may hold any number of sections and the reader
        // drains each one it is not interested in — so without this a body of a hundred 10 MB
        // sections would be read in full. The allowance above the cap is what lets the server drain
        // the tail of a request this code refuses, so the caller reads the 413 instead of a reset.
        // Set before the first read, which is the only time the feature is writable.
        IHttpMaxRequestBodySizeFeature? sizeFeature =
            request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (sizeFeature is { IsReadOnly: false })
        {
            sizeFeature.MaxRequestBodySize = MaxRequestBytes + DrainAllowanceBytes;
        }

        var reader = new MultipartReader(boundary, request.Body);

        bool hasFile = false;
        string fileName = string.Empty;
        ReadOnlyMemory<byte> content = default;
        string? token = null;
        string? options = null;

        try
        {
            while (await reader.ReadNextSectionAsync(cancellationToken).ConfigureAwait(false) is { } section)
            {
                if (!ContentDispositionHeaderValue.TryParse(
                        section.ContentDisposition,
                        out ContentDispositionHeaderValue? disposition))
                {
                    continue;
                }

                string name = HeaderUtilities.RemoveQuotes(disposition.Name).ToString();

                if (string.Equals(name, FileField, StringComparison.Ordinal))
                {
                    if (hasFile)
                    {
                        continue;
                    }

                    hasFile = true;

                    // FileNameStar is RFC 5987's encoded form and is what a browser sends for a
                    // non-ASCII name; preferred when present, exactly as the header's own rule says.
                    fileName = HeaderUtilities
                        .RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName)
                        .ToString();

                    (bool tooLarge, content) = await ReadCappedAsync(
                        section.Body, MaxRequestBytes, cancellationToken).ConfigureAwait(false);

                    if (tooLarge)
                    {
                        return Failed(UploadFormOutcome.TooLarge);
                    }

                    continue;
                }

                if (string.Equals(name, TurnstileTokenField, StringComparison.Ordinal))
                {
                    token ??= await ReadFieldAsync(section.Body, cancellationToken).ConfigureAwait(false);
                }
                else if (string.Equals(name, OptionsField, StringComparison.Ordinal))
                {
                    options ??= await ReadFieldAsync(section.Body, cancellationToken).ConfigureAwait(false);
                }

                // Any other field is ignored rather than refused. §3.1 names three and rejects
                // unknown members of `options`; it says nothing about extra FORM fields, and a
                // browser is free to add one. Ignoring them is the reading that does not invent a
                // rung.
            }
        }
        catch (BadHttpRequestException failure) when (failure.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            // The server enforced MaxRequestBodySize before this code counted anything — a body
            // whose bulk is in its boundaries or in a field rather than in the file section.
            return Failed(UploadFormOutcome.TooLarge);
        }
        catch (Exception failure) when (failure is InvalidDataException or IOException)
        {
            // A malformed multipart envelope. InvalidDataException is a header block over the
            // reader's limit or a section the reader cannot make sense of; IOException is the body
            // simply stopping — an unterminated section, a final boundary that never arrives, a
            // caller whose connection dropped. Kestrel's own BadHttpRequestException is an
            // IOException too, and every one of it other than the 413 caught above means the same
            // thing here.
            //
            // All of them are step 4's answer rather than a 500: no field reached this code, and a
            // body this service could not read is not a fault in this service. A caller who has
            // gone away is not answered at all, so a 400 written into a closed connection costs
            // nothing.
            return Failed(UploadFormOutcome.NotMultipart);
        }

        return new UploadForm(UploadFormOutcome.Read, hasFile, fileName, content, token, options);
    }

    /// <summary>
    /// Reads and throws away what is left of the body of a request the FS-16 §3.1 ladder has already
    /// refused, so that the refusal can be handed over on a connection that is still healthy.
    /// </summary>
    /// <param name="request">The request. What remains of its body is consumed and discarded.</param>
    /// <param name="cancellationToken">Abandons the drain when the caller hangs up.</param>
    /// <returns>
    /// A task that completes when the body has ended, the allowance is spent, or the caller has gone.
    /// It does not fault: every way this can end is a way the refusal above it is already written.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    /// <remarks>
    /// <para><b>Why the server has to do this itself, rather than let the framework do it.</b> A
    /// handler that answers without having read the whole body leaves the rest of it on the socket,
    /// and Kestrel drains that remainder for it afterwards — under a wall clock of its own that is
    /// not configurable and is not a member of <c>KestrelServerLimits</c>: <b>five seconds</b>,
    /// after which it aborts the connection. Measured, with Kestrel naming it
    /// (event <c>RequestBodyDrainTimedOut</c>, "automatic draining of the request body timed out
    /// after taking over 5 seconds"): the caller's 413 had already been written and delivered, and
    /// the reset that followed it took the response with it — an
    /// <c>IOException: An existing connection was forcibly closed by the remote host</c> at the
    /// caller, which is not a status code and cannot be told apart from the site being down.</para>
    /// <para><b>Five seconds is shorter than a 10 MB upload.</b> That is why this matters beyond a
    /// loaded test box: every rung above §3.1's parse answers before a byte of the body is read — the
    /// kill switch, step 2's <c>Content-Length</c> half, the rate check and the 501 — and so does
    /// step 4 itself when <see cref="ReadAsync"/> found no boundary to parse with. On all of them the
    /// whole declared body is what has to drain, and on any ordinary uplink it does not
    /// arrive inside five seconds. Draining here puts the same work inside the request, where the
    /// limit that applies is <c>MinRequestBodyDataRate</c> — a RATE, which drops a peer that has
    /// stopped talking and cannot mistake a slow caller for a dead one. The wall clock was the whole
    /// defect; this does not replace it with another one.</para>
    /// <para><b>It does not touch the connection's own ceiling, and that is a correction rather than
    /// an omission.</b> Lowering <c>MaxRequestBodySize</c> to
    /// <see cref="MaxRequestBytes"/> + <see cref="DrainAllowanceBytes"/> here — the total the stream
    /// half sets, which looks like the symmetrical thing to do — cuts the connection off mid-body for
    /// exactly the caller FS-16 §13's <c>play-oversized-11mb</c> row says must be answered: an 11 MB
    /// upload is 900 KB past that total, so the server would stop reading and abort with the 413
    /// undelivered. Measured, on Linux, by the row itself; Windows passed it, because whether the
    /// caller is still writing when the abort lands is a property of the socket buffers.
    /// <b>The connection's limit is the connection's policy</b> — Kestrel's default, or whatever the
    /// stream half already fixed it to — and a refusal is not the place to redefine it.</para>
    /// <para><b>What bounds THIS loop is the request's own declaration</b>, plus
    /// <see cref="DrainAllowanceBytes"/> for a caller whose header under-declared: a body that says
    /// how long it is cannot need more than that, and a chunked body, which says nothing, gets
    /// <see cref="MaxRequestBytes"/> — the most it was ever allowed to send. That is a backstop
    /// against a stream that neither ends nor fails rather than a policy: the policy is the ceiling
    /// above, which trips first for anything genuinely abusive and arrives here as an exception.
    /// Nothing is held either way — the bytes go into one reused chunk and are dropped.</para>
    /// <para><b>Called after the refusal is on the wire, not before.</b> The caller keeps the early
    /// answer they already got; what this adds is that the connection carrying it survives long
    /// enough for them to read it. <c>UploadLadder.AnswerThenDrainAsync</c> is where that order is
    /// fixed for all five rungs that need it, and has the measurement for why it is that way
    /// round.</para>
    /// <para><b>Nothing here is worth failing a request over</b>, which is why it swallows rather
    /// than propagates. The response is already committed by the time this is called, so there is no
    /// answer left to change; a fault would only turn a request that was answered correctly into an
    /// error-level log line. A caller who declared a body and then stopped sending it is dropped by
    /// <c>MinRequestBodyDataRate</c> in the deployed shape — the test fixture turns that rate off on
    /// purpose (see the suite's own <c>PlaygroundServer</c>), so there a drain waits for the host to
    /// stop it.</para>
    /// </remarks>
    internal static async Task DrainAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        byte[] chunk = new byte[81920];
        long allowance = (request.ContentLength ?? MaxRequestBytes) + DrainAllowanceBytes;

        try
        {
            while (allowance > 0)
            {
                int read = await request.Body
                    .ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, allowance)), cancellationToken)
                    .ConfigureAwait(false);

                if (read == 0)
                {
                    return;
                }

                allowance -= read;
            }
        }
        catch (Exception failure) when (failure is IOException or OperationCanceledException)
        {
            // Three shapes, one answer. Kestrel's own 413 for MaxRequestBodySize is a
            // BadHttpRequestException and therefore an IOException; a caller who went away mid-body
            // is a plain one; and a connection the server itself aborts — a caller who hung up, a
            // host that is shutting down — surfaces as a cancellation on this read. None of them
            // leaves anything to drain, and the refusal above is written and flushed before any of
            // them can happen, so there is nothing for this method to report to anybody.
        }
    }

    /// <summary>The multipart boundary, when the request is a multipart form at all.</summary>
    private static bool TryGetBoundary(HttpRequest request, out string boundary)
    {
        boundary = string.Empty;

        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out MediaTypeHeaderValue? mediaType)
            || !mediaType.MediaType.Equals(MultipartFormData, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // An empty or absent boundary makes the body unparseable; MultipartReader would throw on
        // it, and this is the same answer without the exception.
        boundary = HeaderUtilities.RemoveQuotes(mediaType.Boundary).ToString();
        return boundary.Length > 0;
    }

    /// <summary>A non-file field's value, capped at <see cref="MaxFieldBytes"/>.</summary>
    private static async Task<string> ReadFieldAsync(Stream body, CancellationToken cancellationToken)
    {
        (_, ReadOnlyMemory<byte> bytes) = await ReadCappedAsync(body, MaxFieldBytes, cancellationToken)
            .ConfigureAwait(false);

        // No BOM handling and no encoding detection: a form field is UTF-8, and a value that is not
        // decodes to replacement characters and then fails whichever rung is about to judge it.
        return Encoding.UTF8.GetString(bytes.Span);
    }

    /// <summary>
    /// Reads a section's body into memory, stopping at <paramref name="limit"/> bytes.
    /// </summary>
    /// <returns>
    /// Whether the section had more to give than the limit allowed, and the bytes read up to it.
    /// The caller decides what that means: over the request cap it is step 2's 413, over the field
    /// cap it is a truncated value the ladder judges on its merits.
    /// </returns>
    private static async Task<(bool TooLarge, ReadOnlyMemory<byte> Content)> ReadCappedAsync(
        Stream body,
        long limit,
        CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];

        while (true)
        {
            int read = await body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return (false, buffer.ToArray());
            }

            if (buffer.Length + read > limit)
            {
                buffer.Write(chunk, 0, (int)(limit - buffer.Length));
                return (true, buffer.ToArray());
            }

            buffer.Write(chunk, 0, read);
        }
    }
}
