using System.Diagnostics;
using System.Globalization;
using System.Net;
using Azure;
using Azure.Storage.Queues;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Email.Jobs;
using Rendlio.Playground.Email.Mail;
using Rendlio.Playground.Email.Storage;
using Rendlio.Playground.Email.Tests.Fakes;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// <c>play-email-flow</c> against REAL Azure Storage — the half the port-level suite cannot reach.
/// </summary>
/// <remarks>
/// <para>Everything else in this suite runs against <see cref="InMemoryEmailQueue"/>, and that is the
/// right shape for the FS-16 §7 branches: a suite that needed a container to assert the dedupe rule or
/// the retirement threshold would be run rarely and trusted less. What it cannot check is the three
/// things that only exist at the boundary — that the producer's base64 and this consumer's decode
/// agree, that a pop receipt really is what authorises the delete, and that the
/// <c>dequeueCount</c> the poison ladder counts is the service's own and not something this job
/// increments. Those are what these rows are for.</para>
/// <para><b>The headline row drives <see cref="EmailJobHost.Build"/>, not the adapter directly.</b>
/// The point is that the DEPLOYED composition sends a notification for a message off a real queue:
/// settings read from <c>PLAY_*</c>, connection branch chosen, client built with its pinned service
/// version, adapter registered with the visibility timeout the composition states. Half of what could
/// break here is in the wiring, and a row that new'd up the adapter itself would not touch any of
/// it.</para>
/// <para><b>The provider is mocked at the TRANSPORT, not at the port</b> — the real
/// <see cref="PostmarkEmailSender"/> over a <see cref="StubHttpMessageHandler"/>, which is the rule
/// this suite's project file states and what the acceptance criterion asks for ("Postmark mocked").
/// So the request that would have gone to the provider is a real one, and nothing here reaches
/// <c>api.postmarkapp.com</c>.</para>
/// <para><b>The suite plays the converter worker's side by hand</b> — create the queue, send the §7
/// body base64-encoded — rather than referencing <c>Rendlio.Playground.Worker</c>. Two container
/// images, no project reference between them; what keeps the two halves honest is that
/// <see cref="Messages.ProducerExample"/> is the producer's own published message, copied character
/// for character.</para>
/// </remarks>
[Collection(AzuriteSuite.Name)]
[Trait(AzuriteRows.Name, AzuriteRows.Trait)]
public sealed class AzureEmailQueueRoundTripTests
{
    /// <summary>
    /// The one lease in this file that is not <see cref="EmailJobSettings.VisibilityTimeout"/>.
    /// </summary>
    /// <remarks>
    /// Named rather than written twice, because a second file now depends on this exact number:
    /// <c>StorageContractTests.The_transports_default_retry_window_reaches_past_the_one_shortened_lease</c>
    /// is what says WHY the row using it is the only one that needs
    /// <see cref="AzuriteFixture.QueuesWithoutRetries"/>, and a duplicated literal that drifted would
    /// leave that row asserting something about a lease nothing uses. Short so the redelivery is
    /// visible in a second instead of in a minute and a half.
    /// </remarks>
    internal static readonly TimeSpan ShortenedLease = TimeSpan.FromSeconds(1);

    private readonly AzuriteFixture _azurite;

    /// <summary>Creates the fixture-bound rows.</summary>
    /// <param name="azurite">The collection's emulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="azurite"/> is null.</exception>
    public AzureEmailQueueRoundTripTests(AzuriteFixture azurite)
    {
        ArgumentNullException.ThrowIfNull(azurite);
        _azurite = azurite;
    }

    [Fact]
    public async Task Given_a_section_7_message_on_a_real_queue_When_the_deployed_job_runs_Then_one_request_is_made_and_the_message_is_deleted()
    {
        // The whole point of RE-442, in one row and in the definition-of-done's own words: a message the
        // producer's encoding put on a real queue becomes ONE Postmark request and a deleted message.
        string queue = _azurite.QueueName(nameof(Given_a_section_7_message_on_a_real_queue_When_the_deployed_job_runs_Then_one_request_is_made_and_the_message_is_deleted));
        QueueClient producer = await _azurite.SendAsync(queue, Messages.ProducerExample);

        using StubHttpMessageHandler provider = new(HttpStatusCode.OK, Accepted);
        using IHost host = BuildHost(queue, provider);

        int exitCode = await EmailJobHost.RunAsync(host);

        exitCode.ShouldBe(DrainOutcome.Success);

        // ONE, and it carries the §7 recipient. Counted at the transport, which is what makes "exactly
        // one transactional email" a fact about what left the process rather than about what a port was
        // asked for.
        CapturedRequest request = provider.Single();
        request.Uri.ShouldBe(new Uri(PostmarkEmailSender.Endpoint, UriKind.Absolute));
        request.Body.ShouldContain(Messages.Recipient);

        // And asked from the service, which is the other reason this row exists: the in-memory queue
        // cannot be wrong about a delete. That a 0 here means "deleted" and not merely "leased" is not
        // assumed — the lease row below measures that a leased message still counts 1.
        (await AzuriteFixture.DepthAsync(producer)).ShouldBe(0);
    }

    [Fact]
    public async Task Given_the_same_job_delivered_twice_When_one_execution_drains_both_Then_the_redelivery_is_deleted_unsent()
    {
        // The definition of done's second half: "a redelivery becomes no second request". Two copies of
        // ONE job's notification — which is what a producer that retried, or a lease that expired
        // between the send and the delete, actually puts on the queue.
        //
        // The scope being asserted is one execution, which is what FS-16 §7's rule is enforced over and
        // all this job can promise; E-OPEN-5 in the lane README records the residual and why it is
        // accepted. Both messages still leave the queue: the duplicate is terminal, not left to be
        // redelivered forever.
        string queue = _azurite.QueueName(nameof(Given_the_same_job_delivered_twice_When_one_execution_drains_both_Then_the_redelivery_is_deleted_unsent));
        QueueClient producer = await _azurite.SendAsync(queue, Messages.ProducerExample);
        await producer.SendMessageAsync(BinaryData.FromString(Messages.ProducerExample), null, null);

        using StubHttpMessageHandler provider = new(HttpStatusCode.OK, Accepted);
        using IHost host = BuildHost(queue, provider);

        int exitCode = await EmailJobHost.RunAsync(host);

        exitCode.ShouldBe(DrainOutcome.Success);
        provider.Requests.Count.ShouldBe(1, "the redelivery must not reach the provider a second time");
        (await AzuriteFixture.DepthAsync(producer)).ShouldBe(0);
    }

    [Fact]
    public async Task Given_a_body_that_is_not_base64_When_the_adapter_receives_Then_it_faults_instead_of_reporting_an_empty_queue()
    {
        // A producer that forgot the encoding both halves are pinned to. The adapter registers no
        // MessageDecodingFailed handler, so this surfaces as a fault the drain logs — NOT as a null,
        // which would hide the message behind an apparently empty queue and end the execution reporting
        // success. The type is the SDK's; that it throws at all is the contract.
        string queue = _azurite.QueueName(nameof(Given_a_body_that_is_not_base64_When_the_adapter_receives_Then_it_faults_instead_of_reporting_an_empty_queue));

        QueueClient raw = _azurite.Queues(base64: false).GetQueueClient(queue);
        await raw.CreateIfNotExistsAsync();
        await raw.SendMessageAsync(BinaryData.FromString(Messages.ProducerExample), null, null);

        var consumer = new AzureEmailQueue(_azurite.Queues(), queue, EmailJobSettings.VisibilityTimeout);

        // The specific type, not Exception: `Exception` also passes for a 404, a connection reset or an
        // NRE inside the adapter, so the row could go green on an unrelated failure while the property
        // it names silently stopped holding. FormatException is what the SDK raises here, and the
        // message is asserted too so a FormatException from elsewhere in the call chain cannot stand in
        // for this one.
        FormatException failure = await Should.ThrowAsync<FormatException>(
            async () => await consumer.ReceiveAsync(CancellationToken.None));

        failure.Message.ShouldContain("Base-64");
    }

    [Fact]
    public async Task Given_a_message_with_no_body_When_the_execution_drains_it_Then_it_is_dropped_and_leaves_the_queue()
    {
        // The one claim AzureEmailQueue's own remarks make that nothing else measures: a body that is
        // empty rather than absent "goes down the same path as any other unusable body — the parser
        // refuses it, the drain counts it dropped as malformed, and the message is deleted".
        //
        // The delete is the half that needs a real service. A message the parser cannot read must LEAVE
        // the queue, or the drain takes it again on every execution forever and each one ends reporting
        // success — a queue that looks drained, a job that looks healthy, and a notification behind it
        // that is never sent. The port-level rows assert the disposition; only this one asserts that the
        // pop receipt of a message nothing parsed still authorises removing it.
        string queue = _azurite.QueueName(nameof(Given_a_message_with_no_body_When_the_execution_drains_it_Then_it_is_dropped_and_leaves_the_queue));
        QueueClient producer = await _azurite.SendAsync(queue, string.Empty);

        using StubHttpMessageHandler provider = new(HttpStatusCode.OK, Accepted);
        using IHost host = BuildHost(queue, provider);

        int exitCode = await EmailJobHost.RunAsync(host);

        // Dropped is not failed: nothing about an unreadable message is retryable, so the execution is a
        // success that sent nothing. A non-zero exit here would have ACA record a failed execution and
        // retry a message that will be refused identically every time.
        exitCode.ShouldBe(DrainOutcome.Success);
        provider.Requests.ShouldBeEmpty("an unreadable message must not reach the provider");
        (await AzuriteFixture.DepthAsync(producer)).ShouldBe(0, "a malformed message that stays on the queue is drained forever");
    }

    [Fact]
    public async Task Given_a_queue_that_was_never_created_When_the_consumer_receives_Then_it_faults_rather_than_reporting_it_empty()
    {
        // The "this consumer does not create the queue" decision, made checkable. It matters because a
        // producer and a consumer pointed at two different queue names would otherwise be an empty queue
        // drained forever in silence, with every conversion notification piling up unread on the other
        // one — a user never told their conversion finished, and a green execution log.
        var consumer = new AzureEmailQueue(
            _azurite.Queues(),
            _azurite.QueueName(nameof(Given_a_queue_that_was_never_created_When_the_consumer_receives_Then_it_faults_rather_than_reporting_it_empty)),
            EmailJobSettings.VisibilityTimeout);

        RequestFailedException failure = await Should.ThrowAsync<RequestFailedException>(
            async () => await consumer.ReceiveAsync(CancellationToken.None));

        failure.Status.ShouldBe(404);
    }

    [Fact]
    public async Task Given_a_received_message_When_the_queue_is_asked_again_Then_the_lease_holds_it_invisible()
    {
        // The visibility timeout is not decoration: it is derived to sit above the 30 s Postmark client
        // timeout so a message cannot reappear while its own e-mail is in flight, and two executions
        // cannot notify one job. This is the half of that which is assertable in milliseconds — the
        // message does not come back at once.
        //
        // RE-561: THE PRODUCTION 90 s CONSTANT STAYS IN THE LOOP, and the observation is measured
        // instead of assumed. The row used to ask the second time after several other service calls'
        // worth of work, so whether it was still inside the lease depended on how fast the box was.
        // Under two competing solution-wide runs the row itself took 153 s; the lease expired during it
        // and the service handed the message back for the one reason that is not a defect in anything
        // under test.
        //
        // Giving the row a lease of its own would have cured that and cost what the row is for: no row
        // would drive the deployed number end to end any more. It is not even a cure — a box that turns
        // a five-second row into 153 s outruns any fixed lease, and a SHORTER one is strictly more
        // fragile. So the window is measured instead, and the two readings a redelivery can carry are
        // separated by the measurement rather than conflated:
        //
        //   `window` runs from BEFORE the receive that took the lease to AFTER the receive that saw the
        //   message come back, so it is an upper bound on that message's true lease age. A redelivery
        //   inside it is therefore a PROOF that the lease did not hold — the defect this row exists to
        //   catch — and it fails on the spot with the measurement in the message.
        //
        //   A redelivery at or past the lease proves nothing either way: the service did exactly what
        //   the lease says, and this row simply never got its observation. So it is retaken rather than
        //   reported, and at no cost in waiting — the redelivery IS a fresh lease and is already in hand.
        //
        // What the 90 s constant itself is, and why it is derived rather than picked, is pinned by
        // StorageSettingsTests and HostCompositionTests; neither of those needs a service, so the
        // number is not this row's to assert.
        string queue = _azurite.QueueName(nameof(Given_a_received_message_When_the_queue_is_asked_again_Then_the_lease_holds_it_invisible));
        QueueClient producer = await _azurite.SendAsync(queue, Messages.ProducerExample);

        var consumer = new AzureEmailQueue(_azurite.Queues(), queue, EmailJobSettings.VisibilityTimeout);

        long asked = Stopwatch.GetTimestamp();
        QueueMessageLease? first = await consumer.ReceiveAsync(CancellationToken.None);
        first.ShouldNotBeNull();

        // The port's promise: the body is the DECODED JSON, so EmailJobMessageParser never sees base64.
        EmailJobMessage parsed = EmailJobMessageParser.Parse(first.Body);
        parsed.JobId.ShouldBe(Messages.JobId);
        parsed.Email.ShouldBe(Messages.Recipient);

        // 1 on the FIRST hand-out, and asserted out here rather than inside the loop below: a retake is
        // by definition a redelivery and the service counts it, so only this lease can read 1.
        first.DequeueCount.ShouldBe(1);

        // The half that makes the headline row's delete assertion mean something. A LEASED message still
        // counts as 1 — measured here rather than assumed from the service's documentation — so a 0 over
        // there can only be a delete, never an invisible message. Without this row, an emulator that
        // excluded leased messages from the count would make that assertion silently vacuous.
        //
        // Timing-free, and so left where it reads best: a message whose lease expired is still on the
        // queue and still counts 1. It only widens the FIRST window, which a retake absorbs.
        (await AzuriteFixture.DepthAsync(producer)).ShouldBe(
            1,
            "a leased message must still be counted, or the delete assertions prove nothing");

        QueueMessageLease held = first;

        for (int retake = 0; ; retake++)
        {
            long asking = Stopwatch.GetTimestamp();
            QueueMessageLease? again = await consumer.ReceiveAsync(CancellationToken.None);
            TimeSpan window = Stopwatch.GetElapsedTime(asked);

            if (again is null)
            {
                // Observed: the lease held the message invisible.
                break;
            }

            string measured = window.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture);
            string lease = EmailJobSettings.VisibilityTimeout.TotalSeconds.ToString("F0", CultureInfo.InvariantCulture);

            window.ShouldBeGreaterThanOrEqualTo(
                EmailJobSettings.VisibilityTimeout,
                $"the message was handed out again {measured} s into a {lease} s lease, which is inside it");

            // A retake is two consecutive receives and nothing else, so exhausting this bound means the
            // box could not complete two service calls inside the lease that many times running. That is
            // no longer a slow box and a red is the honest answer — but it says which reading it is.
            string attempts = Attempts.ToString(CultureInfo.InvariantCulture);

            retake.ShouldBeLessThan(
                Retakes,
                $"the {lease} s lease expired before this row could observe it, {attempts} times running:"
                    + " the box outran the lease, which is not a defect in the queue adapter");

            held = again;
            asked = asking;
        }

        // And the lease really does authorise the delete, which is the other half of what the port claims
        // about the pop receipt. The lease CURRENTLY held, not the first one: a retaken message carries a
        // fresh pop receipt and the first one's is stale, which the service refuses.
        await consumer.DeleteAsync(held, CancellationToken.None);
        (await AzuriteFixture.DepthAsync(producer)).ShouldBe(0);
    }

    [Fact]
    public async Task Given_a_lease_that_expired_When_it_is_handed_out_again_Then_the_dequeue_count_is_the_services_own()
    {
        // The FS-16 §4 poison ladder this job applies to `emails` counts redeliveries, and the count
        // comes off the service — nothing in this job increments it. A short visibility timeout is the
        // only way to see that in a second rather than in a minute and a half, and it is exactly why
        // AzureEmailQueue takes the timeout as a constructor argument instead of reaching into
        // EmailJobSettings.VisibilityTimeout itself.
        string queue = _azurite.QueueName(nameof(Given_a_lease_that_expired_When_it_is_handed_out_again_Then_the_dequeue_count_is_the_services_own));
        await _azurite.SendAsync(queue, Messages.ProducerExample);

        // QueuesWithoutRetries, and only here. The one-second lease above is shorter than the SDK's
        // default retry backoff, so a repeated receive lands after the message is visible again and
        // hands it out a second time — the count then answers "how many times was the wire asked",
        // which is the one reading this row's name rules out. Measured on a box under a competing
        // solution-wide run: `first.DequeueCount should be 1L but was 3L`, on the first receive of a
        // queue nothing else can see. With no repeats, every hand-out below is a line in this row.
        var consumer = new AzureEmailQueue(_azurite.QueuesWithoutRetries(), queue, ShortenedLease);

        QueueMessageLease? first = await consumer.ReceiveAsync(CancellationToken.None);
        first.ShouldNotBeNull();
        first.DequeueCount.ShouldBe(1);

        QueueMessageLease? redelivered = await ReceiveWhenVisibleAsync(consumer);
        redelivered.ShouldNotBeNull("the one-second lease never expired");
        redelivered.DequeueCount.ShouldBe(2);
    }

    [Fact]
    public async Task Given_an_already_cancelled_token_When_the_queue_is_used_Then_neither_verb_reports_success()
    {
        // The drain passes its token to both verbs, and an ACA Job execution that reaches its replica
        // timeout is sent SIGTERM mid-drain. Each verb has a way of failing that is silent rather than
        // loud, and neither is checkable against InMemoryEmailQueue — a fake that cannot be wrong about
        // a token:
        //
        //   ReceiveAsync returning null under cancellation would be indistinguishable from "the queue is
        //   empty", which is the port's documented meaning for null — so a job being shut down would
        //   report a clean, complete drain of a queue it had not finished.
        //
        //   DeleteAsync completing under cancellation would be a retirement it did not perform. The
        //   message would be redelivered anyway and this job's own logs would say it was dealt with.
        string queue = _azurite.QueueName(nameof(Given_an_already_cancelled_token_When_the_queue_is_used_Then_neither_verb_reports_success));
        QueueClient producer = await _azurite.SendAsync(queue, Messages.ProducerExample);

        var consumer = new AzureEmailQueue(_azurite.Queues(), queue, EmailJobSettings.VisibilityTimeout);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            async () => await consumer.ReceiveAsync(cancelled.Token));

        // And the cancelled receive did not consume the message: a live one still finds it, which is what
        // makes the redelivery the poison ladder relies on actually happen.
        QueueMessageLease? lease = await consumer.ReceiveAsync(CancellationToken.None);
        lease.ShouldNotBeNull("the cancelled receive took the message with it");

        await Should.ThrowAsync<OperationCanceledException>(
            async () => await consumer.DeleteAsync(lease, cancelled.Token));

        // Still on the queue. That this count means "not deleted" rather than "leased and therefore
        // invisible" is the lease row above — it measures a leased message still counting 1.
        (await AzuriteFixture.DepthAsync(producer)).ShouldBe(1);
    }

    [Fact]
    public async Task Given_a_provider_that_refuses_the_send_When_the_execution_ends_Then_the_message_is_still_on_the_queue()
    {
        // The redelivery ladder, measured against the service rather than against a recorder. A failed
        // send deliberately leaves the message alone so the visibility timeout redelivers it and the
        // dequeue threshold eventually retires it; a delete on this path would turn one provider outage
        // into one notification silently lost forever.
        //
        // 500, not 422: the drain distinguishes a transient failure from a permanent refusal, and only
        // the transient one is left for redelivery.
        string queue = _azurite.QueueName(nameof(Given_a_provider_that_refuses_the_send_When_the_execution_ends_Then_the_message_is_still_on_the_queue));
        QueueClient producer = await _azurite.SendAsync(queue, Messages.ProducerExample);

        using StubHttpMessageHandler provider = new(
            HttpStatusCode.InternalServerError,
            """{ "ErrorCode": 500, "Message": "x" }""");
        using IHost host = BuildHost(queue, provider);

        int exitCode = await EmailJobHost.RunAsync(host);

        // The exit code is the contract with the platform: non-zero means at least one message is still
        // on the queue for a reason this execution could not resolve, so ACA records a failed execution —
        // which is safe precisely because the message really is still there.
        exitCode.ShouldBe(DrainOutcome.Failure);
        (await AzuriteFixture.DepthAsync(producer)).ShouldBe(1);
    }

    /// <summary>
    /// How many times the lease row may retake an observation the box outran before it gives up.
    /// </summary>
    /// <remarks>
    /// Each retake is two consecutive receives and nothing else, so this bounds consecutive pathological
    /// windows rather than total runtime, and it costs nothing on a box where the first one lands.
    /// </remarks>
    private const int Retakes = 3;

    /// <summary>Observations the lease row takes before it reports the box, for its failure message.</summary>
    private const int Attempts = Retakes + 1;

    /// <summary>A Postmark acceptance, as the provider's documented response shape.</summary>
    private const string Accepted =
        """
        {
          "To": "a@b.example",
          "SubmittedAt": "2026-08-25T09:15:00Z",
          "MessageID": "11111111-2222-3333-4444-555555555555",
          "ErrorCode": 0,
          "Message": "OK"
        }
        """;

    /// <summary>The deployed composition, pointed at the emulator and at a mocked transport.</summary>
    /// <remarks>
    /// Every storage and queue value here is a <c>PLAY_*</c> key the platform itself sets on an
    /// execution, which is the point: the queue port is NOT substituted, so the graph under test is the
    /// graph <c>Program.cs</c> builds — real settings, real client, real adapter. The one substitution
    /// is the provider's transport, which is what the acceptance criterion asks for and the only way to
    /// assert a send without one.
    /// <para>The values go over <see cref="HostConfiguration.WithoutAmbientSettings"/>'s floor for the
    /// reason that helper records: naming the emulator is not saying <c>PLAY_STORAGE_ACCOUNT</c> is
    /// absent, and on a machine that exports one these rows fail at boot with "both are set" rather than
    /// running against the emulator this fixture started.</para>
    /// </remarks>
    private IHost BuildHost(string queue, StubHttpMessageHandler provider) =>
        EmailJobHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(HostConfiguration.WithoutAmbientSettings(
            [
                new KeyValuePair<string, string?>(EmailJobSettings.PostmarkServerTokenKey, "not-a-real-token"),
                new KeyValuePair<string, string?>(EmailJobSettings.StorageEmulatorKey, _azurite.ConnectionString),
                new KeyValuePair<string, string?>(EmailJobSettings.EmailsQueueKey, queue),
            ])),
            builder =>
            {
                builder.Logging.ClearProviders();

                // The real adapter over a stub handler — the transport is mocked, the request is not.
                // The HttpClient is left to the handler's own `using` at the call site rather than
                // registered for disposal: PostmarkEmailSender's two-argument overload deliberately does
                // not own a client it was handed.
                builder.Services.AddSingleton<IEmailSender>(services => new PostmarkEmailSender(
                    services.GetRequiredService<EmailJobSettings>(),
                    new HttpClient(provider, disposeHandler: false)));
            });

    /// <summary>Receives once the lease this row shortened has expired, or gives up.</summary>
    /// <remarks>
    /// A loop rather than a <c>Task.Delay</c> of the timeout: Azurite makes a message visible on its own
    /// schedule, so "one second plus a margin" is a guess and this is a measurement.
    /// </remarks>
    private static async Task<QueueMessageLease?> ReceiveWhenVisibleAsync(AzureEmailQueue consumer)
    {
        for (int attempt = 0; attempt < 60; attempt++)
        {
            QueueMessageLease? lease = await consumer.ReceiveAsync(CancellationToken.None);
            if (lease is not null)
            {
                return lease;
            }

            await Task.Delay(125);
        }

        return null;
    }
}
