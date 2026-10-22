using System.Text.Json;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// FS-16 §13 <c>play-email-flow</c>: "done + email option (Postmark mocked) | one email
/// enqueued/sent; no send when marketingOptIn absent beyond the single transactional message".
/// </summary>
/// <remarks>
/// <para><b>Where this row stops, stated rather than implied.</b> FS-16 §5 step 8 puts ONE message on
/// the §7 <c>emails</c> queue; <c>apps/playground-email</c> drains that queue and calls Postmark. This
/// suite runs the first half against a real queue and asserts the message; the Postmark request, its
/// template and its idempotency are that service's own suite (<c>EmailFlowTests</c>), which mocks
/// Postmark exactly as §13 asks. Running both halves in one process would need a third host and would
/// still be two assertions — so the seam is where the queue is, which is where production puts it.
/// </para>
/// <para><b>And why the port is supplied at all.</b> <c>WorkerHost</c> registers the explaining stub
/// for <c>IEmailQueue</c> in every configuration: the worker's Azure adapter for the §7 queue has not
/// landed. <see cref="RecordingEmailQueue"/> is that adapter's shape, over the same emulator, so the
/// row states what the WORKER does — once, only on <c>done</c>, only when asked — rather than what a
/// missing adapter does.</para>
/// <para><b>"No send beyond the single transactional message"</b> is the marketing rule: a submitter
/// who did not opt in is still owed the one e-mail they asked for, and nothing else. Asserted as a
/// count of one and as the absence of any second message for a job that opted OUT.</para>
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.EmailFlow)]
public sealed class PlayEmailFlowTests(ServiceEmulator emulator)
{
    /// <summary>The submitter's address. A documentation domain, never a routable one.</summary>
    private const string Submitter = "someone@example.com";

    [ServiceFact]
    public async Task Play_email_flow_enqueues_exactly_one_notification_for_a_done_job_that_asked()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(
            StubCliBinary.ThreeSheetWorkbook(),
            options: "{\"email\":\"" + Submitter + "\"}");

        using (JsonDocument done = await stack.AwaitRetiredAsync(jobId))
        {
            done.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        }

        string body = stack.Emails.BodiesFor(jobId).ShouldHaveSingleItem(
            "FS-16 §5 step 8: one message, for a job that reached done and asked for one");

        using var message = JsonDocument.Parse(body);
        message.RootElement.GetProperty("jobId").GetString().ShouldBe(jobId);
        message.RootElement.GetProperty("email").GetString().ShouldBe(Submitter);
        message.RootElement.GetProperty("template").GetString().ShouldBe("playground-report");

        // It really went on the queue, not merely through the port: this is the hand-off
        // apps/playground-email is on the other side of.
        (await Queue.BodiesForAsync(stack.EmailsQueue, jobId)).ShouldHaveSingleItem();
    }

    [ServiceFact]
    public async Task Play_email_flow_sends_nothing_for_a_job_that_asked_for_nothing()
    {
        // The other half of "no send beyond the single transactional message": a submitter who left
        // the field empty is not on any list, and a worker that enqueued anyway would be the one
        // place a playground upload became a marketing contact.
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());

        using (JsonDocument done = await stack.AwaitRetiredAsync(jobId))
        {
            done.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        }

        stack.Emails.BodiesFor(jobId).ShouldBeEmpty();
        (await Queue.BodiesForAsync(stack.EmailsQueue, jobId)).ShouldBeEmpty();
    }

    [ServiceFact]
    public async Task Play_email_flow_sends_nothing_for_a_job_that_failed()
    {
        // FS-16 §5 step 8 is on the done path. A failure notification is a product decision nobody
        // has taken, and a worker that took it here would send one to an address it was given for a
        // different purpose.
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(
            StubCliBinary.RenamedWordPackage(),
            "renamed.xlsx",
            options: "{\"email\":\"" + Submitter + "\"}");

        using (JsonDocument failed = await stack.AwaitRetiredAsync(jobId))
        {
            failed.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Failed);
        }

        stack.Emails.BodiesFor(jobId).ShouldBeEmpty();
    }

    [ServiceFact]
    public async Task Play_email_flow_the_address_reaches_the_queue_and_nothing_else()
    {
        // FS-16's logging rule: an e-mail address is content, and the §7 message is the ONE place in
        // this worker it may appear. A status document a caller can fetch with a job id and no
        // credential must never carry it.
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(
            StubCliBinary.ThreeSheetWorkbook(),
            options: "{\"email\":\"" + Submitter + "\"}");

        using (JsonDocument done = await stack.AwaitRetiredAsync(jobId))
        {
            done.RootElement.ToString().ShouldNotContain(Submitter, Case.Insensitive);
        }

        byte[] record = (await ServiceEmulator.ReadAsync(
            JobBlobs.ResultsContainer,
            JobBlobs.Status(jobId))).ShouldNotBeNull();

        System.Text.Encoding.UTF8.GetString(record)
            .ShouldNotContain(Submitter, Case.Insensitive);
    }
}
