using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The refusals the FS-16 §3.1 ladder can decide with the caller's body still on the wire — the kill
/// switch, the §8.2 rate check, the <c>501 not_implemented</c> a revision with no storage answers,
/// and step 4's <c>missing_field</c> on the road where there was no form to parse — asked the one
/// question their rows in <see cref="ConversionLadderTests"/> cannot: whether the caller still HAS
/// the answer when the exchange ends.
/// </summary>
/// <remarks>
/// <para><b>Every row here is a clock, and that is why they are slow.</b> A rung that answers before
/// it has read the body keeps its answer only while the server finishes reading what it refused; left
/// to the framework, an unread body is drained after the response on a five-second window that is not
/// configurable and that ends in an aborted connection
/// (<see cref="ConversionHarness.AutomaticDrainWindow"/>, and Kestrel names it in its own log). The
/// only way to reach a clock is to wait past it, so each of these posts a body whose tail arrives well
/// after that window — <see cref="ConversionHarness.PostSlowlyAsync"/> carries the measured
/// multiplier. Shortening it would not make these rows faster, it would make them stop failing on a
/// service that is broken.</para>
/// <para><b>Why a class of its own rather than more rows beside their rungs.</b> The rows in
/// <see cref="ConversionLadderTests"/> that these mirror are the fast ones: they post a body that has
/// already arrived in full, because <c>ByteArrayContent</c> over loopback hands it over in one write,
/// and they assert the status code and what the rung did not touch. Every row here costs twelve
/// seconds and xUnit runs one CLASS at a time on a thread, so beside their rungs their sum would be
/// ADDED to the assembly's longest class instead of spent alongside it. Step 2's twin —
/// <c>Step_2_answers_a_caller_who_is_still_sending_when_it_answers</c> — stays where RE-549 wrote it,
/// beside the rung it belongs to.</para>
/// <para><b>The bodies are small, and the mechanism does not care.</b> What reaches the five-second
/// window is a body the handler did not finish reading, not a big one: sixty-four bytes outstanding
/// for twelve seconds is the same unread body as eight megabytes outstanding for twelve seconds, and
/// costs the suite nothing to send. Step 2's rows are over the cap because their rung is about the
/// cap; the rows here refuse an upload that is under it, and the step-4 row refuses one that is
/// well-formed as well — what its rung rejects is the declaration, not the bytes.</para>
/// </remarks>
public sealed class EarlyRefusalDrainTests
{
    [Fact]
    public async Task Step_1_a_closed_playground_answers_a_caller_who_is_still_sending()
    {
        // Measured on the unchanged service before it was changed: a legal, under-cap upload to a
        // closed playground was answered 503 at once and then lost the answer to the framework's
        // drain — HttpRequestException / IOException "An existing connection was forcibly closed by
        // the remote host", which is not a status code and cannot be told apart from the site being
        // down. That is the one thing FS-16 §3.1 step 1's body exists to prevent: the island reads
        // `killSwitch: true` off it and falls back to the §3.3 gallery (FS-17 §6), and a reset
        // carries no body at all.
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            settings: [(PlaygroundSettings.EnabledKey, "false")]);

        using HttpResponseMessage response = await harness.PostSlowlyAsync(
            ConversionHarness.Body(ConversionHarness.Workbook()));

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        await ShouldCarryCode(response, "temporarily_disabled");

        // Draining is reading and discarding; the lever still has no side effects.
        harness.SiteVerify.Requests.ShouldBeEmpty();
        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Step_3_a_caller_out_of_quota_is_answered_while_they_are_still_sending()
    {
        // The rung where losing the envelope costs the caller the most, because the envelope is not
        // the whole answer: FS-16 §3.1 step 3 carries `Retry-After`, and a caller who gets a reset
        // socket instead cannot tell "you are out of quota until 10:00" from "the site is down".
        // Same argument RE-549 accepted for `file_too_large`, on a rung that refuses far more callers.
        //
        // Eleven requests, exactly as this rung's fast row does
        // (ConversionLadderTests.Step_3_a_caller_out_of_quota_is_429_before_the_body_is_read): the
        // deployed limiter over a counter table that lives in memory, never a stand-in for it.
        var store = new InMemoryRateLimitCounterStore();

        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: services => services.AddSingleton<IRateLimitCounterStore>(store));

        for (int i = 1; i <= 10; i++)
        {
            using HttpResponseMessage allowed = await harness.PostValidAsync();
            allowed.StatusCode.ShouldBe(HttpStatusCode.Accepted, $"request {i} is inside the hour limit");
        }

        using HttpResponseMessage refused = await harness.PostSlowlyAsync(
            ConversionHarness.Body(ConversionHarness.Workbook()));

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        await ShouldCarryCode(refused, "rate_limited");

        refused.Headers.RetryAfter.ShouldNotBeNull(
            "the actionable half of the 429 is the one the reset was taking away");

        harness.Uploads.Count.ShouldBe(10, "the eleventh request still never reached step 10");
        harness.Queue.Messages.Count.ShouldBe(10);
    }

    [Fact]
    public async Task The_501_answers_a_caller_who_is_still_sending()
    {
        // Not a §3.1 rung: a revision with no storage account has nowhere to put an upload, so the
        // ladder says so below rung 3 rather than blaming the caller with a 4xx. It is the local
        // loop's ordinary state and the state of any revision whose storage setting is missing —
        // which is exactly when an operator needs the answer to survive, because a reset socket would
        // send them looking at the network instead of at PLAY_STORAGE_ACCOUNT.
        await using ConversionHarness harness = await ConversionHarness.StartAsync(storagePorts: false);

        using HttpResponseMessage response = await harness.PostSlowlyAsync(
            ConversionHarness.Body(ConversionHarness.Workbook()));

        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        await ShouldCarryCode(response, "not_implemented");

        harness.SiteVerify.Requests.ShouldBeEmpty("the 501 is decided above step 5");
    }

    [Fact]
    public async Task Step_4_a_body_the_parse_never_touched_answers_a_caller_who_is_still_sending()
    {
        // The fifth rung, and the one that hides: step 4 is BELOW the parse, so it reads as a rung
        // whose body is spent by the time it decides — and on one road into it, it is not.
        // UploadForm.ReadAsync takes the multipart boundary off `Content-Type` and gives up there
        // when there is none, before the reader is constructed and before a byte of the body is
        // touched; the ladder then answers 400 `missing_field` with the whole declared body still on
        // the wire. Same five-second window, same reset, same lost envelope as the four above it.
        //
        // The declaration is unusable and the body is not: what the server has on the socket is a
        // perfectly well-formed upload it has decided not to read. `application/json` is the other
        // road into the same line of ReadAsync and is covered fast by
        // ConversionLadderTests.Step_4_a_body_that_is_not_multipart_at_all_is_400_missing_field —
        // one line of code does not need two twelve-second rows.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostRawSlowlyAsync(
            "multipart/form-data",
            ConversionHarness.Body(ConversionHarness.Workbook()).Bytes);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await ShouldCarryCode(response, "missing_field");

        harness.SiteVerify.Requests.ShouldBeEmpty("step 4 is decided above step 5, so no token is verified");
        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    private static async Task ShouldCarryCode(HttpResponseMessage response, string code)
    {
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);

        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe(code);
        body.RootElement.GetProperty("error").GetProperty("message").GetString().ShouldNotBeNullOrWhiteSpace();
        body.RootElement.TryGetProperty("killSwitch", out _)
            .ShouldBe(code == "temporarily_disabled", "only the kill switch carries the island's cue");
    }
}
