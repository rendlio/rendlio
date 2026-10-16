using System.Net;

namespace Rendlio.Playground.Email.Tests.Fakes;

/// <summary>
/// An <see cref="HttpMessageHandler"/> that answers from a script and keeps what it was asked, so the
/// Postmark adapter is testable without a network.
/// </summary>
/// <remarks>
/// The adapter's whole job is the shape of one request and the reading of one response, and both are
/// only assertable if the transport is under the test's control. The request body is captured as text
/// before the response is produced, because <see cref="HttpRequestMessage"/> is disposed by the time an
/// assertion runs.
/// </remarks>
internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;
    private readonly List<CapturedRequest> _requests = [];

    /// <summary>Answers every request with <paramref name="status"/> and <paramref name="body"/>.</summary>
    /// <param name="status">The status to return.</param>
    /// <param name="body">The response body.</param>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    internal StubHttpMessageHandler(HttpStatusCode status, string body)
    {
        ArgumentNullException.ThrowIfNull(body);

        _respond = (_, _) => Task.FromResult(
            new HttpResponseMessage(status) { Content = new StringContent(body) });
    }

    /// <summary>Answers by calling <paramref name="respond"/>.</summary>
    /// <param name="respond">Produces the response, or throws to simulate a transport failure.</param>
    /// <exception cref="ArgumentNullException"><paramref name="respond"/> is <see langword="null"/>.</exception>
    internal StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        ArgumentNullException.ThrowIfNull(respond);
        _respond = (request, _) => Task.FromResult(respond(request));
    }

    /// <summary>What it was asked, in order.</summary>
    internal IReadOnlyList<CapturedRequest> Requests => _requests;

    /// <summary>The one request this scenario made.</summary>
    /// <returns>It.</returns>
    internal CapturedRequest Single() => _requests.ShouldHaveSingleItem();

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A real handler observes the token; a stub that did not would let a test pass that only proved
        // the stub ignores cancellation.
        cancellationToken.ThrowIfCancellationRequested();

        string body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        _requests.Add(new CapturedRequest(
            request.Method,
            request.RequestUri,
            request.Headers.TryGetValues("X-Postmark-Server-Token", out IEnumerable<string>? token)
                ? string.Join(',', token)
                : null,
            request.Content?.Headers.ContentType?.MediaType,
            body));

        return await _respond(request, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>One request a <see cref="StubHttpMessageHandler"/> saw.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Uri">The target.</param>
/// <param name="ServerToken">The <c>X-Postmark-Server-Token</c> header, if present.</param>
/// <param name="MediaType">The request's content type.</param>
/// <param name="Body">The request body as text.</param>
internal sealed record CapturedRequest(
    HttpMethod Method,
    Uri? Uri,
    string? ServerToken,
    string? MediaType,
    string Body);
