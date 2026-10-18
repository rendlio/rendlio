using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Rendlio.Playground.Email.Mail;

/// <summary>
/// The FS-16 §7 provider, over its documented single-message REST endpoint.
/// </summary>
/// <remarks>
/// <para><b>Plain <see cref="HttpClient"/> against the documented endpoint, and no client package.</b>
/// The official Postmark client is MIT and would restore, but it buys nothing this adapter needs — one
/// POST, one JSON body, one response object — and this lane may reference only packages already pinned
/// AND already recorded in <c>spec/dependency-policy.json</c> (apps/README.md, "Dependencies"), which
/// for <c>apps/playground-email/</c> is none. The work item says the same thing from the other end: a
/// Postmark NuGet client would need B2-03b registration first.</para>
/// <para><b>It owns its <see cref="HttpClient"/>, and disposes it.</b> A client with a bounded
/// <see cref="SocketsHttpHandler.PooledConnectionLifetime"/> is the documented pattern for a long-lived
/// client without <c>IHttpClientFactory</c> — it pools sockets and still re-resolves DNS. Taking the
/// factory would mean admitting <c>Microsoft.Extensions.Http</c> for one endpoint. The constructor that
/// accepts a client exists for a host that wants to supply one; that client is left to its owner, and
/// it is what the suite drives through a stub handler.</para>
/// <para><b>Transient and permanent are told apart, because a human reading the counters needs the
/// difference.</b> A 429 or a 5xx is worth the message's remaining deliveries; a rejected recipient or
/// a refused token is not. Note the case this makes visible: while the Postmark account is in
/// <b>Test mode</b> — production approval for sending to arbitrary recipients is submitted and pending
/// (HANDOVER-M2) — sending to an address the account has not confirmed comes back as a permanent
/// rejection. That is correct, and it is why the first live send waits on the operator's application
/// rather than on code.</para>
/// <para><b>A 200 with no <c>SubmittedAt</c> is still accepted.</b> Nothing in FS-16 §9
/// measures this send's latency — the metric is a count — so a missing timestamp here is recorded as
/// absent rather than turned into a refusal. Failing an accepted send would leave the message on the
/// queue and send the recipient a second copy on the next delivery, which is the one outcome FS-16 §7's
/// "ONE transactional email" rules out.</para>
/// <para>The server token is read from configuration by <see cref="EmailJobSettings"/>, which refuses a
/// value holding a control character, and is never logged, never put in an exception message, and never
/// returned.</para>
/// </remarks>
internal sealed class PostmarkEmailSender : IEmailSender, IDisposable
{
    /// <summary>Postmark's single-message endpoint.</summary>
    internal const string Endpoint = "https://api.postmarkapp.com/email";

    /// <summary>
    /// The message stream this job sends on: Postmark's default transactional stream, whose id is
    /// <c>outbound</c>.
    /// </summary>
    /// <remarks>
    /// Stated rather than configurable. FS-16 §7 names no setting for it, and a playground notification
    /// on a broadcast stream would be a deliverability defect nobody could see from configuration — and
    /// would also be the marketing-list behaviour §7 forbids, arrived at by a stream id.
    /// </remarks>
    internal const string TransactionalStream = "outbound";

    /// <summary>
    /// How long one send may take before the attempt is abandoned: 30 seconds.
    /// </summary>
    /// <remarks>
    /// <para>The whole request, and there is exactly one per delivery —
    /// <see cref="Jobs.EmailDrain"/> does not retry inside a lease, because a retry is what the queue's
    /// redelivery ladder is for. So this is the hard bound on how long a message can be held while its
    /// e-mail is in flight, and that makes it the number <see cref="EmailJobSettings.VisibilityTimeout"/>
    /// is derived from rather than a private detail of this adapter. Named rather than inline so the two
    /// can be asserted against each other: a lease at or below this bound would redeliver a message
    /// whose send has not yet returned, which is the duplicate FS-16 §7 rules out.</para>
    /// <para>Stated rather than configurable, for the reason the stream id above is: FS-16 names no
    /// setting for it, and a value an operator could raise past the lease would be a way to configure
    /// that duplicate.</para>
    /// </remarks>
    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    private const string TokenHeader = "X-Postmark-Server-Token";

    private static readonly JsonSerializerOptions WireOptions = new()
    {
        // Postmark's field names are PascalCase, which is how the DTOs below are declared, so no naming
        // policy is applied. Case-insensitive reads because a provider that starts returning camelCase
        // must not silently deserialize to an empty result.
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient _http;
    private readonly SocketsHttpHandler? _ownedHandler;
    private readonly string _serverToken;

    /// <summary>Creates the adapter with a client of its own.</summary>
    /// <param name="settings">The job settings, for the server token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    internal PostmarkEmailSender(EmailJobSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _serverToken = settings.PostmarkServerToken;

        // Held in a field rather than handed to the client's disposeHandler, so ownership of both is
        // this object's and Dispose releases both. PooledConnectionLifetime is what makes a long-lived
        // client safe: sockets are pooled, and recycling them means a DNS change is picked up rather
        // than pinned for the process's life. The timeout is well under a queue visibility window, so a
        // hung provider fails the attempt instead of holding the message invisible.
        _ownedHandler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        };
        _http = new HttpClient(_ownedHandler, disposeHandler: false)
        {
            Timeout = RequestTimeout,
        };
    }

    /// <summary>Creates the adapter over a supplied client.</summary>
    /// <param name="settings">The job settings, for the server token.</param>
    /// <param name="http">The client to send on. Not disposed by this instance.</param>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    internal PostmarkEmailSender(EmailJobSettings settings, HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(http);

        _serverToken = settings.PostmarkServerToken;
        _http = http;
        _ownedHandler = null;
    }

    /// <inheritdoc />
    public async Task<EmailSendResult> SendAsync(
        OutboundEmail email,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);

        // Checked before the request is built, and not left to the transport: the token is cancelled on
        // shutdown, and starting a send nothing is left to record the outcome of would risk exactly the
        // duplicate FS-16 §7's "ONE transactional email" rules out.
        cancellationToken.ThrowIfCancellationRequested();

        using HttpRequestMessage request = new(HttpMethod.Post, Endpoint);

        // The result is not read because it cannot be false: this overload validates the header's NAME
        // alone, and TokenHeader is a constant that passes. It is also why EmailJobSettings checks the
        // token's own characters — no part of this call, and nothing in the socket handler underneath
        // it, looks at the value.
        request.Headers.TryAddWithoutValidation(TokenHeader, _serverToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = new StringContent(
            JsonSerializer.Serialize(SendRequest.Build(email), WireOptions),
            Encoding.UTF8,
            "application/json");

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new EmailSendException(
                "The Postmark endpoint could not be reached: " + exception.Message,
                isTransient: true,
                exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Our own token was not cancelled, so this is the client's timeout rather than a shutdown.
            // A shutdown must surface as cancellation and leave the message on the queue.
            throw new EmailSendException(
                "The Postmark request timed out.",
                isTransient: true,
                exception);
        }

        using (response)
        {
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return Interpret(response.StatusCode, body);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        // Only the client this instance created is disposed; a supplied one belongs to its owner.
        if (_ownedHandler is not null)
        {
            _http.Dispose();
            _ownedHandler.Dispose();
        }
    }

    private static EmailSendResult Interpret(HttpStatusCode status, string body)
    {
        SendResponse? parsed = null;
        if (body.Length > 0)
        {
            try
            {
                parsed = JsonSerializer.Deserialize<SendResponse>(body, WireOptions);
            }
            catch (JsonException)
            {
                // Left null on purpose: an unparseable body is reported by status code below rather
                // than masked by a parser failure. Postmark's own errors are JSON; a gateway's are not.
            }
        }

        if (status is HttpStatusCode.OK && parsed is { ErrorCode: 0 })
        {
            return new EmailSendResult(parsed.MessageID ?? "unknown", parsed.SubmittedAt);
        }

        if (status is HttpStatusCode.OK && parsed is null)
        {
            // Postmark answers this endpoint with JSON, so a 200 that is not JSON was written by
            // something else on the path — a proxy, a gateway, a captive portal — and whether the
            // message was accepted is then unknown. Said plainly rather than folded into the refusal
            // below: nothing refused it, and a reader sent looking for a rejection in the provider's
            // activity feed would not find one. Not transient, for the same reason the ambiguity
            // exists: the message may already have gone out, and a retry would send the recipient a
            // second copy rather than settle the question.
            throw new EmailSendException(
                "Postmark answered HTTP 200 with a body this adapter could not read, so whether the "
                    + "message was accepted is unknown: there is no MessageID to look the send up by.",
                isTransient: false);
        }

        string code = parsed is null
            ? "none"
            : parsed.ErrorCode.ToString(CultureInfo.InvariantCulture);

        // Postmark's own 'Message' field is deliberately not read into this: for an inactive or
        // rejected recipient it quotes the address, and an exception message reaches the log. The status
        // and the error code are enough to look the failure up in the provider's activity feed.
        throw new EmailSendException(
            $"Postmark refused the message: HTTP {((int)status).ToString(CultureInfo.InvariantCulture)},"
                + $" provider error code {code}.",
            isTransient: status is HttpStatusCode.TooManyRequests || (int)status >= 500)
        {
            ProviderErrorCode = parsed?.ErrorCode,
        };
    }

    /// <summary>The request body, in Postmark's own field names.</summary>
    private sealed class SendRequest
    {
        public string From { get; init; } = string.Empty;

        public string To { get; init; } = string.Empty;

        public string Subject { get; init; } = string.Empty;

        public string TextBody { get; init; } = string.Empty;

        public string HtmlBody { get; init; } = string.Empty;

        public string MessageStream { get; init; } = TransactionalStream;

        /// <summary>
        /// Open tracking, off. Postmark injects a tracking pixel when this is on, and a playground
        /// notification is not a campaign: FS-16 §7 puts the address in the queue message and the
        /// provider's send log, and an open record is a third place it would exist.
        /// </summary>
        public bool TrackOpens { get; init; }

        /// <summary>
        /// Link tracking, off, for the same reason — and for one more. Rewriting the result-page URL
        /// through a tracking domain would make the link in the email differ from the one FS-16 §7
        /// specifies, and would put a redirect between a recipient and a page that expires in an hour.
        /// </summary>
        public string TrackLinks { get; init; } = "None";

        internal static SendRequest Build(OutboundEmail email) => new()
        {
            From = email.From,
            To = email.To,
            Subject = email.Subject,
            TextBody = email.TextBody,
            HtmlBody = email.HtmlBody,
        };
    }

    /// <summary>The response body, in Postmark's own field names.</summary>
    private sealed class SendResponse
    {
        public string? MessageID { get; init; }

        public DateTimeOffset? SubmittedAt { get; init; }

        public int ErrorCode { get; init; }
    }
}
