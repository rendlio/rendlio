using System.Text.Json;

namespace Rendlio.Playground.Api.Turnstile;

/// <summary>
/// The default <see cref="ITurnstileVerifier"/>: one form POST to Cloudflare's siteverify endpoint.
/// </summary>
/// <remarks>
/// <para><b>The secret is never in this repository, in configuration, or in CI.</b> It reaches the
/// deployed app as <c>TURNSTILE_SECRET_KEY</c>, whose value is a Key Vault reference the app's own
/// managed identity resolves; the local loop uses Cloudflare's published always-passes test secret,
/// which is a documented constant rather than a credential. Nothing here logs it, echoes it or puts
/// it in an exception message — <see cref="VerifyFailed"/> and <see cref="VerifyRefused"/> carry no
/// argument at all.</para>
/// <para><b>Nothing about the caller is logged either.</b> Not the token, not the address, not the
/// error codes siteverify returned: the token is a bearer value for one challenge and the address is
/// the one thing FS-16 §8.2 refuses to keep. What an operator gets is that a verification failed and
/// whether it failed because the endpoint could not be reached — which is the only half of it they
/// can act on.</para>
/// <para><b>Fail closed, everywhere.</b> A network failure, a timeout, a non-2xx answer, a body that
/// does not parse, and a revision with no secret at all are all <see langword="false"/>. The
/// alternative — allowing an upload because the challenge could not be checked — would turn any
/// outage at Cloudflare into an open playground, which is the exact condition §8's controls exist
/// for.</para>
/// <para><b>The mockable seam is the <see cref="HttpMessageHandler"/> under this client, not this
/// class.</b> The FS-16 §13 row <c>play-turnstile-invalid</c> therefore drives the shipped form
/// encoding, the shipped endpoint and the shipped response reading, and substitutes only the wire —
/// the same choice, for the same reason, as the rate limiter's stubbed table transport.</para>
/// </remarks>
internal sealed partial class TurnstileVerifier : ITurnstileVerifier
{
    /// <summary>
    /// The app-setting name the secret arrives under.
    /// </summary>
    /// <remarks>
    /// <b>Deliberately not in the <c>PLAY_*</c> namespace</b>, and the one setting this service
    /// reads that is not. <c>PLAY_*</c> is this lane's operational-switch family and
    /// <see cref="PlaygroundSettings"/> states that none of its members is a secret or may become
    /// one; a Key Vault reference is a different kind of thing. The vault secret is
    /// <c>turnstile-secret-key</c>.
    /// </remarks>
    internal const string SecretKeySetting = "TURNSTILE_SECRET_KEY";

    /// <summary>The siteverify endpoint FS-16 §3.1 step 5 names.</summary>
    internal const string SiteVerifyUrl = "https://challenges.cloudflare.com/turnstile/v0/siteverify";

    /// <summary>The named <see cref="HttpClient"/> the verifier is built on.</summary>
    /// <remarks>
    /// A named client rather than a bare <see cref="HttpClient"/> so the handler's lifetime — and
    /// therefore DNS refresh — is the factory's problem, and so a test can substitute the primary
    /// handler for this name alone without reaching any other HTTP this service might one day do.
    /// The client is created per verification and never held: this verifier is a singleton, and a
    /// singleton that captured one would pin the handler chain it was built with for the life of
    /// the revision — which is exactly the rotation the factory exists to do. Creating one is a
    /// small allocation over a pooled handler, not a new connection pool.
    /// </remarks>
    internal const string HttpClientName = "turnstile";

    /// <summary>
    /// How long siteverify gets. FS-16 gives no number, so this is a documented fallback: it is an
    /// abuse control in front of an upload, and a caller waiting on a challenge check is a caller
    /// watching a spinner.
    /// </summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly IHttpClientFactory _clients;
    private readonly string _secret;
    private readonly ILogger<TurnstileVerifier> _logger;

    /// <summary>Creates the verifier.</summary>
    /// <param name="clients">The factory the form POST's client comes from.</param>
    /// <param name="secret">
    /// The Turnstile secret, or empty when this revision has none. Empty is not a boot failure — see
    /// the class remarks and <c>ConversionServices</c>.
    /// </param>
    /// <param name="logger">Where a failed verification is recorded, without its inputs.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal TurnstileVerifier(IHttpClientFactory clients, string secret, ILogger<TurnstileVerifier> logger)
    {
        ArgumentNullException.ThrowIfNull(clients);
        ArgumentNullException.ThrowIfNull(secret);
        ArgumentNullException.ThrowIfNull(logger);

        _clients = clients;
        _secret = secret;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<bool> VerifyAsync(string token, string remoteIp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(remoteIp);

        if (_secret.Length == 0)
        {
            // No round trip: with no secret every answer would be a refusal anyway, and calling
            // Cloudflare once per upload to be told so would be an outbound request per attacker
            // request. The startup warning already told the operator; this is the per-request half,
            // at Warning because a revision in this state accepts nothing.
            VerifyUnconfigured(_logger);
            return false;
        }

        var fields = new List<KeyValuePair<string, string>>(3)
        {
            new("secret", _secret),
            new("response", token),
        };

        if (remoteIp.Length > 0)
        {
            fields.Add(new KeyValuePair<string, string>("remoteip", remoteIp));
        }

        try
        {
            using HttpClient client = _clients.CreateClient(HttpClientName);
            using var content = new FormUrlEncodedContent(fields);
            using HttpResponseMessage response = await client
                .PostAsync(new Uri(SiteVerifyUrl, UriKind.Absolute), content, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                VerifyRefused(_logger, (int)response.StatusCode);
                return false;
            }

            await using Stream body = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);

            using JsonDocument document = await JsonDocument
                .ParseAsync(body, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            // `success` and nothing else. `error-codes` is deliberately unread: it would only ever
            // reach a log line, and a log line naming why one caller's challenge failed is a log
            // line about that caller.
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("success", out JsonElement success)
                && success.ValueKind == JsonValueKind.True;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The CALLER hung up. Not a verification failure and not this service's to log —
            // rethrown so the request unwinds rather than being answered 403 by a ladder nobody is
            // listening to.
            throw;
        }
        catch (Exception failure) when (failure is HttpRequestException or OperationCanceledException or JsonException)
        {
            // Unreachable endpoint, the client's own timeout (which surfaces as a cancellation with
            // nobody's token signalled), or a body that is not JSON. Fail closed. The exception's
            // type is enough for an operator to tell an outage from a misconfiguration; its message
            // is not logged, because an HttpRequestException's can carry the request URI and a
            // JsonException's can carry the body.
            VerifyFailed(_logger, failure.GetType().Name);
            return false;
        }
    }

    [LoggerMessage(
        EventId = 30,
        Level = LogLevel.Warning,
        Message = "A Turnstile verification could not be made: no secret is configured, so every upload is refused.")]
    private static partial void VerifyUnconfigured(ILogger logger);

    [LoggerMessage(
        EventId = 31,
        Level = LogLevel.Warning,
        Message = "Turnstile siteverify answered {StatusCode}; the upload is refused.")]
    private static partial void VerifyRefused(ILogger logger, int statusCode);

    [LoggerMessage(
        EventId = 32,
        Level = LogLevel.Warning,
        Message = "Turnstile siteverify could not be reached ({Failure}); the upload is refused.")]
    private static partial void VerifyFailed(ILogger logger, string failure);
}
