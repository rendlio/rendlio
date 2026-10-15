using System.Net;
using System.Text;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>One siteverify request, as the stub saw it on the wire.</summary>
/// <param name="Uri">The full request URI.</param>
/// <param name="Fields">The decoded <c>application/x-www-form-urlencoded</c> body.</param>
internal sealed record RecordedSiteVerify(Uri Uri, IReadOnlyDictionary<string, string> Fields)
{
    /// <summary>One field's value, or <see langword="null"/> when the body did not carry it.</summary>
    /// <param name="name">The field name, e.g. <c>remoteip</c>.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    internal string? Field(string name) => Fields.TryGetValue(name, out string? value) ? value : null;
}

/// <summary>
/// Cloudflare's siteverify endpoint, stubbed at the transport — the FS-16 §13 row
/// <c>play-turnstile-invalid</c>'s "mocked siteverify".
/// </summary>
/// <remarks>
/// <para><b>Why a handler rather than a fake <c>ITurnstileVerifier</c>.</b> Replacing the port would
/// leave the shipped verifier — its form encoding, its endpoint, its reading of <c>success</c>, its
/// fail-closed arms — exercised by nothing at all, and those are where the claims live that fail
/// silently when they are wrong: a secret sent under the wrong field name is a permanent
/// <c>success: false</c> that looks exactly like a caller with a bad token. Substituting the
/// <see cref="HttpMessageHandler"/> keeps every layer above the socket real. Same choice, same
/// reason, as <see cref="StubTableTransport"/>.</para>
/// <para>It records what went out, so the tests can assert that the secret and the token travel
/// under §3.1's own field names and that <c>remoteip</c> is the caller's address.</para>
/// </remarks>
internal sealed class StubSiteVerifyHandler : HttpMessageHandler
{
    private readonly Lock _gate = new();
    private readonly List<RecordedSiteVerify> _requests = [];
    private readonly Func<RecordedSiteVerify, HttpResponseMessage> _respond;

    /// <summary>Creates a handler that answers every request the same way.</summary>
    /// <param name="respond">What to answer with.</param>
    internal StubSiteVerifyHandler(Func<RecordedSiteVerify, HttpResponseMessage> respond)
    {
        ArgumentNullException.ThrowIfNull(respond);
        _respond = respond;
    }

    /// <summary>Every siteverify request that was made, in order.</summary>
    internal IReadOnlyList<RecordedSiteVerify> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>A handler that answers <c>{ "success": true }</c>.</summary>
    /// <returns>The handler.</returns>
    internal static StubSiteVerifyHandler Passing() => new(static _ => Json("{\"success\":true}"));

    /// <summary>
    /// A handler that answers <c>{ "success": false, "error-codes": ["invalid-input-response"] }</c>
    /// — what Cloudflare returns for a token that is not good, and a 200 while it does so.
    /// </summary>
    /// <returns>The handler.</returns>
    internal static StubSiteVerifyHandler Failing() =>
        new(static _ => Json("{\"success\":false,\"error-codes\":[\"invalid-input-response\"]}"));

    /// <summary>A handler that answers with a status rather than a verdict.</summary>
    /// <param name="status">The status to answer with.</param>
    /// <returns>The handler.</returns>
    internal static StubSiteVerifyHandler Answering(HttpStatusCode status) =>
        new(_ => new HttpResponseMessage(status) { Content = new StringContent(string.Empty) });

    /// <summary>A handler whose every request fails at the transport.</summary>
    /// <returns>The handler.</returns>
    internal static StubSiteVerifyHandler Unreachable() =>
        new(static _ => throw new HttpRequestException("siteverify is unreachable"));

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        string body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        var recorded = new RecordedSiteVerify(
            request.RequestUri ?? new Uri("about:blank"),
            Decode(body));

        lock (_gate)
        {
            _requests.Add(recorded);
        }

        return _respond(recorded);
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

    private static Dictionary<string, string> Decode(string body)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = pair.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
            {
                continue;
            }

            fields[Uri.UnescapeDataString(pair[..equals])] =
                Uri.UnescapeDataString(pair[(equals + 1)..].Replace('+', ' '));
        }

        return fields;
    }
}
