using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Storage;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The FS-16 §4/§5 contract against REAL Azure Storage — the half B2-04 could not reach.
/// </summary>
/// <remarks>
/// <para>Everything else in this suite runs against <see cref="Fakes.InMemoryJobQueue"/> and
/// <see cref="Fakes.InMemoryBlobStore"/>, and that is the right shape for the contract's branches: a
/// suite that needed a container to assert the poison ladder would be run rarely and trusted less.
/// What it cannot check is the two things that only exist at the boundary — that the producer's base64
/// and the consumer's decode agree, and that a full blob path resolves to the container the API
/// actually wrote to. Those are what these rows are for.</para>
/// <para><b>The headline row drives <see cref="WorkerHost.Build"/>, not the adapters directly.</b> The
/// point is that the DEPLOYED composition converts a message off a real queue: settings read from
/// <c>PLAY_*</c>, credential branch chosen, clients built with their pinned service versions, adapters
/// registered, consumer started. Half of what could break here is in the wiring, and a row that
/// new'd up the two adapters itself would not touch any of it.</para>
/// <para><b>The suite plays the API's side by hand</b> — put the upload in <c>uploads</c>, send the
/// §4 message base64-encoded — rather than referencing <c>Rendlio.Playground.Api</c>. Two ACA apps,
/// no project reference between them (see the worker's project file); what keeps the two halves
/// honest is that both send and expect FS-16 §4's literal shape, which is what
/// <see cref="JobMessages.Body"/> spells.</para>
/// </remarks>
[Collection(AzuriteSuite.Name)]
[Trait(AzuriteRows.Name, AzuriteRows.Trait)]
public sealed class AzureStorageRoundTripTests
{
    private readonly AzuriteFixture _azurite;

    /// <summary>Creates the fixture-bound rows.</summary>
    /// <param name="azurite">The collection's emulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="azurite"/> is null.</exception>
    public AzureStorageRoundTripTests(AzuriteFixture azurite)
    {
        ArgumentNullException.ThrowIfNull(azurite);
        _azurite = azurite;
    }

    [Fact]
    public async Task Given_a_section_4_message_on_a_real_queue_When_the_deployed_host_runs_Then_the_job_is_converted_and_retired()
    {
        // The whole point of B2-04b, in one row: a message the API's own encoding put on a real queue,
        // consumed by the composition Program.cs runs, converted by a real child process, and answered
        // with results/{jobId}/status.json in a real container — then deleted.
        string jobId = AzuriteFixture.JobId();
        string queue = _azurite.QueueName(nameof(Given_a_section_4_message_on_a_real_queue_When_the_deployed_host_runs_Then_the_job_is_converted_and_retired));
        string statusPath = JobStatus.BlobPath(jobId);
        _azurite.Track(statusPath);

        string inputBlob = await _azurite.PutInputAsync(jobId, StubCli.ValidWorkbook());

        // The producing side: create-if-absent and a base64 body, which is what the API's
        // StorageConvertJobQueue does. FS-16 §4's message, verbatim.
        QueueClient producer = _azurite.Queues().GetQueueClient(queue);
        await producer.CreateIfNotExistsAsync();
        await producer.SendMessageAsync(
            BinaryData.FromString(JobMessages.Body(jobId: jobId, inputBlob: inputBlob)),
            visibilityTimeout: null,
            timeToLive: null);

        using (var workRoot = TempWorkRoot.Create(nameof(Given_a_section_4_message_on_a_real_queue_When_the_deployed_host_runs_Then_the_job_is_converted_and_retired)))
        {
            using IHost host = BuildHost(queue, workRoot.Path);

            await host.StartAsync();
            try
            {
                // ROUND 1 [Medium]: the queue is IN the predicate, not asserted after the shutdown.
                // JobRunner writes the terminal status (step 6) and deletes the message (step 9) on the
                // same stoppingToken that StopAsync cancels, and ConversionWorker catches that
                // cancellation and breaks — so a poll that returned as soon as the status went terminal
                // could stop the host in the window between the two, and the delete would never run.
                // Waiting for both makes step 9 a measurement taken while the thing that performs it is
                // still alive, instead of a read taken after it was cancelled.
                await WaitForAsync(async () =>
                {
                    if (await _azurite.ReadAsync(statusPath) is not { Text: var text }
                        || JsonDocument.Parse(text).RootElement.GetProperty("status").GetString()
                            == JobStatus.Running)
                    {
                        return false;
                    }

                    return (await producer.GetPropertiesAsync()).Value.ApproximateMessagesCount == 0;
                });
            }
            finally
            {
                await host.StopAsync();
            }
        }

        (string Text, string? ContentType)? status = await _azurite.ReadAsync(statusPath);
        status.ShouldNotBeNull($"nothing was written to {statusPath}");

        JsonElement document = JsonDocument.Parse(status.Value.Text).RootElement;
        document.GetProperty("status").GetString().ShouldBe(JobStatus.Done);

        // In range, not a literal: FS-16 §5 step 4 maps 0, 1 and 2 all to `done`, and WHICH of them a
        // valid workbook draws is the CLI's business — CliContractTests pins that against the stub, and
        // at swap day the real binary may well answer differently. This row is about the storage
        // boundary, and hard-coding the stub's 1 here would make it fail for a reason it does not check.
        document.GetProperty("exitCode").GetInt32().ShouldBeInRange(0, 2);

        // The lane's choice, and the consequential one: FS-16 §6 has the browser fetching this over a
        // read-only SAS, and application/octet-stream is offered as a download rather than parsed.
        status.Value.ContentType.ShouldBe(AzureJobBlobStore.StatusContentType);

        // FS-16 §5 step 9. Asserted from the service rather than from a recorder, which is the whole
        // reason this row exists: the in-memory queue cannot be wrong about a delete. That this count
        // means "deleted" and not merely "leased" is not assumed — the lease row below measures that a
        // leased message still counts as 1, which is what makes a 0 here load-bearing.
        QueueProperties properties = await producer.GetPropertiesAsync();
        properties.ApproximateMessagesCount.ShouldBe(0);

        // §6: "no anonymous access". The worker created this container, so the guarantee is the
        // adapter's to keep — and CreateIfNotExists defaults to private, which is exactly why the
        // adapter passes PublicAccessType.None explicitly rather than inheriting it.
        BlobContainerProperties container = await _azurite.Blobs()
            .GetBlobContainerClient(AzureJobBlobStore.ResultsContainer)
            .GetPropertiesAsync();
        container.PublicAccess.ShouldBe(PublicAccessType.None);
    }

    [Fact]
    public async Task Given_a_body_that_is_not_base64_When_the_adapter_receives_Then_it_faults_instead_of_reporting_an_empty_queue()
    {
        // A producer that forgot FS-16 §4's encoding. The adapter registers no MessageDecodingFailed
        // handler, so this surfaces as a fault the consumer loop logs — NOT as a null, which would hide
        // the message behind an apparently empty queue, and not as a delete, which would invent a
        // disposition FS-16 does not describe. The type is the SDK's; that it throws at all is the
        // contract.
        string queue = _azurite.QueueName(nameof(Given_a_body_that_is_not_base64_When_the_adapter_receives_Then_it_faults_instead_of_reporting_an_empty_queue));

        QueueClient raw = _azurite.Queues(base64: false).GetQueueClient(queue);
        await raw.CreateIfNotExistsAsync();
        await raw.SendMessageAsync(BinaryData.FromString(JobMessages.Body()), null, null);

        var consumer = new AzureJobQueue(_azurite.Queues(), queue, WorkerSettings.VisibilityTimeout);

        // ROUND 1 [Low]: the specific type, not Exception. `Exception` also passes for a 404, a
        // connection reset or an NRE inside the adapter, so the row could have gone green on an
        // unrelated failure while the property it names silently stopped holding. FormatException is
        // what the SDK actually raises here — measured, and the message is asserted too so a future
        // FormatException from somewhere else in the call chain cannot stand in for this one.
        FormatException failure = await Should.ThrowAsync<FormatException>(
            async () => await consumer.ReceiveAsync(CancellationToken.None));

        failure.Message.ShouldContain("Base-64");
    }

    [Fact]
    public async Task Given_a_queue_that_was_never_created_When_the_consumer_receives_Then_it_faults_rather_than_reporting_it_empty()
    {
        // The "this consumer does not create the queue" decision, made checkable. It matters because
        // the two halves of this lane do not agree on a default queue name (W-OPEN-6): a consumer that
        // created its own would poll an empty queue forever in silence, and this is what makes that
        // configuration a visible failure instead.
        var consumer = new AzureJobQueue(
            _azurite.Queues(),
            _azurite.QueueName(nameof(Given_a_queue_that_was_never_created_When_the_consumer_receives_Then_it_faults_rather_than_reporting_it_empty)),
            WorkerSettings.VisibilityTimeout);

        RequestFailedException failure = await Should.ThrowAsync<RequestFailedException>(
            async () => await consumer.ReceiveAsync(CancellationToken.None));

        failure.Status.ShouldBe(404);
    }

    [Fact]
    public async Task Given_a_queue_holding_messages_When_the_depth_is_asked_Then_it_is_the_services_own_count()
    {
        // ROUND 2 [Medium]: the third verb, and the one behind FS-16 §9's rendlio_play_queue_depth.
        // Everything else in the lane sees it through InMemoryJobQueue, which cannot be wrong about a
        // count it keeps itself — so what went unchecked without this row is the claim the adapter
        // makes: that QueueProperties.ApproximateMessagesCountLong is the number an operator's
        // dashboard and KEDA's queueLength both act on.
        string queue = _azurite.QueueName(nameof(Given_a_queue_holding_messages_When_the_depth_is_asked_Then_it_is_the_services_own_count));
        QueueClient producer = _azurite.Queues().GetQueueClient(queue);
        await producer.CreateIfNotExistsAsync();

        var consumer = new AzureJobQueue(_azurite.Queues(), queue, WorkerSettings.VisibilityTimeout);

        (await consumer.ApproximateDepthAsync(CancellationToken.None)).ShouldBe(0L);

        for (int message = 0; message < 3; message++)
        {
            await producer.SendMessageAsync(BinaryData.FromString(JobMessages.Body()), null, null);
        }

        (await consumer.ApproximateDepthAsync(CancellationToken.None)).ShouldBe(3L);

        // And a message being converted right now still counts. The gauge is what an autoscaler acts
        // on, so a depth that dropped as each replica took its message would read as an idle service
        // at the moment it is busiest. The lease row below measures the same property from the
        // producer's side; this asks it through the port that feeds the gauge.
        (await consumer.ReceiveAsync(CancellationToken.None)).ShouldNotBeNull();
        (await consumer.ApproximateDepthAsync(CancellationToken.None)).ShouldBe(3L);
    }

    [Fact]
    public async Task Given_a_queue_that_was_never_created_When_the_depth_is_asked_Then_it_faults_rather_than_reporting_it_empty()
    {
        // The same decision as the receive above, and the reason the adapter's remark spells it out:
        // QueueDepthMonitor is the one place that decides what an unreadable depth does to the gauge,
        // and it withdraws the gauge and logs. An adapter that answered 0 for a queue it could not
        // reach would make a storage outage indistinguishable from an idle service — and 0 is the
        // number that scales the service to nothing.
        var consumer = new AzureJobQueue(
            _azurite.Queues(),
            _azurite.QueueName(nameof(Given_a_queue_that_was_never_created_When_the_depth_is_asked_Then_it_faults_rather_than_reporting_it_empty)),
            WorkerSettings.VisibilityTimeout);

        RequestFailedException failure = await Should.ThrowAsync<RequestFailedException>(
            async () => await consumer.ApproximateDepthAsync(CancellationToken.None));

        failure.Status.ShouldBe(404);
    }

    [Fact]
    public async Task Given_a_received_message_When_the_queue_is_asked_again_Then_the_lease_holds_it_invisible()
    {
        // The visibility timeout is not decoration: FS-16 §4 pins it above the 90 s hard kill so a
        // message cannot reappear while its own child process is still alive, and two replicas cannot
        // convert one job. This is the half of that which is assertable in milliseconds — the message
        // does not come back at once.
        //
        // RE-561: THE PRODUCTION 120 s CONSTANT STAYS IN THE LOOP, and the observation is measured
        // instead of assumed. The row used to ask the second time after several other service calls'
        // worth of work, so whether it was still inside the lease depended on how fast the box was —
        // the same assumption the e-mail job's copy of this row carried, where a box under two competing
        // solution-wide runs stretched a five-second row to 153 s, expired the lease during it, and made
        // the service handing the message back look like a defect. 120 s is a wider margin than that
        // row's 90 s, not a different property; the fix is the same one and is applied to both.
        //
        // Giving the row a lease of its own would cure that and cost what the row is for: no row would
        // drive the deployed number end to end any more. It is not even a cure — a box that stretches a
        // row 30-fold outruns any fixed lease, and a SHORTER one is strictly more fragile. So the window
        // is measured, and the two readings a redelivery can carry are separated rather than conflated:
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
        // What the 120 s constant is, and that it clears the hard kill FS-16 §4 pins it against, is
        // WorkerSettingsTests' — no service needed, so the number is not this row's to assert.
        string queue = _azurite.QueueName(nameof(Given_a_received_message_When_the_queue_is_asked_again_Then_the_lease_holds_it_invisible));
        QueueClient producer = _azurite.Queues().GetQueueClient(queue);
        await producer.CreateIfNotExistsAsync();
        await producer.SendMessageAsync(BinaryData.FromString(JobMessages.Body()), null, null);

        var consumer = new AzureJobQueue(_azurite.Queues(), queue, WorkerSettings.VisibilityTimeout);

        long asked = Stopwatch.GetTimestamp();
        QueueMessageLease? first = await consumer.ReceiveAsync(CancellationToken.None);
        first.ShouldNotBeNull();

        // The port's promise: the body is the DECODED JSON, so JobMessageParser never sees base64.
        JobMessage parsed = JobMessageParser.Parse(first.Body);
        parsed.JobId.ShouldBe(JobMessages.JobId);

        // 1 on the FIRST hand-out, and asserted out here rather than inside the loop below: a retake is
        // by definition a redelivery and the service counts it, so only this lease can read 1.
        first.DequeueCount.ShouldBe(1);

        // ROUND 1 [Medium], the half that makes the headline row's step-9 assertion mean something. A
        // LEASED message still counts as 1 — measured here rather than assumed from the service's docs —
        // so `ApproximateMessagesCount == 0` over there can only be a delete, never an invisible
        // message. Without this row, an emulator that excluded leased messages from the count would make
        // that assertion silently vacuous rather than red.
        //
        // Timing-free, and so left where it reads best: a message whose lease expired is still on the
        // queue and still counts 1. It only widens the FIRST window, which a retake absorbs.
        (await producer.GetPropertiesAsync()).Value.ApproximateMessagesCount.ShouldBe(
            1,
            "a leased message must still be counted, or the step-9 assertion proves nothing");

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
            string lease = WorkerSettings.VisibilityTimeout.TotalSeconds.ToString("F0", CultureInfo.InvariantCulture);

            window.ShouldBeGreaterThanOrEqualTo(
                WorkerSettings.VisibilityTimeout,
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

        // And the lease really does authorise the delete, which is the other half of what the port
        // claims about the pop receipt. The lease CURRENTLY held, not the first one: a retaken message
        // carries a fresh pop receipt and the first one's is stale, which the service refuses.
        await consumer.DeleteAsync(held, CancellationToken.None);
        (await producer.GetPropertiesAsync()).Value.ApproximateMessagesCount.ShouldBe(0);
    }

    [Fact]
    public async Task Given_a_lease_that_expired_When_it_is_handed_out_again_Then_the_dequeue_count_is_the_services_own()
    {
        // FS-16 §4's poison ladder counts redeliveries, and the count comes off the service — nothing
        // in this worker increments it. A short visibility timeout is the only way to see that in a
        // second rather than in two minutes, and it is exactly why AzureJobQueue takes the timeout as a
        // constructor argument instead of reaching into WorkerSettings.VisibilityTimeout itself.
        string queue = _azurite.QueueName(nameof(Given_a_lease_that_expired_When_it_is_handed_out_again_Then_the_dequeue_count_is_the_services_own));
        QueueClient producer = _azurite.Queues().GetQueueClient(queue);
        await producer.CreateIfNotExistsAsync();
        await producer.SendMessageAsync(BinaryData.FromString(JobMessages.Body()), null, null);

        var consumer = new AzureJobQueue(_azurite.Queues(), queue, TimeSpan.FromSeconds(1));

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
        // ConversionWorker passes its stoppingToken to both verbs, and an ACA revision being replaced
        // cancels it mid-loop. Each has a way of failing that is silent rather than loud, and neither is
        // checkable against InMemoryJobQueue — which is a fake that cannot be wrong about a token:
        //
        //   ReceiveAsync returning null under cancellation would be indistinguishable from "the queue is
        //   empty", which is the port's documented meaning for null — so a shutting-down replica would
        //   read as an idle one and the loop would spin instead of ending.
        //
        //   DeleteAsync completing under cancellation would be FS-16 §5 step 9 reporting a retirement it
        //   did not perform. The job would be redelivered anyway and the worker's own logs would say it
        //   had been dealt with.
        string queue = _azurite.QueueName(nameof(Given_an_already_cancelled_token_When_the_queue_is_used_Then_neither_verb_reports_success));
        QueueClient producer = _azurite.Queues().GetQueueClient(queue);
        await producer.CreateIfNotExistsAsync();
        await producer.SendMessageAsync(BinaryData.FromString(JobMessages.Body()), null, null);

        var consumer = new AzureJobQueue(_azurite.Queues(), queue, WorkerSettings.VisibilityTimeout);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            async () => await consumer.ReceiveAsync(cancelled.Token));

        // And the cancelled receive did not consume the message: a live one still finds it, which is
        // what makes the redelivery FS-16 §4 relies on actually happen.
        QueueMessageLease? lease = await consumer.ReceiveAsync(CancellationToken.None);
        lease.ShouldNotBeNull("the cancelled receive took the message with it");

        await Should.ThrowAsync<OperationCanceledException>(
            async () => await consumer.DeleteAsync(lease, cancelled.Token));

        // Still on the queue. That this count means "not deleted" rather than "leased and therefore
        // invisible" is the lease row above — it measures a leased message still counting 1.
        (await producer.GetPropertiesAsync()).Value.ApproximateMessagesCount.ShouldBe(1);
    }

    [Fact]
    public async Task Given_a_path_naming_a_container_FS16_does_not_define_When_the_store_is_asked_Then_it_refuses_before_any_request()
    {
        // inputBlob arrives on an untrusted queue message and JobMessageParser checks only that it is
        // present. Without this guard, anything that could write the queue could point the worker at
        // any container the app's identity can read — and have the conversion publish what it found.
        var store = new AzureJobBlobStore(_azurite.Blobs());

        ArgumentException failure = await Should.ThrowAsync<ArgumentException>(
            async () => await store.DownloadAsync(
                "private/9f3c2d84/secret.bin",
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "never-written.bin"),
                CancellationToken.None));

        // The refusal does not echo the path: a blob path is content-adjacent, and on a hostile message
        // it carries whatever the sender chose.
        failure.Message.ShouldNotContain("private/9f3c2d84");
        failure.Message.ShouldContain(AzureJobBlobStore.UploadsContainer);
        failure.Message.ShouldContain(AzureJobBlobStore.ResultsContainer);
    }

    [Theory]
    [InlineData("uploads/../{0}/secret.txt")]
    [InlineData("results/../{0}/secret.txt")]
    [InlineData("uploads/../../{0}/secret.txt")]
    [InlineData("uploads/./../{0}/secret.txt")]
    [InlineData("uploads/x/../../{0}/secret.txt")]
    [InlineData("uploads//../{0}/secret.txt")]
    [InlineData("uploads/..//{0}/secret.txt")]
    [InlineData("uploads/%2e%2e/{0}/secret.txt")]
    [InlineData("uploads/%2E%2E/{0}/secret.txt")]
    [InlineData("uploads/..%2f{0}/secret.txt")]
    [InlineData("uploads/x#/../../{0}/secret.txt")]
    [InlineData("uploads/x?/../../{0}/secret.txt")]
    [InlineData("uploads/..\\{0}/secret.txt")]
    public async Task Given_a_hostile_input_blob_When_the_store_is_asked_Then_a_blob_outside_the_two_containers_is_never_read(
        string shape)
    {
        // ROUND 1 [High], and the row that proves it closed. `Split` picks the container from the FIRST
        // segment and used to hand the rest of the path to GetBlobClient unexamined — but a blob name is
        // joined into the request URI, where System.Uri resolves dot segments. So
        // `uploads/../<other>/secret` passed the closed-set guard and then read <other>. Measured on
        // this row before the fix: the first five shapes did NOT throw and the download SUCCEEDED.
        //
        // THE ASSERTION IS THE SECURITY PROPERTY, NOT THE MECHANISM. Some of these shapes are refused by
        // the guard; others never had to be, because the SDK percent-escapes them (`%2e%2e`, `..%2f`,
        // `#`, `?`, `\`) so they address a literally-named blob inside `uploads` that does not exist. A
        // row that demanded `ArgumentException` for all of them would be asserting which of the two
        // mechanisms happens to catch each one — and would go red the day the SDK's escaping changes,
        // for a shape that was never dangerous. What must hold is that the bytes never arrive. The tight
        // contract assertion — that a dot segment is refused by `Split` itself — is in `BlobPathTests`,
        // where the closed-set contract lives.
        const string Outside = "b204b-outside";
        const string Secret = "if you can read this, the container guard does not hold";

        BlobContainerClient outside = _azurite.Blobs().GetBlobContainerClient(Outside);
        await outside.CreateIfNotExistsAsync(PublicAccessType.None);
        await outside.GetBlobClient("secret.txt")
            .UploadAsync(BinaryData.FromString(Secret), overwrite: true);

        string destination = Path.Combine(Path.GetTempPath(), $"b204b-escape-{Guid.NewGuid():N}.bin");
        var store = new AzureJobBlobStore(_azurite.Blobs());

        try
        {
            try
            {
                await store.DownloadAsync(
                    string.Format(CultureInfo.InvariantCulture, shape, Outside),
                    destination,
                    CancellationToken.None);
            }
            catch (Exception failure) when (failure is ArgumentException or RequestFailedException)
            {
                // Either mechanism is an acceptable outcome; what follows is what must hold either way.
            }

            if (File.Exists(destination))
            {
                (await File.ReadAllTextAsync(destination)).ShouldNotContain(
                    Secret,
                    Case.Sensitive,
                    $"'{shape}' read a blob outside the FS-16 §6 containers");
            }
        }
        finally
        {
            File.Delete(destination);
            await outside.DeleteIfExistsAsync();
        }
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

    /// <summary>The deployed composition, pointed at the emulator and the stub.</summary>
    /// <remarks>
    /// Every value here is a <c>PLAY_*</c> key the platform itself sets on a revision, which is the
    /// point: nothing is injected through <c>configureServices</c>, so the graph under test is the
    /// graph <c>Program.cs</c> builds. The hard kill is shortened only so a hung child could not hold
    /// the row for 90 seconds.
    /// </remarks>
    private IHost BuildHost(string queue, string workRoot) =>
        WorkerHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(
            [
                new KeyValuePair<string, string?>(WorkerSettings.StorageEmulatorKey, _azurite.ConnectionString),
                new KeyValuePair<string, string?>(WorkerSettings.ConversionsQueueKey, queue),
                new KeyValuePair<string, string?>(WorkerSettings.WorkRootKey, workRoot),
                new KeyValuePair<string, string?>(WorkerSettings.ConvertCliKey, StubCli.Path),
                new KeyValuePair<string, string?>(WorkerSettings.DiagnoseCliKey, StubCli.Path),
                new KeyValuePair<string, string?>(WorkerSettings.HardKillSecondsKey, "30"),
            ]));

    /// <summary>
    /// Polls until <paramref name="done"/>, then gives up. Polling rather than a fixed wait for the
    /// usual reason: a fixed wait is either flaky on a loaded machine or slow on an idle one — and here
    /// the work includes a container round trip and a child process.
    /// </summary>
    private static async Task WaitForAsync(Func<Task<bool>> done)
    {
        for (int attempt = 0; attempt < 240; attempt++)
        {
            if (await done())
            {
                return;
            }

            await Task.Delay(125);
        }
    }

    /// <summary>Receives once the lease this row shortened has expired, or gives up.</summary>
    /// <remarks>
    /// A loop rather than a <c>Task.Delay</c> of the timeout: Azurite makes a message visible on its
    /// own schedule, so "one second plus a margin" is a guess and this is a measurement.
    /// </remarks>
    private static async Task<QueueMessageLease?> ReceiveWhenVisibleAsync(AzureJobQueue consumer)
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

/// <summary>A scratch directory standing in for the container's <c>/tmp</c> tmpfs.</summary>
/// <remarks>
/// <see cref="WorkerScenario"/> makes its own and keeps it for the FS-16 §5 step 9 assertions; the
/// storage rows need only that the worker has somewhere to write, so this is the same idea with none
/// of the accessors.
/// </remarks>
internal sealed class TempWorkRoot : IDisposable
{
    private TempWorkRoot(string path)
    {
        Path = path;
    }

    /// <summary>The directory.</summary>
    internal string Path { get; }

    /// <summary>Creates it, replacing a leftover from a previous run of the same row.</summary>
    /// <param name="name">A name unique within the suite.</param>
    /// <returns>The directory, to be disposed by the caller.</returns>
    internal static TempWorkRoot Create(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // The process id keeps two concurrent `dotnet test` runs on one machine apart without a clock
        // or a random source, exactly as WorkerScenario does it.
        string path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "rendlio-worker-tests",
            string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{name}"));

        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }

        Directory.CreateDirectory(path);
        return new TempWorkRoot(path);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp directory is not worth failing a green row over; Create deletes it next
            // time round.
        }
    }
}
