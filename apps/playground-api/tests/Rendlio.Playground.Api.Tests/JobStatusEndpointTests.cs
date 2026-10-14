using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// <c>GET /v1/conversions/{jobId}</c> over HTTP — FS-16 §3.2's resolution and the body each case
/// produces.
/// </summary>
/// <remarks>
/// The §13 rows this class stands in for: <c>play-happy-basic</c> (a <c>done</c> job answers with a
/// result, a report and thumbnails), <c>play-ttl-cleanup</c> (a wiped job answers 404,
/// indistinguishably from one that never existed) and <c>play-diagnose-privacy</c> (a <c>done</c>
/// diagnose job carries <c>reportUrl</c> and nothing else). The one-hour SAS expiry that
/// <c>play-happy-basic</c> also names is in <see cref="ArtefactSasPolicyTests"/>, where the grants
/// rather than the body are the subject.
/// </remarks>
public sealed class JobStatusEndpointTests
{
    /// <summary>A job identifier in the canonical form the ladder issues.</summary>
    private const string JobIdentifier = "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90";

    /// <summary>A second one, for the cases that need two jobs to be distinct.</summary>
    private const string OtherJobIdentifier = "9b0d3c71-5e42-4a08-b6f1-0c7d2e5a4b83";

    private static readonly DateTimeOffset Now = new(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_job_is_a_404_in_the_envelope()
    {
        await using PlaygroundServer server = await StartAsync(new InMemoryJobStore());

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        Members(body).ShouldBe(["error"]);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("not_found");
    }

    [Fact]
    public async Task A_job_whose_ttl_has_passed_is_the_same_404_as_one_that_never_existed()
    {
        // FS-16 §3.2: "also after TTL cleanup — expiry looks identical to unknown". Cleanup removes
        // both prefixes, so the wiped job reaches the same two misses. play-ttl-cleanup.
        InMemoryJobStore store = new InMemoryJobStore().WithUpload(OtherJobIdentifier);
        await using PlaygroundServer server = await StartAsync(store);

        using HttpResponseMessage wiped = await GetAsync(server, JobIdentifier);
        string wipedBody = await wiped.Content.ReadAsStringAsync();
        int wipedReads = store.StatusReads + store.UploadReads;

        using HttpResponseMessage unknown = await GetAsync(server, "3c9e1a52-7d04-4f16-8b2a-1e5c9d7f4062");
        string unknownBody = await unknown.Content.ReadAsStringAsync();
        int unknownReads = store.StatusReads + store.UploadReads - wipedReads;

        wiped.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        unknownBody.ShouldBe(wipedBody);

        // Same body and same status is half of it; the same work is the other half. Both answers
        // cost one status read and one upload read, so the two are not separable by timing either.
        wipedReads.ShouldBe(2);
        unknownReads.ShouldBe(wipedReads);
    }

    [Fact]
    public async Task A_malformed_identifier_is_the_same_404_and_never_a_400()
    {
        // A 400 would tell a caller probing the route that its guess was the wrong SHAPE, which is
        // the one hint that turns an unguessable token into a search.
        await using PlaygroundServer server = await StartAsync(new InMemoryJobStore());

        using HttpResponseMessage unknown = await GetAsync(server, JobIdentifier);
        string unknownBody = await unknown.Content.ReadAsStringAsync();

        foreach (string malformed in new[]
        {
            "2F681B04-1C0E-4B41-9C3D-6A1F5E7D8A90",
            "2f681b041c0e4b419c3d6a1f5e7d8a90",
            "not-a-guid",
            "12345",
        })
        {
            using HttpResponseMessage response = await GetAsync(server, malformed);

            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, malformed);
            (await response.Content.ReadAsStringAsync()).ShouldBe(unknownBody, malformed);
        }
    }

    [Fact]
    public async Task A_malformed_identifier_never_reaches_storage()
    {
        // The grammar is checked before the round trip: an identifier that cannot name a blob should
        // not cost one, and a probe should not be able to drive traffic at the storage account.
        var store = new InMemoryJobStore();
        await using PlaygroundServer server = await StartAsync(store);

        using HttpResponseMessage response = await GetAsync(server, "not-a-guid");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        store.StatusReads.ShouldBe(0);
        store.UploadReads.ShouldBe(0);
    }

    [Fact]
    public async Task An_upload_with_no_job_record_is_queued()
    {
        // FS-16 §3.2: "Upload exists, no status.json → queued."
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithUpload(JobIdentifier));

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        Members(body).ShouldBe(["status"]);
        body.RootElement.GetProperty("status").GetString().ShouldBe("queued");
    }

    [Fact]
    public async Task A_running_job_carries_its_status_and_nothing_else()
    {
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(JobIdentifier, """{"status":"running"}"""));

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        Members(body).ShouldBe(["status"]);
        body.RootElement.GetProperty("status").GetString().ShouldBe("running");
    }

    [Fact]
    public async Task The_job_record_governs_even_when_the_upload_is_still_there()
    {
        // "Otherwise status.json governs" — and it costs one round trip, not two: the upload is
        // consulted only for the queued-versus-404 question.
        InMemoryJobStore store = new InMemoryJobStore()
            .WithUpload(JobIdentifier)
            .WithRecord(JobIdentifier, """{"status":"running"}""");
        await using PlaygroundServer server = await StartAsync(store);

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("status").GetString().ShouldBe("running");
        store.StatusReads.ShouldBe(1);
        store.UploadReads.ShouldBe(0);
    }

    [Fact]
    public async Task A_done_convert_job_carries_the_result_the_report_and_the_thumbnails()
    {
        // play-happy-basic. The island fetches the report through this URL and gets it verbatim —
        // compat-report schema v1 is the artefact, never a transform of it.
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                """{"status":"done","mode":"convert","thumbnails":2,"pages":2,"exitCode":1}"""));

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        Members(body).ShouldBe(["status", "resultUrl", "reportUrl", "thumbnails"]);
        body.RootElement.GetProperty("status").GetString().ShouldBe("done");
        body.RootElement.GetProperty("resultUrl").GetString().ShouldNotBeNull().ShouldContain("out.pdf");
        body.RootElement.GetProperty("reportUrl").GetString().ShouldNotBeNull().ShouldContain("report.json");

        string[] thumbnails =
        [
            .. body.RootElement.GetProperty("thumbnails").EnumerateArray()
                .Select(element => element.GetString() ?? string.Empty),
        ];

        thumbnails.Length.ShouldBe(2);
        thumbnails[0].ShouldContain("thumb-1.png");
        thumbnails[1].ShouldContain("thumb-2.png");
    }

    [Fact]
    public async Task A_done_convert_job_with_no_thumbnails_carries_an_empty_array_not_a_missing_one()
    {
        // §3.2 lists thumbnails among the members a done response carries. An island reading
        // body.thumbnails.length should not have to tell "none" apart from "not this shape".
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(JobIdentifier, """{"status":"done","thumbnails":0}"""));

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        Members(body).ShouldBe(["status", "resultUrl", "reportUrl", "thumbnails"]);
        body.RootElement.GetProperty("thumbnails").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task A_done_diagnose_job_carries_the_report_and_nothing_else()
    {
        // play-diagnose-privacy. FS-16 §3.4: "the done response carries reportUrl only (never
        // resultUrl/thumbnails)". A diagnose run is somebody asking what is wrong with a workbook
        // they may not be free to share; handing back a rendering of it would be the leak.
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                """{"status":"done","mode":"diagnose","thumbnails":4}"""),
            minter);

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);
        string json = await response.Content.ReadAsStringAsync();

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        Members(body).ShouldBe(["status", "reportUrl"]);
        body.RootElement.GetProperty("reportUrl").GetString().ShouldNotBeNull().ShouldContain("report.json");

        // Not merely absent from the body — never minted. A URL that exists but is dropped is a URL
        // a later edit can return, so the record's thumbnail count is deliberately non-zero here:
        // "we minted four and then dropped them" would fail this.
        json.ShouldNotContain("out.pdf", Case.Insensitive);
        json.ShouldNotContain("thumb-", Case.Insensitive);
        minter.Grants.Count.ShouldBe(1);
        minter.Grants[0].BlobName.ShouldBe(JobBlobs.Report(JobIdentifier));
    }

    [Theory]
    [InlineData("invalid_input")]
    [InlineData("resource_limit")]
    [InlineData("timeout")]
    [InlineData("internal_error")]
    public async Task A_failed_job_carries_a_published_code_and_no_urls(string code)
    {
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                $$"""{"status":"failed","errorCode":"{{code}}","thumbnails":3}"""),
            minter);

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, "a failed JOB is not a failed REQUEST");

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        Members(body).ShouldBe(["status", "error"]);
        body.RootElement.GetProperty("status").GetString().ShouldBe("failed");

        JsonElement error = body.RootElement.GetProperty("error");
        error.EnumerateObject().Select(property => property.Name).ShouldBe(["code", "message"]);
        error.GetProperty("code").GetString().ShouldBe(code);
        error.GetProperty("message").GetString().ShouldNotBeNullOrWhiteSpace();

        // "present only when done" governs the mints as well as the members.
        minter.Grants.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failure_code_the_worker_invented_is_answered_as_internal_error()
    {
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                """{"status":"failed","errorCode":"disk_full"}"""));

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);
        string json = await response.Content.ReadAsStringAsync();

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("internal_error");

        // The four codes are the contract B1 mocks. A fifth reaching the wire would be a silent
        // FS-16 §3.2 change.
        json.ShouldNotContain("disk_full", Case.Insensitive);
    }

    [Fact]
    public async Task A_failure_code_the_worker_invented_is_logged_for_an_operator()
    {
        // The projection is the one place this API rewrites a worker-supplied value instead of
        // refusing it, and what makes rewriting defensible is that the drift reaches an operator
        // rather than only a caller. Without this line a worker that started emitting `disk_full`
        // would turn every failure into `internal_error` with nothing anywhere to say so.
        using var logs = new CapturingLoggerProvider();
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                """{"status":"failed","errorCode":"disk_full"}"""),
            logs: logs);

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        // Named, not merely counted: an operator who cannot see WHICH code arrived has to go and
        // read blobs to find out.
        DriftWarnings(logs).ShouldHaveSingleItem().ShouldContain("disk_full", Case.Sensitive);
    }

    [Fact]
    public async Task A_published_failure_code_is_no_drift_and_is_not_warned_about()
    {
        // The warning means "the worker's contract has moved". A job that failed one of the four
        // ways FS-16 says it can is not that, and a warning on every ordinary failure would train an
        // operator to ignore the one that matters.
        using var logs = new CapturingLoggerProvider();
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                """{"status":"failed","errorCode":"timeout"}"""),
            logs: logs);

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        DriftWarnings(logs).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failure_code_that_is_really_a_sentence_reaches_neither_the_body_nor_the_log()
    {
        // Nothing content-derived leaves this lane in a body OR in a log, and a worker's code is not
        // vouched for by this API — that it is not is the whole reason it is being projected. So the
        // drift is reported without the string being repeated: the signal survives, the content does
        // not.
        using var logs = new CapturingLoggerProvider();
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                """
                {"status":"failed","errorCode":"cannot read sheet 'Salaries' of Q4 pricing.xlsx"}
                """),
            logs: logs);

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);
        string json = await response.Content.ReadAsStringAsync();
        string written = string.Join('\n', logs.Lines.Select(line => line.Message));

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("internal_error");

        foreach (string content in new[] { "Salaries", "pricing", "xlsx" })
        {
            json.ShouldNotContain(content, Case.Insensitive);
            written.ShouldNotContain(content, Case.Insensitive);
        }

        DriftWarnings(logs).ShouldHaveSingleItem().ShouldContain("(not a code)", Case.Sensitive);
    }

    [Fact]
    public async Task The_failure_message_is_ours_and_never_the_workers()
    {
        // Nothing content-derived leaves this lane. A worker-authored sentence could carry a sheet
        // name out of a parser message or a path out of an I/O error.
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(
                JobIdentifier,
                """
                {"status":"failed","errorCode":"invalid_input","message":"Q4 pricing.xlsx: sheet 'Salaries' is corrupt"}
                """));

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);
        string json = await response.Content.ReadAsStringAsync();

        json.ShouldNotContain("Salaries", Case.Insensitive);
        json.ShouldNotContain("pricing", Case.Insensitive);
    }

    [Fact]
    public async Task A_job_record_this_api_cannot_read_is_a_500_and_never_a_404()
    {
        // A 404 would say the job does not exist, which would be a lie about a job that does. The
        // record is written by this suite's own worker, so no request a caller can make gets here.
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(JobIdentifier, """{"status":"cancelled"}"""));

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("error");
        body.RootElement.TryGetProperty("killSwitch", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task The_response_is_never_stored_by_a_cache_between_here_and_the_caller()
    {
        // The done body carries capability URLs — holding one IS the authorisation to read that
        // blob — and FS-16 §1 puts this service behind Cloudflare, so a shared cache handing a copy
        // to the next visitor would be a real leak rather than a hypothetical one.
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(JobIdentifier, """{"status":"done"}"""));

        foreach (string identifier in new[] { JobIdentifier, OtherJobIdentifier, "not-a-guid" })
        {
            using HttpResponseMessage response = await GetAsync(server, identifier);

            response.Headers.CacheControl.ShouldNotBeNull(identifier).NoStore.ShouldBeTrue(identifier);
        }
    }

    [Fact]
    public async Task The_route_answers_501_for_every_identifier_alike_until_a_store_is_registered()
    {
        // The ladder's next rung, and it is checked BEFORE the grammar on purpose: 404 for a
        // malformed identifier and 501 for a well-formed one would publish the grammar through the
        // status code. A fabricated 404 would be worse still — it would tell a caller its job does
        // not exist when the truth is that this service has not looked.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        foreach (string identifier in new[] { JobIdentifier, "not-a-guid", "12345" })
        {
            using HttpResponseMessage response = await GetAsync(server, identifier);

            response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented, identifier);

            using JsonDocument body = await PlaygroundServer.BodyAsync(response);
            body.RootElement.GetProperty("error").GetProperty("code").GetString()
                .ShouldBe("not_implemented");
        }
    }

    [Fact]
    public async Task A_status_poll_answers_while_the_kill_switch_is_closed()
    {
        // FS-16 [OPEN]: §3.1 step 1 is the first rung of the two POST ladders and §3.2's resolution
        // has no gate among its three cases. Gating a poll would strand every job already accepted —
        // the caller holds an identifier for work that is still running and has no other way to
        // learn what became of it — and §8.3 makes the switch a lever against accepting NEW work.
        await using PlaygroundServer server = await StartAsync(
            new InMemoryJobStore().WithRecord(JobIdentifier, """{"status":"running"}"""),
            settings: [(PlaygroundSettings.EnabledKey, "false")]);

        using HttpResponseMessage response = await GetAsync(server, JobIdentifier);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("status").GetString().ShouldBe("running");
        body.RootElement.TryGetProperty("killSwitch", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task The_response_never_echoes_the_identifier_a_caller_sent()
    {
        // Every URL in a done body is built from the identifier, so a malformed one must be refused
        // before any of them is composed — an echo would make this route a reflector.
        await using PlaygroundServer server = await StartAsync(new InMemoryJobStore());

        using HttpResponseMessage response = await GetAsync(server, "a-caller-chose-this-word");
        string json = await response.Content.ReadAsStringAsync();

        json.ShouldNotContain("a-caller-chose-this-word", Case.Insensitive);
    }

    private static Task<PlaygroundServer> StartAsync(
        InMemoryJobStore store,
        RecordingSasMinter? minter = null,
        CapturingLoggerProvider? logs = null,
        params (string Key, string? Value)[] settings) =>
        PlaygroundServer.StartWithJobsAsync(
            store,
            minter ?? new RecordingSasMinter(),
            new StubTimeProvider(Now),
            logs,
            settings);

    /// <summary>
    /// The drift warnings the service wrote — matched on the sentence rather than on the level
    /// alone, so an unrelated warning from the host cannot make these assertions pass or fail.
    /// </summary>
    /// <param name="logs">What the running service logged.</param>
    /// <returns>The messages, in order.</returns>
    private static string[] DriftWarnings(CapturingLoggerProvider logs) =>
    [
        .. logs.Lines
            .Where(line => line.Level == LogLevel.Warning
                && line.Message.Contains("is not one this API publishes", StringComparison.Ordinal))
            .Select(line => line.Message),
    ];

    private static Task<HttpResponseMessage> GetAsync(PlaygroundServer server, string jobId) =>
        server.Client.GetAsync(
            new Uri(PlaygroundEndpoints.ConversionsPath + "/" + jobId, UriKind.Relative));

    private static string[] Members(JsonDocument body) =>
        [.. body.RootElement.EnumerateObject().Select(property => property.Name)];
}
