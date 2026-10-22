using System.Text.Json;
using Azure;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Telemetry;
using Rendlio.Playground.Worker;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// FS-16 §13 <c>play-poison-message</c>: "Worker crash injection ×4 dequeues | poison handling:
/// <c>failed/internal_error</c>, message deleted, metric incremented".
/// </summary>
/// <remarks>
/// <para><b>The four dequeues are real and the wait is not.</b> FS-16 §4 sets the visibility timeout
/// at 120 s, so letting redelivery drive the <c>dequeueCount</c> to four would take six minutes for
/// one row. Instead this row takes the lease itself three times and hands it straight back — an
/// <c>UpdateMessage</c> with a zero visibility timeout, which is exactly what a lease expiring early
/// looks like to the service — and then starts the consumer, which sees dequeue four. The counter
/// the worker reads is the SERVICE's, incremented by the service, so nothing here fakes the number
/// the ladder turns on.</para>
/// <para><b>Why the message is a real one.</b> It is produced by a real POST through the real ladder
/// rather than hand-written: FS-16 §4's poison check happens after parsing, so a message that did not
/// parse would take the <c>unusable</c> path instead and this row would silently be about something
/// else.</para>
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.PoisonMessage)]
public sealed class PlayPoisonMessageTests(ServiceEmulator emulator)
{
    [ServiceFact]
    public async Task Play_poison_message_retires_on_the_fourth_dequeue_and_deletes_the_message()
    {
        // Its own queue and its own two stacks: this row drives the dequeue ladder BY HAND, so a
        // consumer sharing the queue would take the message out from under it.
        string queue = await emulator.CreateQueueAsync("poison");
        string jobId;

        // The producer half: one real message, then the stack goes away so nothing consumes it while
        // the lease is being cycled below.
        await using (ServiceStack producer = await ServiceStack.StartAsync(
            emulator,
            new ServiceStackOptions { ConversionsQueue = queue }))
        {
            jobId = await producer.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());
        }

        await CycleLeaseAsync(queue, WorkerSettings.DefaultPoisonDequeues);

        await using ServiceStack consumer = await ServiceStack.StartAsync(
            emulator,
            new ServiceStackOptions { WithWorker = true, ConversionsQueue = queue });

        using JsonDocument failed = await consumer.AwaitTerminalAsync(jobId);

        // FS-16 §4: the poison path writes a status document, so a caller polling gets an answer
        // rather than a job that is queued forever.
        failed.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Failed);
        failed.RootElement.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe(JobErrorCodes.InternalError);

        (await Queue.DepthAsync(queue)).ShouldBe(
            0,
            "FS-16 §4: a retired message is deleted, or the ladder would run forever");

        // "metric incremented", and specifically the poison one — not the internal_error one the
        // status document carries. FS-16 §4 defines poison by the dequeue threshold, and folding it
        // into the failure counter would make the poison rate unreadable.
        consumer.Metrics.Conversions.ShouldContain(ConversionStatuses.Poison);
    }

    [ServiceFact]
    public async Task Play_poison_message_a_job_below_the_threshold_is_still_converted()
    {
        // The other side of the ladder, without which the row above would pass against a worker that
        // poisoned everything. Three dequeues is the threshold itself — FS-16 §4 says "dequeueCount
        // > 3", so the third is still a working job and the fourth is not.
        string queue = await emulator.CreateQueueAsync("poison-below");
        string jobId;

        await using (ServiceStack producer = await ServiceStack.StartAsync(
            emulator,
            new ServiceStackOptions { ConversionsQueue = queue }))
        {
            jobId = await producer.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());
        }

        await CycleLeaseAsync(queue, WorkerSettings.DefaultPoisonDequeues - 1);

        await using ServiceStack consumer = await ServiceStack.StartAsync(
            emulator,
            new ServiceStackOptions { WithWorker = true, ConversionsQueue = queue });

        using JsonDocument done = await consumer.AwaitTerminalAsync(jobId);

        done.RootElement.GetProperty("status").GetString().ShouldBe(
            JobStatusWire.Done,
            "dequeue "
            + WorkerSettings.DefaultPoisonDequeues
            + " is the threshold, and FS-16 §4 retires on the one after it");

        consumer.Metrics.Conversions.ShouldNotContain(ConversionStatuses.Poison);
    }

    /// <summary>
    /// Takes and immediately releases the single message on a queue, so the SERVICE increments its
    /// <c>dequeueCount</c>.
    /// </summary>
    /// <param name="queue">The queue holding exactly one message.</param>
    /// <param name="times">How many dequeues to spend.</param>
    /// <returns>A task that completes with the message visible again.</returns>
    private static async Task CycleLeaseAsync(string queue, int times)
    {
        QueueClient client = ServiceEmulator.Queues().GetQueueClient(queue);

        for (int taken = 0; taken < times; taken++)
        {
            Response<QueueMessage[]> received = await client
                .ReceiveMessagesAsync(maxMessages: 1, visibilityTimeout: TimeSpan.FromSeconds(30))
                .ConfigureAwait(false);

            QueueMessage message = received.Value.ShouldHaveSingleItem(
                $"the queue should still hold the row's one message at dequeue {taken + 1}");

            message.DequeueCount.ShouldBe(taken + 1, "the service counts the dequeues, not this row");

            // Null text keeps the body; a zero visibility timeout is what an expired lease looks
            // like, and it is the whole mechanism this helper stands in for.
            await client.UpdateMessageAsync(
                    message.MessageId,
                    message.PopReceipt,
                    messageText: null,
                    visibilityTimeout: TimeSpan.Zero)
                .ConfigureAwait(false);
        }
    }
}
