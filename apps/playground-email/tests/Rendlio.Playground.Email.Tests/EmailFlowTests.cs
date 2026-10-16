using Rendlio.Playground.Email.Diagnostics;
using Rendlio.Playground.Email.Jobs;
using Rendlio.Playground.Email.Mail;
using Rendlio.Playground.Email.Tests.Fakes;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// <c>play-email-flow</c>: the B2 plan's §13 acceptance row for this job — "done + email option
/// (Postmark mocked) | one email enqueued/sent; no send when <c>marketingOptIn</c> absent beyond the
/// single transactional message".
/// </summary>
/// <remarks>
/// Every row here drives the real <see cref="EmailDrain"/> over the real template and asserts at the
/// two seams a deployment fills — what reached the provider, and what is left on the queue. The
/// provider is mocked, which is what the acceptance criterion asks for.
/// </remarks>
public sealed class EmailFlowTests
{
    [Fact]
    public async Task A_done_job_with_an_email_option_produces_exactly_one_send_and_the_message_is_deleted()
    {
        // The acceptance row itself, against the producer's own published message.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.ProducerExample);

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.ShouldBe(new DrainOutcome(Sent: 1, Dropped: 0, Failed: 0, Faulted: false));
        outcome.ExitCode.ShouldBe(DrainOutcome.Success);

        OutboundEmail sent = scenario.Sender.Single();
        sent.To.ShouldBe(Messages.Recipient);
        sent.From.ShouldBe(scenario.Settings.From);

        scenario.Queue.Deleted.ShouldHaveSingleItem();
        scenario.Queue.Remaining.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_send_is_counted_under_the_FS16_metric_with_the_template_dimension()
    {
        // FS-16 §9, quoted: rendlio_play_emails_sent_total{template}.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.ProducerExample);

        await scenario.RunAsync();

        RecordedMetric sent = scenario.Metrics.Named(EmailMetrics.SentTotal).ShouldHaveSingleItem();
        sent.Value.ShouldBe(1);
        sent.Dimension(EmailMetrics.TemplateDimension).ShouldBe(EmailJobMessage.Template);
    }

    [Fact]
    public async Task Nothing_beyond_the_one_transactional_message_is_sent_and_no_list_is_subscribed()
    {
        // The other half of the acceptance row. `marketingOptIn` is not on the FS-16 §7 message at all,
        // so the guarantee is structural rather than conditional: there is exactly one outbound call
        // per job and no other collaborator this drain could subscribe anyone through. The row is
        // written as a count because that is the only observable form the claim has — and a future
        // change that added a second call site would fail it.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.Body(jobId: Messages.JobId));
        scenario.Queue.Enqueue(Messages.Body(jobId: Messages.OtherJobId));

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.Sent.ShouldBe(2);
        scenario.Sender.Sent.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_message_carrying_marketingOptIn_is_refused_rather_than_silently_ignored()
    {
        // The parser refuses unknown properties, so a producer that started putting the consent flag on
        // this queue is a visible refusal and not a field this job might one day act on. E-OPEN-1 in the
        // lane README is the cost of that strictness, written down; this row is the behaviour.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.Body(extra: "\"marketingOptIn\":true"));

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.ShouldBe(new DrainOutcome(Sent: 0, Dropped: 1, Failed: 0, Faulted: false));
        scenario.Sender.Sent.ShouldBeEmpty();
        scenario.Metrics.Named(EmailMetrics.DroppedTotal)
            .ShouldHaveSingleItem()
            .Dimension(EmailMetrics.ReasonDimension)
            .ShouldBe(EmailMetrics.MalformedReason);
    }

    [Fact]
    public async Task Two_messages_for_one_job_are_one_notification_and_both_are_deleted()
    {
        // The producer enqueues before it deletes its own conversion message, so a crash in that window
        // redelivers the job and produces a second, byte-identical notification
        // (apps/converter-worker/README.md). One email, and the redelivery is retired rather than left
        // to be delivered again.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.ProducerExample);
        scenario.Queue.Enqueue(Messages.ProducerExample);

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.ShouldBe(new DrainOutcome(Sent: 1, Dropped: 1, Failed: 0, Faulted: false));
        scenario.Sender.Sent.Count.ShouldBe(1);
        scenario.Queue.Deleted.Count.ShouldBe(2);
        scenario.Metrics.Named(EmailMetrics.DroppedTotal)
            .ShouldHaveSingleItem()
            .Dimension(EmailMetrics.ReasonDimension)
            .ShouldBe(EmailMetrics.DuplicateReason);
    }

    [Fact]
    public async Task Two_different_jobs_each_get_their_own_email()
    {
        // The other side of the dedupe row: the key is the job id and not the template, so a second
        // conversion is a second notification.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.Body(jobId: Messages.JobId));
        scenario.Queue.Enqueue(Messages.Body(jobId: Messages.OtherJobId));

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.Sent.ShouldBe(2);
        scenario.Sender.Sent.Select(email => email.TextBody).Distinct(StringComparer.Ordinal).Count()
            .ShouldBe(2, "each email links its own job's result page");
    }

    [Fact]
    public async Task A_message_past_the_delivery_threshold_is_retired_unsent_and_deleted()
    {
        // FS-16 §4's threshold applied to this queue: dequeueCount > PLAY_EMAIL_POISON_DEQUEUES.
        using var scenario = DrainScenario.Create(poisonDequeues: 3);
        scenario.Queue.Enqueue(Messages.ProducerExample, dequeueCount: 4);

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.ShouldBe(new DrainOutcome(Sent: 0, Dropped: 1, Failed: 0, Faulted: false));
        scenario.Sender.Sent.ShouldBeEmpty();
        scenario.Queue.Deleted.ShouldHaveSingleItem();
        scenario.Metrics.Named(EmailMetrics.DroppedTotal)
            .ShouldHaveSingleItem()
            .Dimension(EmailMetrics.ReasonDimension)
            .ShouldBe(EmailMetrics.PoisonReason);
    }

    [Fact]
    public async Task The_threshold_is_strict_so_the_last_allowed_delivery_still_sends()
    {
        // Azure counts deliveries from 1, so a message on its third delivery reads 3 and a threshold of
        // 3 must still send it. An off-by-one here retires a notification a delivery early.
        using var scenario = DrainScenario.Create(poisonDequeues: 3);
        scenario.Queue.Enqueue(Messages.ProducerExample, dequeueCount: 3);

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.Sent.ShouldBe(1);
        scenario.Sender.Sent.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task The_retirement_log_line_carries_counts_and_nothing_from_the_message()
    {
        // The work item's own wording: "poison after N dequeues with count-only logging". The body is
        // never read on this path, so there is nothing here that could carry a job id or an address.
        using var scenario = DrainScenario.Create(poisonDequeues: 3);
        scenario.Queue.Enqueue(Messages.ProducerExample, dequeueCount: 9);

        await scenario.RunAsync();

        string retired = scenario.Logs.Lines
            .Where(line => line.Contains("retired unsent", StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        retired.ShouldContain("9");
        retired.ShouldContain("3");
        retired.ShouldNotContain(Messages.Recipient);
        retired.ShouldNotContain(Messages.JobId);
    }

    [Fact]
    public async Task An_unreadable_message_is_deleted_rather_than_left_to_be_refused_three_more_times()
    {
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue("{ this is not json");

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.ShouldBe(new DrainOutcome(Sent: 0, Dropped: 1, Failed: 0, Faulted: false));
        scenario.Queue.Deleted.ShouldHaveSingleItem();
        scenario.Metrics.Named(EmailMetrics.DroppedTotal)
            .ShouldHaveSingleItem()
            .Dimension(EmailMetrics.ReasonDimension)
            .ShouldBe(EmailMetrics.MalformedReason);
    }

    [Fact]
    public async Task A_failed_send_leaves_its_message_on_the_queue_and_fails_the_execution()
    {
        // The ladder FS-16 §4 gives the conversions queue, applied here: nothing is deleted, so the
        // visibility timeout redelivers the message and the threshold retires it if the cause persists.
        // The non-zero exit is what makes ACA retry the execution, which is safe precisely because the
        // message is still there.
        using var scenario = DrainScenario.Create(
            new RecordingEmailSender(_ => throw new EmailSendException("provider is down", isTransient: true)));
        scenario.Queue.Enqueue(Messages.ProducerExample);

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.ShouldBe(new DrainOutcome(Sent: 0, Dropped: 0, Failed: 1, Faulted: false));
        outcome.ExitCode.ShouldBe(DrainOutcome.Failure);
        scenario.Queue.Deleted.ShouldBeEmpty();

        scenario.Metrics.Named(EmailMetrics.FailedTotal)
            .ShouldHaveSingleItem()
            .Dimension(EmailMetrics.TransientDimension)
            .ShouldBe("true");
        scenario.Metrics.Named(EmailMetrics.SentTotal).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_permanently_refused_send_is_recorded_as_permanent_and_still_left_for_the_ladder()
    {
        // Told apart because "the provider is down" and "this address will never be accepted" look
        // identical in a counter and need different answers from a human. Not acted on differently:
        // shortening the ladder here would need a second retirement mechanism.
        using var scenario = DrainScenario.Create(
            new RecordingEmailSender(_ => throw new EmailSendException("recipient refused", isTransient: false)));
        scenario.Queue.Enqueue(Messages.ProducerExample);

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.Failed.ShouldBe(1);
        scenario.Queue.Deleted.ShouldBeEmpty();
        scenario.Metrics.Named(EmailMetrics.FailedTotal)
            .ShouldHaveSingleItem()
            .Dimension(EmailMetrics.TransientDimension)
            .ShouldBe("false");
    }

    [Fact]
    public async Task A_job_whose_send_failed_is_retried_rather_than_treated_as_already_notified()
    {
        // The dedupe set must not absorb a job whose email never went out. Two deliveries of the same
        // job id in one execution, the first send failing: the second must be attempted.
        int attempts = 0;
        using var scenario = DrainScenario.Create(
            new RecordingEmailSender(_ =>
                ++attempts == 1
                    ? throw new EmailSendException("first attempt fails", isTransient: true)
                    : new EmailSendResult("second-attempt", null)));

        scenario.Queue.Enqueue(Messages.ProducerExample);
        scenario.Queue.Enqueue(Messages.ProducerExample, dequeueCount: 2);

        DrainOutcome outcome = await scenario.RunAsync();

        attempts.ShouldBe(2);
        outcome.Sent.ShouldBe(1);
        outcome.Failed.ShouldBe(1);
    }

    [Fact]
    public async Task A_queue_that_cannot_be_read_ends_the_execution_and_reports_a_failure()
    {
        // An ACA Job execution that cannot read its queue has nothing to do; the retry belongs to the
        // platform, which is where a backoff lives. The queue is untouched.
        using var scenario = DrainScenario.Create();
        scenario.Queue.ReceiveFailure = new InvalidOperationException("storage unreachable");

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.Faulted.ShouldBeTrue();
        outcome.ExitCode.ShouldBe(DrainOutcome.Failure);
        scenario.Queue.Receives.ShouldBe(1, "the drain ends rather than spinning on a broken queue");
    }

    [Fact]
    public async Task A_delete_that_fails_after_a_send_still_counts_the_send_and_faults_the_execution()
    {
        // The email went out, so it is counted and logged as sent — a delete failure is not a statement
        // about the notification. It is still a fault: the message will be redelivered, and once this
        // execution ends the in-run dedupe set is gone, so a second copy can go out. E-OPEN-5.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.ProducerExample);
        scenario.Queue.DeleteFailure = new InvalidOperationException("delete refused");

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.Sent.ShouldBe(1);
        outcome.Failed.ShouldBe(0);
        outcome.Faulted.ShouldBeTrue();
        outcome.ExitCode.ShouldBe(DrainOutcome.Failure);
        scenario.Metrics.Named(EmailMetrics.SentTotal).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_delete_that_fails_on_a_retired_message_faults_the_execution_without_counting_a_send()
    {
        // The other delete-failure shape, and the one whose consequence is worse than the sent one's: a
        // message retired at the threshold that cannot be deleted comes back, and comes back retired, so
        // it never leaves the queue on its own. The execution has to report that, and it must not report
        // it as a send or a failed send — nothing was handed to the provider at all.
        using var scenario = DrainScenario.Create(poisonDequeues: 3);
        scenario.Queue.Enqueue(Messages.ProducerExample, dequeueCount: 4);
        scenario.Queue.DeleteFailure = new InvalidOperationException("delete refused");

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.ShouldBe(new DrainOutcome(Sent: 0, Dropped: 1, Failed: 0, Faulted: true));
        outcome.ExitCode.ShouldBe(DrainOutcome.Failure);
        scenario.Sender.Sent.ShouldBeEmpty();
        scenario.Metrics.Named(EmailMetrics.SentTotal).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_drain_that_only_dropped_messages_still_exits_zero()
    {
        // Dropped is not Failed: an unreadable message and a duplicate are both terminal and both
        // deleted, so nothing is left on the queue and there is nothing for ACA to retry. An exit code
        // that said otherwise would put a permanently-red execution history in front of an operator for
        // a producer bug that this job already absorbed.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue("{ this is not json");
        scenario.Queue.Enqueue(Messages.ProducerExample, dequeueCount: 9);

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.ShouldBe(new DrainOutcome(Sent: 0, Dropped: 2, Failed: 0, Faulted: false));
        outcome.ExitCode.ShouldBe(DrainOutcome.Success);
        scenario.Queue.Remaining.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_empty_queue_ends_the_execution_cleanly()
    {
        // How a queue-triggered ACA Job ends. One receive, no send, exit zero.
        using var scenario = DrainScenario.Create();

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.ShouldBe(new DrainOutcome(Sent: 0, Dropped: 0, Failed: 0, Faulted: false));
        outcome.ExitCode.ShouldBe(DrainOutcome.Success);
        scenario.Queue.Receives.ShouldBe(1);
    }

    [Fact]
    public async Task Shutdown_before_the_first_receive_is_not_a_failure_and_takes_no_message()
    {
        // An ACA Job execution that hits its replica timeout is sent SIGTERM. Nothing was deleted and
        // nothing was sent, so the next execution picks the queue up where this one left it — that is a
        // deploy, not an incident.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.ProducerExample);

        DrainOutcome outcome = await scenario.RunAsync(new CancellationToken(canceled: true));

        outcome.ShouldBe(new DrainOutcome(Sent: 0, Dropped: 0, Failed: 0, Faulted: false));
        outcome.ExitCode.ShouldBe(DrainOutcome.Success);
        scenario.Queue.Receives.ShouldBe(0);
        scenario.Queue.Remaining.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Shutdown_during_a_send_leaves_the_message_and_does_not_mark_the_job_notified()
    {
        using CancellationTokenSource cancellation = new();
        using var scenario = DrainScenario.Create(
            new RecordingEmailSender(_ =>
            {
                cancellation.Cancel();
                throw new OperationCanceledException(cancellation.Token);
            }));
        scenario.Queue.Enqueue(Messages.ProducerExample);

        DrainOutcome outcome = await scenario.RunAsync(cancellation.Token);

        outcome.ShouldBe(new DrainOutcome(Sent: 0, Dropped: 0, Failed: 0, Faulted: false));
        outcome.ExitCode.ShouldBe(DrainOutcome.Success);
        scenario.Queue.Deleted.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unexpected_failure_in_the_send_path_is_counted_and_the_message_is_left_alone()
    {
        // Not an EmailSendException — a bug, or something the adapter did not wrap. It is still a
        // delivery attempt that failed, so it is counted and the message is left for redelivery rather
        // than deleted on a path nobody predicted.
        using var scenario = DrainScenario.Create(
            new RecordingEmailSender(_ => throw new InvalidOperationException("unexpected")));
        scenario.Queue.Enqueue(Messages.ProducerExample);

        DrainOutcome outcome = await scenario.RunAsync();

        outcome.Failed.ShouldBe(1);
        scenario.Queue.Deleted.ShouldBeEmpty();
        scenario.Metrics.Named(EmailMetrics.FailedTotal)
            .ShouldHaveSingleItem()
            .Dimension(EmailMetrics.TransientDimension)
            .ShouldBe("true", "an unclassified failure is assumed retryable; only the adapter says otherwise");
    }
}
