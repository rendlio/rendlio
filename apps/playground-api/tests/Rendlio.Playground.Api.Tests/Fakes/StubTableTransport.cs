
using System.Net;
using System.Text;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// One request the <c>RateLimits</c> table client put on the wire, as the stub saw it.
/// </summary>
/// <param name="Method">The HTTP method — the difference between a merge and a replace.</param>
/// <param name="Uri">The full request URI, including the OData query.</param>
/// <param name="Headers">The request headers, joined per name.</param>
/// <param name="Body">The request body, or empty when there was none.</param>
internal sealed record RecordedTableRequest(
    string Method,
    Uri Uri,
    IReadOnlyDictionary<string, string> Headers,
    string Body)
{
    /// <summary>The value of a request header, or <see langword="null"/> when it was not sent.</summary>
    /// <param name="name">The header name, matched case-insensitively as HTTP does.</param>
    /// <returns>The joined value, or <see langword="null"/>.</returns>
    internal string? Header(string name) =>
        Headers.TryGetValue(name, out string? value) ? value : null;

    /// <summary>The decoded value of one OData query parameter, or <see langword="null"/>.</summary>
    /// <param name="name">The parameter name, e.g. <c>$filter</c>.</param>
    /// <returns>The decoded value, or <see langword="null"/> when the query has no such parameter.</returns>
    internal string? Query(string name)
    {
        foreach (string pair in Uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = pair.IndexOf('=', StringComparison.Ordinal);
            if (equals > 0 && Uri.UnescapeDataString(pair[..equals]) == name)
            {
                return Uri.UnescapeDataString(pair[(equals + 1)..]);
            }
        }

        return null;
    }
}

/// <summary>
/// The Table Storage wire, stubbed — what <see cref="Rendlio.Playground.Api.RateLimiting.TableRateLimitCounterStore"/>
/// sends, and what it is told back.
/// </summary>
/// <remarks>
/// <para><b>Why a transport rather than the in-memory store.</b>
/// <see cref="InMemoryRateLimitCounterStore"/> replaces the port, so every test above it exercises
/// the limiter's rule and none of them exercises the adapter under it. That adapter is where the
/// claims live that fail SILENTLY when they are wrong: a merge written as a replace rewrites
/// <c>purgeAfter</c> on every request and turns FS-16 §8.2's fixed window into a sliding one; a
/// purge filter that quoted its column name compares a string to a string and sweeps nothing, for
/// ever, with no error anywhere. Neither shows up as a failed request, so neither can be caught by
/// anything except reading what went on the wire.</para>
/// <para><b>Offline, and deliberately not Azurite.</b> The WI defers the emulator leg to B2-18, and
/// a container is the wrong tool for these assertions anyway: Azurite would answer the requests but
/// would not let a test say "this was a MERGE and it carried If-Match". Substituting the
/// <see cref="HttpMessageHandler"/> under the SDK's own <c>HttpClientTransport</c> keeps every layer
/// of <c>Azure.Data.Tables</c> — its URI building, its OData serialisation, its ETag handling and
/// its status-to-exception mapping — in the test, and replaces only the socket.</para>
/// </remarks>
internal sealed class StubTableTransport : HttpMessageHandler
{
    private readonly Func<RecordedTableRequest, HttpResponseMessage> _respond;
    private readonly List<RecordedTableRequest> _requests = [];
    private readonly Lock _gate = new();

    /// <summary>Creates the stub.</summary>
    /// <param name="respond">
    /// Answers each request. Called after the request is recorded, so a responder may switch on
    /// what has already been asked.
    /// </param>
    internal StubTableTransport(Func<RecordedTableRequest, HttpResponseMessage> respond)
    {
        ArgumentNullException.ThrowIfNull(respond);
        _respond = respond;
    }

    /// <summary>Every request the client made, in order.</summary>
    internal IReadOnlyList<RecordedTableRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>The requests that were not the client's one-off <c>CreateIfNotExists</c> call.</summary>
    /// <remarks>
    /// The adapter creates the table on first use (its own remarks say why), so every store test
    /// would otherwise have to skip a request it did not ask for. Matched on the collection URI
    /// rather than on an index, so it stays right if the create ever moves.
    /// </remarks>
    internal IReadOnlyList<RecordedTableRequest> EntityRequests =>
        [.. Requests.Where(request => !IsTableCreate(request))];

    /// <summary>The <c>CreateIfNotExists</c> calls — the adapter claims there is at most one.</summary>
    internal IReadOnlyList<RecordedTableRequest> TableCreateRequests =>
        [.. Requests.Where(IsTableCreate)];

    private static bool IsTableCreate(RecordedTableRequest request) =>
        request.Uri.AbsolutePath.EndsWith("/Tables", StringComparison.Ordinal);

    /// <summary>An empty 2xx, as the service answers a write.</summary>
    /// <param name="status">The status code.</param>
    /// <returns>The response.</returns>
    internal static HttpResponseMessage NoContent(HttpStatusCode status = HttpStatusCode.NoContent) =>
        new(status) { Content = new StringContent(string.Empty) };

    /// <summary>A JSON entity body, as the service answers a point read or a query.</summary>
    /// <param name="json">The body.</param>
    /// <returns>The response.</returns>
    internal static HttpResponseMessage Json(string json)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

        return response;
    }

    /// <summary>A failure, in the shape the SDK maps to <see cref="Azure.RequestFailedException"/>.</summary>
    /// <param name="status">The status code.</param>
    /// <param name="code">The Table Storage error code.</param>
    /// <returns>The response.</returns>
    internal static HttpResponseMessage Failure(HttpStatusCode status, string code)
    {
        // Concatenated rather than interpolated: the OData error envelope ends in three closing
        // braces, which a raw interpolated literal cannot carry without more '$' than it is worth.
        string body =
            "{\"odata.error\":{\"code\":\"" + code
            + "\",\"message\":{\"lang\":\"en-US\",\"value\":\"" + code + "\"}}}";

        return new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        string body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, IEnumerable<string> values) in request.Headers)
        {
            headers[name] = string.Join(",", values);
        }

        if (request.Content is not null)
        {
            foreach ((string name, IEnumerable<string> values) in request.Content.Headers)
            {
                headers[name] = string.Join(",", values);
            }
        }

        var recorded = new RecordedTableRequest(
            request.Method.Method,
            request.RequestUri ?? throw new InvalidOperationException("a request with no URI"),
            headers,
            body);

        lock (_gate)
        {
            _requests.Add(recorded);
        }

        HttpResponseMessage response = _respond(recorded);
        response.RequestMessage = request;
        return response;
    }
}
