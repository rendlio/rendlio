using System.Net;
using System.Text.Json;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The status route as the browser meets it: the paths and verbs that are not a poll, the CORS
/// header the island reads the answer through, and the bytes two identical polls produce.
/// </summary>
/// <remarks>
/// <para><see cref="JobStatusEndpointTests"/> asks what the body says; this asks what happens around
/// it. The two are different failure modes — a resolution bug returns the wrong job, a transport bug
/// returns the right job to nobody, because the island cannot read a response the browser refused to
/// hand it.</para>
/// <para>The consumer is real and is written from the FS text rather than from this code: rendlio-web
/// [B1-10]/[B1-19a] polls this route from an island on <c>https://rendlio.com</c> and mocks it from
/// FS-16 §3 (FS-17 Open decision 1). Anything below that changed would be a change to that contract.
/// </para>
/// </remarks>
public sealed class JobStatusWireTests
{
    private const string JobIdentifier = "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90";

    /// <summary>The one origin the default policy allows — pinned in <see cref="CorsPolicyTests"/>.</summary>
    private const string SiteOrigin = "https://rendlio.com";

    private static readonly DateTimeOffset Now = new(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("..%2F..%2Fuploads%2Fin.xlsx")]
    [InlineData("%2E%2E%2F%2E%2E%2Fuploads")]
    [InlineData("2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90%2F..%2Fin.xlsx")]
    public async Task An_encoded_path_traversal_is_refused_before_any_blob_path_is_composed(string segment)
    {
        // Every blob name this route touches is `{jobId}/…` concatenated, and what makes that safe
        // is the grammar upstream of it: no `/`, no `..`, no percent-encoding. Percent-encoded
        // separators are how that guarantee gets probed, because they survive a client's own path
        // normalisation and arrive as one segment.
        //
        // The assertion is the property rather than the mechanism — whichever layer refuses it,
        // nothing composes a blob path out of it, so the storage account never sees the request.
        // JobIdTests covers the same string as a value; this covers it as a URL.
        InMemoryJobStore store = new InMemoryJobStore().WithRecord(JobIdentifier, """{"status":"done"}""");
        await using PlaygroundServer server = await StartAsync(store);

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri(PlaygroundEndpoints.ConversionsPath + "/" + segment, UriKind.Relative));
        using HttpResponseMessage response = await server.Client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound, segment);
        store.StatusReads.ShouldBe(0, segment);
        store.UploadReads.ShouldBe(0, segment);

        // The route's own 404 rather than the unmatched-path one — the two carry different
        // sentences, and asserting the route's is what says the grammar refused this and not the
        // router. Without it the whole test could pass on a request that never arrived.
        using HttpResponseMessage unknown = await GetAsync(
            server, "9b0d3c71-5e42-4a08-b6f1-0c7d2e5a4b83");

        (await response.Content.ReadAsStringAsync())
            .ShouldBe(await unknown.Content.ReadAsStringAsync(), segment);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    public async Task A_get_on_the_conversions_collection_answers_the_envelope_and_reads_nothing(string suffix)
    {
        // `GET /v1/conversions` is what a client one edit away from the right URL sends, and the
        // trailing-slash form is what a template that forgot to interpolate produces. Neither is a
        // job identifier, so neither may reach storage — and both still answer in the FS-16 §3
        // envelope, because a bodiless 405 is not something the island can read a code out of.
        InMemoryJobStore store = new InMemoryJobStore().WithRecord(JobIdentifier, """{"status":"done"}""");
        await using PlaygroundServer server = await StartAsync(store);

        using HttpResponseMessage response = await server.Client.GetAsync(
            new Uri(PlaygroundEndpoints.ConversionsPath + suffix, UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed, suffix);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe("method_not_allowed");

        store.StatusReads.ShouldBe(0, suffix);
        store.UploadReads.ShouldBe(0, suffix);
    }

    [Theory]
    [InlineData("HEAD")]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task Only_a_get_reaches_a_job(string verb)
    {
        // FS-16 §3.2 publishes one verb on this path and the route maps one. What is being pinned is
        // that no other verb reads a job: a DELETE that resolved would be a caller reaching into the
        // results container through the one route that knows how to name blobs in it.
        InMemoryJobStore store = new InMemoryJobStore().WithRecord(JobIdentifier, """{"status":"done"}""");
        await using PlaygroundServer server = await StartAsync(store);

        using var request = new HttpRequestMessage(
            new HttpMethod(verb),
            new Uri(PlaygroundEndpoints.ConversionsPath + "/" + JobIdentifier, UriKind.Relative));
        using HttpResponseMessage response = await server.Client.SendAsync(request);

        // The status code alone for HEAD: a HEAD response carries no body to assert an envelope on.
        response.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed, verb);
        store.StatusReads.ShouldBe(0, verb);
        store.UploadReads.ShouldBe(0, verb);
    }

    [Fact]
    public async Task The_island_can_read_a_done_poll_cross_origin()
    {
        // The island is served from rendlio.com and this API answers on api.rendlio.com, so every
        // poll is cross-origin and the allow-origin header is what makes the body readable rather
        // than merely delivered. CorsPolicyTests asserts the policy on the gallery and on the kill
        // switch's 503; the status route is the one the island spends its time on, and a policy that
        // covered the others and not this one would leave a visitor watching a spinner.
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                """{"status":"done","mode":"convert","thumbnails":1}"""));

        using HttpResponseMessage response = await GetWithOriginAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        Header(response, "Access-Control-Allow-Origin").ShouldBe(SiteOrigin);
    }

    [Fact]
    public async Task The_island_can_read_the_404_a_wiped_job_answers_with()
    {
        // The failure this prevents is specific: without the header on the error, a browser reports
        // the 404 as a network failure with no status and no body, so the island cannot tell "your
        // results expired" — the ordinary end of every job's hour — from "the API is down".
        await using PlaygroundServer server = await StartAsync(new InMemoryJobStore());

        using HttpResponseMessage response = await GetWithOriginAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        Header(response, "Access-Control-Allow-Origin").ShouldBe(SiteOrigin);
    }

    [Fact]
    public async Task Two_polls_at_one_instant_are_the_same_bytes()
    {
        // Determinism, at the one place this service composes a document: given the same record and
        // the same clock, the answer is the same bytes — member order included, because a client
        // that diffed two polls should see a change only when the job changed. The expiry moving
        // between polls is the property A_second_poll_mints_again_from_the_clock_it_finds asserts;
        // this is the other half, with the clock held still.
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                """{"status":"done","mode":"convert","thumbnails":3}"""));

        string first;
        string second;

        using (HttpResponseMessage response = await GetAsync(server, JobIdentifier))
        {
            response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");
            first = await response.Content.ReadAsStringAsync();
        }

        using (HttpResponseMessage response = await GetAsync(server, JobIdentifier))
        {
            second = await response.Content.ReadAsStringAsync();
        }

        second.ShouldBe(first);
    }

    private static Task<PlaygroundServer> StartAsync(InMemoryJobStore store) =>
        PlaygroundServer.StartWithJobsAsync(
            store,
            new RecordingSasMinter(),
            new StubTimeProvider(Now));

    private static Task<HttpResponseMessage> GetAsync(PlaygroundServer server, string jobId) =>
        server.Client.GetAsync(
            new Uri(PlaygroundEndpoints.ConversionsPath + "/" + jobId, UriKind.Relative));

    private static async Task<HttpResponseMessage> GetWithOriginAsync(
        PlaygroundServer server,
        string jobId)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri(PlaygroundEndpoints.ConversionsPath + "/" + jobId, UriKind.Relative));
        request.Headers.Add("Origin", SiteOrigin);

        return await server.Client.SendAsync(request).ConfigureAwait(false);
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out IEnumerable<string>? values)
            ? string.Join(",", values)
            : null;
}
