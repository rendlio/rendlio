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
    /// <summary>How many messages this row will take off the shared queue looking for its own.</summary>
    /// <remarks>
    /// A bound rather than a loop: the shared consumer-less stack is only written by the rows in this
    /// collection, so one is the normal answer and a runaway would mean something else is producing.
    /// </remarks>
    private const int MaxSharedQueueDrain = 8;

    [ServiceFact]
    public async Task Play_poison_message_retires_on_the_fourth_dequeue_and_deletes_the_message()
    {
        // Its own QUEUE, because this row drives the dequeue ladder by hand and a consumer sharing
        // the queue would take the message out from under it.
        string queue = await emulator.CreateQueueAsync("poison");

        string jobId = await ProduceOntoAsync(emulator, queue);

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

        string jobId = await ProduceOntoAsync(emulator, queue);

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
    /// Puts one real FS-16 §4 message on a queue of this row's own, produced by the real ladder.
    /// </summary>
    /// <param name="emulator">The storage this collection shares.</param>
    /// <param name="queue">The queue the message must end up on.</param>
    /// <returns>The job the message names.</returns>
    /// <remarks>
    /// <para><b>Produced on the shared consumer-less stack and then MOVED.</b> FS-16 §4's poison
    /// check happens after parsing, so a hand-written message would take the <c>unusable</c> path
    /// instead and this row would silently be about something else — it has to be a real one. But it
    /// also has to sit on a queue no consumer is watching, and a stack of this row's own to produce
    /// it was two more hosts per assertion than any other row here opened; that row was also the one
    /// that intermittently lost a POST to a hundred-second stall. So the message is made by the real
    /// ladder on the stack that is already up, and relocated by reading its body off one queue and
    /// writing it to another.</para>
    /// <para>Relocating is not weakening: what the poison ladder reads is the message BODY and the
    /// service's own <c>dequeueCount</c>, and the body is the one the API composed, byte for byte.
    /// The receive here is what takes it off the shared queue, so no consumer of that stack — there
    /// is none — and no later assertion sees it.</para>
    /// </remarks>
    private static async Task<string> ProduceOntoAsync(ServiceEmulator emulator, string queue)
    {
        ServiceStack producer = await emulator.SharedAsync(SharedStacks.Api, SharedStacks.ApiOptions);
        string jobId = await producer.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());

        QueueClient source = ServiceEmulator.Queues().GetQueueClient(producer.ConversionsQueue);
        string body = string.Empty;

        // The shared queue may hold other rows' messages, so take until this job's turns up rather
        // than assuming it is first. Each one taken is deleted: nothing else consumes that queue.
        for (int taken = 0; taken < MaxSharedQueueDrain && body.Length == 0; taken++)
        {
            Response<QueueMessage[]> received = await source
                .ReceiveMessagesAsync(maxMessages: 1, visibilityTimeout: TimeSpan.FromMinutes(1))
                .ConfigureAwait(false);

            QueueMessage message = received.Value.ShouldHaveSingleItem(
                "the message the ladder just enqueued should still be on the shared queue");

            await source.DeleteMessageAsync(message.MessageId, message.PopReceipt).ConfigureAwait(false);

            string candidate = message.Body.ToString();
            if (candidate.Contains("\"jobId\":\"" + jobId + "\"", StringComparison.Ordinal))
            {
                body = candidate;
            }
        }

        body.ShouldNotBeEmpty($"job {jobId}'s message never came off {producer.ConversionsQueue}");

        await ServiceEmulator.Queues().GetQueueClient(queue).SendMessageAsync(body).ConfigureAwait(false);
        return jobId;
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
